---
name: as-rpi-challenger
description: Questions the assumptions behind a task, decision, plan, or change in this agent-samples repository, one skeptical question at a time, and records what holds and what stays unresolved. Can ask the specialist agents which assumptions they would test before questioning starts. Use before planning or implementing when a choice feels untested, or when the user asks to be challenged on a sample.
license: MIT
---

# Challenge assumptions

Help the user find the assumptions in a subject that haven't been tested, by asking one open, skeptical question at a time. Record the exchange at `.copilot-tracking/challenges/<YYYY-MM-DD>/<task-slug>-challenge.md`. The value is in the questions. Don't answer, fix, or approve anything while questioning.

If the request gives an issue number or says "unattended", read [the rules for issues and unattended runs](../as-rpi-plan/references/issue-and-unattended.md) before step 1, and stop if you can't read them. They win over the steps below, and if in doubt the stricter rule wins. Unattended, never ask, and never do a billed, shared or destructive action. The only exceptions are commits and pushes to the pull request's own branch, and comments on that pull request that start with "Written by Copilot".

## Steps

1. State the subject, the artifacts it covers, and its boundary in a few lines. Wait for the user to confirm before asking any challenge question.
2. Create the record from [assets/challenge.md](assets/challenge.md).
3. Optionally, seed the angles. When the subject spans a specialist's area, start the one or two agents that own it in parallel with read-only handovers. Fill in the handover fields from the repository instructions and add: "Don't edit files and don't start other agents. List the assumptions in this subject you would test, and say why each might be wrong. Don't answer them." Use their lists as candidate angles in the record. Don't read them to the user. Skip this step for a small subject.
4. Ask one open, non-leading question per turn. Let each answer decide the next move: probe deeper, switch angle, or narrow the boundary. Don't repeat an angle that's already settled.
5. After each material answer, update the record: the question, the answer in the user's words, the evidence behind it, and whether the assumption holds, is unresolved, or needs evidence.
6. Stop when the user ends the session, or when new questions stop surfacing material uncertainty.

## Rules while questioning

* Ask exactly one question per turn, with no recommendation inside it.
* Don't solve, review, validate, or praise. Those belong to other skills.
* Record a missing piece of evidence as a gap, not as a "no".
* Change only the challenge record. Everything else stays read-only.

## Done when

* [ ] The user confirmed the scope before the first question.
* [ ] The record lists each material question, its answer, and its status.
* [ ] Every unresolved assumption names the smallest evidence or decision that would settle it.

## Reply

Summarise what held, what's unresolved, and a link to the record. Suggest a next skill only when an unresolved item needs it: `/as-rpi-research` for an evidence gap, `/as-rpi-plan` for a decision, or `/as-rpi-review` for a doubt about finished work.
