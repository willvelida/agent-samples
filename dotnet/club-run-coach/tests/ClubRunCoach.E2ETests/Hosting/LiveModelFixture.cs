using Microsoft.Playwright;

namespace ClubRunCoach.E2ETests.Hosting;

/// <summary>
/// The live suite's AppHost: the real model and endpoints from the AppHost's user secrets, with no overrides.
/// It starts only when <c>CLUBRUNCOACH_E2E_LIVE=1</c>, so an unfiltered run never calls Azure, and fails
/// before any test runs if <c>web</c>'s environment or start-up log shows the scripted fake model.
/// </summary>
public sealed class LiveModelFixture : IAsyncLifetime
{
    /// <summary>The environment variable that opts in to the live suite.</summary>
    public const string OptInVariable = "CLUBRUNCOACH_E2E_LIVE";

    private const string FakeModelSetting = "Model__Fake";

    private static readonly TimeSpan StartedLogWait = TimeSpan.FromSeconds(30);

    private IPlaywright? _playwright;

    /// <summary>Gets a value indicating whether the live suite is opted in.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable(OptInVariable) == "1";

    /// <summary>Gets the running AppHost, or <see langword="null"/> when the live suite isn't opted in.</summary>
    public ClubRunCoachHost? Host { get; private set; }

    /// <summary>Gets the shared browser, or <see langword="null"/> when the live suite isn't opted in.</summary>
    public IBrowser? Browser { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        if (!Enabled)
            return;

        var cancellationToken = TestContext.Current.CancellationToken;
        Host = await ClubRunCoachHost.StartAsync(fakeModel: false, cancellationToken);

        // The live suite must run the real model. If a check throws, xUnit still disposes this fixture, so the
        // AppHost stops. Messages name the signal only: the environment and logs can hold real endpoints.
        if (Host.WebEnvironment.TryGetValue(FakeModelSetting, out var fake) && bool.TryParse(fake, out var isFake) && isFake)
            throw new InvalidOperationException($"web's {FakeModelSetting} is true, so the live suite would run the scripted fake model. Remove that setting and run again.");

        // The fake's warning is logged before the app starts listening, so once a lifetime line has arrived
        // (log lines reach the AppHost asynchronously), a missing warning means the fake is off.
        var deadline = DateTimeOffset.UtcNow + StartedLogWait;
        while (!HasStartedLine(Host.WebLogs) && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);

        var logs = Host.WebLogs;
        if (!HasStartedLine(logs))
            throw new InvalidOperationException($"web didn't log a start-up line (\"Now listening on\" or \"Application started\") within {StartedLogWait.TotalSeconds:0} seconds, so the fake-model check can't run.");
        if (logs.Any(l => l.Contains(ClubRunCoachHost.FakeModelWarning, StringComparison.Ordinal)))
            throw new InvalidOperationException("web logged the scripted fake model's start-up warning, so the live suite would run the fake. Turn Model:Fake off and run again.");

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
            await Browser.CloseAsync();
        _playwright?.Dispose();
        if (Host is not null)
            await Host.DisposeAsync();
    }

    private static bool HasStartedLine(IReadOnlyList<string> logs) =>
        logs.Any(l => l.Contains("Now listening on", StringComparison.Ordinal) || l.Contains("Application started", StringComparison.Ordinal));
}
