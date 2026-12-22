using ClubRunCoach.E2ETests.Pages;
using Microsoft.Playwright;

namespace ClubRunCoach.E2ETests.Hosting;

/// <summary>
/// One browser context per test: a fresh Blazor circuit (default plan and toggles), the chat page, and
/// CoachDashboard. A Playwright trace and a screenshot are kept only when the test fails.
/// </summary>
public abstract class BrowserSession : IAsyncLifetime
{
    // The chat box and the activity panel stick to the window, so in a full-page screenshot they'd cover the
    // content. This applies only while the screenshot is taken.
    private const string UnpinnedStyle = ".crc-composer,.crc-activity{position:static!important}";

    private readonly IBrowser _browser;
    private readonly Uri _webUrl;
    private readonly Uri _coachDashboardUrl;
    private IBrowserContext? _context;

    /// <summary>Creates the session for a running host.</summary>
    /// <param name="browser">The shared browser.</param>
    /// <param name="host">The running host.</param>
    protected BrowserSession(IBrowser browser, ClubRunCoachHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _browser = browser;
        _webUrl = host.WebUrl;
        _coachDashboardUrl = host.CoachDashboardUrl;
    }

    /// <summary>Gets the chat page.</summary>
    protected CoachPage Coach { get; private set; } = null!;

    /// <summary>Gets CoachDashboard.</summary>
    protected CoachDashboardPage Dashboard { get; private set; } = null!;

    /// <inheritdoc/>
    public virtual async ValueTask InitializeAsync()
    {
        _context = await _browser.NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 900 } });
        await _context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });
        Coach = new CoachPage(await _context.NewPageAsync(), _webUrl);
        Dashboard = new CoachDashboardPage(_context, _coachDashboardUrl);
    }

    /// <inheritdoc/>
    public virtual async ValueTask DisposeAsync()
    {
        if (_context is null)
            return;

        if (TestContext.Current.TestState?.Result == TestResult.Failed)
        {
            var name = SafeName(TestContext.Current.Test?.TestDisplayName ?? "test");
            var folder = Path.Combine(FakeModelFixture.ArtifactsDirectory, "failures");
            Directory.CreateDirectory(folder);
            await Coach.Page.ScreenshotAsync(new()
            {
                Path = Path.Combine(folder, $"{name}.png"),
                FullPage = true,
                Style = UnpinnedStyle,
            });
            await _context.Tracing.StopAsync(new() { Path = Path.Combine(folder, $"{name}.trace.zip") });
        }
        else
        {
            await _context.Tracing.StopAsync();
        }

        await _context.CloseAsync();
        GC.SuppressFinalize(this);
    }

    private static string SafeName(string name)
    {
        // Not Path.GetInvalidFileNameChars: on Linux it allows characters, such as ':', that GitHub's artifact upload rejects.
        var safe = new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_')]);
        return safe.Length > 120 ? safe[..120] : safe;
    }
}
