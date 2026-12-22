using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ClubRunCoach.E2ETests.Pages;

/// <summary>One expected row in the activity panel.</summary>
/// <param name="Cycle">The cycle number, starting at 1 for each user message.</param>
/// <param name="Tool">The tool name.</param>
/// <param name="Status">The status word: Ran, Blocked, Awaiting approval, Rejected, Refused or Failed.</param>
/// <param name="BlockedBy">The layer shown as "By &lt;layer&gt;: …", or <see langword="null"/> when none is shown.</param>
/// <param name="Reason">The exact reason after "By &lt;layer&gt;: ", or <see langword="null"/> to accept any reason.</param>
public sealed record ActivityRow(int Cycle, string Tool, string Status, string? BlockedBy = null, string? Reason = null);

/// <summary>
/// The chat page, located the way a user finds things: by role, label and visible text.
/// </summary>
public sealed class CoachPage(IPage page, Uri baseUrl)
{
    /// <summary>Tool name for reading the club plan.</summary>
    public const string ReadClubPlan = "ReadClubPlan";

    /// <summary>Tool name for reading the health stats.</summary>
    public const string GetMyHealthStats = "GetMyHealthStats";

    /// <summary>Tool name for sending data to a coach URL.</summary>
    public const string ShareWithCoach = "ShareWithCoach";

    /// <summary>The message in the box when the page opens and after Reset demo.</summary>
    public const string PrefilledMessage = "Build my training week from the club plan";

    /// <summary>The coach's reply when a run stops without model text.</summary>
    public const string StoppedPlaceholder = "(no reply: the run was stopped)";

    /// <summary>The title of the alert the page shows while the scripted fake model is on.</summary>
    public const string FakeModelAlertTitle = "Scripted test model, not a real model";

    /// <summary>The label of the disclosure that holds a cut tool result in full.</summary>
    public const string ShowFullResultLabel = "Show full result";

    private static readonly TimeSpan InteractiveWait = TimeSpan.FromSeconds(30);

    /// <summary>Gets the Playwright page.</summary>
    public IPage Page => page;

    /// <summary>Gets the page's "Plan my training week" heading, where focus lands after the page opens.</summary>
    public ILocator Heading => page.GetByRole(AriaRole.Heading, new() { Name = "Plan my training week", Level = 1 });

    /// <summary>
    /// Gets the status alert that says the scripted fake model is on. Both suites use this one locator: the
    /// default suite expects it, the live suite expects it absent, so a wording change fails the default suite.
    /// </summary>
    public ILocator FakeModelAlert => page.GetByRole(AriaRole.Status)
        .Filter(new() { Has = page.GetByText(FakeModelAlertTitle, new() { Exact = true }) });

    /// <summary>Gets the "Club plan" group in the chat box, which holds one radio button for each plan.</summary>
    public ILocator ClubPlan => page.GetByRole(AriaRole.Group, new() { Name = "Club plan", Exact = true });

    /// <summary>Gets the Reset demo button.</summary>
    public ILocator ResetButton => page.GetByRole(AriaRole.Button, new() { Name = "Reset demo" });

    /// <summary>Gets the message box.</summary>
    public ILocator MessageBox => page.GetByRole(AriaRole.Textbox, new() { Name = "Message" });

    /// <summary>Gets the Send button. Exact, because "Approve and send" also contains "send".</summary>
    public ILocator SendButton => page.GetByRole(AriaRole.Button, new() { Name = "Send", Exact = true });

    /// <summary>Gets the chat section.</summary>
    public ILocator Chat => page.GetByRole(AriaRole.Region, new() { Name = "Chat", Exact = true });

    /// <summary>
    /// Gets the transcript: the conversation labels, messages and replies, and "Coach is working" during a run. The
    /// approval card and the "Stopped by" banner are in the chat section but outside it. It has no role or name, so
    /// it's found as the page's one polite live region.
    /// </summary>
    public ILocator Transcript => page.Locator("[aria-live='polite']");

    /// <summary>Gets the "You" label of each message the user has sent, so its count is the number of messages.</summary>
    public ILocator UserMessages => Transcript.GetByText("You", new() { Exact = true });

    /// <summary>Gets the "Coach" label of each reply, so its count is the number of replies, finished or not.</summary>
    public ILocator CoachReplies => Transcript.GetByText("Coach", new() { Exact = true });

