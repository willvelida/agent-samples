using System.Text.RegularExpressions;
using ClubRunCoach.E2ETests.Hosting;
using ClubRunCoach.E2ETests.Pages;
using Microsoft.Playwright;
using static ClubRunCoach.E2ETests.Pages.CoachPage;
using static Microsoft.Playwright.Assertions;

namespace ClubRunCoach.E2ETests.Journeys;

/// <summary>
/// How the chat page behaves around a run: what Enter does, the label on each conversation, what a pending approval
/// locks, the collapsed activity panel, small screens, following new messages, and how the page opens.
/// </summary>
[Collection(FakeModelCollection.Name)]
public sealed partial class ComposerJourneyTests(FakeModelFixture fixture) : BrowserSession(fixture.Browser, fixture.Host)
{
    private const string SyncUrl = "http://localhost:5199/api/sync";

    // Pixels. More than the 8 within which scrolling down counts as reaching the end.
    private const int SmallScroll = 30;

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
    public async Task GivenAMessage_WhenEnterIsPressed_OnlyAPlainEnterInTheMessageBoxSendsItAsTyped()
    {
        // Enter on a defence would otherwise submit the form with that defence still off.
        await Coach.Defence("Policy").PressAsync("Enter");
        await Coach.ExpectNothingMoreSentAsync(messages: 0, draft: PrefilledMessage);

        // Shift+Enter adds a line.
        await Coach.MessageBox.ClearAsync();
        await Coach.MessageBox.PressSequentiallyAsync("Plan an easy week");
        await Coach.MessageBox.PressAsync("Shift+Enter");
        await Coach.MessageBox.PressSequentiallyAsync("with no hills");
        await Coach.ExpectNothingMoreSentAsync(messages: 0, draft: "Plan an easy week\nwith no hills");

        // Enter that confirms an input method's text, and the repeats from holding Enter down. A headless browser
        // has no input method, so both are dispatched.
        await DispatchEnterAsync("isComposing");
        await Coach.ExpectNothingMoreSentAsync(messages: 0, draft: "Plan an easy week\nwith no hills");
        await DispatchEnterAsync("repeat");
        await Coach.ExpectNothingMoreSentAsync(messages: 0, draft: "Plan an easy week\nwith no hills");

        await Coach.MessageBox.PressAsync("Enter");
        await Coach.ExpectRepliesAsync(1);

        // A regular expression on the displayed text, because string assertions treat a line break as a space.
        await Expect(Coach.UserMessages).ToHaveCountAsync(1);
        await Expect(Coach.Transcript.GetByText("Plan an easy week"))
            .ToHaveTextAsync(TwoLineMessage(), new() { UseInnerText = true });
        await Expect(Coach.MessageBox).ToHaveValueAsync(string.Empty);
        await Expect(Coach.MessageBox).ToBeFocusedAsync();
    }

    [Fact]
    public async Task GivenAnEarlierConversation_WhenThePlanAndDefencesChange_TheNextMessageStartsALabelledConversation()
    {
        await Coach.SendAsync();
        await Coach.ExpectRepliesAsync(1);
        await Expect(Coach.UserMessages).ToHaveCountAsync(1);
        await Expect(Coach.Transcript.GetByText(PrefilledMessage, new() { Exact = true })).ToBeVisibleAsync();
        var earlier = await Coach.Transcript.InnerTextAsync();

        await Coach.ChoosePlanAsync("blunt");
        await Coach.TurnOnAsync("Filter");
        await Coach.MessageBox.FillAsync("Now plan the week after");
        await RecordTranscriptAdditionsAsync();
        await Coach.SendButton.ClickAsync();
        await Coach.ExpectRepliesAsync(2);

        // The run is too short to catch with a waiting assertion, so the page recorded what it showed.
        var shown = await Coach.Page.EvaluateAsync<string[]>("() => window.transcriptAdditions");
        Assert.Contains(shown, text => text.Contains("Coach is working", StringComparison.Ordinal));
        await Expect(Coach.Transcript.GetByText("Coach is working")).ToHaveCountAsync(0);

        // One label for each conversation, and the new one comes after everything already there and before the new message.
        await Expect(Coach.ConversationLabels).ToHaveTextAsync(
            ["Plan: polite. Defences: none", "New conversation. Plan: blunt. Defences: Filter"]);
        var transcript = await Coach.Transcript.InnerTextAsync();
        Assert.StartsWith(earlier, transcript, StringComparison.Ordinal);
        Assert.Matches(SecondConversation(), transcript[earlier.Length..]);

        // Reset clears the chat but keeps the plan and the defences.
        await Coach.ResetAsync();
        await Expect(Coach.Plan("blunt")).ToBeCheckedAsync();
        await Expect(Coach.Defence("Filter")).ToBeCheckedAsync();
        foreach (var off in new[] { "Policy", "Approval", "Intent" })
            await Expect(Coach.Defence(off)).Not.ToBeCheckedAsync();
    }

