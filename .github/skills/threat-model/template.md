# Threat model: name

- **Date:** YYYY-MM-DD
- **Version reviewed:** commit
- **Scope:** included, and not included

## Top risks

1.
2.
3.

## Data flow

```mermaid
flowchart LR
    user([User]) -->|HTTPS| api
    subgraph azure [Trust boundary: Azure subscription]
        api[API] --> agent[AI agent]
        agent --> data[(Data)]
    end
    agent -->|prompt| model[Model]
```

## Assets and identities

| Asset or identity | Why it matters | Access it has |
|---|---|---|

## Threats

| ID | Boundary | Type | Threat | Likelihood | Impact | Response | Control | Owner | Test |
|---|---|---|---|---|---|---|---|---|---|

## Accepted risks

| ID | Reason | Accepted by | Review date |
|---|---|---|---|

## Not covered
