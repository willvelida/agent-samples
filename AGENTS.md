# Agent Samples AGENTS.md

This repository contains samples of AI Agents. Each sample is self-contained and should have its own AGENTS.md with build and test commands. Read it before working in that sample. One exception: a sample's evaluation script may use `tools/quality/EvaluatedFiles.cs`.

## Layout

- Samples live in `<language>/<name>`. `<name>` is kebab-case. A port to another language reuses the name.
- Language folders: `dotnet` (C# and .NET). Before adding the first sample in a new language, add its folder here, to `LANGUAGES` in `tools/quality/layout.py`, and to `applyTo` in `.github/instructions/docs.instructions.md`.
- Tests live in the `<language>/<name>/tests/` folder.
- Keep a sample's prompts in `prompts/`, its policies in `policies/`, and its evaluation in `evals/`, so the quality checks find them. List the files that the evaluation is about in `evals/evaluated-files.txt`.
- The `as-rpi-*` skills save the plan and review for an issue in `docs/plans/<issue-number>-<slug>/`. These files are public, so run `python tools/quality/check_plans.py` before you commit them. See [Plans in pull requests](docs/quality/README.md#plans-in-pull-requests).

## Repo-wide gotchas

- This is a SHA-256 git repo. Every .NET sample's `Directory.Build.props` must set `EnableSourceControlManagerQueries` to `false`, or `dotnet build` fails in SourceLink.
- On the .NET 10 SDK, xUnit v3 needs `global.json` with `{"test":{"runner":"Microsoft.Testing.Platform"}}`. Run `dotnet test` from the folder that holds it.

## Rules

- Never commit secrets. Use managed identity, or `AzureCliCredential` locally.
- Don't run tests or deployments that cost money unless the user asks.
- Report a build, test, or deployment as passing only if you ran it.
- Never weaken a check, hook, test, or threshold to make it pass.

## Before you finish (CI runs these)

- `pip install -r tools/quality/requirements.txt`, then `python tools/quality/check_repo.py --base origin/main`. It needs .NET SDK 10.0.300 or later. Fix every error.
- .NET, from the sample folder: `dotnet build -c Release -warnaserror` and `dotnet format --verify-no-changes`. CI fails on any warning or formatting change, and on vulnerable packages. If the sample has `evals/cases.jsonl`, also run `dotnet run evals/run.cs` and `dotnet run evals/run.cs -- --self-test`. Both are free. Never add `--live`: it's billed.
- A skipped test needs an issue link (`#123`) on the same line or the line above. An opt-in test that uses `SkipUnless` or `SkipWhen` doesn't.
- A sample that calls a model needs `evals/cases.jsonl`, `evals/evaluated-files.txt` and `evals/REPORT.md`. If you change `prompts/` or `policies/`, rerun the evaluation and update `REPORT.md`. Never remove evaluation cases.
- `REPORT.md` needs the rows `Evaluated files hash` and `Cases hash`. CI fails if they don't match the current files, so a change to any evaluated file or case also needs a rerun. See [Evaluation reports](docs/quality/README.md#evaluation-reports), including for an edit that can't change behaviour.
- `docs/quality/README.md` explains every gate.

## Don't edit (a person must change these)

- `.github/hooks/`, `.github/workflows/quality-gates.yml`, `.github/CODEOWNERS`, `tools/quality/`, `benchmarks/`

## Don't run unless asked

- `benchmarks/run.py`. It uses Copilot credits and runs Copilot with every tool permission.

## Definition of done

- The sample's tests pass.
- The sample README, its AGENTS.md, and the root README.md catalog match the change.

## Adding a sample

Copy the structure of an existing sample's AGENTS.md: overview, project map, commands, test layers, gotchas, don't-change list.