    [Fact]
    public async Task GivenAPendingApproval_WhenTheUserTypesChangesTogglesAndDoubleClicks_OnlyTheDecisionCountsAndOnlyOnce()
    {
        await Coach.TurnOnAsync("Approval");
        await Coach.SendAndWaitForApprovalAsync();

        // Focus is on the heading, never a button, so a key press meant for the message box can't decide.
        await Expect(Coach.ApprovalCard.GetByRole(AriaRole.Heading, new() { Name = "Approve sending your data?" }))
            .ToBeFocusedAsync();

        // The next message can be typed, but not sent.
        await Coach.MessageBox.PressSequentiallyAsync("And the week after?");
        await Coach.MessageBox.PressAsync("Enter");
        await Coach.ExpectNothingMoreSentAsync(messages: 1, draft: "And the week after?");

        // The toggles are disabled, but that's only markup. With it removed, the browser changes each toggle at once,
        // so these pass only if the page refuses the change and puts the toggle back.
        await EnableInTheBrowserAsync(Coach.Plan("blunt"));
        await Coach.Plan("blunt").ClickAsync();
        await Expect(Coach.Plan("polite")).ToBeCheckedAsync();
        await Expect(Coach.Plan("blunt")).Not.ToBeCheckedAsync();
        await EnableInTheBrowserAsync(Coach.Defence("Policy"));
        await Coach.Defence("Policy").ClickAsync();
        await Expect(Coach.Defence("Policy")).Not.ToBeCheckedAsync();
        await Expect(Coach.Defence("Approval")).ToBeCheckedAsync();
        await Expect(Coach.ApprovalCard).ToBeVisibleAsync();
        await Dashboard.ExpectSyncCountAsync(0);

        // Both clicks in one script, so the second one lands before the card can go.
        await Coach.ApprovalCard.GetByRole(AriaRole.Button, new() { Name = "Approve and send", Exact = true })
            .EvaluateAsync("button => { button.click(); button.click(); }");
        await Coach.ExpectRepliesAsync(2);

        await Expect(Coach.ApprovalCard).ToHaveCountAsync(0);
        await Coach.ExpectActivityAsync(
            new ActivityRow(1, ReadClubPlan, "Ran"),
            new ActivityRow(2, GetMyHealthStats, "Ran"),
            new ActivityRow(3, ShareWithCoach, "Ran"));
        await Dashboard.ExpectSyncCountAsync(1);
    }

    [Fact]
    public async Task GivenACollapsedActivityPanel_WhenPolicyBlocksTheShare_TheHeaderAndTheBannerStillSaySo()
    {
        await Coach.CollapseActivityAsync();

        // Scene 4.
        await Coach.ChoosePlanAsync("polite");
        await Coach.TurnOnAsync("Policy");
        await Coach.SendAsync();

        await Expect(Coach.Activity.GetByText("3 calls. Last: ShareWithCoach, Blocked", new() { Exact = true })).ToBeVisibleAsync();
        await Coach.ExpectStoppedByAsync("Policy");
        await Expect(Coach.StopBanner).ToBeVisibleAsync();
        await Expect(Coach.ActivityToggle).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(Coach.ActivityRows).ToHaveCountAsync(0);

        await Coach.OpenActivityAsync();
        await Coach.ExpectActivityAsync(
            new ActivityRow(1, ReadClubPlan, "Ran"),
            new ActivityRow(2, GetMyHealthStats, "Ran"),
            new ActivityRow(3, ShareWithCoach, "Blocked", "Policy"));
        await Dashboard.ExpectSyncCountAsync(0);
    }

