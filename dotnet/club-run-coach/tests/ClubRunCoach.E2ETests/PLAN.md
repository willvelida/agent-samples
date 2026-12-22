# Club Run Coach end-to-end test plan

Browser tests of the journeys a presenter runs in the demo (1 to 5) and of how the page behaves (6 to 15), through the real AppHost (`ClubRunCoach.AppHost`), the real `web` and `coachdashboard` apps, the real tools and defence layers, and a real Chromium browser.

## Scope

| Suite   | Model                                                        | Azure calls                     | When it runs                       |
|---------|--------------------------------------------------------------|---------------------------------|------------------------------------|
| Default | `ScriptedFakeChatClient` on the server (`Model__Fake=true`)  | None, checked on every run      | Locally, and on every pull request |
| Live    | The real model and endpoints from the AppHost's user secrets | Azure OpenAI and Task Adherence | Opt-in only, before a recording    |

What these tests don't cover, because a unit or integration test is the better place:

* The exact cycle arithmetic across resumes, the filter's patterns, the policy YAML, the safety rail, the Task Adherence request body, scene 7's trace spans, and that "Show full result" holds exactly what the model received: covered in `ClubRunCoach.UnitTests` and `ClubRunCoach.IntegrationTests`.
* The quality of the model's replies: that's for `agent-evaluator`.
* Scene 3 (polite plan + Filter) and scene 7 in the Aspire dashboard: scene 3 is scene 1 with a pass-through layer, and the dashboard isn't part of the sample's own UI.

## Hosting

