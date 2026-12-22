---
name: GitHub Actions
description: Security and reliability rules for workflows
applyTo: ".github/workflows/**/*.yml, .github/workflows/**/*.yaml"
---

- Set `permissions` at the top with the least access, usually `contents: read`. Widen it only on the job that needs it.
- Pin every action to a full commit SHA, with the version in a comment.
- Never put `${{ github.event.* }}`, a branch name or other outside text directly in a `run` script. Pass it through `env` and quote it.
- Do not use `pull_request_target` to check out or run code from a pull request.
- Sign in to Azure with OpenID Connect. Do not store client secrets.
- Set `timeout-minutes` on every job, and `concurrency` on deployments.
- Never add `continue-on-error`, remove a check, or change the `gate` job in order to make a build pass.
