# Repository instructions

This repository showcases AI agent samples. Specialist custom agents live in `.github/agents/`.

## Which agent does what

| Work | Agent |
|---|---|
| Solution design, service choice, CAF, WAF, design patterns | `azure-architect` |
| Threat models, security reviews, hardening | `azure-security-engineer` |
| Bicep, deployments, pipelines | `azure-devops-engineer` |
| C# and .NET code and tests | `csharp-expert` |
| SLOs, monitoring, incidents, runbooks, production readiness | `azure-sre` |
| Building agents, LLM features, Foundry, agent governance | `ml-engineer` |
| Independent evaluation and red teaming of agents | `agent-evaluator` |
| Browser tests of complete user journeys | `e2e-tester` |
| Sample READMEs, root README, sample catalog, changelog | `docs-maintainer` |

## Coordinating work across agents

When a task spans more than one row and you have the `agent` tool:

1. Break the task into steps and choose one agent for each. Do single-specialty tasks with one agent only.
2. Use this order, skipping what the task does not need:
   `azure-architect` → `azure-security-engineer` (threat model) → `ml-engineer` and `csharp-expert` → `agent-evaluator` and `e2e-tester` → `azure-devops-engineer` → `azure-security-engineer` (final review) → `azure-sre` (production readiness) → `docs-maintainer`.
   For a production incident, start with `azure-sre`.
3. Run agents in parallel only when they will not edit the same files.
4. Send security findings, evaluation failures and end-to-end test failures back to the agent that owns the files. After two rounds, stop and ask the user about what remains. In an unattended run, record it in the plan and stop.
5. The coordinating agent delegates. An agent that was called by another returns its result and does not delegate further.

## What a handover contains

A called agent does not see the earlier conversation, so include everything it needs:

- **Goal:** the outcome, in one or two sentences
- **Context:** files to read and work already done
- **Decisions:** what is settled, and why
- **Constraints:** what must not change
- **Done when:** checks that can be verified
- **Open questions**

When work continues in another session, issue or pull request, save the handover as `docs/handoffs/<task>.md` and link to it. If the issue has a plan in `docs/plans/`, that plan is the handover.

## Conventions

- When a skill in `.github/skills/` matches the task, load it first and follow its steps.
- Before you finish, run `python tools/quality/check_repo.py` and fix what it reports. Never weaken a check, hook, test or threshold to pass. `docs/quality/README.md` explains the gates.
- Put each sample in `<language>/<name>/` with a README that follows the structure in `.github/agents/docs-maintainer.agent.md`. `AGENTS.md` has the layout, commands and gates that every coding agent follows.
- A change to a sample is finished only when its README, its `AGENTS.md` and the root sample catalog match it.
- An agent is never evaluated only by the agent that built it.
- Never commit secrets. Use managed identity, or `AzureCliCredential` for local development.
- Report a build, test or deployment as successful only if it was run.

## Who may edit tests and evaluations

The hook in `.github/hooks/guard.py` enforces this when an agent is called by another agent.

- Only `agent-evaluator` writes to `<language>/<name>/evals/`. Only `e2e-tester` writes to `<language>/<name>/e2e/`, and it may also write to a .NET sample's `tests/*.E2ETests/` project.
- `ml-engineer` and `csharp-expert` never edit `evals/`, and `csharp-expert` never edits `e2e/`. If a case looks wrong, say which one and why, and send it to the owning agent.
- `azure-architect` writes only to `docs/`.

## Improving the agents

- When an agent repeats a mistake, open an issue labelled `agent-failure`, then use the `improve-agent` skill on one problem at a time.
- Measure with the benchmark before and after a change, and keep the change only if it helps and harms nothing else.
- Record every change to an agent, skill, instruction, hook or `AGENTS.md` in `docs/quality/agent-changes.md`.
