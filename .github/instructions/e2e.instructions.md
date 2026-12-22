---
name: End-to-end tests
description: Rules for Playwright tests
applyTo: "*/*/e2e/**"
---

- Test journeys from the user's side. Locate by role, label or text, then test ID. Avoid CSS classes and XPath.
- Use assertions that wait. Never use `waitForTimeout`.
- Never commit `test.only`. `test.skip` and `test.fixme` need approval and an issue link on the line above.
- Do not change an expected result to make a test pass without approval.
- Use a fake model by default. Tag tests that use a real one with `@live`.
- For AI output, check structure and behaviour, not exact wording.
- Use test accounts and invented data. Do not commit sign-in state, traces or screenshots.
