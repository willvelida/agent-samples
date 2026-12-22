---
name: threat-model
description: Builds a threat model for an Azure workload or AI agent - data flow, trust boundaries, STRIDE threats, agent-specific threats, and controls with owners. Use before building something exposed to the internet, handling sensitive data, or giving an AI agent tools.
---

# Threat model

## 1. Draw the system

Make a Mermaid data flow of users, components, data stores, external services and AI models. Mark each **trust boundary**: any point where data or control passes between parties with different privileges. Check the drawing against the code and Bicep.

## 2. List what matters

Assets, entry points, identities, and what each identity may do.

## 3. Find threats at each boundary

| STRIDE | Ask |
|---|---|
| Spoofing | Can someone pretend to be a user, service or agent? |
| Tampering | Can data, prompts or policies be changed? |
| Repudiation | Could we prove who did this? |
| Information disclosure | What leaks through responses, logs or errors? |
| Denial of service | What can be exhausted, including tokens and budget? |
| Elevation of privilege | Can a caller act with rights it should not have? |

If there is an AI agent, also ask:

- Which text reaching the model could an attacker control: documents, web pages, tool results, memory, other agents?
- What is the worst thing its tools can do with that text?
- Which control still works if the model is fully persuaded?

## 4. Rate and respond

Rate likelihood and impact from what is really exposed. For each threat choose to fix, reduce, accept or transfer it. A control needs an owner and a way to test it. Only the user can accept a risk.

**A prompt instruction is not a control.** Use identity, network, policy or approval.

## 5. Write it up

Use [template.md](template.md), saved as `docs/security/threat-model-<name>.md`. Keep the top threats first.

Send testable AI threats to agent-evaluator as adversarial cases, and design changes to azure-architect. Update the model when a tool, data source or trust boundary changes.
