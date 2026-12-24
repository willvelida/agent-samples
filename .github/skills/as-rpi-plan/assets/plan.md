<!-- markdownlint-disable-file -->
# Plan: {{task}}

## Summary

* Issue: {{#number, or none}}
* Outcome: {{what will exist or change when the plan is done}}
* Readiness: {{Ready | Not ready: blocker}}
* Research: {{path, or none. With an issue number: no path, see Evidence}}
* Critique: {{path and verdict, or "skipped by the user". With an issue number: the verdict, no path}}
* Approval: {{none | the commit, the date and the person's words}}

## Questions for the reviewer

{{With an issue number only. Otherwise remove this section}}

* Q1: {{question, with the ID of its decision}}
  * Options: {{each option, with its main consequence}}
  * Recommendation: {{option, because}}
  * Blocks: {{task IDs, or nothing}}
  * Answer: {{open | the date and the person's words}}

## Phases

### [ ] P01: {{phase outcome}}

#### [ ] P01-T01: {{task title}}

* Agent: {{csharp-expert}}
* Goal: {{observable behaviour}}. Done when: {{what proves it}}
* Requirements: {{FR-001, NFR-002}}
* Files: {{`path/to/file.cs`, `path/to/FileTests.cs`}}
* Details: {{contracts, versions with evidence IDs, decisions that bind this task}}
* Validation: {{`dotnet build`, `dotnet test` from `dotnet/<sample>`}}
* Validation results: {{with an issue number only: none yet, or each command: passed, failed, not run (reason), and why if the task isn't ticked}}
* Depends on: {{none | P00-T00}}
* Parallel with: {{none | P01-T02}}
* Needs user confirmation: {{no | yes, because}}

## Requirements

* FR-001: {{checkable behaviour}}
* NFR-001: {{checkable constraint}}

## Decisions

| ID | Decision     | Status                        | Owner    | Rationale or evidence |
|----|--------------|-------------------------------|----------|-----------------------|
| D1 | {{decision}} | {{proposed, confirmed, open}} | {{user}} | {{reason}}            |

## Evidence

{{With an issue number only. Otherwise remove this section}}

| ID | Source (public path or URL, with retrieval date) | What it shows | Verified by                    |
|----|--------------------------------------------------|---------------|--------------------------------|
| C1 | {{source}}                                       | {{fact}}      | {{probe, reading, unverified}} |

## Risks

| Risk     | Affects     | Mitigation | Owner     |
|----------|-------------|------------|-----------|
| {{risk}} | {{P01-T01}} | {{action}} | {{owner}} |

## Specialist input

| Agent     | Asked about | Adopted    | Rejected, and why |
|-----------|-------------|------------|-------------------|
| {{agent}} | {{topic}}   | {{advice}} | {{advice: why}}   |

## Critique disposition

| Finding | Severity     | Disposition                      | Change made  |
|---------|--------------|----------------------------------|--------------|
| PC-001  | {{severity}} | {{resolved, accepted, rejected. With an issue number, also open}} | {{change}}   |

## Follow-up items

* {{Work found during planning that is out of scope, with an owner}}
