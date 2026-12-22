# Agent change log

One row for each change to an agent, skill, instruction or hook. Newest first. See the [improvement loop](README.md#improve).

| Date | What changed | Evidence before | Result after | Kept? |
|---|---|---|---|---|
| 2026-12-22 | The write hook checks every file in a patch before it asks about a protected one. The `e2e-tester` agent and the `e2e-journey` skill send a plan to `tests/*.E2ETests/` only when that project exists | A review found that a patch with a protected file first got `ask` even when a later file was forbidden, and that a new .NET sample's plan and tests could end up in different folders | The hook returns `deny` whatever the order. Covered by `tools/quality/test_guard.py`. No benchmark run | Yes, approved by the user |
| 2026-12-22 | The write hook matches each agent's allowed folders one folder name at a time. The `e2e-tester` agent, the `e2e-journey` skill and the quality guide also name a .NET sample's `tests/*.E2ETests/` project | A review found that the hook let `e2e-tester` write to `src/App/tests/x.E2ETests/`, because `*` also matched `/`, and that three places still named only `e2e/` | Those writes are denied, and the intended folders still work. Covered by `tools/quality/test_guard.py`. No benchmark run | Yes, approved by the user |
| 2026-12-22 | The write hook, the `e2e-tester` agent and the repository instructions let `e2e-tester` write to a .NET sample's `tests/*.E2ETests/` project | The hook returned `deny` for an `e2e-tester` edit of `dotnet/club-run-coach/tests/ClubRunCoach.E2ETests/Pages/CoachPage.cs` | The hook allows that edit, and still denies `tests/ClubRunCoach.UnitTests/` and `src/`. Covered by `tools/quality/test_guard.py`. No benchmark run | Yes, approved by the user |
