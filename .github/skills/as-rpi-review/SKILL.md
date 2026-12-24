---
name: as-rpi-review
description: Reviews finished work on a sample in this agent-samples repository against its plan. Runs the plan's validation, sends read-only review lanes to the specialist agents that match what changed (azure-security-engineer always, plus csharp-expert, azure-devops-engineer, ml-engineer, agent-evaluator, docs-maintainer as needed), verifies every finding, and writes one review with RV-xxx findings, routes, and a ready-to-commit verdict. Use after /as-rpi-implement, or before committing a sample change.
license: MIT
---

# Review with the specialist agents

Produce one review at `.copilot-tracking/reviews/logs/<YYYY-MM-DD>/<task-slug>-review.md` that says whether the work meets its plan, the repository conventions, and its security boundaries, and whether it's ready to commit. Each finding has a severity, evidence, the smallest fix, and a route. The user decides the routes. Review changes no source files.

If the request gives an issue number or says "unattended", read [the rules for issues and unattended runs](../as-rpi-plan/references/issue-and-unattended.md) before step 1, and stop if you can't read them. They win over the steps below, and if in doubt the stricter rule wins. Unattended, never ask, and never do a billed, shared or destructive action. The only exceptions are commits and pushes to the pull request's own branch, and comments on that pull request that start with "Written by Copilot".

## Steps

1. Load the plan, its critique, the changes record, and the research. When tasks in scope are still unticked, review what's done and mark the review Partial.
2. Run the plan's validation commands yourself, such as build, tests, and `az bicep build`, and record the results. Don't run billed or shared actions, such as deployments or live model runs, unless the user agrees.
3. Use `git status` and `git diff` to see what changed, and save both outputs to a temporary file outside the repo so you can compare them after the lanes return. Then start the lanes that match, in one parallel batch:

   | What changed                                    | Lane                                  |
   |-------------------------------------------------|---------------------------------------|
   | Anything                                        | `azure-security-engineer`             |
   | `.cs`, `.csproj`, `.razor`, tests               | `csharp-expert`                       |
   | `.bicep`, `.bicepparam`, pipelines              | `azure-devops-engineer`               |
   | Agent, tool, prompt, or model code              | `ml-engineer` and `agent-evaluator`   |
   | Sample README or root catalog                   | `docs-maintainer`                     |
   | A sample that targets production                | `azure-sre`                           |

   Fill in the handover fields from the repository instructions, and add: "Review only. Don't edit files and don't start other agents. Return candidate findings, each with a severity, file and symbol, expected and observed behaviour, evidence, and the smallest fix. For each requirement you found met, give the file and symbol where it's met." When a lane needs a source outside the repo, such as a brand kit or an outline, name it and say it's read-only.
4. While the lanes run, compare the plan yourself. Check each `FR`, `NFR`, and task requirement against the code, check the changes record's claims against the code, and check that the critique's dispositions were applied.
5. Verify every lane candidate at its cited location before you record it. Drop what you can't confirm and merge duplicates. A requirement counts as met only when you've seen where it's met. Run `git status` and `git diff` again and compare them with the saved outputs. If a lane changed anything, stop, tell the user what changed, and don't treat the review as read-only.
6. Write the review from [assets/review.md](assets/review.md). Order the findings `RV-001`, `RV-002` by severity, and give each a route:
   * `/as-rpi-implement` for a defect that fits the plan.
   * `/as-rpi-plan` for a gap that needs a decision or a plan change.
   * `/as-rpi-research` for missing evidence.
   * Follow-up for work outside the plan's scope.
7. Ask the user about every finding in one form, with one field per finding. Default each field to the suggested route, and offer accept, defer, or reject. Record the answers in Decisions.
8. Set the outcome (Conformant, Defects found, or Not accepted) separately from the execution status (Complete, Partial, or Blocked), and say whether the work is ready to commit. A required check that didn't run makes the review Partial and is never reported as passed. Name it, and say whether the work is ready to commit without it.

If you can't start subagents, or an agent isn't available, review that lane yourself and note it under Lanes.

## Severity

* Critical: data or secrets leave their boundary, the build or tests fail, or a defence doesn't work.
* High: a requirement is unmet, or a security control is wrong.
* Medium: a gap in fidelity, required documentation, or an accessibility checklist.
* Low: a minor defect or inconsistency.

## Gotchas

* Nobody reviews only their own work. Lanes for an agent that built files in this task never stand alone: the security lane always runs, and `agent-evaluator` covers agent code.
* Changes records can be wrong. In this repo a recorded "visible focus" pass couldn't happen because `clip-path` hid the element, and a test said to prove comma-list matching passed a single value. When a claim matters and a probe is cheap, run it in a temporary folder outside the repo.
* Specialists have edit tools. The report-only brief and the `git status` check after lanes return are what keep review read-only.
* Run `dotnet test` from the sample folder that holds `global.json`.
* Known deviations the plan or changes record already accepted aren't new findings. Confirm they're documented.

## Done when

* [ ] Validation results are recorded, including skipped checks and why.
* [ ] Every finding has a severity, evidence, the smallest fix, a route, and the user's decision.
* [ ] Coverage lists each requirement with the location where it's met, or a finding.
* [ ] No source file changed during the review.

## Reply

Lead with whether the work is ready to commit and why. Then give a findings table (ID, severity, file and plan ID, issue, smallest fix, route), the validation results, the decisions, and a link to the review. End with the next command, usually `/as-rpi-implement` for accepted defects.
