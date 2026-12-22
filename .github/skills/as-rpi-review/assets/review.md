<!-- markdownlint-disable-file -->
# Review: {{task}}

## Summary

* Ready to commit: {{yes | yes after RV-xxx | no, because}}
* Outcome: {{Conformant | Defects found | Not accepted}}
* Execution: {{Complete | Partial: what wasn't reviewed | Blocked: blocker}}
* Findings: {{n}} Critical, {{n}} High, {{n}} Medium, {{n}} Low
* Validation: {{one line}}

## Findings

### RV-001 [{{severity}}]: {{title}}

* Related: {{FR-001, P01-T02}}, `{{file}}`
* Expected: {{requirement or convention}}
* Observed: {{what the code does, with file and symbol}}
* Impact: {{why it matters}}
* Smallest fix: {{the change, or the evidence that would resolve it}}
* Route: {{/as-rpi-implement | /as-rpi-plan | /as-rpi-research | follow-up}}

## Decisions

| Finding | Decision                         | Route     | Note     |
|---------|----------------------------------|-----------|----------|
| RV-001  | {{accepted, deferred, rejected}} | {{route}} | {{note}} |

## Validation

| Command     | Status                                                    | Summary    |
|-------------|-----------------------------------------------------------|------------|
| {{command}} | {{passed, failed, skipped (reason), unavailable (reason)}} | {{result}} |

## Coverage

| Requirement | Where it's met (file and symbol, or test) | Result                 |
|-------------|-------------------------------------------|------------------------|
| {{FR-001}}  | {{location}}                              | {{met, RV-001}}        |

## Lanes

| Agent     | Scope      | Candidates | Confirmed  | Rejected, and why |
|-----------|------------|------------|------------|-------------------|
| {{agent}} | {{files}}  | {{n}}      | {{RV-001}} | {{reason}}        |

## Limits

* {{What wasn't checked, and why}}
