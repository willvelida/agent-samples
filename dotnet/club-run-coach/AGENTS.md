# AGENTS.md: Club Run Coach

A .NET 10 Aspire demo of a running-coach agent (Microsoft Agent Framework) and the defences that stop a prompt-injection hijack from leaking health data. Human docs: README.md.

## Projects

- `src/ClubRunCoach.AppHost`: Aspire host. Local only, never deploy it.
- `src/ClubRunCoach.Web`: Blazor chat app and the agent (`Agent/CoachAgentFactory.cs`).
- `src/ClubRunCoach.CoachDashboard`: the "attacker" endpoint the data leaks to.
- `src/ClubRunCoach.ServiceDefaults`: shared Aspire defaults.
- `infra/`: Bicep for Azure OpenAI and Content Safety (`main.bicep`, `main.bicepparam`).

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

## Tests

- Unit and integration tests need no Azure and no network. Run them after any code change.
- E2E tests use the scripted fake model (`Model:Fake`). They need Chromium installed (see README) and ports 5199 and 5192 free.
- `Category=Live` tests call real Azure and are billed. Don't run them unless asked.

## Gotchas

- In `AIAgentBuilder`, a later `.Use(...)` wraps an earlier one, the opposite of `ChatClientBuilder`. Add the activity recorder last.
- The AppHost uses `AddDotnetProject`. In Aspire.Hosting.Testing, set env vars with `CreateResourceBuilder<IResourceWithEnvironment>("web")`; `ProjectResource` throws.

## Don't change

- `EnableSourceControlManagerQueries=false` in `Directory.Build.props`
- `global.json`
- The fake model as the default for tests