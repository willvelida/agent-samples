---
name: architecture-decision
description: Compares options and writes an architecture decision record (ADR). Use when choosing between Azure services, patterns, hosting models or frameworks, or when a decision is costly to reverse and should be recorded.
---

# Record an architecture decision

1. **Check that it needs a record.** Write one when the choice is costly to reverse, affects several components, or people will ask why. Otherwise a comment is enough.
2. **Read the existing records** in `docs/architecture/decisions/`. If this one replaces another, plan to mark the old one as superseded.
3. **Write the question** in one sentence, then the criteria that decide it. Take the criteria from requirements, and put them in order of importance **before** you compare options.
4. **Compare two or three real options**, including the simplest one. Do not add a weak option to make another look good.
5. **Check the facts** that decide the outcome on Microsoft Learn: limits, SLA, region, preview status, price model. Link each one. Mark anything you could not check as unverified.
6. **Decide.** State what you give up, and what would make you change the decision.
7. **Write the record** from [template.md](template.md) to `docs/architecture/decisions/NNNN-<title>.md`, with the next free number. Set the status to `Proposed`; only the user accepts it.

Keep it to one page. Never rewrite an accepted record; write a new one that supersedes it.
