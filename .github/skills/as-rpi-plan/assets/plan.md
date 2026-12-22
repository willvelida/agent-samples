<!-- markdownlint-disable-file -->
# Plan: {{task}}

## Summary

* Outcome: {{what will exist or change when the plan is done}}
* Readiness: {{Ready | Not ready: blocker}}
* Research: {{path, or none}}
* Critique: {{path and verdict, or "skipped by the user"}}

## Phases

### [ ] P01: {{phase outcome}}

#### [ ] P01-T01: {{task title}}

* Agent: {{csharp-expert}}
* Goal: {{observable behaviour}}. Done when: {{what proves it}}
* Requirements: {{FR-001, NFR-002}}
* Files: {{`path/to/file.cs`, `path/to/FileTests.cs`}}
* Details: {{contracts, versions with evidence IDs, decisions that bind this task}}
* Validation: {{`dotnet build`, `dotnet test` from `dotnet/<sample>`}}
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
| PC-001  | {{severity}} | {{resolved, accepted, rejected}} | {{change}}   |

## Follow-up items

* {{Work found during planning that is out of scope, with an owner}}
