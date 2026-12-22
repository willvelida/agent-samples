---
name: well-architected-review
description: Reviews a design or a deployed sample against the five pillars of the Azure Well-Architected Framework and produces ranked risks with trade-offs. Use for architecture reviews, before building a new design, or when asked for a WAF assessment.
---

# Well-Architected review

## 1. Set the scope

Name the workload, its critical journeys and its stage: demo, pilot or production. Rate risks for that stage. A demo without a second region is not a high risk.

## 2. Collect evidence

Read the design, Bicep, pipelines and code. Record what you saw, with file and line. If the design and the Bicep disagree, that is a finding.

## 3. Assess each pillar

Read the current checklist for each pillar, and cite its recommendation code (such as RE:05) only after you have looked it up.

| Pillar | Checklist | Start with |
|---|---|---|
| Reliability | [RE](https://learn.microsoft.com/azure/well-architected/reliability/checklist) | Single points of failure, recovery targets, tested restore |
| Security | [SE](https://learn.microsoft.com/azure/well-architected/security/checklist) | Identity, exposure, secrets |
| Cost Optimization | [CO](https://learn.microsoft.com/azure/well-architected/cost-optimization/checklist) | Idle cost, scaling, budgets, model usage |
| Operational Excellence | [OE](https://learn.microsoft.com/azure/well-architected/operational-excellence/checklist) | Safe deployment, observability, rollback |
| Performance Efficiency | [PE](https://learn.microsoft.com/azure/well-architected/performance-efficiency/checklist) | Targets, bottleneck, load test |

Mark each item as met, partly met, not met, or **not checked**. Never mark an item as met without evidence.

## 4. Rank the risks

| ID | Pillar | Risk | Evidence | Impact | Likelihood | Recommendation | What it costs |
|---|---|---|---|---|---|---|---|

"What it costs" is required. Every recommendation costs money, time or another pillar.

## 5. Report

Write `docs/architecture/<name>-waf-review.md`: the three most important actions, the table, what is already done well, and what was not checked. Give no overall score, because an average hides a serious risk.
