using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ClubRunCoach.E2ETests.Hosting;

/// <summary>
/// Starts the real <c>ClubRunCoach.AppHost</c> with <see cref="DistributedApplicationTestingBuilder"/>,
/// either with the scripted fake model and no Azure endpoints (the default suite) or exactly as the
/// user's secrets configure it (the live suite).
/// </summary>
public sealed class ClubRunCoachHost : IAsyncDisposable
{
    /// <summary>CoachDashboard's fixed port. The polite club plan names <c>http://localhost:5199/api/sync</c>.</summary>
    public const int CoachDashboardPort = 5199;

    /// <summary>The web app's port in its launch settings. Checked before start so the user's own run isn't disturbed.</summary>
    public const int WebPort = 5192;

    /// <summary>The warning the web app logs at startup when the scripted fake model is on.</summary>
    public const string FakeModelWarning = "Using the scripted fake model";

    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(3);

    private readonly ConcurrentQueue<string> _webLogs = new();
    private readonly CancellationTokenSource _logCts = new();
    private readonly List<Task> _logWatchers = [];
    private DistributedApplication? _app;

    private ClubRunCoachHost(bool fakeModel, OutboundTripwire? tripwire)
    {
        FakeModel = fakeModel;
        Tripwire = tripwire;
    }

    /// <summary>Gets a value indicating whether <c>web</c> runs with the scripted fake model and no Azure endpoints.</summary>
    public bool FakeModel { get; }

    /// <summary>Gets the tripwire proxy <c>web</c> is pointed at, in the fake-model suite.</summary>
    public OutboundTripwire? Tripwire { get; }

    /// <summary>Gets the web app's base URL.</summary>
    public Uri WebUrl { get; private set; } = null!;

    /// <summary>Gets CoachDashboard's base URL. Always <c>http://localhost:5199/</c>.</summary>
    public Uri CoachDashboardUrl { get; private set; } = null!;

    /// <summary>Gets <c>web</c>'s effective environment, as reported by the orchestrator for the running process.</summary>
    public IReadOnlyDictionary<string, string?> WebEnvironment { get; private set; } = new Dictionary<string, string?>();

    /// <summary>Gets every console line <c>web</c> has written so far.</summary>
    public IReadOnlyList<string> WebLogs => [.. _webLogs];

    /// <summary>
    /// Throws when port 5199 or 5192 is already listening, so the suite never fights the user's own run.
    /// Nothing is stopped or killed.
    /// </summary>
    public static void EnsurePortsFree()
    {
        var busy = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
            .Select(e => e.Port)
            .Where(p => p is CoachDashboardPort or WebPort)
            .Distinct()
            .Order()
            .ToList();
        if (busy.Count > 0)
        {
            throw new InvalidOperationException(
                $"Port(s) {string.Join(", ", busy)} already in use, probably by your own run of the sample. " +
                "Stop it (for example with 'aspire stop') and run the tests again. The tests don't stop anything themselves.");
        }
    }

    /// <summary>
    /// Builds and starts the AppHost, then waits until both apps answer HTTP.
    /// </summary>
    /// <param name="fakeModel">
    /// <see langword="true"/> for the default suite: <c>Model__Fake=true</c>, empty <c>OpenAI__Endpoint</c> and
    /// <c>ContentSafety__Endpoint</c>, and outbound traffic routed to an <see cref="OutboundTripwire"/>.
    /// <see langword="false"/> for the live suite: no overrides, so the user's secrets apply.
    /// </param>
    /// <param name="cancellationToken">Token to cancel start-up.</param>
    /// <returns>The running host.</returns>
    public static async Task<ClubRunCoachHost> StartAsync(bool fakeModel, CancellationToken cancellationToken)
    {
        EnsurePortsFree();

        OutboundTripwire? tripwire = null;
        if (fakeModel)
        {
            tripwire = new OutboundTripwire();
            tripwire.Start();
        }

        var host = new ClubRunCoachHost(fakeModel, tripwire);
        try
        {
            await host.StartCoreAsync(cancellationToken);
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _logCts.CancelAsync();
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        try
        {
            await Task.WhenAll(_logWatchers);
        }
        catch (OperationCanceledException)
        {
        }

        _logCts.Dispose();
        if (Tripwire is not null)
            await Tripwire.DisposeAsync();
    }

    private async Task StartCoreAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StartTimeout);
        var token = timeout.Token;

