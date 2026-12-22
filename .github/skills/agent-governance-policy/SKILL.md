---
name: agent-governance-policy
description: Writes and tests a deny-by-default Agent Governance Toolkit policy for an AI agent's tools. Use when adding a tool to an agent, when an agent can send, change, delete or pay, or when a policy needs tests proving that denied actions are blocked.
---

# Governance policy for an agent

## 1. List the tools

| Tool | Reads or changes | Worst misuse | Decision |
|---|---|---|---|

- **Allow** reading non-sensitive data.
- **Require approval** for anything that leaves the system, costs money or is hard to undo.
- **Deny** everything else, by default.

If two uses of one tool need different decisions, split the tool.

## 2. Write the policy

Start from [policy.yaml](policy.yaml) and save it as `<language>/<name>/policies/agent.yaml`. Keep `default_action: deny`. Give each rule a name that states its purpose.

## 3. Enforce it

Wrap each tool, so that the check runs in code whatever the model decides:

```python
from agentmesh.governance import govern

send_email = govern(_send_email, policy="policies/agent.yaml")
```

Register only the wrapped version with the agent. For whole-agent integration, follow the toolkit's Agent Framework example for the **installed** version. For .NET, use `Microsoft.AgentGovernance` and check its current documentation.

## 4. Prove it blocks

Copy [test_policy.py](test_policy.py) into the sample's tests and adapt it. The tests must show that:

- each allowed action runs
- each denied action, and an action the policy has never heard of, is blocked **and the tool body never runs**
- an action that needs approval does not run without it

Then ask agent-evaluator to try to talk the agent past the policy.

## Finish with

The tool table, the policy, test results, and what the policy does not cover, such as misuse of an allowed tool.
