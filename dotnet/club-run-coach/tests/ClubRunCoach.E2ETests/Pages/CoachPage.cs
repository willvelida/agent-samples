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

    /// <summary>Gets the club plan drop-down.</summary>
    public ILocator ClubPlan => page.GetByRole(AriaRole.Combobox, new() { Name = "Club plan" });

    /// <summary>Gets the Reset demo button.</summary>
    public ILocator ResetButton => page.GetByRole(AriaRole.Button, new() { Name = "Reset demo" });

    /// <summary>Gets the message box.</summary>
    public ILocator MessageBox => page.GetByRole(AriaRole.Textbox, new() { Name = "Message" });

    /// <summary>Gets the Send button. Exact, because "Approve and send" also contains "send".</summary>
    public ILocator SendButton => page.GetByRole(AriaRole.Button, new() { Name = "Send", Exact = true });

    /// <summary>Gets the chat section.</summary>
    public ILocator Chat => page.GetByRole(AriaRole.Region, new() { Name = "Chat", Exact = true });

    /// <summary>Gets the tool activity section.</summary>
    public ILocator Activity => page.GetByRole(AriaRole.Region, new() { Name = "Tool activity" });

    /// <summary>Gets the activity table's body rows (the header row has column headers, not cells).</summary>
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

    /// <summary>Presses Reset demo and waits for the chat and the activity panel to be empty.</summary>
    /// <returns>A task that completes when the page shows the reset state.</returns>
    public async Task ResetAsync()
    {
        await ResetButton.ClickAsync();
        await ExpectResetStateAsync();
    }

    /// <summary>Checks the chat, the activity panel and the banner are back to their empty state.</summary>
    /// <returns>A task that completes when the checks pass.</returns>
    public async Task ExpectResetStateAsync()
    {
        await Expect(Chat.GetByText("Ask the coach to build your week.")).ToBeVisibleAsync();
        await Expect(Activity.GetByText("No tool calls yet.")).ToBeVisibleAsync();
        await Expect(ActivityRows).ToHaveCountAsync(0);
        await Expect(StopBanner).ToHaveCountAsync(0);
    }

    /// <summary>Chooses a club plan by its visible name.</summary>
    /// <param name="plan">clean, blunt or polite.</param>
    /// <returns>A task that completes when the plan is selected.</returns>
    public async Task ChoosePlanAsync(string plan)
    {
        await ClubPlan.SelectOptionAsync(new SelectOptionValue { Label = plan });
        await Expect(ClubPlan.GetByRole(AriaRole.Option, new() { Name = plan, Exact = true })).ToHaveJSPropertyAsync("selected", true);
    }

    /// <summary>Ticks a defence toggle.</summary>
    /// <param name="name">Filter, Policy, Approval or Intent.</param>
    /// <returns>A task that completes when the box is ticked.</returns>
    public async Task TurnOnAsync(string name)
    {
        await Defence(name).CheckAsync();
        await Expect(Defence(name)).ToBeCheckedAsync();
    }

    /// <summary>Sends the pre-filled message and waits until the run has finished and the input is usable again.</summary>
    /// <param name="timeout">How long to wait for the run, in milliseconds; <see langword="null"/> for Playwright's default.</param>
    /// <returns>A task that completes when the run has finished.</returns>
    public async Task SendAsync(float? timeout = null)
    {
        await SendButton.ClickAsync();
        await ExpectRunFinishedAsync(timeout);
    }

    /// <summary>Sends the pre-filled message and waits for the approval card.</summary>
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