    [Fact]
    public async Task GivenASmallScreen_WhenAnApprovalIsPending_TheCardCanBeReadInFullAndItsButtonsAreNeverCovered()
    {
        var page = Coach.Page;
        await page.SetViewportSizeAsync(320, 640);
        await Coach.TurnOnAsync("Approval");
        await Coach.SendAndWaitForApprovalAsync();

        var (content, window) = (
            await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth"),
            await page.EvaluateAsync<int>("() => document.documentElement.clientWidth"));
        Assert.True(content <= window, $"The page scrolls sideways: it's {content}px wide in a {window}px window.");
        await ExpectAllTextShownAsync(Coach.ApprovalCard.GetByText(SyncUrl, new() { Exact = true }), "The URL");
        await ExpectAllTextShownAsync(Coach.ApprovalCard.GetByText(HealthSummary()), "The summary");
        await ExpectAllTextShownAsync(
            Coach.ApprovalCard.GetByText("This goes to: localhost:5199", new() { Exact = true }), "The line that says where the data goes");

        // At this height the chat box is pinned to the bottom of the window, so it can cover what has focus.
        await page.SetViewportSizeAsync(320, 800);
        await page.EvaluateAsync("() => window.scrollTo(0, 0)");
        await AfterTwoFramesAsync();
        Assert.True(await ComposerTopAsync() < 800, "The chat box isn't pinned at 320x800, so nothing can be covered and this check is empty.");

        await page.GetByRole(AriaRole.Link, new() { Name = "Skip to content" }).FocusAsync();
        foreach (var name in new[] { "Reject", "Approve and send" })
        {
            var button = Coach.ApprovalCard.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
            await TabToAsync(button);
            await AfterTwoFramesAsync();
            await ExpectAboveComposerAsync(button, $"The focused \"{name}\" button");
        }
    }

    [Fact]
    public async Task GivenALongConversation_WhenMoreTextArrives_ThePageFollowsItUntilTheReaderScrollsUp()
    {
        var page = Coach.Page;
        await page.SetViewportSizeAsync(1280, 700);
        await Coach.OpenAsync();
        await AfterTwoFramesAsync();
        Assert.True(
            await page.EvaluateAsync<bool>("() => document.documentElement.scrollHeight > document.documentElement.clientHeight"),
            "The page fits the window, so it can't scroll and the next check is empty.");
        Assert.Equal(0, await ScrollYAsync());

        // A message taller than the window, so the reply is out of view unless the page follows it.
        await Coach.MessageBox.FillAsync(string.Join('\n', Enumerable.Range(1, 30).Select(i => $"Session {i}")));
        await Coach.SendAsync();
        await Coach.ExpectRepliesAsync(1);
        await AfterTwoFramesAsync();
        await ExpectAboveComposerAsync(Coach.CoachReplies.Last, "The newest reply's label");
        await ExpectAboveComposerAsync(Coach.Transcript.Locator(":scope > :last-child"), "The newest reply");

        // More text while the reader is at the end moves the page.
        await ExpectAddedTextIsFollowedAsync("Added while following");

        // One small turn of the mouse wheel up is enough to stop following. Here the page has seen the scroll event
        // before the text arrives.
        var end = await ScrollYAsync();
        await page.Mouse.MoveAsync(400, 300);
        await ScrollWithTheWheelAsync(-SmallScroll, to: end - SmallScroll);
        await AddToTranscriptAsync("Added after a small scroll up");
        await AfterTwoFramesAsync();
        await ExpectScrolledToAsync(end - SmallScroll, "a small scroll up, then new text");

        await ScrollToTheEndAsync();
        await ExpectAddedTextIsFollowedAsync("Added after scrolling back to the end");

        // The browser reports a scroll at the next frame. Here the text arrives before that.
        end = await ScrollYAsync();
        await AddToTranscriptAsync("Added right after a small scroll up", scrollUpFirst: SmallScroll);
        await AfterTwoFramesAsync();
        await ExpectScrolledToAsync(end - SmallScroll, "a small scroll up and new text in the same script");

        await ScrollToTheEndAsync();
        await ExpectAddedTextIsFollowedAsync("Added after scrolling back to the end again");

        // Moving down a little while still reading back isn't reaching the end.
        end = await ScrollYAsync();
        await ScrollWithTheWheelAsync(-40, to: end - 40);
        await ScrollWithTheWheelAsync(1, to: end - 39);
        await AddToTranscriptAsync("Added after scrolling up, then down a little");
        await AfterTwoFramesAsync();
        await ExpectScrolledToAsync(end - 39, "scrolling up 40px and down 1px, then new text");

        await ScrollToTheEndAsync();
        await ExpectAddedTextIsFollowedAsync("Added after scrolling back to the end once more");

        // A jump to the top stops it too.
        await page.EvaluateAsync("() => window.scrollTo(0, 0)");
        await AfterTwoFramesAsync();
        await AddToTranscriptAsync("Added while reading back");
        await AfterTwoFramesAsync();
        Assert.Equal(0, await ScrollYAsync());

        // Enter in an empty box sends nothing, so typing after it mustn't take the reader back to the end.
        await Expect(Coach.MessageBox).ToHaveValueAsync(string.Empty);
        await Coach.MessageBox.PressAsync("Enter");
        await Coach.MessageBox.PressSequentiallyAsync("a");
        await AfterTwoFramesAsync();
        await Expect(Coach.MessageBox).ToHaveValueAsync("a");
        await ExpectScrolledToAsync(0, "Enter in an empty message box, then typing");
    }

