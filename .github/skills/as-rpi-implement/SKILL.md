---
name: as-rpi-implement
description: Implements a plan for a sample in this agent-samples repository by handing each task to the specialist agent its Agent line names (csharp-expert, ml-engineer, azure-devops-engineer, docs-maintainer, agent-evaluator), running independent tasks in parallel, verifying every result with a diff and the task's validation commands, and keeping a changes record. Use when a plan from /as-rpi-plan is ready, or to fix accepted findings from /as-rpi-review.
license: MIT
---

# Implement with the specialist agents

Complete the plan's tasks in the declared scope (the whole plan, one `Pxx` phase, or one `Pxx-Txx` task). Hand each task to its agent, check every result yourself, tick the plan, and keep a changes record at `.copilot-tracking/changes/<YYYY-MM-DD>/<task-slug>-changes.md`. A task is done only when you have verified it, not when its agent says so.

If the request gives an issue number or says "unattended", read [the rules for issues and unattended runs](../as-rpi-plan/references/issue-and-unattended.md) before step 1, and stop if you can't read them. They win over the steps below, and if in doubt the stricter rule wins. Unattended, never ask, and never do a billed, shared or destructive action. The only exceptions are commits and pushes to the pull request's own branch, and comments on that pull request that start with "Written by Copilot".

## Steps

1. Load the plan and the declared scope. When the plan is Not ready, or has unresolved Critical or High critique findings, name them and ask the user before starting the affected tasks.
2. Create or continue the changes record from [assets/changes.md](assets/changes.md).
3. Pick the tasks in scope whose dependencies are done. Run tasks in one parallel batch only when their `Files:` lists don't overlap. Otherwise run them in plan order.
4. Hand each task to the agent in its `Agent:` line. Build the handover from the task block, using the fields in the repository instructions:
   * Goal and Done when: the task's goal, requirements, and validation commands.
   * Context: the task's `Details:`, the files to read, and results and `Guidance:` notes from earlier tasks.
   * Decisions: the plan decisions that bind the task.
   * Constraints: "Edit only these files: …", "Don't start other agents", "Don't commit, push, deploy, or run billed actions; ask me instead", plus the repository conventions the task needs. Subagents don't receive custom instructions, so include the conventions in the handover.
   * Open questions: anything the plan leaves to the agent's judgement, or "none".
   * Return: files changed, the behaviour that changed, commands run with their results, anything not done, and anything a later task should know.
5. Verify each result before ticking it:
   * Check that only the task's files changed, using `git status` and `git diff`. `git diff` doesn't show new files, so read every untracked file the task created.
   * Run the task's validation commands yourself.
   * Read the diff against the task's requirements.

   When verification passes, tick `[x]` on the task and add a changes entry: the behaviour that changed, the files, and the validation results. When it fails, send the failure back to the same agent once. If it fails again, stop that task and ask the user, as the repository instructions require after two rounds.
6. Handle discoveries:
   * When a later task needs something this task created, such as a class, contract, or path, add a `Guidance:` line to that later task.
   * When the work changes requirements, scope, or architecture, pause the dependent tasks, ask the user, and record the decision in the plan.
   * Put unrelated work in Follow-up items.
7. Before any billed, shared, or destructive action, such as `az deployment`, deleting resources, a live model run, or a push, ask the user.
8. When the scope is finished, bring the plan markers, changes record, remaining work, and follow-ups up to date.

If you can't start subagents, or an agent isn't available, do the task yourself and mark the changes entry "done by the coordinating agent".

## Fixing review findings

To fix accepted `RV-xxx` findings from `/as-rpi-review`, treat each finding as a task. Send it to the agent that owns the file, and use the finding's resolution condition as Done when. Record the fixes in the same changes record under the finding IDs. A fix doesn't trigger a new review unless the user asks for one.

## Gotchas

* Agents report success optimistically. Write the changes record from what you verified. A recorded "pass" that the code can't produce is a defect that review will find.
* Two agents editing the same file in parallel overwrite each other's work.
* For .NET samples, run `dotnet test` from the sample folder that holds `global.json`, which selects Microsoft Testing Platform. Builds need `EnableSourceControlManagerQueries=false` in the sample's `Directory.Build.props`, because the repo uses SHA-256 git objects.
* Keep `.copilot-tracking/` paths out of code, comments, and READMEs.

## Done when

* [ ] Every task in scope is ticked only after its diff and validation were checked.
* [ ] Every ticked task has a changes entry with its validation results.
* [ ] No file outside a task's list changed without a recorded reason.
* [ ] Remaining work, blockers, and follow-ups are current.

## Reply

Lead with what now works and what doesn't yet. Then give the tasks completed and remaining, the validation results, any blockers with what clears them, and links to the plan and the changes record. End with `/as-rpi-review` when the scope is complete.
