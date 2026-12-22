---
name: Bicep
description: Rules for Bicep templates and parameter files
applyTo: "**/*.bicep, **/*.bicepparam"
---

- Give every parameter a `@description`. Mark secrets `@secure()`, and never give them a default or output them.
- Prefer an Azure Verified Module with an exact version. Use stable API versions.
- Use managed identity with the narrowest role at the narrowest scope. Turn off local or key authentication where the service allows it.
- Do not add public network access without a comment that gives the reason. Require TLS 1.2 or later.
- Refer to resources by symbolic name. Avoid `dependsOn`, and avoid building resource IDs by hand.
- Use parameters for what differs between environments, not for everything.
- Put no real subscription, tenant or principal IDs in parameter files.