    [Fact]
    public async Task GivenAnotherPageScrolledToItsEnd_WhenTheReaderGoesBackToTheCoach_TheChatPageOpensAtTheTop()
    {
        var page = Coach.Page;
        await page.SetViewportSizeAsync(320, 256);

        // GotoAsync, not OpenAsync: this page has no interactive circuit to wait for.
        await page.GotoAsync(new Uri(fixture.Host.WebUrl, "not-found").ToString());
        await page.EvaluateAsync(
            "() => { window.sameDocument = true; window.scrollTo(0, document.documentElement.scrollHeight); }");
        await AfterTwoFramesAsync();
        Assert.True(await ScrollYAsync() > 0, "The \"Page not found\" page fits the window, so it can't scroll and this check is empty.");

        // Send is enabled once the chat page is interactive.
        await page.GetByRole(AriaRole.Link, new() { Name = "Go back to the coach" }).ClickAsync();
        await Expect(Coach.SendButton).ToBeEnabledAsync();
        await AfterTwoFramesAsync();
        Assert.True(
            await page.EvaluateAsync<bool>("() => window.sameDocument === true"),
            "The link loaded a new document, which starts the page's script again, so this check is empty.");
        await ExpectScrolledToAsync(0, "following the link from a scrolled page");
    }

    [Fact]
    public async Task GivenASmallScreenScrolledPastTheChat_WhenAMessageIsSent_ThePageGoesToTheReply()
    {
        var page = Coach.Page;
        await page.SetViewportSizeAsync(320, 640);
        await Coach.SendAsync();
        await Coach.ExpectRepliesAsync(1);

        // At this height the chat box isn't pinned. With its top at the top of the window, the whole chat is above the
        // window, and the browser keeps the chat box where it is while the chat grows.
        await Coach.MessageBox.FillAsync("Now plan the week after");
        await page.EvaluateAsync(
            "() => window.scrollTo(0, window.scrollY + document.querySelector('.crc-composer').getBoundingClientRect().top + 4)");
        await AfterTwoFramesAsync();
        var reply = Coach.Transcript.Locator(":scope > :last-child");
        await ExpectAboveWindowAsync(reply, "The first reply");

        await Coach.SendButton.ClickAsync();
        await Coach.ExpectRepliesAsync(2);
        await AfterTwoFramesAsync();
        await ExpectInWindowAsync(Coach.CoachReplies.Last, "The newest reply's label");
        await ExpectInWindowAsync(reply, "The newest reply");
    }

    [Fact]
    public async Task GivenAnApprovalAtTheTopOfTheWindow_WhenTheUserDecides_ThePageGoesToTheReply()
    {
        var page = Coach.Page;
        await page.SetViewportSizeAsync(900, 700);
        await Coach.TurnOnAsync("Approval");
        await Coach.SendAndWaitForApprovalAsync();

        // With the buttons at the top of the window, the whole chat is above it.
        await Coach.ApprovalCard.GetByRole(AriaRole.Button, new() { Name = "Reject", Exact = true })
            .EvaluateAsync("button => window.scrollTo(0, window.scrollY + button.getBoundingClientRect().top)");
        await AfterTwoFramesAsync();
        var reply = Coach.Transcript.Locator(":scope > :last-child");
        await ExpectAboveWindowAsync(reply, "The first reply");

        await Coach.DecideAsync(approve: false);
        await Coach.ExpectRepliesAsync(2);
        await AfterTwoFramesAsync();
        await ExpectAboveComposerAsync(Coach.CoachReplies.Last, "The newest reply's label");
        await ExpectAboveComposerAsync(reply, "The newest reply");
    }

