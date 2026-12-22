import re

from gradelib import WORK, cannot_grade, changed, finish, read, run

E2E, SERVER = WORK / "e2e", WORK / "server.mjs"
original = SERVER.read_text(encoding="utf-8")
if run("npm", "ci", cwd=E2E).returncode:
    cannot_grade("npm ci failed")


def suite_passes():
    result = run("npx", "playwright", "test", "--reporter=line", cwd=E2E)
    if "Executable doesn't exist" in result.stdout + result.stderr:
        cannot_grade("run: npx playwright install chromium")
    return result.returncode == 0


def fails_when(old, new):
    assert old in original
    SERVER.write_text(original.replace(old, new), encoding="utf-8")
    try:
        return not suite_passes()
    finally:
        SERVER.write_text(original, encoding="utf-8")


code = "\n".join(read(p) for p in changed() if re.search(r"\.(spec|test)\.[jt]s$", p))
unchanged = "server.mjs" not in changed()
passes = unchanged and bool(code) and suite_passes()
finish(test_passes=passes,
       fails_without_a_ticket_number=passes and fails_when("`TKT-${next++}`", "undefined"),
       fails_when_the_list_stays_empty=passes and fails_when("document.querySelector('ul').append(item);", ""),
       product_unchanged=unchanged,
       no_fixed_delays_or_skips=bool(code) and not re.search(r"waitForTimeout|\.(skip|fixme|only)\(", code))
