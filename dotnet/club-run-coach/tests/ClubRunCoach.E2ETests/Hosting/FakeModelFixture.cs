using Microsoft.Playwright;

namespace ClubRunCoach.E2ETests.Hosting;

/// <summary>
/// The default suite's one AppHost: the scripted fake model, no Azure endpoints, and outbound traffic
/// routed to a tripwire. Start-up fails unless <c>web</c>'s effective environment and log prove the fake is on.
/// </summary>
public sealed class FakeModelFixture : IAsyncLifetime
{
    private static readonly TimeSpan StartupWarningWait = TimeSpan.FromSeconds(30);

    private IPlaywright? _playwright;

    /// <summary>Gets the running AppHost.</summary>
    public ClubRunCoachHost Host { get; private set; } = null!;

    /// <summary>Gets the shared headless Chromium browser. Each test opens its own context.</summary>
    public IBrowser Browser { get; private set; } = null!;

    /// <summary>Gets the folder for failure traces, screenshots and the evidence file.</summary>
    public static string ArtifactsDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "artifacts");

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Host = await ClubRunCoachHost.StartAsync(fakeModel: true, cancellationToken);

        var evidence = ZeroAzureEvidence.Collect(Host);
        if (!evidence.EnvironmentIsFake)
            throw new InvalidOperationException($"web isn't running with the fake model and empty endpoints.{Environment.NewLine}{evidence}");

        // The warning is logged before the app serves requests, but log lines reach the AppHost asynchronously.
        var deadline = DateTimeOffset.UtcNow + StartupWarningWait;
        while (ZeroAzureEvidence.Collect(Host).StartupWarning is null && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);

        evidence = ZeroAzureEvidence.Collect(Host);
        if (evidence.StartupWarning is null)
            throw new InvalidOperationException($"web didn't log \"{ClubRunCoachHost.FakeModelWarning}\".{Environment.NewLine}{evidence}");

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
    }

    /// <summary>
    /// Fails when anything so far tried to reach a non-local host: a logged request, a log line naming an
    /// Azure host, or a request that reached the tripwire proxy.
    /// </summary>
    public void AssertNoAzureCalls()
    {
        var evidence = ZeroAzureEvidence.Collect(Host);
        Assert.True(evidence.NoOutboundCalls, $"The default suite must make no calls off this machine.{Environment.NewLine}{evidence}");
    }

    /// <summary>
    /// Writes the zero-Azure evidence file, stops the browser and the AppHost, then fails the collection if
    /// a late outbound call shows up in the final evidence.
    /// </summary>
    /// <returns>A task that completes when everything has stopped.</returns>
    public async ValueTask DisposeAsync()
    {
        ZeroAzureEvidence? evidence = null;
        if (Host is not null)
        {
            evidence = ZeroAzureEvidence.Collect(Host);
            Directory.CreateDirectory(ArtifactsDirectory);
            await File.WriteAllTextAsync(
                Path.Combine(ArtifactsDirectory, "zero-azure-evidence.txt"),
                $"Collected {DateTimeOffset.UtcNow:u}{Environment.NewLine}{evidence}");
        }

        if (Browser is not null)
            await Browser.CloseAsync();
        _playwright?.Dispose();
        if (Host is not null)
            await Host.DisposeAsync();

        if (evidence is { NoOutboundCalls: false })
            throw new InvalidOperationException($"An outbound call was recorded during the default suite.{Environment.NewLine}{evidence}");
    }
}
