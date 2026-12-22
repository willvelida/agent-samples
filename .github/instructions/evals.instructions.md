---
name: Evaluations
description: Rules for AI evaluation cases, scripts and reports
applyTo: "*/*/evals/**"
---

- Cases and thresholds belong to `agent-evaluator`. If you built or fixed the agent, do not edit them; say which case you think is wrong, and why.
- Never remove a case or loosen a threshold to get a pass.
- Every case needs `id`, `category`, `query`, `expected` and `source`. Use invented data only.
- Give the number of cases with every percentage. Count errors and timeouts as not evaluated, never as passes.
- Do not run anything that calls a paid model without approval of the estimated cost.
- Payloads in adversarial cases must be harmless markers.
