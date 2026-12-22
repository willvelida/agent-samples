---
name: service-levels
description: Defines SLIs, SLOs, an error budget policy and burn-rate alerts for a service or AI agent. Use when setting reliability targets, designing alerts, replacing noisy alerts, or deciding whether to release while a service is unreliable.
---

# Define service levels

## 1. Choose the journeys

Name one to three journeys that users would complain about. For each, write "good" as something you can count.

| Journey | SLI: good / valid | Measured at | Excluded |
|---|---|---|---|
| Submit a ticket | Responses that are not 5xx and take under 1 s / all valid requests | Gateway | Client errors, health probes |

For an AI agent, add completed tasks and time to first token. Track answer quality separately, with agent-evaluator.

## 2. Set the target

Use what users need, and the last 30 days if there is data. Without data, mark the target as provisional with a review date. Calculate what it means:

```bash
python .github/skills/service-levels/error_budget.py --slo 99.9 --days 30 --requests 500000
```

Check that dependencies make the target possible. Two services in series at 99.9% give about 99.8%, assuming independent failures.

## 3. Agree the policy

Write what happens at 50%, 100% and repeated overspend of the budget, and who decides. A target with no consequence is only a wish. The service owner approves it.

## 4. Design the alerts

Use the thresholds that the script prints: fast burn pages someone, slow burn opens a ticket. Each alert needs both windows, an owner and a runbook. For a service with little traffic, use a synthetic check or a minimum number of events.

## 5. Write it up

Save `docs/reliability/<service>-slo.md` with the journeys, SLIs with their queries, targets, policy, alerts and review date. Hand the alert specification to azure-devops-engineer to build in Bicep.