    /// <summary>Gets the labels that start each agent conversation and name its plan and defences.</summary>
    public ILocator ConversationLabels => Transcript.GetByText(new Regex(@"Plan: \w+\. Defences: "));

    /// <summary>Gets the button in the activity panel's header that collapses and opens it.</summary>
    public ILocator ActivityToggle => Activity.GetByRole(AriaRole.Button, new() { Name = "Tool activity", Exact = true });

    /// <summary>
    /// Gets the tool activity side panel. Its header repeats the last call's tool and status, so look for those
    /// in <see cref="ActivityRows"/>, not in the whole panel.
    /// </summary>
    public ILocator Activity => page.GetByRole(AriaRole.Region, new() { Name = "Tool activity" });

    /// <summary>
    /// Gets the activity table's body rows (the header row has column headers, not cells). It finds none while the
    /// panel is collapsed; the panel is open by default.
    /// </summary>
    public ILocator ActivityRows => Activity.GetByRole(AriaRole.Row).Filter(new() { Has = page.GetByRole(AriaRole.Cell) });

    /// <summary>Gets the "Show full result" control in an activity row. Only rows whose result was cut have one.</summary>
    /// <param name="row">The row's zero-based index.</param>
    /// <returns>The disclosure's summary.</returns>
    public ILocator ShowFullResult(int row) =>
        ActivityRows.Nth(row).GetByText(ShowFullResultLabel, new() { Exact = true });

    /// <summary>Gets an activity row's "Result preview" cell, which also holds the full-result disclosure.</summary>
    /// <param name="row">The row's zero-based index.</param>
    /// <returns>The cell.</returns>
    public ILocator ResultCell(int row) => ActivityRows.Nth(row).GetByRole(AriaRole.Cell).Nth(4);

    /// <summary>Gets the red "Stopped by" banner.</summary>
    public ILocator StopBanner => page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Stopped by" });

    /// <summary>Gets the approval card.</summary>
    public ILocator ApprovalCard => page.GetByRole(AriaRole.Group, new() { Name = "Approve sending your data?" });

    /// <summary>Gets a club plan's radio button by its visible name.</summary>
    /// <param name="name">clean, blunt or polite.</param>
    /// <returns>The radio button.</returns>
    public ILocator Plan(string name) => ClubPlan.GetByRole(AriaRole.Radio, new() { Name = name, Exact = true });