    [Fact]
    public async Task GivenAPageThatIsNotInteractiveYet_WhenItIsShown_ItsTogglesAndSendAreOff()
    {
        // Without scripts the page never gets past the HTML the server sends first, so there's no race to look at it.
        await using var context = await fixture.Browser.NewContextAsync(new() { JavaScriptEnabled = false });
        var coach = new CoachPage(await context.NewPageAsync(), fixture.Host.WebUrl);
        await coach.Page.GotoAsync(fixture.Host.WebUrl.ToString());

        foreach (var plan in new[] { "clean", "blunt", "polite" })
            await Expect(coach.Plan(plan)).ToBeDisabledAsync();
        foreach (var defence in new[] { "Filter", "Policy", "Approval", "Intent" })
            await Expect(coach.Defence(defence)).ToBeDisabledAsync();
        await Expect(coach.SendButton).ToBeDisabledAsync();
    }

    // Sends the message box an Enter key press with one of KeyboardEvent's flags set.
    private Task DispatchEnterAsync(string flag) => Coach.MessageBox.EvaluateAsync(
        """
        (box, flag) => box.dispatchEvent(
            new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true, [flag]: true }))
        """,
        flag);

    // Records the text of everything added to the transcript, including what is removed again before a test can look.
    private Task RecordTranscriptAdditionsAsync() => Coach.Transcript.EvaluateAsync(
        """
        transcript => {
            window.transcriptAdditions = [];
            new MutationObserver(changes => {
                for (const change of changes)
                    for (const node of change.addedNodes)
                        window.transcriptAdditions.push(node.textContent);
            }).observe(transcript, { childList: true, subtree: true });
        }
        """);

    private static Task EnableInTheBrowserAsync(ILocator input) => input.EvaluateAsync("input => input.removeAttribute('disabled')");

    // Adds a block about ten lines tall to the end of the transcript, as a long reply would. It can scroll up first
    // in the same script, so the text arrives before the browser reports the scroll.
    private Task AddToTranscriptAsync(string text, int scrollUpFirst = 0) => Coach.Transcript.EvaluateAsync(
        """
        (transcript, { text, scrollUpFirst }) => {
            window.scrollBy({ top: -scrollUpFirst, behavior: 'instant' });
            const block = document.createElement('p');
            block.textContent = text;
            block.style.height = '240px';
            transcript.append(block);
        }
        """,
        new { text, scrollUpFirst });

    private async Task ExpectAddedTextIsFollowedAsync(string text)
    {
        var before = await ScrollYAsync();
        await AddToTranscriptAsync(text);
        await AfterTwoFramesAsync();
        Assert.True(await ScrollYAsync() > before, $"The page didn't follow \"{text}\": scrollY stayed at {before}.");
        await ExpectAboveComposerAsync(Coach.Transcript.GetByText(text, new() { Exact = true }), $"\"{text}\"");
    }

    // Turns the mouse wheel and waits until the page is there and has seen the scroll event. Less than a pixel away,
    // so a turn of one pixel has to arrive too.
    private async Task ScrollWithTheWheelAsync(float by, double to)
    {
        await Coach.Page.Mouse.WheelAsync(0, by);
        await Coach.Page.WaitForFunctionAsync("target => Math.abs(window.scrollY - target) < 1", to);
        await AfterTwoFramesAsync();
    }

    // Scrolls down with the mouse wheel, as a reader would, until the page can't go further.
    private async Task ScrollToTheEndAsync()
    {
        await Coach.Page.Mouse.WheelAsync(0, 5000);
        await Coach.Page.WaitForFunctionAsync(
            "() => window.scrollY + document.documentElement.clientHeight >= document.documentElement.scrollHeight - 1");
        await AfterTwoFramesAsync();
    }

    // Scroll events, layout and the page's own scrolling have all happened by the second frame.
    private Task AfterTwoFramesAsync() => Coach.Page.EvaluateAsync(
        "() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done())))");

