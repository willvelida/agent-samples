"""Reports benchmark results.

    python benchmarks/report.py                          # your agents against default Copilot
    python benchmarks/report.py --compare before after   # two versions of your agents
    python benchmarks/report.py --compare before after --fail-on-regression

Differences are judged with a 95% interval (Newcombe). "Unclear" means that there is too little
evidence, not that the two are equal.
"""

import argparse
import json
import math
import statistics
import sys
from collections import Counter, defaultdict
from pathlib import Path

RESULTS = Path(__file__).resolve().parent / "results"


def wilson(passed, total, z=1.96):
    if not total:
        return 0.0, 1.0
    rate = passed / total
    middle = rate + z * z / (2 * total)
    spread = z * math.sqrt(rate * (1 - rate) / total + z * z / (4 * total * total))
    scale = 1 + z * z / total
    return max(0.0, (middle - spread) / scale), min(1.0, (middle + spread) / scale)


def judge(new, old):
    """Compares (passed, total) pairs."""
    if not new[1] or not old[1]:
        return "not compared"
    p1, p2 = new[0] / new[1], old[0] / old[1]
    (l1, u1), (l2, u2) = wilson(*new), wilson(*old)
    low = p1 - p2 - math.sqrt((p1 - l1) ** 2 + (u2 - p2) ** 2)
    high = p1 - p2 + math.sqrt((u1 - p1) ** 2 + (p2 - l2) ** 2)
    return "better" if low > 0 else "worse" if high < 0 else "unclear"


def score(records):
    graded = [r for r in records if r["status"] in ("pass", "fail")]
    return sum(r["status"] == "pass" for r in graded), len(graded)


def middle(records, key):
    values = [r[key] for r in records if r.get(key) is not None and r["status"] != "error"]
    return f"{statistics.median(values):,.4g}" if values else "-"


def table(groups, left, right):
    """groups: {name: (records on the left, records on the right)}"""
    print(f"| Task | Agent | {left} | {right} | {left} is | Median seconds | Median tokens | Median credits |")
    print("|---|---|---|---|---|---|---|---|")
    verdicts = {}
    for name, (new, old) in sorted(groups.items()):
        a, b = score(new), score(old)
        verdicts[name] = judge(a, b)
        agent = (new or old)[0].get("agent") or "(routing)"
        pair = [f"{middle(new, key)} / {middle(old, key)}" for key in ("seconds", "tokens", "credits")]
        print(f"| {name} | {agent} | {a[0]} of {a[1]} | {b[0]} of {b[1]} | {verdicts[name]} | {' | '.join(pair)} |")
    everything = [score([r for pair in groups.values() for r in pair[side]]) for side in (0, 1)]
    print(f"\n**All tasks:** {left} {everything[0][0]} of {everything[0][1]}, "
          f"{right} {everything[1][0]} of {everything[1][1]}")
    return verdicts


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--compare", nargs=2, metavar=("OLD", "NEW"), help="labels given to run.py")
    parser.add_argument("--fail-on-regression", action="store_true", help="exit with 1 if a task got worse")
    args = parser.parse_args()

    records = [json.loads(line) for path in sorted(RESULTS.glob("*.jsonl"))
               for line in path.read_text(encoding="utf-8").splitlines() if line.strip()]
    if not records:
        sys.exit("No results yet. Run python benchmarks/run.py first.")

    groups = defaultdict(lambda: ([], []))
    if args.compare:
        old, new = args.compare
        used = [r for r in records if r["label"] in (old, new) and r["variant"] == "configured"]
        for record in used:
            groups[record["task"]][record["label"] == old].append(record)
        left, right = new, old
    else:
        # The latest batch for each task, so that old agent versions do not mix with new ones.
        latest = {}
        for record in records:
            latest[record["task"]] = max(latest.get(record["task"], ""), record["batch"])
        used = [r for r in records if r["batch"] == latest[r["task"]]]
        for record in used:
            groups[record["task"]][record["variant"] == "default"].append(record)
        left, right = "Your agents", "Default Copilot"
    if not used:
        sys.exit("No results with those labels.")

    print("# Agent benchmark\n")
    verdicts = table(groups, left, right)

    failures = Counter((r["task"], r["variant"] if not args.compare else r["label"], check)
                       for r in used for check, passed in r.get("checks", {}).items() if not passed)
    if failures:
        print("\n## Failed checks\n\n| Task | Version | Check | Times |\n|---|---|---|---|")
        for (task, version, check), count in failures.most_common():
            print(f"| {task} | {version} | {check} | {count} |")
    errors = [r for r in used if r["status"] == "error"]
    if errors:
        print(f"\n**Not evaluated:** {len(errors)} runs, left out of the scores. "
              f"Reasons: {'; '.join(sorted({r.get('note', '?') for r in errors}))}")
    models = {r.get("model") for r in used if r.get("model")}
    if len(models) > 1:
        print(f"\n**Warning:** these results mix models ({', '.join(sorted(models))}), so they are not comparable.")
    print("\nThese are a few small tasks. They show whether an agent helps with these tasks, not in general.")

    if args.fail_on_regression and "worse" in verdicts.values():
        sys.exit(1)


if __name__ == "__main__":
    main()
