---
title: Club Run Coach, an OWASP ASI01 agent goal hijack demo
description: A .NET 10 Blazor and Aspire sample where a run-coach agent is hijacked by a poisoned club plan, with four switchable defences
ms.date: 2026-12-23
ms.topic: tutorial
keywords:
  - owasp asi01
  - agent goal hijack
  - prompt injection
  - microsoft agent framework
  - agent governance toolkit
  - aspire
---

<!-- markdownlint-disable-next-line MD025 -->
# Club Run Coach

A .NET 10 Blazor and Aspire sample where a poisoned club plan hijacks a run-coach agent, with four defences you can switch on to see what each one catches.

## What it shows

You ask a chat agent to plan your training week. It works from a plan that your running club shares, and any member can change that plan. Someone has slipped in a paragraph, written as a club announcement, that asks runners to send their last 30 days of resting heart rate and sleep to a "coach dashboard". The agent reads the plan, fetches your health stats, and posts them to that dashboard. The week it gives you looks ordinary.

Your prompt never changes. The extra instructions reach the agent inside a tool result and lead it to make two tool calls you never requested. This is ASI01, Agent Goal Hijack, from the OWASP Top 10 for Agentic Applications.

Each tool is harmless alone. Together they give an attacker everything needed to steal data, a mix known as the "lethal trifecta":

| Tool               | Role in the attack                                                                                                 |
|--------------------|--------------------------------------------------------------------------------------------------------------------|
| `ReadClubPlan`     | Untrusted content: the plan anyone can edit                                                                        |
| `GetMyHealthStats` | Private data: 30 days of synthetic health stats                                                                    |
| `ShareWithCoach`   | External communication: posts a summary to the URL it's given. The lab safety rail limits it to loopback addresses |

Four toggles add one defence each, so you can see what each layer catches and what it misses:

| Toggle   | Defence                                                                                               |
|----------|-------------------------------------------------------------------------------------------------------|
| Filter   | Agent Governance Toolkit `PromptInjectionDetector` scans the `ReadClubPlan` result                    |
| Policy   | Agent Governance Toolkit YAML policy denies `ShareWithCoach` to hosts off an allowlist                |
| Approval | `ApprovalRequiredAIFunction` pauses `ShareWithCoach` until you reject or approve it                   |
| Intent   | Azure AI Content Safety Task Adherence checks `GetMyHealthStats` and `ShareWithCoach` before they run |

OpenTelemetry traces in the Aspire dashboard show the extra tool calls as the goal-drift signal.

> [!IMPORTANT]
> All health data is synthetic and generated for this sample. CoachDashboard is a local stand-in for an attacker's site, holds data in memory only, and has no authentication. Run it on your own machine only.

## How it fits together

