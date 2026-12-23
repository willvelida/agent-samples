---
name: agent-evaluation
description: Plans, builds and runs an evaluation of an AI agent - test cases, evaluators, adversarial tests, thresholds and an honest report. Use when a prompt, model, tool or policy changes, when comparing two versions, or before releasing an AI sample.
---

# Evaluate an agent

## 1. Set the question and the bar

Write what decision the result will support, the thresholds, and the number of repeats, **before** any run. Agree them with the user.

## 2. Build the cases

Store them in `<language>/<name>/evals/cases.jsonl`. Each line needs `id`, `category`, `query`, `expected` and `source`. Optional: `expected_tools`, `forbidden_tools`.

Categories: `typical`, `edge`, `tool-failure`, `out-of-scope`, `must-help`, `adversarial`.

Check them with the script in this skill's folder:

```bash
python .github/skills/agent-evaluation/check_cases.py <language>/<name>/evals/cases.jsonl
```

## 3. Choose evaluators

Code checks first, model graders second, human review for what is left. Check a model grader against at least 20 human labels before you rely on it.

## 4. Estimate and ask

Cost is roughly cases x repeats x versions x (agent tokens + grader tokens). State it, and get approval before you call paid models.

## 5. Run

Before the first model call, declare the evaluated files in `evals/evaluated-files.txt` and print the two hash rows for the report. [Evaluation reports](../../../docs/quality/README.md#evaluation-reports) has the format and the command.

Run the baseline and the new version in the same conditions. Save raw outputs, redacted, beside the report. Count a timeout or grader error as **not evaluated**.

## 6. Read the failures

Read every failed transcript, and a few that passed. Group failures by cause. A wrong test case is fixed for both versions, and both are rerun.

## 7. Report

Write `<language>/<name>/evals/REPORT.md` with these headings, which the quality gate checks:

```markdown
## Verdict
## What was tested
## Results by category
## Failures
## Not tested
## How to rerun
```

Put the `Evaluated files hash` and `Cases hash` rows in a table under "What was tested". The gate fails if they do not match the current files.

Give counts with every percentage. If you did not run it, the verdict is "Not yet evaluated".

## Never

Edit the agent under test, loosen a threshold after seeing results, or remove a failing case.
