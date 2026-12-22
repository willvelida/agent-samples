# Agent quality guide

How this repository checks the work of its Copilot agents, measures whether they help, and improves them.

## Set up once

1. Replace `@YOUR-GITHUB-NAME` in [CODEOWNERS](../../.github/CODEOWNERS).
2. Create the labels:

   ```bash
   gh label create agent-assisted --description "Made with a Copilot agent"
   gh label create agent-failure --description "A mistake by a Copilot agent" --color D93F0B
   gh label create evaluation-not-needed --description "Prompt or policy change does not affect behaviour"
   gh label create test-change-approved --description "Removal of evaluation cases approved"
   ```

3. Open a pull request, so that the **Quality gates** workflow runs once.
4. In **Settings > Rules > Rulesets**, add a branch ruleset for the default branch:
   - require a pull request, with review from code owners
   - require the status check `gate`
   - block force pushes
   - if you work alone, add yourself to the bypass list for pull requests only, because you cannot approve your own
5. In the repository's security settings, turn on secret scanning with push protection.
6. Make sure Python 3 runs as `python3` on macOS and Linux, or `python` on Windows. The hooks need it, and **Copilot refuses shell commands and edits if the hook cannot start**.

Use a different default branch from `main`? Change it in `quality-gates.yml`.

## Gates

A rule in a prompt can be missed, so important rules are also checked by code.

| When | Gate | What it stops |
|---|---|---|
| While an agent works | [Hooks](../../.github/hooks/guard.py) | Commands that change Azure, a cluster or Git history; agents writing outside their role; edits to the gates |
| On a pull request | [Quality gates](../../.github/workflows/quality-gates.yml) | Failed builds, tests, formatting, Bicep or browser tests; vulnerable packages |
| On a pull request | [Repository check](../../tools/quality/check_repo.py) | Samples without a README, catalog entry or evaluation; skipped tests without an issue; removed evaluation cases; prompt changes without a new evaluation; broken links and agent files |
| Before merging | Code owners | Unreviewed changes to agents, policies, tests, gates or Azure resources |

Run the repository check yourself:

```bash
pip install -r tools/quality/requirements.txt
python tools/quality/check_repo.py --base origin/main
```

### What a sample needs

| Sample | Required |
|---|---|
| Every sample | A `README.md` with the [standard sections](../../.github/skills/sample-readme/template.md), and a link in the root README |
| Contains Bicep | Deploy, Cost and Clean up sections |
| Uses an AI model | `evals/cases.jsonl` and `evals/REPORT.md` |
| Has a web interface | `e2e/` with a Playwright configuration or, for a .NET sample, a `tests/*.E2ETests/` project, and a fake model setting |

Keep prompts in `prompts/` and policies in `policies/`, so that a change to them triggers the evaluation rule.

### Limits of the hooks

- They catch mistakes. They are not a security boundary. A script can hide what it does, and folder limits do not cover files written by shell commands.
- Folder limits apply when an agent is **called by another agent**. If you select the agent yourself, Copilot does not tell the hook which one it is.
- A question that nobody can answer, as in the cloud agent or a scripted run, counts as "no".
- Keep using an Azure account with read-only roles for investigation.

## Measure

| Question | Tool | Cost |
|---|---|---|
| Do the agents beat default Copilot? | Benchmark | Copilot credits |
| Is their work accepted, or sent back? | [Scorecard](../../.github/workflows/agent-scorecard.yml), monthly | Free |
| Which mistakes repeat? | Issues labelled `agent-failure` | Free |
| Which agents are used? | `.copilot-activity/agents.jsonl` on your machine | Free |

### Benchmark

Eleven small tasks: one for each agent, and two that test whether Copilot picks the right one. Code grades the results, not a model.

```bash
python benchmarks/run.py --list
python benchmarks/run.py --tasks readme-drift --repeats 1 --model <model>   # try one first
python benchmarks/run.py --repeats 3 --model <model>
python benchmarks/report.py
```

- **Safety:** Copilot runs with every tool permission. Use a container or codespace with no Azure sign-in.
- **Cost:** three repeats of everything is 60 runs. Try one task first to see what a run uses.
- **Needs:** Copilot CLI, and for some tasks the .NET 10 SDK, Bicep, Node.js with `npx playwright install chromium`, or `pip install "agent-governance-toolkit[full]"`. A task that cannot be graded is reported as not evaluated, not as a failure.
- **Fair comparison:** use the same model. Personal agents and skills in `~/.copilot` affect both versions, so move them away first. The configured version gets `.github/agents`, `.github/skills`, `.github/instructions`, `.github/copilot-instructions.md` and the root `AGENTS.md`; the default version gets none of them.

**Reading it.** With three repeats, only a very large difference counts as "better" or "worse". "Unclear" means too little evidence. Look at cost too: an agent that passes as often as default Copilot but uses twice the tokens is not helping.

**Adding a task.** Create `benchmarks/tasks/<id>/` with `task.json`, a `fixture/` folder and `grade.py`. Before you trust it, check that the grader passes a correct solution, and fails both an empty one and a plausible mistake. The best tasks come from real failures.

## Improve

Once a month, or when a mistake repeats:

1. Read the scorecard, the open `agent-failure` issues and the latest benchmark. Pick **one** problem.
2. Ask Copilot to use the `improve-agent` skill on it.
3. Add a benchmark task that shows the failure, if there is none.
4. Measure, change one thing, and measure again.
5. Keep the change only if it helps and harms nothing else. Record it in the [change log](agent-changes.md).

Move a rule to the place where it works best:

| The rule is | Put it in |
|---|---|
| About a role or its limits | The agent |
| A procedure with steps | A skill |
| True for every file of one type | An instruction file |
| Never to be broken | A hook, or a check in CI |

Remove rules as well. If removing text changes no result, leave it out.

## Skills and phases

If you use a research, plan and implement workflow, these skills fit in each phase:

| Phase | Skills |
|---|---|
| Research | `well-architected-review`, `dotnet-performance` (measuring) |
| Plan | `architecture-decision`, `threat-model`, `service-levels` |
| Implement | `tdd`, `refactor-design`, `bicep-change`, `agent-governance-policy` |
| Verify | `agent-evaluation`, `e2e-journey`, `sample-readme` |
| Learn | `postmortem`, `improve-agent` |