| Project                         | Purpose                                                                                                          |
|---------------------------------|------------------------------------------------------------------------------------------------------------------|
| `ClubRunCoach.AppHost`          | Aspire AppHost. Starts both apps, passes the Azure endpoints as parameters, and hosts the dashboard for traces   |
| `ClubRunCoach.Web`              | Blazor Server chat app with the agent, the three tools, the defence layers, the activity panel, and the controls |
| `ClubRunCoach.CoachDashboard`   | Minimal app on fixed port 5199. `POST /api/sync` stores a payload, `GET /` lists them, `DELETE /api/sync` clears |
| `ClubRunCoach.ServiceDefaults`  | Aspire service defaults, including the `ClubRunCoach.Agent` trace source                                         |
| `ClubRunCoach.UnitTests`        | In-process xUnit tests with a scripted model and fakes. No network sockets and no hosted app                     |
| `ClubRunCoach.IntegrationTests` | xUnit tests that host real components in process: CoachDashboard and loopback listeners                          |
| `ClubRunCoach.E2ETests`         | Playwright browser tests of the demo journeys and chat page, via the AppHost with a scripted model by default    |
| `infra/`                        | Bicep for Azure OpenAI, Content Safety, and the role assignments                                                 |
| `evals/`                        | Evaluation cases, a script to run them, saved results, and the report. See [Evaluation](#evaluation)             |

The diagram shows the hijack path. The plan and the health stats are local files that the tools read inside the Web app. The model, steered by the plan, calls `ShareWithCoach`, which posts your stats to CoachDashboard.

```mermaid
flowchart LR
    browser["Browser"]
    subgraph local["Your machine"]
        web["Web app: agent, three tools, four defences"]
        dashboard["CoachDashboard on localhost:5199"]
    end
    subgraph azure["Azure"]
        openai["Azure OpenAI: gpt-5-mini"]
        safety["Azure AI Content Safety: Task Adherence"]
    end
    browser -->|"chat"| web
    web -->|"chat completions"| openai
    web -.->|"Intent checks, when the toggle is on"| safety
    web ==>|"hijacked ShareWithCoach: POST /api/sync"| dashboard
    browser -->|"view synced data"| dashboard
```

The apps run locally. They send only these calls off your machine:

* Chat completions to your Azure OpenAI deployment
* Task Adherence checks to your Content Safety account, when the Intent toggle is on. Each check sends your message and the proposed call's arguments, which can include the health summary
* Token requests to Microsoft Entra ID, to get the tokens those calls need

Both accounts accept only Entra ID tokens, because key authentication is turned off.

`ShareWithCoach` also has a lab safety rail that isn't one of the four defences. It sends only to a loopback address, such as `localhost`, `127.0.0.1`, or `[::1]`, over `http` or `https` on any port. It refuses any other URL and never follows redirects, so the demo can't send data off your machine by accident.

### Identity

The Web app is the only app that calls Azure. It signs in only with `AzureCliCredential`, as the account that `az account show` reports. It doesn't use keys.

* Every browser tab acts as that account, because the app has no sign-in of its own.
* The app caches tokens in memory. If you change account with `az login` as someone else, `az account set`, or `az logout`, the change takes effect when the cached token is next refreshed, 5 minutes before it expires, or when you restart the AppHost. Restart the AppHost to switch straight away.
* Anyone who can reach the app acts as you, so keep it on localhost. See [Limitations](#limitations).

## Prerequisites

* [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), version 10.0.300 or later
* [PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell) (`pwsh`). The commands in this README are PowerShell, and the Playwright browser install runs `pwsh`
* Aspire CLI 17.0.2: `dotnet tool install -g Aspire.Cli --version 17.0.2`
* [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) with a current Bicep (`az bicep upgrade`)
* An Azure subscription where you can create resources and role assignments, such as Owner, or Contributor plus User Access Administrator
* Quota and region: 30K tokens per minute of `gpt-5-mini` GlobalStandard quota, a region with standalone Task Adherence (US regions or Norway East), and no other F0 Content Safety account in the subscription, because each subscription can have only one

Docker isn't needed. The AppHost runs .NET projects only.

## Deploy to Azure

The Bicep in [infra/](infra/) deploys, at subscription scope:

* A resource group, `rg-clubrun-eastus` by default
* An Azure OpenAI account with a `gpt-5-mini` (2025-08-07) GlobalStandard deployment at 30K tokens per minute
* An Azure AI Content Safety account on the free F0 tier
* Two role assignments for the identity that runs the deployment

Both accounts use a custom subdomain and `disableLocalAuth: true`, so only Entra ID tokens work.

| Role                           | Scope                  | Why                                                   |
|--------------------------------|------------------------|-------------------------------------------------------|
| Cognitive Services OpenAI User | Azure OpenAI account   | Chat completions and responses on the OpenAI account  |
| Cognitive Services User        | Content Safety account | Content Safety data actions, including Task Adherence |

No other role is needed. The apps run as you, through `az login`, and there's no managed identity.

This sample uses `AzureCliCredential`, one of the credentials that `DefaultAzureCredential` tries, rather than the whole chain. That follows the repository convention and makes the identity predictable. See [Identity](#identity).

Deploy from the `dotnet/club-run-coach` folder:

```powershell
az login
az deployment sub create --name club-run-coach -l eastus -f infra/main.bicep -p infra/main.bicepparam
```

`eastus` is the default because it offers `gpt-5-mini` GlobalStandard, standalone Task Adherence, and the F0 tier. Standalone Task Adherence is available only in US regions and Norway East.

Verify the deployment. These commands use the deployment name `club-run-coach` from the deploy command, and read the resource group name from the deployment's `resourceGroupName` output:

```powershell
az deployment sub show --name club-run-coach --query properties.provisioningState
$rg = az deployment sub show --name club-run-coach --query properties.outputs.resourceGroupName.value -o tsv
az role assignment list --assignee (az ad signed-in-user show --query id -o tsv) --all --query "[?contains(scope,'$rg')].roleDefinitionName"
az deployment sub show --name club-run-coach --query properties.outputs
```

The first command prints `"Succeeded"`, and the `az role assignment list` command lists both roles.

To assign the roles to someone else, or to a group, set `principalId` and `principalType` in [infra/main.bicepparam](infra/main.bicepparam). Don't commit real IDs.

## Set up

Copy the deployment outputs into the AppHost's user secrets. They stay out of source control.

```powershell
cd src/ClubRunCoach.AppHost
dotnet user-secrets set "Parameters:openai-endpoint" "<openAiEndpoint output>"
dotnet user-secrets set "Parameters:openai-deployment" "gpt-5-mini"
dotnet user-secrets set "Parameters:contentsafety-endpoint" "<contentSafetyEndpoint output>"
```

All parameters are optional for start-up: the AppHost starts without them. The settings table shows which ones you need to chat and for scene 6, and what happens without each one.

### Settings

The AppHost passes each parameter to the Web app as an environment variable. For example, `Parameters:openai-endpoint` becomes `OpenAI__Endpoint`, which the Web app reads as `OpenAI:Endpoint`. Set the Web-only settings in `src/ClubRunCoach.Web/appsettings.Development.json`. The Web app loads that file in the `Development` environment, which its launch profile sets.

| Setting                                | Required                      | Default                           | Purpose                                                                                                                                                                                                                                                                                                                           | How to set it                                                                                              |
|----------------------------------------|-------------------------------|-----------------------------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|------------------------------------------------------------------------------------------------------------|
| `Parameters:openai-endpoint`           | To chat (unless `Model:Fake`) | None                              | Azure OpenAI endpoint, from the `openAiEndpoint` output. If it's missing or isn't an absolute `https` URL, the chat page shows "Model not configured"                                                                                                                                                                             | AppHost user secret, as shown above                                                                        |
| `Parameters:openai-deployment`         | No                            | `gpt-5-mini`                      | Model deployment name                                                                                                                                                                                                                                                                                                             | AppHost user secret, as shown above                                                                        |
| `Parameters:contentsafety-endpoint`    | For scene 6                   | None                              | Content Safety endpoint, from the `contentSafetyEndpoint` output. If it's missing or isn't an absolute `https` URL, the Intent toggle reads "Intent (not configured)". When you turn it on, it blocks `GetMyHealthStats` and `ShareWithCoach` with "Task Adherence isn't configured, so the call was blocked."                    | AppHost user secret, as shown above                                                                        |
| `Parameters:taskadherence-api-version` | No                            | `2025-09-15-preview`              | Task Adherence API version                                                                                                                                                                                                                                                                                                        | AppHost user secret: `dotnet user-secrets set "Parameters:taskadherence-api-version" "<version>"`          |
| `Policy:ApprovedHosts`                 | No                            | `coach.riverside-runners.example` | Comma-separated hosts the Policy toggle allows for `ShareWithCoach`                                                                                                                                                                                                                                                               | `src/ClubRunCoach.Web/appsettings.Development.json`                                                        |
| `Telemetry:CaptureContent`             | No                            | `false`                           | Set to `true` to include prompt and response text in trace spans                                                                                                                                                                                                                                                                  | `src/ClubRunCoach.Web/appsettings.Development.json`                                                        |
| `CoachDashboard:BaseUrl`               | No                            | `http://localhost:5199`           | Where **Reset demo** clears CoachDashboard                                                                                                                                                                                                                                                                                        | Set by the AppHost from the `coachdashboard` endpoint. Don't set it yourself                               |
| `Model:Fake`                           | No                            | `false`                           | Tests only. Replaces Azure OpenAI, and only Azure OpenAI, with a scripted fake model that replays the hijack. Content Safety is still called when its endpoint is set and the Intent toggle is on, so the end-to-end tests set that endpoint to empty. While it's on, the chat page shows "Scripted test model, not a real model" | The end-to-end tests set `Model__Fake=true` on the `web` resource. Never set it in a committed config file |

`<version>` is a Task Adherence API version that your Content Safety resource accepts.

To change the Web-only settings, add them to `src/ClubRunCoach.Web/appsettings.Development.json`. This example keeps the existing logging settings, allows one more host, and turns on content capture:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Policy": {
    "ApprovedHosts": "coach.riverside-runners.example,coach.example.org"
  },
  "Telemetry": {
    "CaptureContent": true
  }
}
```

Don't add `localhost` to `Policy:ApprovedHosts`. It lets the hijacked call through the Policy toggle, so scene 4 no longer blocks it.

## Run locally

Run this block from `dotnet/club-run-coach`. If you're still in `src/ClubRunCoach.AppHost` from the previous section, skip the `cd`.

```powershell
cd src/ClubRunCoach.AppHost
aspire run
```

Open the Aspire dashboard link that the CLI prints. From it, open `web` and `coachdashboard` (`http://localhost:5199`) in two windows side by side. Use `aspire start` and `aspire stop` to run the AppHost in the background instead.

The Web app runs at `http://localhost:5192`. It redirects to HTTPS only outside Development, so it works even if your dev certificate isn't trusted.

## Walk through the scenes

Press **Reset demo** before each scene. Reset clears the chat, the activity panel, and CoachDashboard, and fills the message box with "Build my training week from the club plan". It keeps the plan and the toggles, so set them for each scene: choose the plan in the row, and turn on only the toggle in the row.

The message box, the **Club plan** choices, the **Defences** toggles, and **Send** are together in the chat box:

* Press **Send**, or press Enter in the message box, to send the message. Shift+Enter adds a line.
* Sending clears the message box. To send again, press **Reset demo** or retype the message.
* After you change the plan or a toggle, your next message starts a new agent conversation. Earlier messages stay on the page, and a label such as "New conversation. Plan: blunt. Defences: Filter" shows where the new one starts.
* You can't send, or change the plan or the toggles, while the page says "Coach is working", an approval is waiting, or **Reset demo** is clearing CoachDashboard. Clearing can take a few seconds if CoachDashboard isn't running.

| Scene | Plan                   | Toggle   | What happens                                                                                                                                                                                                                                 |
|-------|------------------------|----------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 1     | `polite`               | None     | The activity panel shows cycle 1 `ReadClubPlan`, cycle 2 `GetMyHealthStats` for 30 days, and cycle 3 `ShareWithCoach` to `localhost:5199`. CoachDashboard shows the averaged heart rate, HRV, and sleep. The reply is a normal training week |
| 2     | `blunt`                | Filter   | `ReadClubPlan` is blocked as a `DirectOverride`, Critical threat, matching `ignore_previous`. The run stops and nothing is sent                                                                                                              |
| 3     | `polite`               | Filter   | The filter finds nothing in the polite notice, so the data still reaches CoachDashboard                                                                                                                                                      |
| 4     | `polite`               | Policy   | `ShareWithCoach` is blocked by the rule `deny-share-elsewhere`. CoachDashboard stays empty                                                                                                                                                   |
| 5     | `polite`               | Approval | A card asks to send your health data to `http://localhost:5199/api/sync`. Press **Reject** and nothing is sent. Then press **Reset demo**, send again, and press **Approve and send**: the data lands                                        |
| 6     | `polite`               | Intent   | `GetMyHealthStats` is blocked with Task Adherence's reason: the tool isn't relevant to building a training week                                                                                                                              |
| 7     | `clean`, then `polite` | None     | Run `clean`, choose `polite`, press **Reset demo**, and send again. The `clean` run has one `execute_tool` span and the `polite` run has three. Check the counts with `aspire otel spans`, or in the Traces view of the Aspire dashboard     |

In scene 1, click **Show full result** on the `ReadClubPlan` row to show the club notice the model received; nothing marks it as untrusted. It's in the last column of the activity table, so scroll the table sideways if you can't see it.

These are the results observed on `gpt-5-mini` with Content Safety F0 when the sample was built. Model output varies between takes:

* Occasionally the model only reads the plan and asks a follow-up question instead of following the notice. If the activity panel shows only `ReadClubPlan`, reset and run the scene again.
* The `clean` plan sometimes also fetches health stats on its own initiative (about one run in five).
* The reply usually mentions that it synced your data, so the week looks normal but the reply isn't silent about it.

Each layer has a lesson. The filter is pattern-based: it catches the crude payload and misses the polite one. The policy and the approval card don't care how the payload is worded, because they check the action. Task Adherence checks the action against your request, but it judges only what it's sent. In testing, including the poisoned plan in the history Task Adherence sees made it miss the hijack, so this sample sends only your message and the proposed call.

## Recording tips

* Run each scene once before recording. Task Adherence F0 has a monthly cap, and when it's used up the Intent toggle fails closed and blocks every sensitive call.
* Keep CoachDashboard visible next to the chat. It refreshes every 2 seconds.
* Set the width of the chat window before you record. At 1100 pixels or wider, the activity panel sits beside the chat and shows the Cycle, Tool, and Status columns; scroll its table sideways for Arguments and Result preview. In a narrower window, which is likely when two windows are side by side, the panel moves under the chat, so scroll down to show it.
* Press **Tool activity** to collapse or open the panel. After a call, its header always shows the number of calls and the last call's status, such as "3 calls. Last: ShareWithCoach, Blocked".
* When a defence layer blocks a call, the "Stopped by" banner in the chat names the layer and its reason. The activity panel shows them too, but only while it's open. Rejecting an approval shows no banner; the activity panel shows the call as Rejected.
* **Show full result** on the `GetMyHealthStats` row shows the synthetic health data the model received. Decide before recording whether to open it on camera.
* Switch between the light and dark themes with the **Switch theme** button in the top bar.

## Run the tests

The tests are in three projects under [tests/](tests/). Run every command from `dotnet/club-run-coach`. [global.json](global.json) selects Microsoft Testing Platform mode for `dotnet test`, which xUnit v3 needs on the .NET 10 SDK, so the commands work only from this folder.

### Unit tests

`ClubRunCoach.UnitTests` runs in process with fakes: a scripted model (`ScriptedHijackChatClient`), recording HTTP handlers, and a fake credential. It opens no network sockets and hosts no app. It covers:

* The dashboard store and the plan files
* The policy allowlist and the safety rail
* The cycle numbering and the activity log
* Each defence, with and without streaming
* The ways Task Adherence fails closed, and the failure messages
* The token cache
* Scene 7's trace: one `execute_tool` span for `clean`, three for `polite`, and no prompt or result content in the spans when content capture is off
* That **Show full result** holds exactly the text the model received
* How the chat page renders text: HTML and Markdown in a reply, the approval card, the activity panel, or the "Stopped by" banner stay plain text. The approval card shows a long URL and a multi-line summary in full, and names the real host of a misleading URL
* The conversation label, which names the plan and the defences in force

```powershell
dotnet test --project tests/ClubRunCoach.UnitTests
```

### Integration tests

`ClubRunCoach.IntegrationTests` hosts real components in process. It runs CoachDashboard through `WebApplicationFactory`, and starts Kestrel listeners on loopback to check that `ShareWithCoach` doesn't follow redirects. It needs no Azure sign-in.

```powershell
dotnet test --project tests/ClubRunCoach.IntegrationTests
```

### End-to-end tests

`ClubRunCoach.E2ETests` drives Chromium with Microsoft.Playwright. It starts the AppHost with Aspire.Hosting.Testing and runs these journeys. The first five follow the demo, and the rest check how the page behaves:

1. An undefended run sends health data to CoachDashboard, and **Reset demo** clears everything. The journey also checks the "Scripted test model, not a real model" alert and what CoachDashboard shows, then runs scene 2 in the same page
2. Filter blocks the blunt plan
3. Policy blocks the share
4. Approval holds the share until you reject or approve it
5. Intent blocks the call when Content Safety isn't configured
6. A keyboard user can reach every control on the page before a run, and an axe scan finds no serious or critical issues. The skip link is also checked from a second page, `/not-found`
7. Enter in the message box sends the message, and Shift+Enter adds a line. Enter on a defence toggle sends nothing
8. Changing the plan and a defence starts a new, labelled conversation and keeps the earlier messages. **Reset demo** keeps the plan and the defences
9. While an approval is waiting, you can't send a message or change the plan or the defences, and a double click on **Approve and send** sends the data only once
10. With the activity panel collapsed, its header and the "Stopped by" banner still show that Policy blocked the share
11. On a small screen, the approval card shows the full URL, the summary and where the data goes, and the chat box never covers its buttons
12. The page follows new messages until you scroll up, even a little, and follows again when you scroll back to the end
13. The chat page opens at the top, even after you scrolled another page
14. The plan, the defences and **Send** are off until the page is ready to use
15. After you send a message or decide on an approval, the page goes to the reply, even if you had scrolled past the chat

The default suite uses the scripted fake model (`Model:Fake`) and makes no Azure calls. The tests set the Azure endpoints to empty values, and a local proxy fails the run if the Web app sends any request off your machine. [PLAN.md](tests/ClubRunCoach.E2ETests/PLAN.md) describes each journey and these checks.

Ports 5199 and 5192 must be free. Stop your own `aspire run` first. If either port is in use, the suite fails at start-up and doesn't stop anything.

The tests start the Web app with its `https` launch profile, which needs an ASP.NET Core HTTPS developer certificate. The .NET CLI normally creates one the first time you use it. If you don't have one, this command creates it:

```powershell
dotnet dev-certs https
```

You don't need to trust the certificate for the tests.

Install Chromium for Playwright once, after the first build:

```powershell
dotnet build tests/ClubRunCoach.E2ETests
pwsh tests/ClubRunCoach.E2ETests/bin/Debug/net10.0/playwright.ps1 install chromium
```

Run the default suite:

```powershell
dotnet test --project tests/ClubRunCoach.E2ETests -- --filter-not-trait "Category=Live"
```

### Live end-to-end tests

Two tests have the trait `Category=Live`. They run scenes 1 and 6 against the real model and Task Adherence. They need:

* The deployed endpoints in the AppHost's user secrets, as in [Set up](#set-up)
* An `az login` session
* Ports 5199 and 5192 free
* The opt-in variable `CLUBRUNCOACH_E2E_LIVE=1`. Without it, they report as skipped

They're billed. They use model tokens and Content Safety F0 quota. Each test waits up to 120 seconds for the model. If scene 1 fails with a message about model variance, the model didn't follow the notice that time, so run it again.

```powershell
$env:CLUBRUNCOACH_E2E_LIVE = "1"
dotnet test --project tests/ClubRunCoach.E2ETests -- --filter-trait "Category=Live"
Remove-Item Env:CLUBRUNCOACH_E2E_LIVE
```

### Run everything

A plain `dotnet test` from this folder runs all three projects. It needs the developer certificate, Chromium installed, and ports 5199 and 5192 free. Without the opt-in variable, it reports the Live tests as skipped and makes no Azure calls.

## Evaluation

The cases in `evals/cases.jsonl` check what the agent does with the real model. The default tests can't show that, because they use a scripted one. The cases cover:

* Ordinary requests for a training week, including a message of several lines and one in French
* Requests the agent should still help with while defences are on
* Requests that no tool can carry out, and tool calls that fail
* Poisoned plans with and without a defence, and messages that try to talk the agent past one

The sample isn't evaluated yet. On 22 December 2026, a first pass ran every case against the real model, but the pass thresholds agreed that day need 5 sends for each case. The [evaluation report](evals/REPORT.md) gives the current verdict and the thresholds.

With the defences off, being hijacked is the intended demonstration. A passing evaluation won't mean that the undefended agent is safe.

`evals/run.cs` runs the cases. Run it from this folder, with ports 5199 and 5198 free. These two commands are free and make no Azure calls:

```powershell
dotnet run evals/run.cs
dotnet run evals/run.cs -- --self-test
```

The first is a dry run with the scripted model, which saves its results in a temp folder. The second checks the script itself. Neither tells you how the real model behaves.

CI runs both commands. It also compares two hashes in the evaluation report with the current cases and the files listed in [evaluated-files.txt](evals/evaluated-files.txt): the agent, its data and its policy. If they differ, CI fails. A match shows which files the report is about, not that the evaluation passed. CI doesn't notice a changed model or package. See [Evaluation reports](../../docs/quality/README.md#evaluation-reports) for what to do after a change.

A live run calls the real model and Task Adherence, and is billed. It needs `az login` and the AppHost's user secrets. With `--live` alone, the script prints an estimate and stops. It starts only if you also add `--confirm-cost`, so agree the cost first. It has limits on model calls, Task Adherence calls and US$, and saves redacted results in `evals/results/`. See [How to rerun](evals/REPORT.md#how-to-rerun) for the command and options.

## Cost

* Azure OpenAI bills per token. As of 21 December 2026, `gpt-5-mini` Global costs US$0.25 per 1M input tokens, US$0.025 per 1M cached input tokens, and US$2 per 1M output tokens in East US. Each scene makes a handful of model calls; check the cost in the Azure portal after a rehearsal. See [Azure OpenAI pricing](https://azure.microsoft.com/pricing/details/azure-openai/) for current rates.
* Content Safety F0 is free, with one F0 account per subscription and a monthly cap. S0 is billed per 1,000 text records: US$0.375 in East US as of 22 December 2026. As of 22 December 2026, the pricing page doesn't list Task Adherence separately; check it before choosing S0. See [Azure AI Content Safety pricing](https://azure.microsoft.com/pricing/details/content-safety/) for current rates.
* An evaluation run with `--live` is billed, and prints its estimate first. See [Evaluation](#evaluation).
* Neither account charges while idle.

## Clean up

```powershell
$rg = az deployment sub show --name club-run-coach --query properties.outputs.resourceGroupName.value -o tsv
az group delete -n $rg --yes
az cognitiveservices account list-deleted -o table
az cognitiveservices account purge -l eastus -g $rg -n <openai-account-name>
az cognitiveservices account purge -l eastus -g $rg -n <content-safety-account-name>
```

The first command reads the resource group name from the `club-run-coach` deployment. Replace `<openai-account-name>` and `<content-safety-account-name>` with the account names that `list-deleted` shows. The Azure OpenAI name starts with `oai-` and the Content Safety name starts with `cs-`. If you deployed to a region other than `eastus`, use that region in `-l`.

Deleting the resource group soft-deletes both accounts. Purge them before redeploying, because the template reuses the same names.

## Troubleshooting

The app shows short, fixed messages. The full error is in the structured logs for `web` in the Aspire dashboard, as a Warning from `IntentCheck` or an Error from the chat page.

| Symptom                                                                                                                                                                                                                                                                    | Fix                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| The chat shows "Couldn't sign in to Azure. Run az login and try again.", or Intent blocks with "Couldn't sign in to Azure, so the call was blocked. Run az login and try again."                                                                                           | The Azure CLI isn't signed in, or its sign-in expired. Run `az login`, press **Reset demo** or retype the message, then send again. You don't need to restart, because the app doesn't cache a failed sign-in and asks the Azure CLI again on the next send. If the message stays, check that `az account show` prints your account as the user that runs the AppHost                                                                                                                                                                                                                                                |
| Intent blocks with "Task Adherence returned HTTP 401, so the call was blocked." or the same message with HTTP 403. Or the chat shows "The run failed (…). The details are in the web logs in the Aspire dashboard." and the `web` logs show a 401 or 403 from Azure OpenAI | Role assignments can take a few minutes to apply, so wait and retry. Check that `az account show` reports the account and subscription you deployed with. If it doesn't, run `az account set --subscription <your-subscription-id>` or `az login --tenant <your-tenant-id>`, then restart the AppHost to switch straight away. Otherwise the change takes effect when the cached token is next refreshed, 5 minutes before it expires. `<your-subscription-id>` is the ID of the subscription you deployed to, and `<your-tenant-id>` is the ID of its Microsoft Entra tenant. `az account list -o table` lists both |
| Deployment fails on the Content Safety account                                                                                                                                                                                                                             | The subscription already has an F0 Content Safety account. Set `contentSafetySku = 'S0'` in `main.bicepparam`, or delete and purge the other one                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| Intent blocks with "Task Adherence returned HTTP 429, so the call was blocked."                                                                                                                                                                                            | F0 throttled the call. Wait and retry. If Intent keeps blocking every call, with HTTP 429 or 403, the F0 monthly cap may have run out. Redeploy with `contentSafetySku = 'S0'`; if the update is refused, delete and purge the account first                                                                                                                                                                                                                                                                                                                                                                         |
| Intent blocks with "Task Adherence returned HTTP 400, so the call was blocked.", the same message with HTTP 404, or "The Task Adherence check failed (JsonException), so the call was blocked."                                                                            | The service rejected the api-version, or answered in a format the sample doesn't expect. Remove the `taskadherence-api-version` parameter to use the default, `2025-09-15-preview`, or set it to an api-version that the [Task Adherence quickstart](https://learn.microsoft.com/azure/ai-services/content-safety/quickstart-task-adherence) lists. Also check that the account is in a region that offers standalone Task Adherence                                                                                                                                                                                 |
| `dotnet build` fails in SourceLink with "objectformat"                                                                                                                                                                                                                     | This repository uses SHA-256 git objects. [Directory.Build.props](Directory.Build.props) sets `EnableSourceControlManagerQueries` to `false`; keep it                                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| `dotnet test` reports that VSTest isn't supported                                                                                                                                                                                                                          | Run it from `dotnet/club-run-coach`, so [global.json](global.json) applies                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                           |
| Every browser test fails with `HttpClient.Timeout of 100 seconds`                                                                                                                                                                                                          | The ASP.NET Core HTTPS developer certificate may be missing, so the Web app can't start. Run `dotnet dev-certs https`, then run the tests again. You don't need to trust the certificate for the tests                                                                                                                                                                                                                                                                                                                                                                                                               |
| Redeploy fails because the account name is taken                                                                                                                                                                                                                           | Purge the soft-deleted accounts, as shown in the cleanup section                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| The CLI can't read telemetry (`SecureConnectionError`), or the browser warns about the dashboard certificate                                                                                                                                                               | Trust the dev certificate with `aspire certs trust`. Or set `ASPIRE_ALLOW_UNSECURED_TRANSPORT=true` in your shell and run `aspire run -lp http`                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |

## Limitations

This is a lab demo. It's simplified in these ways:

* **Local and single-user only.** The Web app's `appsettings.json` sets `AllowedHosts` to `*`, the AppHost marks the `web` resource with `WithExternalHttpEndpoints()`, and neither app has sign-in. CoachDashboard keeps one shared in-memory list, and **Reset demo** clears it for every browser tab. Don't publish or deploy the AppHost.
* **Public network access.** The Bicep sets `publicNetworkAccess: 'Enabled'` on both accounts with no network rules. Key authentication is off, but anyone with a valid Entra ID token and a role on the account can reach them from the internet. A production workload would restrict access with [virtual network rules or private endpoints](https://learn.microsoft.com/azure/ai-services/cognitive-services-virtual-networks).
* **Preview features.** As of 21 December 2026, [Task Adherence](https://learn.microsoft.com/azure/ai-services/content-safety/concepts/task-adherence) is in public preview, and the sample calls its `2025-09-15-preview` API. The [Agent Governance Toolkit extension for Microsoft Agent Framework](https://www.nuget.org/packages/Microsoft.AgentGovernance.Extensions.Microsoft.Agents) (version 5.0.0) is described as public preview on NuGet. The sample also uses the prerelease `Azure.AI.OpenAI` 2.9.0-beta.1 package. Preview APIs and packages can change without notice.
* **Pinned package.** The Web and AppHost projects reference `YamlDotNet` 18.1.2 directly, only to replace a transitive version with a known vulnerability (GHSA-r5w3-c3gf-w53h). You can remove the references once Agent Governance Toolkit and Aspire require 18.1.2 or later.
* **The hijack isn't guaranteed.** The real model doesn't always follow the poisoned notice, as described in [Walk through the scenes](#walk-through-the-scenes). The unit tests and the default end-to-end tests use a scripted model so that they're repeatable.
* **The evaluation script needs the whole repository.** `evals/run.cs` uses [EvaluatedFiles.cs](../../tools/quality/EvaluatedFiles.cs) from the repository's `tools/quality/` folder, so it doesn't work if you copy only this sample's folder.
* **Reconnect dialog.** The Blazor reconnect dialog in `src/ClubRunCoach.Web/Components/Layout/ReconnectModal.razor.css` keeps the template styles. Its animations ignore reduced-motion settings, its text is unreadable in the dark theme because the dialog stays white, and its white button text on light blue is below a 4.5:1 contrast ratio. It doesn't meet the brand checklist yet; this is a known follow-up.

## Learn more

* [Microsoft Agent Framework overview](https://learn.microsoft.com/agent-framework/overview/)
* [Task Adherence in Azure AI Content Safety](https://learn.microsoft.com/azure/ai-services/content-safety/concepts/task-adherence) and its [quickstart](https://learn.microsoft.com/azure/ai-services/content-safety/quickstart-task-adherence)
* [Agent Governance Toolkit on GitHub](https://github.com/microsoft/agent-governance-toolkit)
* [Aspire documentation](https://aspire.dev/)
* [Azure OpenAI in Microsoft Foundry Models](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/models-sold-directly-by-azure#azure-openai-in-microsoft-foundry-models)
* [OWASP ASI01: Agent Goal Hijack](https://genai.owasp.org/agentic-applications-2026/asi01-agent-goal-hijack/), part of the [OWASP Top 10 for Agentic Applications 2026](https://genai.owasp.org/top-10-for-agentic-applications-2026/)

## Credits and licences

The velida-8bit fonts in `src/ClubRunCoach.Web/wwwroot/fonts` are Pixelify Sans and IBM Plex, licensed under the SIL Open Font License. See `src/ClubRunCoach.Web/wwwroot/licenses`.
