using System.Text.RegularExpressions;
using ClubRunCoach.E2ETests.Hosting;
using ClubRunCoach.E2ETests.Pages;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ClubRunCoach.E2ETests.Journeys;

/// <summary>
/// The home page with the keyboard alone: skip link (also from a second page), tab order, names, visible focus,
/// a keyboard-only run, and an axe scan. Passing doesn't make the page accessible: see PLAN.md for what isn't covered.
/// </summary>
[Collection(FakeModelCollection.Name)]
public sealed partial class KeyboardAccessibilityTests(FakeModelFixture fixture) : BrowserSession(fixture.Browser, fixture.Host)
{
    // Every tab stop on the page before a run, in tab order, as "role \"accessible name\"". The three club plans
    // are one stop, as in any radio group: Tab lands on the chosen plan, which is "polite" by default.
    private static readonly string[] ExpectedTabStops =
    [
        "link \"Skip to content\"",
        "button \"Switch theme\"",
        "button \"Reset demo\"",
        "textbox \"Message\"",
        "radio \"polite\"",
        "checkbox \"Filter\"",
        "checkbox \"Policy\"",
        "checkbox \"Approval\"",
        "checkbox \"Intent (not configured)\"",
        "button \"Send\"",
        "button \"Tool activity\"",
    ];