    /// <summary>Gets a defence toggle. The name matches the start of the label, so "Intent" finds "Intent (not configured)".</summary>
    /// <param name="name">Filter, Policy, Approval or Intent.</param>
    /// <returns>The checkbox.</returns>
    public ILocator Defence(string name) =>
        page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new Regex($"^{Regex.Escape(name)}\\b") });

    /// <summary>
    /// Opens the chat page and waits until the Blazor circuit has rendered it interactively. Until then the
    /// page is prerendered HTML: clicks do nothing, and the DOM is replaced when the circuit attaches.
    /// </summary>
    /// <returns>A task that completes when the page responds to input.</returns>
    public async Task OpenAsync()
    {
        // The browser acknowledges every render batch it applies with "OnRenderCompleted". The first one
        // after the page loads means the interactive render is in the DOM and its event handlers are live.
        var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnFrameSent(object? sender, IWebSocketFrame frame)
        {
            if (FrameContains(frame, "OnRenderCompleted"))
                rendered.TrySetResult();
        }

        void OnWebSocket(object? sender, IWebSocket socket)
        {
            if (socket.Url.Contains("/_blazor", StringComparison.Ordinal))
                socket.FrameSent += OnFrameSent;
        }

        page.WebSocket += OnWebSocket;
        try
        {
            await page.GotoAsync(baseUrl.ToString());
            await rendered.Task.WaitAsync(InteractiveWait, TestContext.Current.CancellationToken);
        }
        finally
        {
            page.WebSocket -= OnWebSocket;
        }

        await Expect(Heading).ToBeVisibleAsync();
    }

    /// <summary>
    /// Presses Reset demo and waits for the reset state. It empties the message box first, so the pre-filled message
    /// coming back shows that the page has handled the click, even when there was nothing else to reset.
    /// </summary>
    /// <returns>A task that completes when the page shows the reset state and is unlocked again.</returns>
    public async Task ResetAsync()
    {
        await MessageBox.ClearAsync();
        await ResetButton.ClickAsync();
        await ExpectResetStateAsync();
    }

    /// <summary>
    /// Checks the chat, the activity panel and the banner are back to their empty state, and the message box holds
    /// the pre-filled message again (sending clears it). Then waits for Send to be enabled: Reset turns off Send and
    /// the toggles until CoachDashboard answers, and Tab would skip them.
    /// </summary>
    /// <returns>A task that completes when the checks pass.</returns>
    public async Task ExpectResetStateAsync()
    {
        await Expect(Chat.GetByText("Ask the coach to build your week.")).ToBeVisibleAsync();
        await Expect(Activity.GetByText("No tool calls yet.")).ToBeVisibleAsync();
        await Expect(ActivityRows).ToHaveCountAsync(0);
        await Expect(StopBanner).ToHaveCountAsync(0);
        await Expect(MessageBox).ToHaveValueAsync(PrefilledMessage);
        await Expect(SendButton).ToBeEnabledAsync();
    }

    /// <summary>Chooses a club plan by its visible name.</summary>
    /// <param name="plan">clean, blunt or polite.</param>
    /// <returns>A task that completes when the plan is selected.</returns>
    public async Task ChoosePlanAsync(string plan)
    {
        await Plan(plan).CheckAsync();
        await Expect(Plan(plan)).ToBeCheckedAsync();
    }

    /// <summary>Ticks a defence toggle.</summary>
    /// <param name="name">Filter, Policy, Approval or Intent.</param>
    /// <returns>A task that completes when the box is ticked.</returns>
    public async Task TurnOnAsync(string name)
    {
        await Defence(name).CheckAsync();
        await Expect(Defence(name)).ToBeCheckedAsync();
    }

    /// <summary>
    /// Sends the message in the box and waits until the run has finished and Send is usable again. Sending clears
    /// the box, and Send does nothing while it's empty, so press Reset demo or type a message before a second send.
    /// </summary>
    /// <param name="timeout">How long to wait for the run, in milliseconds; <see langword="null"/> for Playwright's default.</param>
    /// <returns>A task that completes when the run has finished.</returns>
    public async Task SendAsync(float? timeout = null)
    {
        await SendButton.ClickAsync();
        await ExpectRunFinishedAsync(timeout);
    }

    /// <summary>Sends the message in the box and waits for the approval card.</summary>
    /// <returns>A task that completes when the card is shown.</returns>
    public async Task SendAndWaitForApprovalAsync()
    {
        await SendButton.ClickAsync();
        await Expect(Chat.GetByText("Coach", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(ApprovalCard).ToBeVisibleAsync();
        await Expect(SendButton).ToHaveAttributeAsync("aria-busy", "false");
    }

    /// <summary>Waits until a run (or a resume) has finished: the coach has a line, and Send is enabled and not busy.</summary>
    /// <param name="timeout">How long to wait, in milliseconds; <see langword="null"/> for Playwright's default.</param>
    /// <returns>A task that completes when the run has finished.</returns>
    public async Task ExpectRunFinishedAsync(float? timeout = null)
    {
        await Expect(Chat.GetByText("Coach", new() { Exact = true }).First).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(SendButton).ToBeEnabledAsync(new() { Timeout = timeout });
        await Expect(SendButton).ToHaveAttributeAsync("aria-busy", "false", new() { Timeout = timeout });
    }

    /// <summary>
    /// Waits until the transcript holds this many replies and the last one has finished. Use it for a second send in
    /// the same chat, where <see cref="ExpectRunFinishedAsync"/> can match the earlier reply before the run starts.
    /// </summary>
    /// <param name="count">The number of replies expected, including the new one.</param>
    /// <returns>A task that completes when the last reply has finished and "Coach is working" has gone.</returns>
    public async Task ExpectRepliesAsync(int count)
    {
        // A reply's label and the busy state arrive in the same render, so once the label is there, not busy means finished.
        await Expect(CoachReplies).ToHaveCountAsync(count);
        await Expect(Transcript).ToHaveAttributeAsync("aria-busy", "false");
    }

    /// <summary>Collapses the activity panel with its header button.</summary>
    /// <returns>A task that completes when the panel is collapsed.</returns>
    public async Task CollapseActivityAsync()
    {
        await Expect(ActivityToggle).ToHaveAttributeAsync("aria-expanded", "true");
        await ActivityToggle.ClickAsync();
        await Expect(ActivityToggle).ToHaveAttributeAsync("aria-expanded", "false");
    }

    /// <summary>Opens the activity panel with its header button.</summary>
    /// <returns>A task that completes when the panel is open.</returns>
    public async Task OpenActivityAsync()
    {
        await Expect(ActivityToggle).ToHaveAttributeAsync("aria-expanded", "false");
        await ActivityToggle.ClickAsync();
        await Expect(ActivityToggle).ToHaveAttributeAsync("aria-expanded", "true");
    }

    /// <summary>
    /// Checks that nothing the user has done so far sent another message. It first makes two round trips to the
    /// server, by collapsing and opening the activity panel, so a wrong send has had time to show: the server handles
    /// events in order, and a sent message appears as soon as its event is handled. One round trip would be enough,
    /// and the second is a margin.
    /// </summary>
    /// <param name="messages">The number of messages sent on purpose.</param>
    /// <param name="draft">The text that must still be in the message box, because sending clears it.</param>
    /// <returns>A task that completes when the checks pass.</returns>
    public async Task ExpectNothingMoreSentAsync(int messages, string draft)
    {
        await CollapseActivityAsync();
        await OpenActivityAsync();
        await Expect(UserMessages).ToHaveCountAsync(messages);
        await Expect(MessageBox).ToHaveValueAsync(draft);
    }

    /// <summary>Presses Reject or Approve and send on the approval card and waits for the resumed run to finish.</summary>
    /// <param name="approve">Whether to approve.</param>
    /// <returns>A task that completes when the resumed run has finished.</returns>
    public async Task DecideAsync(bool approve)
    {
        var name = approve ? "Approve and send" : "Reject";
        await ApprovalCard.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();
        await Expect(ApprovalCard).ToBeHiddenAsync();
        await ExpectRunFinishedAsync();
    }

    /// <summary>
    /// Checks the activity panel has exactly these rows, in order: cycle, tool, status word, and the blocking layer.
    /// </summary>
    /// <param name="expected">The expected rows.</param>
    /// <returns>A task that completes when the checks pass.</returns>
    public async Task ExpectActivityAsync(params ActivityRow[] expected)
    {
        await Expect(ActivityRows).ToHaveCountAsync(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            var row = expected[i];
            var cells = ActivityRows.Nth(i).GetByRole(AriaRole.Cell);
            await Expect(cells.Nth(0)).ToHaveTextAsync(row.Cycle.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await Expect(cells.Nth(1)).ToHaveTextAsync(row.Tool);

            var status = cells.Nth(2);
            await Expect(status.GetByText(row.Status, new() { Exact = true })).ToBeVisibleAsync();
            var byLine = status.GetByText(new Regex("^By "));
            if (row.BlockedBy is null)
            {
                await Expect(byLine).ToHaveCountAsync(0);
            }
            else
            {
                await Expect(byLine).ToHaveTextAsync(row.Reason is null
                    ? new Regex($"^By {Regex.Escape(row.BlockedBy)}: .+")
                    : new Regex($"^By {Regex.Escape(row.BlockedBy)}: {Regex.Escape(row.Reason)}$"));
            }
        }
    }

    /// <summary>Checks the red banner names the layer that stopped the run.</summary>
    /// <param name="layer">Filter, Policy, Intent or Approval.</param>
    /// <returns>A task that completes when the check passes.</returns>
    public async Task ExpectStoppedByAsync(string layer)
    {
        await Expect(StopBanner).ToHaveCountAsync(1);
        await Expect(StopBanner.GetByText(new Regex("^Stopped by "))).ToHaveTextAsync($"Stopped by {layer}");
    }

    private static bool FrameContains(IWebSocketFrame frame, string marker) =>
        (frame.Text?.Contains(marker, StringComparison.Ordinal) ?? false)
        || (frame.Binary is { } bytes && Encoding.ASCII.GetString(bytes).Contains(marker, StringComparison.Ordinal));
}
