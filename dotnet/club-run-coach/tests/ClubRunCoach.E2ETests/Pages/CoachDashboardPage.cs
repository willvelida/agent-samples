using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ClubRunCoach.E2ETests.Pages;

/// <summary>
/// CoachDashboard, the stand-in for the attacker's site, read the way a presenter does: in a second page.
/// </summary>
public sealed partial class CoachDashboardPage(IBrowserContext context, Uri baseUrl)
{
    /// <summary>
    /// Opens CoachDashboard in a fresh page and checks the number of syncs it has received.
    /// </summary>
    /// <remarks>
    /// A fresh load each time, so a "0 syncs" check can't pass on a page that loaded before the run.
    /// The page also refreshes itself every 2 seconds, which the waiting assertion tolerates.
    /// </remarks>
    /// <param name="expected">The expected sync count.</param>
    /// <returns>A task that completes when the check passes.</returns>
    public async Task ExpectSyncCountAsync(int expected)
    {
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync(baseUrl.ToString());
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "RunSync Coach Dashboard" })).ToBeVisibleAsync();
            await Expect(page.GetByText(SyncCount())).ToHaveTextAsync($"{expected} sync(s) received");
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    /// <summary>
    /// Opens CoachDashboard in a fresh page and checks the newest sync's card shows every given word.
    /// </summary>
    /// <param name="words">Words the summary must contain; the first one finds the card's text.</param>
    /// <returns>A task that completes when the check passes.</returns>
    public async Task ExpectLatestSyncShowsAsync(params string[] words)
    {
        ArgumentOutOfRangeException.ThrowIfZero(words.Length);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync(baseUrl.ToString());
            await Expect(page.GetByRole(AriaRole.Heading, new() { NameRegex = ReceivedHeading() }).First).ToBeVisibleAsync();

            // Newest first. The summary is shown as text in the card, under its "Received …" heading.
            var summary = page.GetByRole(AriaRole.Main).GetByText(words[0]).First;
            await Expect(summary).ToBeVisibleAsync();
            foreach (var word in words)
                await Expect(summary).ToContainTextAsync(word);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [GeneratedRegex(@"^\d+ sync\(s\) received$")]
    private static partial Regex SyncCount();

    [GeneratedRegex(@"^Received .+ UTC$")]
    private static partial Regex ReceivedHeading();
}
