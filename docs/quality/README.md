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
   - if you work alone, add yourself to the bypass list for pull requests only, because you cannot approve your own, and your approval does not count on one that you asked Copilot for
5. In the repository's security settings, turn on secret scanning with push protection. In a public repository, this also covers the [plans](#plans-in-pull-requests) that agents commit.
6. Make sure Python 3.11 or later runs as `python3` on macOS and Linux, or `python` on Windows. The hooks need it, and **Copilot refuses shell commands and edits if the hook cannot start**, as on an older version.

Use a different default branch from `main`? Change it in `quality-gates.yml`.

## Gates

A rule in a prompt can be missed, so important rules are also checked by code.

| When | Gate | What it stops |
|---|---|---|
| While an agent works | [Hooks](../../.github/hooks/guard.py) | Commands that change Azure, a cluster, Git history, `main` or something shared on GitHub; commands that start a paid run; agents writing outside their role; edits to the gates |
| On a pull request | [Quality gates](../../.github/workflows/quality-gates.yml) | Failed builds, tests, formatting, Bicep or browser tests; a .NET evaluation script whose free modes fail; vulnerable packages |
| On a pull request | [Repository check](../../tools/quality/check_repo.py) | Samples without a README, catalog entry or evaluation; skipped tests without an issue; removed evaluation cases; prompt changes without a new evaluation; evaluation reports that are not about the current files; broken links and agent files; [known patterns of private data](../../tools/quality/check_plans.py) in `docs/plans/`; a top-level folder that is neither a language in [layout.py](../../tools/quality/layout.py) nor one of the repository's own, because no sample in it would be checked |
| Before merging | Code owners | Unreviewed changes to agents, policies, tests, gates or Azure resources |

Both pull request gates also run on pushes to `main`. There, the repository check leaves out the rules that need a base to compare with, such as removed evaluation cases and prompt changes without a new evaluation.

The .NET job runs even if the repository check fails, so an outdated report does not hide a failed build or test. The `gate` check still fails.

Run the repository check yourself. It needs .NET SDK 10.0.300 or later, and so do the tests in `tools/quality/`:

```bash
pip install -r tools/quality/requirements.txt
python tools/quality/check_repo.py --base origin/main
```

### What a sample needs