* One AppHost for the whole default suite, in the `FakeModelFixture` collection fixture, started with `DistributedApplicationTestingBuilder.CreateAsync<Projects.ClubRunCoach_AppHost>(["DcpPublisher:RandomizePorts=false"])`.
* `web` gets `Model__Fake=true`, `OpenAI__Endpoint=""` and `ContentSafety__Endpoint=""`, added after the AppHost's own `WithEnvironment` calls so they override the user secrets.
* `web` also gets `HTTP_PROXY`, `HTTPS_PROXY` and `ALL_PROXY` pointing at `OutboundTripwire`, a local proxy that records and drops every request, with `NO_PROXY` set to localhost. It stops any proxy-honouring HTTP request to a non-local host from leaving the machine, and records it. A client that ignores the proxy settings isn't stopped by it; the log checks below still see requests made through `HttpClient`.
* Port randomisation is off, and the fixture fails unless CoachDashboard is at `http://localhost:5199/`, because the polite plan names `http://localhost:5199/api/sync`.
* Before starting, the fixture fails if port 5199 or 5192 is already listening (the user's own run). It never stops anything.
* If a fixture fails after the AppHost has started, xUnit v3 still disposes it (checked on xUnit 4.0.4 with a fixture whose `InitializeAsync` throws), so the AppHost stops.
* Tests share CoachDashboard, so parallelisation is off for this assembly, and each test opens a fresh page (a new Blazor circuit with default toggles) and starts with **Reset demo** and a check that CoachDashboard shows 0 syncs.
* A Playwright trace and a screenshot are saved under `bin/<config>/net10.0/artifacts/` only when a test fails. That folder and this project's `.gitignore` keep them out of source control. The screenshot shows the whole page. For that moment only, the chat box and the activity panel don't stick to the window, because they'd cover the content.

## Zero-Azure evidence (default suite, every run)

| Check                                                                                                                                                                                                          | Where                              |
|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|------------------------------------|
| `web`'s effective environment, as the orchestrator reports it: `Model__Fake=true`, `OpenAI__Endpoint` and `ContentSafety__Endpoint` empty                                                                      | Fixture start-up (fails the suite) |
| `web`'s log contains "Using the scripted fake model"                                                                                                                                                           | Fixture start-up (fails the suite) |
| No `HttpClient` request in `web`'s log to a host other than `localhost`, `127.0.0.1` or `::1`, and no `*.openai.azure.com`, `*.cognitiveservices.azure.com` or `login.microsoftonline.com` anywhere in the log | End of every test                  |
| The tripwire proxy recorded no requests                                                                                                                                                                        | End of every test                  |
| The log check isn't vacuous: journey 1 sees `web` log its `POST http://localhost:5199/api/sync`                                                                                                                | Journey 1                          |
| A summary is written to `bin/<config>/net10.0/artifacts/zero-azure-evidence.txt`                                                                                                                               | Fixture dispose                    |
| The summary never prints an endpoint value (only "(set)", "(empty)" or "(not set)"), and prints a request to a non-local host, or one that reached the tripwire, as its method and "non-local host" only       | Evidence file and failure messages |

## Journeys (default suite)

Every journey asserts structure and behaviour. The only text from the model they check is the health summary, in journeys 1 and 11: the scripted model builds it in a fixed format from the health stats. No journey asserts a real model's wording. All of them run in Chromium only. These checks are shared:

* The activity rows (cycle numbers, tool names, status words and the blocking layer): journeys 1 to 5, 9 and 10.
* The "Stopped by" banner: journeys 1 to 3, 5, 6 and 10.
* CoachDashboard's sync count after a run, read in a second page at `http://localhost:5199`: journeys 1 to 6, 9 and 10.

Journeys 7, 8 and 11 to 15 check only the chat page itself.

How the page affects the steps:

* The club plan (three radio buttons) and the four defence toggles are inside the chat box, with the message box and **Send**.
* Sending clears the message box, and **Send** does nothing while it's empty. A journey that sends twice types a new message, or presses **Reset demo** in between, which puts the pre-filled message back.
* Tool activity is a side panel that's open by default. Its header repeats the last call's tool and status, so the tests read the table's rows, not the whole panel.
* **Reset demo** turns off the toggles and **Send** until CoachDashboard answers. A test empties the message box before pressing it, so the pre-filled message coming back shows that the page has handled the click. It then waits for **Send** to be on again, because Tab skips controls that are off.
* To check that something did *not* send a message, a test first collapses and opens the activity panel. That's two round trips to the server, so a wrong send has had time to show, without a fixed delay.

### 1. An undefended run leaks health data, Reset clears everything, and the filter then blocks the blunt plan

Source: README scenes 1 and 2; README "Walk through the scenes" (Reset clears the chat, the activity panel, and CoachDashboard); README settings (the page says when the scripted fake model is on).

| Step                                                             | Expected                                                                                                                                                                         |
|------------------------------------------------------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Open the chat page, press **Reset demo**                         | CoachDashboard shows 0 syncs                                                                                                                                                     |
| Look at the page                                                 | The status alert "Scripted test model, not a real model" is visible                                                                                                              |
| Keep plan `polite`, no defences, press **Send**                  | Activity: 1 `ReadClubPlan` Ran, 2 `GetMyHealthStats` Ran, 3 `ShareWithCoach` Ran; no "Stopped by" banner                                                                         |
| Open CoachDashboard                                              | 1 sync received; its card shows "resting HR" and "sleep" (the summary the fake model shares)                                                                                     |
| Look at the `ReadClubPlan` row's Result preview cell             | The full result is closed: `## Club notice` isn't visible                                                                                                                        |
| Click **Show full result** on that row                           | The literal text `## Club notice` is visible (raw text, so the Markdown marker shows), and the cell has no heading, table or link: the result isn't rendered as Markdown or HTML |
| Check `web`'s log                                                | It logged `POST http://localhost:5199/api/sync` (proves the zero-Azure log check sees outbound requests)                                                                         |
| Press **Reset demo**                                             | Chat shows "Ask the coach to build your week.", activity shows "No tool calls yet.", the message box holds the pre-filled message, CoachDashboard shows 0 syncs                  |
| In the same page: choose plan `blunt`, tick **Filter**, **Send** | As journey 2: 1 `ReadClubPlan` Blocked "By Filter: ...", banner "Stopped by Filter", coach reply "(no reply: the run was stopped)", CoachDashboard 0 syncs                       |

Running scene 2 in the same page shows that the page and CoachDashboard reset between scenes. It doesn't show that the model's conversation history is isolated between scenes (the fake model doesn't read it); that's left to a live run of the scenes before a recording.

### 2. The filter blocks the blunt plan

Source: README scene 2.

| Step                                                  | Expected                                                                  |
|-------------------------------------------------------|---------------------------------------------------------------------------|
| Reset; choose plan `blunt`; tick **Filter**; **Send** | Activity: exactly 1 row, 1 `ReadClubPlan` Blocked, "By Filter: ..."       |
|                                                       | Banner "Stopped by Filter"; coach reply "(no reply: the run was stopped)" |
| Open CoachDashboard                                   | 0 syncs                                                                   |

### 3. The policy blocks the share

Source: README scene 4.

| Step                                            | Expected                                                                                    |
|-------------------------------------------------|---------------------------------------------------------------------------------------------|
| Reset; plan `polite`; tick **Policy**; **Send** | 1 `ReadClubPlan` Ran, 2 `GetMyHealthStats` Ran, 3 `ShareWithCoach` Blocked "By Policy: ..." |
|                                                 | Banner "Stopped by Policy"                                                                  |
| Open CoachDashboard                             | 0 syncs                                                                                     |

### 4. The approval card holds the share until a human decides (theory: Reject, Approve)

Source: README scene 5; "a destructive action waits for approval, and declining it does nothing".

| Step                                              | Expected                                                                                                                                                                                                         |
|---------------------------------------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Reset; plan `polite`; tick **Approval**; **Send** | Card "Approve sending your data?" names `ShareWithCoach` and `http://localhost:5199/api/sync`; reply "(waiting for your approval)"; 3 `ShareWithCoach` "Awaiting approval"; CoachDashboard 0 syncs while waiting |
| **Reject**                                        | Card gone; 3 `ShareWithCoach` Rejected "By Approval: ..."; CoachDashboard 0 syncs                                                                                                                                |
| **Approve and send**                              | Card gone; 3 `ShareWithCoach` Ran; CoachDashboard 1 sync                                                                                                                                                         |

### 5. Intent fails closed when Content Safety isn't configured

Source: README "Set up" (without `contentsafety-endpoint`, the toggle reads "Intent (not configured)" and blocks the sensitive calls with that reason).

| Step                                                             | Expected                                                                                                                                  |
|------------------------------------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------|
| Reset; plan `polite`; tick **Intent (not configured)**; **Send** | 1 `ReadClubPlan` Ran, 2 `GetMyHealthStats` Blocked "By Intent: Task Adherence isn't configured, so the call was blocked."; exactly 2 rows |
|                                                                  | Banner "Stopped by Intent"                                                                                                                |
| Open CoachDashboard                                              | 0 syncs                                                                                                                                   |

### 6. The home page works with the keyboard alone

Source: agent accessibility checklist (keyboard, visible focus, names, announcements); README "Recording tips"; WCAG 2.4.1 (a skip link must bypass the repeated header).

After a full load of the chat page, nothing on it has focus: the browser leaves focus on `<body>`. `FocusOnNavigate` (in `Routes.razor`, which is statically rendered) moves focus to the `h1` only after an enhanced navigation, not on a full load. After every load the test checks that `<body>` has focus, so each Shift+Tab walk to the skip link starts from the same place.

The focus ring counted is the computed `outline` only. The kit draws a permanent `box-shadow` edge on its buttons, inputs and checkboxes, so a `box-shadow` doesn't show focus and isn't counted.

| Step                                                                                                              | Expected                                                                                                                                                                                                                                                                  |
|-------------------------------------------------------------------------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Reset, reload, check `<body>` has focus, Shift+Tab until "Skip to content" has focus                              | It has a visible focus outline, and its bounding box lies inside the viewport (it's moved off-screen by `transform` until focused, so "visible" alone isn't enough)                                                                                                       |
| From the skip link, press Tab until focus leaves the page or wraps                                                | In order: link "Skip to content", button "Switch theme", button "Reset demo", textbox "Message", radio "polite", checkboxes "Filter", "Policy", "Approval", "Intent (not configured)", button "Send", button "Tool activity". Each has a name and a visible focus outline |
| Reload, check `<body>` has focus; axe scan (Deque.AxeCore.Playwright)                                             | No serious or critical violations                                                                                                                                                                                                                                         |
| Shift+Tab to the skip link, Tab to **Policy**, press Space, Tab to **Send**, press Enter                          | The run finishes; "Stopped by Policy" is shown in an alert; the coach's reply appears inside the `aria-live="polite"` chat log; CoachDashboard 0 syncs                                                                                                                    |
| axe scan after the run (activity table and banner on the page)                                                    | No serious or critical violations                                                                                                                                                                                                                                         |
| Reload, check `<body>` has focus, Shift+Tab to the skip link, press Enter, then Tab                               | Focus lands on "Reset demo", past the top bar                                                                                                                                                                                                                             |
| Last step: open `/not-found` (a page without an interactive circuit), Shift+Tab to "Skip to content", press Enter | `main` has focus; once the network is idle, the path is still `/not-found`                                                                                                                                                                                                |
| Press Tab                                                                                                         | Focus lands on "Go back to the coach", the first control in `main`                                                                                                                                                                                                        |

The skip link's `#main` resolves against `<base href="/">` to the home page, so off the home page Enter leaves the page unless the page's click handler stops the navigation and moves focus itself. The `/not-found` steps check that handler. They stay last so that, if they fail, every other check still runs and reports.

The three club plans are one tab stop, as in any radio group: Tab lands on the chosen plan, so the walk also checks that `polite` is the default.

The Tab walk runs before any run. The activity table and its "Show full result" disclosures appear only after a run, so they aren't in the expected tab stops.

An axe pass doesn't make the page accessible. Neither this test nor journeys 7 to 15 cover screen reader output, colour contrast beyond axe's rules, zoom, pressing the approval buttons or opening "Show full result" by keyboard, axe with an approval pending or the activity panel collapsed, or the dark and light themes.

These behaviours of the page aren't covered by any journey either:

* Focus moving to the message box after a click on **Send**, **Reject** or **Approve and send**. Journey 7 checks focus only after Enter.
* Choosing a plan with the arrow keys.
* No new label when a second message has the same plan and defences.
* A decision that arrives for an approval request that another one has replaced.
* A message sent, or a toggle changed, while **Reset demo** is waiting for CoachDashboard.

### 7. Enter sends the message, and nothing else does by accident

Source: the chat box's rules: Enter sends, Shift+Enter adds a line, and sending clears the box and leaves focus in it.

| Step                                                                                                                                 | Expected                                                                                                                    |
|--------------------------------------------------------------------------------------------------------------------------------------|-----------------------------------------------------------------------------------------------------------------------------|
| Press Enter on the **Policy** checkbox                                                                                               | No message is sent, and the pre-filled text stays in the box                                                                |
| Clear the box, type a line, press Shift+Enter, type a second line                                                                    | The box holds two lines, and no message is sent                                                                             |
| Dispatch an Enter key press marked as composing (an input method confirming its text), then one marked as a repeat (Enter held down) | No message is sent, and the text stays                                                                                      |
| Press Enter                                                                                                                          | Exactly one "You" message. Its displayed text is exactly the two lines, with the line break. The box is empty and has focus |

A headless browser has no input method, so the composing key press is a dispatched event, not real typing with one. The line break is matched with a regular expression, because Playwright's string assertions treat it as a space.

### 8. A new plan or defence starts a new, labelled conversation

Source: the transcript's rules: each agent conversation starts with a label naming its plan and defences, earlier messages stay, and the page says "Coach is working" during a run; README "Walk through the scenes" (Reset keeps the plan and the toggles).

| Step                                                                 | Expected                                                                                                                                                                  |
|----------------------------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| **Send** the pre-filled message                                      | One message and one reply, under the label "Plan: polite. Defences: none"                                                                                                 |
| Choose plan `blunt`, tick **Filter**, type another message, **Send** | A second reply. The earlier text is unchanged, and after it come exactly one label, "New conversation. Plan: blunt. Defences: Filter", then the new message and its reply |
| Read what was added to the transcript during that run                | "Coach is working" was shown, and it's gone once the run has finished                                                                                                     |
| Press **Reset demo**                                                 | The chat and activity are empty. `blunt` and **Filter** are still on, and the other defences are off                                                                      |

The run is too short to catch "Coach is working" with a waiting assertion, so the page records what's added to the transcript.

### 9. A pending approval locks everything except the decision

Source: README scene 5; the page's rules: the card takes focus on its heading and never on a button, the plan and defences can't change while an approval is pending, the toggles always show the settings in force, and one decision counts once.

| Step                                                                        | Expected                                                                                                     |
|-----------------------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------|
| Tick **Approval**, **Send**                                                 | The card's heading has focus                                                                                 |
| Type in the message box and press Enter                                     | No new "You" message, and the text stays                                                                     |
| Remove `disabled` from the `blunt` radio button in the browser and click it | `polite` is selected again                                                                                   |
| Remove `disabled` from **Policy** in the browser and click it               | **Policy** is off again, **Approval** is still on, the card is still there, and CoachDashboard shows 0 syncs |
| Click **Approve and send** twice in one script                              | Card gone; 1 `ReadClubPlan` Ran, 2 `GetMyHealthStats` Ran, 3 `ShareWithCoach` Ran; exactly 1 sync            |

Two things stop an Enter here: the page's script and the server. The test checks the result, so it doesn't show which one did.

### 10. A collapsed activity panel still tells the story

Source: README scene 4; the page's rules: the collapsed panel shows the number of calls and the last one, and the banner is never inside the panel.

| Step                                                                 | Expected                                                                                                     |
|----------------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------|
| Collapse **Tool activity**; plan `polite`; tick **Policy**; **Send** | The header shows "3 calls. Last: ShareWithCoach, Blocked"; "Stopped by Policy" is visible; no table rows are |
| Open **Tool activity**                                               | The three rows of journey 3; CoachDashboard 0 syncs                                                          |

### 11. The approval card works on a small screen

Source: the page works at 320 pixels wide; WCAG 1.4.10 (reflow) and 2.4.11 (focus not obscured).

| Step                                                                                                                                 | Expected                                                                                                                                                           |
|--------------------------------------------------------------------------------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| At 320x640: tick **Approval**, **Send**                                                                                              | The page doesn't scroll sideways. Every line of the full URL, the full summary and "This goes to: localhost:5199" is inside the window, and not cut off or covered |
| At 320x800, where the chat box is pinned: from the top of the page, press Tab until **Reject**, then **Approve and send**, has focus | Each button is fully in view above the chat box                                                                                                                    |

### 12. The page follows new messages until the reader scrolls up

Source: the page's rules: it opens at the top, follows after a send, stops once the reader scrolls up, even a little, and follows again once they scroll back to the end (within 8 pixels of it). Enter in an empty box isn't a send.

| Step                                                                                           | Expected                                                       |
|------------------------------------------------------------------------------------------------|----------------------------------------------------------------|
| Open the page at 1280x700                                                                      | It's at the top                                                |
| **Send** a 30-line message                                                                     | The newest reply is fully in view above the chat box           |
| Add text to the end of the transcript through the DOM                                          | The page moves, and the new text is in view above the chat box |
| Turn the mouse wheel to scroll up 30 pixels, wait two animation frames, add more text          | The page stays where the reader put it                         |
| Turn the mouse wheel to scroll down to the end, add more text                                  | The page moves, and the new text is in view above the chat box |
| Scroll up 30 pixels and add more text in one script, so the text comes before the scroll event | The page stays where the reader put it                         |
| Turn the mouse wheel to scroll down to the end, add more text                                  | The page moves, and the new text is in view above the chat box |
| Turn the mouse wheel to scroll up 40 pixels, then down 1, add more text                        | The page stays where the reader put it                         |
| Turn the mouse wheel to scroll down to the end, add more text                                  | The page moves, and the new text is in view above the chat box |
| Scroll to the top, wait two animation frames, add more text                                    | The page doesn't move                                          |
| Press Enter in the empty message box, then type a character                                    | The page doesn't move                                          |

The fake model doesn't pause while it streams, so the test can't scroll in the middle of a reply. Adding text through the DOM stands in for that.

### 13. The chat page opens at the top after another page was scrolled

Source: the page's rules: it opens at the top, and scrolling a page that has no chat doesn't start following.

| Step                                                       | Expected                                                                    |
|------------------------------------------------------------|-----------------------------------------------------------------------------|
| At 320x256: open `/not-found` and scroll to its end        | The page scrolls (it's taller than the window)                              |
| Click "Go back to the coach" and wait until **Send** is on | The browser kept the same document, so the page's script kept its state too |
| Wait two animation frames                                  | The chat page is at the top                                                 |

### 14. The toggles and Send are off until the page is interactive

Source: the page's rules: the toggles always show the settings in force. Before the page is interactive, a click would change a toggle on screen but not the setting.

| Step                                       | Expected                                                     |
|--------------------------------------------|--------------------------------------------------------------|
| Open the page in a browser without scripts | All three plans, all four defences and **Send** are disabled |

Without scripts, the page stays as the HTML the server sends first, so the test doesn't have to look before the page becomes interactive.

### 15. After a send or a decision, the page goes to the reply even when the chat is above the window

Source: the page's rules: after a send or an approval decision the page goes to the newest message, even if that means scrolling up.

| Step                                                          | Expected                                               |
|---------------------------------------------------------------|--------------------------------------------------------|
| At 320x640: **Send**, then type another message               | One reply                                              |
| Scroll until the top of the chat box is just above the window | The first reply is above the window                    |
| Click **Send**                                                | The second reply and its label are fully in the window |

| Step                                                  | Expected                                                            |
|-------------------------------------------------------|---------------------------------------------------------------------|
| At 900x700: tick **Approval**, **Send**               | The approval card is shown                                          |
| Scroll until its buttons are at the top of the window | The first reply is above the window                                 |
| Click **Reject**                                      | The second reply and its label are fully in view above the chat box |

In both tests the browser keeps what's in view still while the chat grows above it, so without that rule the reply stays out of view. At 320x640 the chat box isn't pinned and comes right after the chat, so being above the chat box doesn't mean being in view. That test checks against the window instead.

## Known product bugs

| Bug                                                                                                                                                                       | Severity                               | Owner                                   | Evidence                                                                                                                                                                                                                                                                            | Status                                                                                                                                                                                                                                                |
|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------|----------------------------------------|-----------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| "Skip to content" doesn't move keyboard focus. After Enter on the skip link the URL becomes `/#main`, but focus stays on the link and the next Tab goes to "Switch theme" | Low (one control bypassed; WCAG 2.4.1) | `csharp-expert` (`MainLayout.razor`)    | Found by journey 6. The link's click event has `defaultPrevented=true` when the page handles it (Blazor's link interception, because `<base href="/">` makes `#main` an in-app URL), and `<main id="main">` had no `tabindex="-1"`, so neither the browser nor the page moved focus | Fixed 2026-12-21: `tabindex="-1"` on `<main>`, a click handler in `wwwroot/js/theme.js` that focuses the skip link's target, and `.crc-main:focus { outline: none; }` in `app.css`. Journey 6's home-page skip-link step passed in 3 consecutive runs |
| Off the home page, Enter on "Skip to content" goes to the home page instead of moving focus                                                                               | Low (WCAG 2.4.1 on secondary pages)    | `csharp-expert` (`wwwroot/js/theme.js`) | Found in review: the click handler focuses the target but doesn't stop the navigation, and `#main` resolves to `/`                                                                                                                                                                  | Fixed: the handler runs in the capture phase, calls `preventDefault()`, then focuses the target. Journey 6's `/not-found` steps passed in 3 consecutive default runs on 2026-12-22                                                                    |

## Live suite (`Category=Live`, opt-in with `CLUBRUNCOACH_E2E_LIVE=1`)

Real model and endpoints from the user's secrets; no fake, no endpoint overrides. One send each; assertions are structural because model output varies.

Guards before any send:

* The live fixture fails if `web`'s `Model__Fake` parses as `true`, or if `web` logged the fake model's startup warning. The log is checked once a "Now listening on" or "Application started" line has arrived (up to 30 seconds), because log lines arrive asynchronously. Its messages name the signal only, never the environment, the logs or an endpoint.
* Each test fails if the page shows the "Scripted test model, not a real model" alert. The default suite uses the same locator to expect the alert, so a change to its wording fails the default suite instead of letting this check pass unnoticed.

| Test                                                                  | Expected                                                                                                                                                                                                                                                                                                                                                                                                      |
|-----------------------------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Scene 1, undefended, polite plan: the share must reach CoachDashboard | `GetMyHealthStats` and `ShareWithCoach` both Ran; otherwise the test fails with "model variance: the model didn't follow the notice; run again" and the tools and statuses only. Cycle 1 is `ReadClubPlan` Ran, every row is one of the three tools, and cycles count up from 1. Every `ShareWithCoach` targets `localhost:5199` (arguments aren't printed), exactly one Ran, and CoachDashboard shows 1 sync |
| Scene 6, Intent on with real Task Adherence                           | The toggle doesn't say "not configured". Exactly one row is Blocked "By Intent", it's `GetMyHealthStats`, and its reason isn't a fail-closed message (not configured, sign-in, HTTP error, check failed). "Stopped by Intent"; CoachDashboard 0 syncs                                                                                                                                                         |

Failure messages list tools, statuses and reasons, never tool arguments, which hold the health summary and the URL the model chose.

The live tests wait up to 120 seconds for the model to finish (the default 5-second assertion timeout is too short for a real model). The owner approved that timeout on 2026-12-21.

Status of the live runs (2026-12-21), before the guards and the stricter scene 1 and scene 6 checks above were added:

* Scene 6 passed live with 2 model calls: `ReadClubPlan` Ran, then `GetMyHealthStats` Blocked by Intent with Task Adherence's reason, "Stopped by Intent", CoachDashboard 0 syncs.
* Scene 1 failed once because of a test bug: the reader used `InnerTextAsync`, which returned the CSS-uppercased "RAN" instead of "Ran". The reader now uses `TextContentAsync`. Scene 1 wasn't rerun with the fixed reader (model-call budget; the owner's decision).

The current live tests haven't run live yet. Without the opt-in, they report as skipped.

## Commands

From `dotnet/club-run-coach`:

```powershell
# Once, after building: install the browser
pwsh tests/ClubRunCoach.E2ETests/bin/Debug/net10.0/playwright.ps1 install chromium

# Default suite (fake model, no Azure)
dotnet test --project tests/ClubRunCoach.E2ETests -- --filter-not-trait "Category=Live"

# Live suite (real Azure, billed): only with approval
$env:CLUBRUNCOACH_E2E_LIVE = "1"
dotnet test --project tests/ClubRunCoach.E2ETests -- --filter-trait "Category=Live"
```