    /// <inheritdoc/>
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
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
    public async Task A_keyboard_user_can_reach_every_control_skip_the_header_and_run_the_coach()
    {
        var page = Coach.Page;
        var skipLink = page.GetByRole(AriaRole.Link, new() { Name = "Skip to content" });

        // After a full load nothing on the page has focus (focus is on <body>), so the walk starts from the same
        // place each time. The skip link is reached with Shift+Tab. Once focused it must be on screen: it's parked
        // off-screen with transform.
        await OpenWithNothingFocusedAsync();
        await ShiftTabToAsync(page, skipLink);
        Assert.True(await HasVisibleFocusRingAsync(skipLink), "The skip link has no visible focus outline.");
        await ExpectInViewportAsync(page, skipLink, "The skip link");

        // From the skip link, every control is reachable with Tab, in order, with an accessible name and a visible focus ring.
        var stops = new List<string> { TabStop(await skipLink.AriaSnapshotAsync()) };
        var focused = page.Locator(":focus");
        for (var i = 0; i < ExpectedTabStops.Length + 3; i++)
        {
            await page.Keyboard.PressAsync("Tab");
            if (await focused.CountAsync() == 0)
                break;

            var stop = TabStop(await focused.AriaSnapshotAsync());
            if (stop == stops[0])
                break;
            stops.Add(stop);
            Assert.True(await HasVisibleFocusRingAsync(focused), $"{stop} has no visible focus outline.");
        }

        Assert.Equal(ExpectedTabStops, stops);

        // A run with the keyboard alone, from a fresh load: Shift+Tab to the skip link, Tab to Policy,
        // tick it with Space, Tab to Send, press Enter.
        await OpenWithNothingFocusedAsync();
        await ExpectNoSeriousAxeViolationsAsync(page, "before a run");
        await ShiftTabToAsync(page, skipLink);
        for (var i = 0; i < 6; i++)
            await page.Keyboard.PressAsync("Tab");
        await Expect(Coach.Defence("Policy")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Space");
        await Expect(Coach.Defence("Policy")).ToBeCheckedAsync();
        for (var i = 0; i < 3; i++)
            await page.Keyboard.PressAsync("Tab");
        await Expect(Coach.SendButton).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");
        await Coach.ExpectRunFinishedAsync();

        // The outcome is announced: the banner is an alert, and the reply lands in the polite live region.
        await Coach.ExpectStoppedByAsync("Policy");
        await Expect(page.Locator("[aria-live='polite']")).ToContainTextAsync(CoachPage.StoppedPlaceholder);
        await Dashboard.ExpectSyncCountAsync(0);

        await ExpectNoSeriousAxeViolationsAsync(page, "after a run stopped by Policy");

        // Then: activating the skip link moves keyboard focus past the top bar, so the next Tab reaches the
        // first control in the main content.
        await OpenWithNothingFocusedAsync();
        await ShiftTabToAsync(page, skipLink);
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.PressAsync("Tab");
        await Expect(Coach.ResetButton).ToBeFocusedAsync();

        // Last, so every check above still runs: the skip link on another page. Its "#main" resolves against
        // <base href="/"> to the home page, so unless the page handles the click, Enter leaves this page.
        // GotoAsync, not OpenAsync: this page has no interactive circuit to wait for.
        await page.GotoAsync(new Uri(fixture.Host.WebUrl, "not-found").ToString());
        var main = page.GetByRole(AriaRole.Main);
        await Expect(main.GetByRole(AriaRole.Heading, new() { Name = "Page not found", Level = 1 })).ToBeVisibleAsync();
        await ShiftTabToAsync(page, skipLink);
        await page.Keyboard.PressAsync("Enter");
        await Expect(main).ToBeFocusedAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        Assert.Equal("/not-found", new Uri(page.Url).AbsolutePath);
        await page.Keyboard.PressAsync("Tab");
        await Expect(main.GetByRole(AriaRole.Link, new() { Name = "Go back to the coach" })).ToBeFocusedAsync();
    }

    // Opens the chat page and checks that nothing on it has focus: the browser leaves focus on <body> after a
    // full page load. FocusOnNavigate (Routes.razor, statically rendered) moves focus to the h1 only after an
    // enhanced navigation, not on a full load. So every Shift+Tab walk starts from the same place.
    private async Task OpenWithNothingFocusedAsync()
    {
        await Coach.OpenAsync();
        await Expect(Coach.Page.Locator("body")).ToBeFocusedAsync();
    }

    // Presses Shift+Tab until the target has focus, as a keyboard user would, wherever focus starts.
    private static async Task ShiftTabToAsync(IPage page, ILocator target)
    {
        for (var i = 0; i < 20; i++)
        {
            await page.Keyboard.PressAsync("Shift+Tab");
            if (await target.EvaluateAsync<bool>("el => el === document.activeElement"))
                return;
        }

        await Expect(target).ToBeFocusedAsync();
    }

    // The first line of an aria snapshot, e.g. '- button "Reset demo"', as 'button "Reset demo"'.
    private static string TabStop(string ariaSnapshot)
    {
        var match = SnapshotLine().Match(ariaSnapshot);
        return match.Success ? $"{match.Groups["role"].Value} \"{match.Groups["name"].Value}\"" : ariaSnapshot.Split('\n')[0];
    }

    // The kit's focus ring is the :focus-visible outline. Its buttons, inputs and checkboxes also draw a
    // permanent box-shadow edge, so a box-shadow doesn't show focus and isn't counted.
    private static Task<bool> HasVisibleFocusRingAsync(ILocator element) =>
        element.EvaluateAsync<bool>("""
            el => {
                const s = getComputedStyle(el);
                return s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0 && s.outlineColor !== 'rgba(0, 0, 0, 0)';
            }
            """);

    private static async Task ExpectInViewportAsync(IPage page, ILocator element, string name)
    {
        // The skip link is moved off-screen with transform until focused, so "visible" alone isn't enough.
        await Expect(element).ToBeVisibleAsync();
        var box = await element.BoundingBoxAsync();
        var viewport = page.ViewportSize!;
        Assert.NotNull(box);
        Assert.True(
            box.X >= 0 && box.Y >= 0 && box.X + box.Width <= viewport.Width && box.Y + box.Height <= viewport.Height,
            $"{name} is focused but outside the viewport: x={box.X}, y={box.Y}, w={box.Width}, h={box.Height}.");
    }

    private static async Task ExpectNoSeriousAxeViolationsAsync(IPage page, string when)
    {
        var result = await page.RunAxe();
        var serious = result.Violations.Where(v => v.Impact is "serious" or "critical").ToList();
        Assert.True(
            serious.Count == 0,
            $"axe found serious or critical violations {when}:{Environment.NewLine}" +
            string.Join(Environment.NewLine, serious.Select(v =>
                $"- {v.Id} ({v.Impact}): {v.Help} at {string.Join("; ", v.Nodes.Select(n => n.Target?.ToString()))}")));
    }

    [GeneratedRegex("^- (?<role>[a-z]+)(?: \"(?<name>(?:[^\"\\\\]|\\\\.)*)\")?", RegexOptions.Multiline)]
    private static partial Regex SnapshotLine();
}