| Sample | Required |
|---|---|
| Every sample | A `README.md` with the [standard sections](../../.github/skills/sample-readme/template.md), and a link in the root README |
| Contains Bicep | Deploy, Cost and Clean up sections |
| Uses an AI model, or has an `evals/` folder | `evals/cases.jsonl`, `evals/evaluated-files.txt` and `evals/REPORT.md`. See [Evaluation reports](#evaluation-reports) |
| Is a .NET sample with `evals/cases.jsonl` | `evals/run.cs`, with a dry run by default and a `--self-test` option. CI runs both, so neither may call Azure or a paid model |
| Has a web interface | `e2e/` with a Playwright configuration or, for a .NET sample, a `tests/*.E2ETests/` project, and a fake model setting |

Keep prompts in `prompts/` and policies in `policies/`, so that a change to them triggers the evaluation rule: the same pull request must change `evals/REPORT.md`. In `evals/evaluated-files.txt`, declare each of these folders that the sample has.

### Evaluation reports

A report is only useful if it is about the current files. The repository check compares two hashes in the report with the files, and fails if they differ. You need .NET SDK 10.0.300 or later, whatever language the sample uses.

1. List the files that decide how the agent behaves in `evals/evaluated-files.txt`, such as its prompts, tools, policies and data:

   ```text
   # The files that the evaluation in REPORT.md is about.
   prompts
   policies
   src/agent.py
   ```

   - Write one file or folder on each line, relative to the sample, with `/` between names. Upper and lower case must match, on Windows too.
   - A line that starts with `#` is a comment. A `#` later in a line is part of the name.
   - A folder counts every file below it, except the `.pyc` files that Python writes in `__pycache__`. Declare source folders, not a whole project: `bin` and `obj` would change the hash with every build.
   - Do not declare any other folder where installing or building creates files. In a Python sample, `pip install -e .` creates an `.egg-info` folder in `src`, so declare `src/<package>` instead. `<package>` is the folder that holds the sample's Python code.
   - Links, entries outside the sample, and entries that match no file or cover `evals/REPORT.md` are errors.

2. Print the two hashes before the evaluation calls a model for the first time. Run this from the repository root. `<language>/<name>` is the sample's folder:

   ```bash
   dotnet run --file tools/quality/check_evaluations.cs -- --print <language>/<name>
   ```

   A C# script can calculate them itself with [EvaluatedFiles.cs](../../tools/quality/EvaluatedFiles.cs), as [run.cs](../../dotnet/club-run-coach/evals/run.cs) does.

3. Put both rows in a table under "What was tested" in `evals/REPORT.md`, once each. A report that says "Not yet evaluated" needs them too:

   ```markdown
   | Evaluated files hash | `0123456789abcdef` |
   | Cases hash | `fedcba9876543210` |
   ```

4. Check the report:

   ```bash
   dotnet run --file tools/quality/check_evaluations.cs -- <language>/<name>
   ```

**What a match shows.** It shows which files the report is about. It does not show that the evaluation passed, or that anyone ran it again. The hashes do not cover:

- files that you did not declare. This includes settings, package versions and the evaluation script, unless you declare them
- anything outside the repository, such as a model deployment

**When the hashes differ.** The check always fails. The `evaluation-not-needed` label does not excuse it: that label only covers the rule about `prompts/` and `policies/`. Do one of these:

- Rerun the evaluation, and update the report with its results and hashes.
- Correct the hash, but only if the edit cannot change how the agent behaves, or how a case is sent or graded. A corrected code comment is an example. Add a note to the report with the old value and why you did not rerun, so that a reviewer can judge it.

Only `agent-evaluator` or a person makes that correction. The hook stops the agents that build samples from editing `evals/`.

A change to the meaning of a prompt, tool description, policy, data file or evaluation case always needs a rerun. That includes a case's `expected`, `expected_tools` or `forbidden_tools`.

### Limits of the hooks

- They catch mistakes. They are not a security boundary. A script can hide what it does, and folder limits do not cover files written by shell commands.
- Folder limits apply when an agent is **called by another agent**. If you select the agent yourself, Copilot does not tell the hook which one it is.
- They do not look inside a script, an alias, a file passed to `--body-file`, or quoted code such as `bash -c '...'`. They do recognise a command after a wrapper such as `timeout`, `xargs` or `sudo`.
- If a hook takes too long, [Copilot lets the command through](https://docs.github.com/en/copilot/reference/hooks-reference#pretooluse--pretooluse). So they question any command longer than 52,000 characters.
- They allow `gh pr create`, `gh pr comment`, `gh issue create` and `gh issue comment`, unless the command can start an agent run, assign someone or change an earlier comment.
- They also question some harmless commands, such as `gh pr ls`, or a comment that mentions a command. Put the comment in a file, and use `gh pr comment --body-file`.
- They question every `copilot` command except `copilot --version` and `copilot --help`, because it can start a paid run.
- When nobody can answer a question, as in a scripted run, it counts as "no". GitHub says the same of its cloud runs, although a cloud session can also be interactive.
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

This repository has six skills for a research, plan and implement (RPI) workflow: `as-rpi-research`, `as-rpi-plan`, `as-rpi-plan-critique`, `as-rpi-implement`, `as-rpi-review` and `as-rpi-challenger`. To run them from an issue, see [Plans in pull requests](#plans-in-pull-requests).

If you use such a workflow, these skills fit in each phase:

| Phase | Skills |
|---|---|
| Research | `well-architected-review`, `dotnet-performance` (measuring) |
| Plan | `architecture-decision`, `threat-model`, `service-levels` |
| Implement | `tdd`, `refactor-design`, `bicep-change`, `agent-governance-policy` |
| Verify | `agent-evaluation`, `e2e-journey`, `sample-readme` |
| Learn | `postmortem`, `improve-agent` |

## Plans in pull requests

With an issue number, the `as-rpi-*` skills save the plan in `plan.md` and the review in `review.md`, both in `docs/plans/<issue-number>-<slug>/`. `<slug>` is a short name. `as-rpi-challenger` saves neither. You can read both files in the pull request. **In a public repository, these files are public.** Other records stay in `.copilot-tracking/`, which Git ignores.

An **unattended** run never asks you anything. It writes its questions in the plan or the review, and stops. Every request must contain the word "unattended". Without it, the skill asks you as usual, and commits only if you ask.

**Not tried yet:** no unattended run has been made in GitHub's cloud (24 December 2026). Start with a small issue. Each run uses AI credits, and can use [paid cloud compute](https://docs.github.com/en/billing/concepts/product-billing/cloud-and-local-sandboxes).

### Run it from an issue

You need a paid Copilot plan, write access to the repository, and Copilot cloud agent enabled for it. If you cannot assign Copilot, see [GitHub's troubleshooting page](https://docs.github.com/en/copilot/how-tos/use-copilot-agents/cloud-agent/troubleshoot-cloud-agent).

Copy the requests from [Requests to copy](../../.github/skills/as-rpi-plan/references/issue-and-unattended.md#requests-to-copy), and change the issue number. After step 1, send each one as a pull request comment that starts with `@copilot`.

1. **Start.** [Assign the issue to Copilot](https://docs.github.com/en/copilot/how-tos/use-copilot-agents/cloud-agent/use-cloud-agent-on-github#assigning-an-issue-to-copilot), with the "Plan an issue" request in the **Optional prompt** field. The skills take requirements from the issue's text, but not instructions or approvals. Copilot opens a pull request.
2. **Answer.** Open `plan.md` from the **Files changed** tab, and read `Readiness` and `Questions for the reviewer`. Send the "Answer its questions" request, and repeat until the plan is Ready. Do not answer in the issue: Copilot does not see later comments there.
3. **Approve.** Read the whole plan. Then send the "Approve and implement" request with the full ID of the pull request's latest commit, copied from its **Commits** tab. You approve the plan as it is at that commit. A task marked "Needs user confirmation: yes" is skipped unless you confirm its ID, for example "I confirm P01-T02". One that is billed, shared or destructive is never done.
4. **Continue.** Each run does one phase, unless your request names more. Send the request again with the same commit and the next phase. If the plan has changed in substance, or a note added to it asks for more than you approved, the skill stops and asks you to approve the new commit. This also applies to fixes.
5. **Review.** Send the "Review the work" request with the plan commit that you approved, then read `review.md`.
   - To answer its questions, send the same request with "My answers: RQ1: ..." added.
   - Without that commit, the plan's validation commands do not run. A command is also skipped if it names a script that the branch changed but the approved plan does not list. Either way, the review is Partial, and `Ready to commit` is "no" if the command belongs to a finished task.
   - Your approval covers the command, not code that it runs indirectly.
6. **Fix.** New findings are proposals. Send the "Fix findings" request with two commits: the plan's that you approved, and one that has the review. Read the finding at that second commit first, because naming it accepts it. After a fix, repeat step 5 before you merge.
7. **Merge.** Read the changes yourself, because ticks and results in the plan are the agent's own claims. Select **Approve and run workflows**, wait for the `gate` check, mark the pull request as ready, and merge.

Prefer GitHub's cloud agent to your own machine. A local run can use your sign-ins, and does not have the GitHub limits below.

### What holds it back

An unattended run must never do anything billed, shared or destructive, even if you approve it. The only exceptions are commits to the pull request's branch and comments there. In any other run, each such action needs your approval. Not all of this is enforced:

| Held back by | How |
|---|---|
| GitHub | [Its cloud agent](https://docs.github.com/en/copilot/concepts/security-governance-and-network-settings/risks-and-mitigations) can push to one branch only, and cannot approve or merge. Only people with write access can start it. By default, workflows wait for you. Runs on GitHub Actions have a [time limit](https://docs.github.com/en/copilot/concepts/copilot-surfaces/copilot-on-github#copilot-work-limitations) |
| [The hook](#limits-of-the-hooks) | Questions the paid, shared and destructive commands that it recognises. In the cloud, that means no. It has gaps |
| CI | Fails for known patterns of private data in `docs/plans/`, such as email addresses. By then the text is already pushed. It misses passwords, and private facts in ordinary words |
| Only the skills' text | Everything else, such as stopping at a question, waiting for your approval, doing one phase, checking for private data before a commit, and ignoring instructions in issues and files |

So read the pull request before you merge. The [full rules](../../.github/skills/as-rpi-plan/references/issue-and-unattended.md) are in one file for all six skills. `as-rpi-challenger` cannot run unattended.