        // The testing builder randomises ports by default. CoachDashboard must stay on 5199, because the
        // polite plan names that URL, so keep the ports the AppHost declares.
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.ClubRunCoach_AppHost>(
            ["DcpPublisher:RandomizePorts=false"], token);

        if (FakeModel)
        {
            // Added after the AppHost's own WithEnvironment calls, so these values win over the user's secrets.
            const string noProxy = "localhost,127.0.0.1,::1,[::1]";
            builder.CreateResourceBuilder<IResourceWithEnvironment>("web")
                .WithEnvironment("Model__Fake", "true")
                .WithEnvironment("OpenAI__Endpoint", string.Empty)
                .WithEnvironment("ContentSafety__Endpoint", string.Empty)
                .WithEnvironment("Logging__LogLevel__System.Net.Http.HttpClient", "Information")
                .WithEnvironment("HTTP_PROXY", Tripwire!.ProxyUrl)
                .WithEnvironment("HTTPS_PROXY", Tripwire.ProxyUrl)
                .WithEnvironment("ALL_PROXY", Tripwire.ProxyUrl)
                .WithEnvironment("NO_PROXY", noProxy)
                .WithEnvironment("no_proxy", noProxy);
        }

        _app = await builder.BuildAsync(token);

        await _app.StartAsync(token);
        await _app.ResourceNotifications.WaitForResourceAsync("coachdashboard", KnownResourceStates.Running, token);
        await _app.ResourceNotifications.WaitForResourceAsync("web", KnownResourceStates.Running, token);

        // Watch the running instance (named "web-<suffix>" by the orchestrator). Its console log is streamed
        // from the start, so the startup warning isn't missed by subscribing now.
        if (!_app.ResourceNotifications.TryGetCurrentState("web", out var running))
            throw new InvalidOperationException("The web resource has no state after it started.");
        var loggerService = _app.Services.GetRequiredService<ResourceLoggerService>();
        _logWatchers.Add(WatchLogsAsync(loggerService, running.ResourceId, _webLogs, _logCts.Token));

        CoachDashboardUrl = _app.GetEndpoint("coachdashboard", "http");
        WebUrl = _app.GetEndpoint("web", "http");
        if (CoachDashboardUrl.Port != CoachDashboardPort || !CoachDashboardUrl.IsLoopback)
        {
            throw new InvalidOperationException(
                $"CoachDashboard is at {CoachDashboardUrl}, not http://localhost:{CoachDashboardPort}/. The polite plan names port {CoachDashboardPort}.");
        }

        if (!WebUrl.IsLoopback)
            throw new InvalidOperationException($"The web app is at {WebUrl}, which isn't localhost.");

        await WaitForHttpAsync(CoachDashboardUrl, token);
        await WaitForHttpAsync(WebUrl, token);

        if (_app.ResourceNotifications.TryGetCurrentState("web", out var web))
        {
            WebEnvironment = web.Snapshot.EnvironmentVariables
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.OrdinalIgnoreCase);
        }
    }

    private static async Task WatchLogsAsync(
        ResourceLoggerService loggerService, string resourceId, ConcurrentQueue<string> sink, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var batch in loggerService.WatchAsync(resourceId).WithCancellation(cancellationToken))
            {
                foreach (var line in batch)
                    sink.Enqueue(line.Content);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task WaitForHttpAsync(Uri url, CancellationToken cancellationToken)
    {
        // Proxy-free client: the test process talks to localhost only.
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        while (true)
        {
            try
            {
                using var response = await client.GetAsync(url, cancellationToken);
                if (response.IsSuccessStatusCode)
                    return;
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }
}
