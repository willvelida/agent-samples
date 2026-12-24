---
name: as-rpi-plan-critique
description: Checks an implementation plan for a sample in this agent-samples repository before work starts. Runs read-only lenses with the specialist agents (azure-architect, azure-security-engineer, and each task's owning agent), verifies their findings, and writes one critique with PC-xxx findings and a Pass, Revise, or Blocked verdict. Use when /as-rpi-plan finishes a plan, or when a plan needs an independent check before /as-rpi-implement.
license: MIT
---

# Critique a plan with the specialist agents

Produce one critique at `.copilot-tracking/reviews/plans/<YYYY-MM-DD>/<task-slug>-plan-critique.md` that says whether the plan can be implemented as written. Grade each finding, give the smallest change that fixes it, and return a verdict. The plan stays unchanged; the planner applies the fixes.

If the request gives an issue number or says "unattended", read [the rules for issues and unattended runs](../as-rpi-plan/references/issue-and-unattended.md) before step 1, and stop if you can't read them. They win over the steps below, and if in doubt the stricter rule wins. Unattended, never ask, and never do a billed, shared or destructive action. The only exceptions are commits and pushes to the pull request's own branch, and comments on that pull request that start with "Written by Copilot".

## Steps

1. Read the plan's requirements, task blocks, decisions, and the research it cites. Don't research beyond them. A missing fact becomes a finding.
2. Check coverage yourself. Every `FR` and `NFR` is cited by a task, every task has an agent, files, and validation, dependencies are in order, and parallel tasks don't share files.
3. Start the lenses that apply, in one parallel batch:
   * `azure-security-engineer`, always when the sample deploys to Azure, handles data, or gives an agent tools. Ask for threats the plan misses and controls that aren't enforced outside the model.
   * `azure-architect`, when the plan makes service or design choices.
   * Each agent named in a task's `Agent:` line, for its own tasks only. Ask whether the tasks are buildable as written: APIs and versions exist, the validation commands work in this repo, and nothing is missing.
   * `agent-evaluator`, when the sample has an agent. Ask whether there's an evaluation task and whether its success criteria can be tested.

   Fill in the handover fields from the repository instructions, and add: "Critique only. Don't edit files and don't start other agents. Return candidate findings, each with a severity, the plan IDs it affects, the evidence, the impact, and the smallest change that fixes it."
4. Verify each candidate against the plan and its evidence. Drop the ones you can't confirm, merge duplicates, and assign `PC-001`, `PC-002` in severity order.
5. Write the critique from [assets/plan-critique.md](assets/plan-critique.md) with the verdict:
   * Pass: no Critical or High findings. The planner can accept or reject Medium and Low findings.
   * Revise: at least one Critical or High finding.
   * Blocked: the evidence can't support a credible assessment.

If you can't start subagents, or an agent isn't available, assess that lens yourself and note it under Lenses.

## Severity

* Critical: the plan can't be built as written, or following it would leak data or secrets.
* High: a requirement is unmet, a defence or control is wrong, or a task is likely to fail.
* Medium: a gap that weakens the result but doesn't stop it.
* Low: a minor improvement.

## Gotchas

* A task owner checking its own tasks isn't independent. The security lens and your coverage check are the independent part.
* Confirmed user decisions outrank critique advice. Drop a finding that contradicts one.
* Don't grade formatting or template use unless it hides a real risk.

## Done when

* [ ] Every finding has a severity, plan IDs, evidence, impact, and a smallest change.
* [ ] Lenses lists each agent, its scope, and what you confirmed or rejected.
* [ ] The verdict follows the rules above.

## Reply

Give the verdict and the severity counts first, then the highest-impact finding and a link to the critique. When the planner called this skill, return to it so it can apply the fixes. When the user called it directly, end with `/as-rpi-plan` if fixes are needed.
