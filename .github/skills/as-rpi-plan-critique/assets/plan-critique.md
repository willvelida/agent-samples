<!-- markdownlint-disable-file -->
# Plan critique: {{task}}

## Summary

* Verdict: {{Pass | Revise | Blocked}}
* Findings: {{n}} Critical, {{n}} High, {{n}} Medium, {{n}} Low
* Plan: {{path}}
* Limits: {{evidence that wasn't available, or none}}

## Findings

### PC-001 [{{severity}}]: {{title}}

* Affects: {{FR-001, P01-T02}}
* Evidence: {{plan section, research ID, or file}}
* Impact: {{what goes wrong if unchanged}}
* Smallest change: {{the edit that fixes it}}
* Needs a user decision: {{no | yes, because}}

## Coverage

| Check                                    | Result          | Note     |
|------------------------------------------|-----------------|----------|
| Every FR and NFR is cited by a task      | {{pass, gap}}   | {{IDs}}  |
| Every task has agent, files, validation  | {{pass, gap}}   | {{IDs}}  |
| Dependencies are in order                | {{pass, gap}}   | {{IDs}}  |
| Parallel tasks don't share files         | {{pass, gap}}   | {{IDs}}  |

## Lenses

| Agent     | Scope       | Candidates | Confirmed | Rejected, and why |
|-----------|-------------|------------|-----------|-------------------|
| {{agent}} | {{P01-T01}} | {{n}}      | {{PC-001}} | {{reason}}       |
