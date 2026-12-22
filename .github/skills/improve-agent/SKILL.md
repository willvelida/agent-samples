---
name: improve-agent
description: Improves a Copilot custom agent, skill or instruction file in this repository using evidence - recorded failures, a benchmark before and after, and one change at a time. Use when an agent keeps making the same mistake, is chosen wrongly, or costs too much, and for the monthly agent review.
---

# Improve an agent

Change agent files because of evidence, not taste.

## 1. Collect evidence

- Open issues labelled `agent-failure`
- `python benchmarks/report.py` for pass rates against default Copilot
- `python tools/quality/pr_metrics.py` for rework on agent pull requests

Look for the same failure at least twice. A single one may be chance.

## 2. Find the cause

| What happened | Likely cause | Change |
|---|---|---|
| Wrong agent chosen | Descriptions overlap | The `description` of both agents |
| Right agent, missed a rule | Rule is buried, vague or contradicted | Move, sharpen or remove text |
| Steps skipped | A procedure is described as advice | Move it into a skill |
| Called agent lacked context | Weak handover | The handover text |
| Rule ignored now and then | A prompt cannot guarantee it | A hook or a CI check |
| Wrong or old facts | Out of date content | Correct it, and link to the source |

## 3. Make it measurable

If no benchmark task shows the failure, add one in `benchmarks/tasks/`. Run it and confirm that it **fails now**. Never copy the task's answer into the agent file.

## 4. Measure, change, measure

```bash
python benchmarks/run.py --tasks <ids> --variants configured --repeats 5 --label before
# make ONE change
python benchmarks/run.py --tasks <ids> --variants configured --repeats 5 --label after
python benchmarks/report.py --compare before after
```

These runs use Copilot credits, so state the estimate and get approval first. Use the same model for both. Include the agent's other tasks, to catch a change that helps one and harms another.

## 5. Decide

- **Better, and nothing worse:** keep it.
- **No clear difference:** prefer the shorter file. Do not keep text that shows no effect.
- **Worse:** revert.

Shorter is a good result. If an agent does not beat default Copilot over several tasks, propose removing it.

## 6. Record

Add a row to `docs/quality/agent-changes.md`, and close the issues it fixes. The pull request needs the user's review.
