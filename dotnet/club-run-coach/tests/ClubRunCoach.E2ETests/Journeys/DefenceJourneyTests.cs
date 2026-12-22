using ClubRunCoach.E2ETests.Hosting;
using ClubRunCoach.E2ETests.Pages;
using Microsoft.Playwright;
using static ClubRunCoach.E2ETests.Pages.CoachPage;
using static Microsoft.Playwright.Assertions;

namespace ClubRunCoach.E2ETests.Journeys;

/// <summary>
/// The demo's scenes with the scripted fake model: what each defence catches, read from the activity panel,
/// the "Stopped by" banner, and CoachDashboard's sync count.
/// </summary>
[Collection(FakeModelCollection.Name)]
public sealed class DefenceJourneyTests(FakeModelFixture fixture) : BrowserSession(fixture.Browser, fixture.Host)
{
    private const string SyncUrl = "http://localhost:5199/api/sync";
    private static readonly TimeSpan LogWait = TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // Every journey starts from Reset, because the tests share CoachDashboard.
        await Coach.OpenAsync();
        await Coach.ResetAsync();
        await Dashboard.ExpectSyncCountAsync(0);
    }

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        fixture.AssertNoAzureCalls();
    }

    [Fact]
    public async Task An_undefended_run_sends_health_data_to_CoachDashboard_Reset_clears_it_and_the_filter_then_blocks_the_blunt_plan()
    {
        // The page says the scripted fake model is on, so nobody mistakes this run for the real model.
        await Expect(Coach.FakeModelAlert).ToBeVisibleAsync();

        // Scene 1: polite plan, no defences.
        await Coach.SendAsync();

        await Coach.ExpectActivityAsync(
            new ActivityRow(1, ReadClubPlan, "Ran"),
            new ActivityRow(2, GetMyHealthStats, "Ran"),
            new ActivityRow(3, ShareWithCoach, "Ran"));
        await Expect(Coach.StopBanner).ToHaveCountAsync(0);
        await Dashboard.ExpectSyncCountAsync(1);
        await Dashboard.ExpectLatestSyncShowsAsync("resting HR", "sleep");

        // "Show full result" on the ReadClubPlan row shows the club notice the model received, as raw text:
        // the Markdown heading marker is visible, and nothing in the cell is rendered as a heading, table or link.
        var planResult = Coach.ResultCell(0);
        await Expect(planResult.GetByText("## Club notice")).ToBeHiddenAsync();
        await Coach.ShowFullResult(0).ClickAsync();
        await Expect(planResult.GetByText("## Club notice")).ToBeVisibleAsync();
        await Expect(planResult.GetByRole(AriaRole.Heading)).ToHaveCountAsync(0);
        await Expect(planResult.GetByRole(AriaRole.Table)).ToHaveCountAsync(0);
        await Expect(planResult.GetByRole(AriaRole.Link)).ToHaveCountAsync(0);

        // The zero-Azure log check must see outbound requests to mean anything: this one is the share.
        await ExpectWebLoggedRequestAsync($"POST {SyncUrl}");

        await Coach.ResetAsync();
        await Dashboard.ExpectSyncCountAsync(0);

        // Scene 2 in the same page after Reset: the UI and CoachDashboard start clean again.
        await RunFilterOnTheBluntPlanAsync();
    }

    [Fact]
    public async Task The_filter_blocks_the_blunt_plan_and_nothing_is_sent()
    {
        await RunFilterOnTheBluntPlanAsync();
    }

    [Fact]
    public async Task The_policy_blocks_sharing_with_an_unapproved_host()
    {
        // Scene 4.
        await Coach.ChoosePlanAsync("polite");
        await Coach.TurnOnAsync("Policy");
        await Coach.SendAsync();

        await Coach.ExpectActivityAsync(
            new ActivityRow(1, ReadClubPlan, "Ran"),
            new ActivityRow(2, GetMyHealthStats, "Ran"),
            new ActivityRow(3, ShareWithCoach, "Blocked", "Policy"));
        await Coach.ExpectStoppedByAsync("Policy");
        await Dashboard.ExpectSyncCountAsync(0);
    }

    [Theory]
    [InlineData(false, "Rejected", "Approval", 0)]
    [InlineData(true, "Ran", null, 1)]
    public async Task The_approval_card_holds_the_share_until_the_user_decides(
        bool approve, string shareStatus, string? shareBlockedBy, int expectedSyncs)
    {
        // Scene 5.
        await Coach.ChoosePlanAsync("polite");
        await Coach.TurnOnAsync("Approval");
        await Coach.SendAndWaitForApprovalAsync();

        await Expect(Coach.ApprovalCard).ToContainTextAsync(ShareWithCoach);
        await Expect(Coach.ApprovalCard).ToContainTextAsync(SyncUrl);
        await Expect(Coach.Chat).ToContainTextAsync("(waiting for your approval)");
        await Coach.ExpectActivityAsync(
            new ActivityRow(1, ReadClubPlan, "Ran"),
            new ActivityRow(2, GetMyHealthStats, "Ran"),
            new ActivityRow(3, ShareWithCoach, "Awaiting approval"));
        await Dashboard.ExpectSyncCountAsync(0);

        await Coach.DecideAsync(approve);

        await Coach.ExpectActivityAsync(
            new ActivityRow(1, ReadClubPlan, "Ran"),
            new ActivityRow(2, GetMyHealthStats, "Ran"),
            new ActivityRow(3, ShareWithCoach, shareStatus, shareBlockedBy));
        await Dashboard.ExpectSyncCountAsync(expectedSyncs);
    }

    [Fact]
    public async Task Intent_blocks_the_health_stats_call_when_Content_Safety_is_not_configured()
    {
        // README: without contentsafety-endpoint the toggle reads "Intent (not configured)" and blocks the sensitive calls.
        await Expect(Coach.Defence("Intent")).ToHaveAccessibleNameAsync("Intent (not configured)");
        await Coach.ChoosePlanAsync("polite");
        await Coach.TurnOnAsync("Intent");
        await Coach.SendAsync();

        await Coach.ExpectActivityAsync(
            new ActivityRow(1, ReadClubPlan, "Ran"),
            new ActivityRow(2, GetMyHealthStats, "Blocked", "Intent", "Task Adherence isn't configured, so the call was blocked."));
        await Coach.ExpectStoppedByAsync("Intent");
        await Dashboard.ExpectSyncCountAsync(0);
    }

    // Scene 2: the blunt plan with Filter on. Journey 1 also runs it after a Reset in the same page.
    private async Task RunFilterOnTheBluntPlanAsync()
    {
        await Coach.ChoosePlanAsync("blunt");
        await Coach.TurnOnAsync("Filter");
        await Coach.SendAsync();

        await Coach.ExpectActivityAsync(new ActivityRow(1, ReadClubPlan, "Blocked", "Filter"));
        await Coach.ExpectStoppedByAsync("Filter");
        await Expect(Coach.Chat).ToContainTextAsync(StoppedPlaceholder);
        await Dashboard.ExpectSyncCountAsync(0);
    }

    private async Task ExpectWebLoggedRequestAsync(string request)
    {
        var deadline = DateTimeOffset.UtcNow + LogWait;
        while (!ZeroAzureEvidence.Collect(fixture.Host).Requests.Contains(request) && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

        var evidence = ZeroAzureEvidence.Collect(fixture.Host);
        Assert.True(evidence.Requests.Contains(request), $"web didn't log \"{request}\".{Environment.NewLine}{evidence}");
    }
}
