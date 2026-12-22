---
name: bicep-change
description: Makes and checks a change to Bicep infrastructure safely - schema lookup, lint, build, validate, what-if review and rollback notes. Use when adding or changing Azure resources, modules or parameters, or when a what-if result needs explaining. Does not deploy.
---

# Change Bicep safely

## 1. Understand the change

Read the affected module, everything that calls it, and each `.bicepparam` file. Write down what should change, in which environments, and what must not.

## 2. Check the facts

- Look up the resource type and a stable API version on Microsoft Learn.
- Find the properties that **force a replacement** or cannot be changed later, such as names, regions and some network settings.
- For an Azure Verified Module, read the notes between the current and the target version.

## 3. Edit, then check

```bash
az bicep lint --file infra/main.bicep
az bicep build --file infra/main.bicep --stdout > /dev/null
```

Fix warnings; do not suppress them. If one must be suppressed, use `#disable-next-line` with a reason.

## 4. Preview

Confirm the subscription with `az account show`, then:

```bash
az deployment group validate -g <rg> -f infra/main.bicep -p infra/environments/dev.bicepparam
az deployment group what-if  -g <rg> -f infra/main.bicep -p infra/environments/dev.bicepparam
```

Explain every line of the what-if:

| Result | Action |
|---|---|
| Create, as expected | Note the cost |
| Modify | Is it intended, or is it noise from a default value? Say why. |
| **Delete, or a replacement** | Stop. State the data and downtime at risk, and ask. |
| Unexpected resource | Stop. Find out who manages it. |

What-if does not catch everything, such as quota, policy or name conflicts.

## 5. Check security

Look for new public access, wider roles, secrets in parameters or outputs, and missing diagnostic settings. Hand any finding to azure-security-engineer.

## Finish with

The files changed, results of each check, the explained what-if, cost effect, rollback steps, and what you could not run. **Do not deploy.** Deployment goes through the pipeline or needs the user's explicit approval.
