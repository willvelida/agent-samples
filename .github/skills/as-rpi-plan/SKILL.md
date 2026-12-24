---
name: as-rpi-plan
description: Writes an implementation plan for a sample in this agent-samples repository in which every task names the specialist agent that will build it (csharp-expert, ml-engineer, azure-devops-engineer, docs-maintainer, agent-evaluator), after consulting azure-architect and azure-security-engineer on the design. Runs /as-rpi-plan-critique before marking the plan ready. Use after /as-rpi-research, or when a sample change needs a plan before /as-rpi-implement.
license: MIT
---

# Plan with the specialist agents

Produce one implementation-ready plan at `.copilot-tracking/plans/<YYYY-MM-DD>/<task-slug>-plan.md`. Every task names one agent, lists the files it may change, and says how to prove it's done, so `/as-rpi-implement` can hand each task over without guessing. You write the plan; the specialists advise.

If the request gives an issue number or says "unattended", read [the rules for issues and unattended runs](references/issue-and-unattended.md) before step 1, and stop if you can't read them. They win over the steps below, and if in doubt the stricter rule wins. Unattended, never ask, and never do a billed, shared or destructive action. The only exceptions are commits and pushes to the pull request's own branch, and comments on that pull request that start with "Written by Copilot".

## Steps

1. Gather inputs: the research record when one exists, the user's direction, and any outline or issue. Reuse the research rather than repeating it. When a decision-critical fact is missing, check it directly if it's small, or recommend `/as-rpi-research`.
2. Write the requirements as checkable `FR-nnn` and `NFR-nnn` items. Add the repository conventions that apply: the sample README and the root catalog match the change, no secrets are committed, Azure access uses managed identity or `AzureCliCredential`, and an agent is evaluated by an agent that didn't build it.
3. Consult the specialists whose area the plan touches, with read-only handovers. Fill in the handover fields from the repository instructions and add "Advise only. Don't edit files and don't start other agents. Return recommendations with reasons, and any requirement you would add." Follow the repository's agent order:
   1. `azure-architect` for service choices and design, unless the research already settled them. Run `ml-engineer` in the same batch when the sample has an agent, tools, or prompts.
   2. `azure-security-engineer` for a threat model of the resulting design, so it can see the architect's choices. Turn each required control into an `NFR` or a task.
   3. `azure-sre` only when the sample targets production.

   Verify each recommendation you adopt, and record adopted and rejected advice in Specialist input.
4. Write phases `Pxx` and tasks `Pxx-Txx` from [assets/plan.md](assets/plan.md). Each task has one `Agent:`. Split a task that spans two agents' areas, such as C# and Bicep. Order tasks the way the repository instructions order agents, and end with:
   * an `agent-evaluator` task when the sample has an agent, prompt, or tool;
   * a `docs-maintainer` task for the sample README and the root catalog.
5. Mark tasks that can run in parallel. Two tasks can run in parallel only when their `Files:` lists don't overlap.
6. List decisions `D1`, `D2` with their status. Ask the user about every unresolved decision in one form, and record the answers.
7. Run `/as-rpi-plan-critique` unless the user says to skip it. Resolve every Critical and High finding, apply compatible fixes in one pass, and record each finding's disposition in the plan.
8. Set readiness: Ready, or Not ready with the blocker.

If you can't start subagents, or an agent isn't available, cover that area yourself and note it in Specialist input.

## Gotchas

* The implementing agent can't see this conversation. Put everything a task needs into its block, because `/as-rpi-implement` passes the block as the handover.
* Pin a package or API version only with an evidence ID from the research, or with a probe you ran.
* Mark tasks that need a billed or shared action, such as `az deployment` or a live model run, with "Needs user confirmation".
* Specialists tend to endorse their own area. The security threat model and the critique are the independent checks, so don't skip them for small changes that touch identity, data, tools, or infrastructure.

## Done when

* [ ] Every `FR` and `NFR` is cited by at least one task.
* [ ] Every task has an agent, files, requirements, validation, and dependencies.
* [ ] No two parallel tasks share a file.
* [ ] Unresolved user decisions are answered, or the plan is marked Not ready.
* [ ] The critique ran, or the user skipped it, and every finding has a disposition.

## Reply

Lead with what the plan will change and whether it's ready. Then give the phases with their agents, the open decisions, the critique verdict, and a link to the plan. End with the next step: `/as-rpi-implement`, or what blocks it.