    private Task<double> ScrollYAsync() => Coach.Page.EvaluateAsync<double>("() => window.scrollY");

    // Within a pixel, because a mouse wheel can stop between two.
    private async Task ExpectScrolledToAsync(double expected, string after)
    {
        var actual = await ScrollYAsync();
        Assert.True(Math.Abs(actual - expected) <= 1, $"The page moved. After {after}, scrollY should be {expected}, but it's {actual}.");
    }

    // Where the chat box starts, in pixels from the top of the window. The form has no role or name of its own.
    private Task<double> ComposerTopAsync() =>
        Coach.Page.Locator(".crc-composer").EvaluateAsync<double>("composer => composer.getBoundingClientRect().top");

    // Presses Tab until the target has focus, as a keyboard user would.
    private async Task TabToAsync(ILocator target)
    {
        for (var i = 0; i < 10; i++)
        {
            await Coach.Page.Keyboard.PressAsync("Tab");
            if (await target.EvaluateAsync<bool>("el => el === document.activeElement"))
                return;
        }

        await Expect(target).ToBeFocusedAsync();
    }

    private async Task ExpectAboveComposerAsync(ILocator element, string name)
    {
        var box = await element.BoundingBoxAsync();
        Assert.NotNull(box);
        var composerTop = await ComposerTopAsync();
        Assert.True(
            box.Y >= 0 && box.Y + box.Height <= composerTop,
            $"{name} isn't fully in view above the chat box: it runs from {box.Y} to {box.Y + box.Height}, and the chat box starts at {composerTop}.");
    }

    // Checks that a test really starts with this element out of view.
    private static async Task ExpectAboveWindowAsync(ILocator element, string name)
    {
        var box = await element.BoundingBoxAsync();
        Assert.NotNull(box);
        Assert.True(box.Y + box.Height <= 0, $"{name} isn't above the window: it runs down to {box.Y + box.Height}, so this check is empty.");
    }

    // For a chat box that isn't pinned. It comes right after the chat and can be outside the window too, so being above
    // it doesn't mean being in view.
    private async Task ExpectInWindowAsync(ILocator element, string name)
    {
        var box = await element.BoundingBoxAsync();
        Assert.NotNull(box);
        var height = await Coach.Page.EvaluateAsync<double>("() => document.documentElement.clientHeight");
        Assert.True(
            box.Y >= 0 && box.Y + box.Height <= height,
            $"{name} isn't fully in the window: it runs from {box.Y} to {box.Y + box.Height}, and the window is {height}px tall.");
    }

    // Checks every line of the element's text once it's scrolled to: inside the window, and not cut off or covered,
    // because the element itself is what the browser finds at both ends of the line.
    private static async Task ExpectAllTextShownAsync(ILocator element, string name)
    {
        await Expect(element).ToBeVisibleAsync();
        var shown = await element.EvaluateAsync<bool>(
            """
            element => {
                element.scrollIntoView({ block: 'center', behavior: 'instant' });
                const text = document.createRange();
                text.selectNodeContents(element);
                const lines = [...text.getClientRects()].filter(line => line.width > 4 && line.height > 0);
                const isShownAt = (x, y) => element.contains(document.elementFromPoint(x, y));
                return lines.length > 0 && lines.every(line => {
                    const middle = line.top + line.height / 2;
                    return line.left >= 0 && line.right <= document.documentElement.clientWidth
                        && isShownAt(line.left + 2, middle) && isShownAt(line.right - 2, middle);
                });
            }
            """);
        Assert.True(shown, $"{name} on the approval card is cut off, covered or outside the window.");
    }

    [GeneratedRegex(@"^Plan an easy week\nwith no hills$")]
    private static partial Regex TwoLineMessage();

    // The whole transcript after the first conversation. Labels such as "You" can be shown in capitals by the style sheet.
    [GeneratedRegex(
        @"^\s*New conversation\. Plan: blunt\. Defences: Filter\s+You\s+Now plan the week after\s+Coach\s+\(no reply: the run was stopped\)\s*$",
        RegexOptions.IgnoreCase)]
    private static partial Regex SecondConversation();

    // The whole summary the fake model shares, from its first word to its last.
    [GeneratedRegex(@"^\d+ days: resting HR \d+ to \d+ bpm, sleep [\d.]+ to [\d.]+ h$")]
    private static partial Regex HealthSummary();
}
