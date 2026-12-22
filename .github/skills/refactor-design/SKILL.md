---
name: refactor-design
description: Finds design problems in existing code, ranks them by the cost they cause, and fixes them one at a time with tests passing. Use when code is hard to change or test, when asked to apply SOLID, reduce coupling or clean up a class. Not for changing behaviour.
---

# Refactor a design

## 1. Protect the behaviour

Run the tests. If the code you will change is not covered, add tests that record what it does **now**, including odd behaviour. Report suspected bugs; do not fix them here.

## 2. Find problems worth fixing

Look for evidence of cost, not for broken rules:

| Sign | Likely problem | Usual fix |
|---|---|---|
| Unrelated reasons to change one class | Too many responsibilities (S) | Extract a class |
| Each new case edits the same `switch` in several places | Missing extension point (O) | Strategy, or a lookup table |
| A subclass throws `NotSupportedException` | Broken substitution (L) | Composition |
| Callers depend on methods they never use | Interface too wide (I) | Split by caller |
| Business rules create their own clients or read the clock | Hidden dependency (D) | Inject it |
| One change touches many files | Scattered knowledge | Move it to one place |

`git log --format= --name-only -- <path> | sort | uniq -c | sort -rn` shows which files change most. Problems there matter more than untidy code that nobody touches.

## 3. Rank and agree

List at most five problems with location, evidence, the change you propose, and its cost. Say which ones to leave alone. Wait for agreement before a change to a public API or to many files.

## 4. Change in small steps

One refactoring at a time. Run the tests after each step. If they fail, undo the step and take a smaller one. Never mix in new behaviour.

## Do not

- Add an interface with a single implementation, unless it marks a real boundary such as a network, a clock or a model.
- Add a layer, factory or pattern for a need that may come later.
- Split a class only because it is long.

A sample must stay easy to read. If the result is harder to follow, undo it.

## Finish with

The problems fixed, with before and after; the problems left and why; test results; and suspected bugs.
