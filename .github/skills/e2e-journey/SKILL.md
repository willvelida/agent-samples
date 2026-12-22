---
name: e2e-journey
description: Plans, writes and proves a Playwright test of one complete user journey, or diagnoses a failing or flaky one. Use when adding browser tests to a sample, or when an end-to-end test fails. Not for unit tests (tdd).
---

# Test a user journey

## Add a journey

1. **Agree it.** Write the journey, steps, expected result and source requirement in `<language>/<name>/e2e/PLAN.md` or, for a .NET sample that has a `tests/*.E2ETests/` project, in that project's `PLAN.md`.
2. **Set up**, if the sample has no tests yet. Copy [playwright.config.ts](playwright.config.ts) into `<language>/<name>/e2e/`, set the start command and address, then:

   ```bash
   npm init -y
   npm install --save-dev --save-exact @playwright/test
   npx playwright install chromium
   ```

   Commit `package.json` and `package-lock.json`.
3. **Use a fake model on the server** through configuration. If the sample cannot do that, stop and ask its owner to add it.
4. **Walk through it** in the browser once by hand, with the browser tools.
5. **Write the test.** Locate by role, label or text. Use assertions that wait, never fixed delays.
6. **Prove that it can fail.** Break the expected value or the fake response, run it, read the failure, and restore it. The failure message must tell a stranger what went wrong.
7. **Check that it is stable:**

   ```bash
   npx playwright test --repeat-each=5
   ```

Tag tests that call a real model with `@live`. The quality gate leaves them out.

## Diagnose a failure

1. Reproduce it and open the trace: `npx playwright show-trace <trace.zip>`.
2. Decide which it is: product bug, intended change, test bug, flaky, or environment. Say what evidence decided it.
3. **Product bug:** leave the test failing and report it. **Intended change:** update the steps, and ask before you change an expected result.
4. **Flaky:** find the race or shared data. More retries or longer timeouts are not a fix.

Never use `test.only`. To use `test.skip` or `test.fixme`, get approval and put the issue link on the line above. The quality gate rejects it otherwise.

## Finish with

Journeys covered, how each test was shown to fail, results of the repeated run, bugs found, and what was not tested.
