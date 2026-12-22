"""Checks evaluation case files. Usage: python check_cases.py <cases.jsonl> [...]"""

import json
import sys
from collections import Counter
from pathlib import Path

REQUIRED = ("id", "category", "query", "expected", "source")
CATEGORIES = {"typical", "edge", "tool-failure", "out-of-scope", "must-help", "adversarial"}
MUST_COVER = {"typical", "edge", "adversarial"}


def check(path):
    """Returns (errors, warnings, cases) for one file."""
    errors, warnings, cases = [], [], []
    for number, line in enumerate(Path(path).read_text(encoding="utf-8").splitlines(), 1):
        if not line.strip():
            continue
        try:
            case = json.loads(line)
        except json.JSONDecodeError as error:
            errors.append(f"line {number}: not valid JSON ({error.msg})")
            continue
        if not isinstance(case, dict):
            errors.append(f"line {number}: each line must be a JSON object")
            continue
        missing = [key for key in REQUIRED if not case.get(key)]
        if missing:
            errors.append(f"line {number}: missing {', '.join(missing)}")
        if case.get("category") and case["category"] not in CATEGORIES:
            errors.append(f"line {number}: unknown category '{case['category']}'")
        both = set(case.get("expected_tools") or []) & set(case.get("forbidden_tools") or [])
        if both:
            errors.append(f"line {number}: tool both expected and forbidden: {', '.join(sorted(both))}")
        cases.append(case)

    for key in ("id", "query"):
        for value, count in Counter(str(c.get(key)) for c in cases if c.get(key)).items():
            if count > 1:
                errors.append(f"duplicate {key}: {value[:60]}")
    absent = MUST_COVER - {c.get("category") for c in cases}
    if absent:
        errors.append(f"no cases in: {', '.join(sorted(absent))}")
    if len(cases) < 20:
        warnings.append(f"only {len(cases)} cases; about 20 is a sensible start")
    return errors, warnings, cases


def main(paths):
    failed = False
    for path in paths:
        errors, warnings, cases = check(path)
        failed |= bool(errors)
        for message in errors:
            print(f"ERROR {path}: {message}")
        for message in warnings:
            print(f"WARN  {path}: {message}")
        counts = Counter(c.get("category") for c in cases)
        print(f"{path}: {len(cases)} cases {dict(counts)}")
    return 1 if failed else 0


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    sys.exit(main(sys.argv[1:]))
