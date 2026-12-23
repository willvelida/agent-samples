# AGENTS.md: Club Run Coach

A .NET 10 Aspire demo of a running-coach agent (Microsoft Agent Framework) and the defences that stop a prompt-injection hijack from leaking health data. Human docs: README.md.

## Projects

- `src/ClubRunCoach.AppHost`: Aspire host. Local only, never deploy it.
- `src/ClubRunCoach.Web`: Blazor chat app and the agent (`Agent/CoachAgentFactory.cs`).
- `src/ClubRunCoach.CoachDashboard`: the "attacker" endpoint the data leaks to.
- `src/ClubRunCoach.ServiceDefaults`: shared Aspire defaults.
- `infra/`: Bicep for Azure OpenAI and Content Safety (`main.bicep`, `main.bicepparam`).
- `evals/`: evaluation cases (`cases.jsonl`), the script that runs them (`run.cs`), the list of evaluated files (`evaluated-files.txt`), saved live results (`results/`) and report (`REPORT.md`). Only `agent-evaluator` edits it.

## Commands

Run everything from `dotnet/club-run-coach`. `global.json` only applies there.

```powershell
dotnet build
dotnet test --project tests/ClubRunCoach.UnitTests
dotnet test --project tests/ClubRunCoach.IntegrationTests
dotnet test --project tests/ClubRunCoach.E2ETests -- --filter-not-trait "Category=Live"
```

Before you finish, run what CI runs:

```powershell
dotnet build -c Release -warnaserror
dotnet format --verify-no-changes
dotnet test -c Release --no-build
```

The last command runs all three test projects. The `Category=Live` tests report as skipped unless `CLUBRUNCOACH_E2E_LIVE=1` is set.

CI also checks the evaluation script. Both commands are free, and need ports 5199 and 5198 free:

```powershell
dotnet run evals/run.cs
dotnet run evals/run.cs -- --self-test
```

Run the self-test after changing `src/ClubRunCoach.Web/Agent/`. `dotnet build` doesn't compile `run.cs`, so it doesn't notice if you break it. The dry run exits 0 even when cases fail, because it tests the script and not the agent.

## Tests

- Unit and integration tests need no Azure and no network. Run them after any code change.
- E2E tests use the scripted fake model (`Model:Fake`). They need an HTTPS developer certificate, Chromium installed (see README for both) and ports 5199 and 5192 free.
- `Category=Live` tests call real Azure and are billed. Don't run them unless asked.
- An evaluation run with `--live` calls paid models and is billed. Never use `--live` unless asked. The evaluation needs rerunning after a change to the model, the agent's instructions or tool descriptions, a defence (all in `src/ClubRunCoach.Web/Agent/`), the policy (`src/ClubRunCoach.Web/Policies/`), the club plans or health data (`src/ClubRunCoach.Web/Data/`), the cases or a package that the agent uses.
- CI fails if a file in `Agent/`, `Data/` or `Policies/`, or `evals/cases.jsonl`, no longer matches the hashes in `evals/REPORT.md`. It doesn't notice a changed model or package. Even a comment in those folders changes the hash: ask `agent-evaluator` to rerun the evaluation or correct the report, as in [Evaluation reports](../../docs/quality/README.md#evaluation-reports).

## Gotchas

- In `AIAgentBuilder`, a later `.Use(...)` wraps an earlier one, the opposite of `ChatClientBuilder`. Add the activity recorder last.
- The AppHost uses `AddDotnetProject`. In Aspire.Hosting.Testing, set env vars with `CreateResourceBuilder<IResourceWithEnvironment>("web")`; `ProjectResource` throws.

## Don't change

- `EnableSourceControlManagerQueries=false` in `Directory.Build.props`
- `global.json`
- The fake model as the default for tests