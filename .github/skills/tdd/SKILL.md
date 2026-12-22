---
name: tdd
description: Test-driven development loop for adding behaviour or fixing a bug in C#, Python or TypeScript. Use when writing new functions, tools or endpoints, or when fixing a defect that a test can reproduce. Not for browser journeys (e2e-journey) or judging AI answers (agent-evaluation).
---

# Test-driven development

One behaviour at a time: red, green, refactor.

## Before you start

1. State the behaviour as examples: given this input, expect this result. Include a boundary and a failure. If you cannot, the requirement is unclear, so ask.
2. Find the existing tests, and use their framework and style.
3. Run the existing tests. If some already fail, report them before you change anything.

## The loop

**1. Red.** Write one test for the next example, then run it.

- It must fail **for the reason you expect**: a wrong value or missing behaviour. A typo or a broken fixture does not count. A compile error counts only for a type or method you are about to add; add an empty version and run again to see the assertion fail.
- If it passes immediately, the behaviour already exists or the test checks nothing. Find out which.

**2. Green.** Write the least code that makes it pass. Run the whole test project, not only the new test.

**3. Refactor.** Improve names, duplication and structure while the tests stay green. Do not add behaviour. Skip this step when there is nothing to improve.

Repeat with the next example.

## Fixing a bug

Write a test that reproduces the bug first. If you cannot reproduce it, say so, and do not guess at a fix.

## Rules

- Never write the implementation first and then tests that confirm it.
- Never change an expected value, delete an assertion, or skip a test to get to green. If a test is wrong, explain why before you change it.
- Test through public behaviour, so that refactoring does not break the tests.
- Replace the network, the clock and AI models with fakes. Do not mock the code under test.
- For a tool that an AI agent calls, also test invalid arguments, because a model wrote them.

## Finish with

| Behaviour | Test | Failed first with | Passes |
|---|---|---|---|

Give the command and result of the final full test run. If you skipped the red step for any behaviour, say so.
