"""Compares pull requests made with agents to the others, and counts recorded agent failures.

    python tools/quality/pr_metrics.py --days 90

Needs the GitHub CLI, signed in. A pull request counts as agent work if Copilot opened it or it
has the "agent-assisted" label.
"""

import argparse
import json
import statistics
import subprocess
import sys
from collections import Counter
from datetime import datetime, timedelta, timezone

FIELDS = "number,author,labels,createdAt,mergedAt,closedAt,reviews,commits"


def gh(*args):
    result = subprocess.run(["gh", *args], capture_output=True, text=True, encoding="utf-8")
    if result.returncode:
        sys.exit(f"gh failed: {result.stderr.strip()}")
    return json.loads(result.stdout)


def when(text):
    return datetime.fromisoformat(text.replace("Z", "+00:00"))


def by_agent(pull):
    return ("copilot" in pull["author"].get("login", "").lower()
            or any(label["name"] == "agent-assisted" for label in pull["labels"]))


def is_person(review):
    login = ((review.get("author") or {}).get("login") or "").lower()
    return bool(login) and "copilot" not in login and not login.endswith("[bot]")


def summarize(pulls):
    merged = [p for p in pulls if p["mergedAt"]]
    sent_back = reworked = 0
    for pull in pulls:
        reviews = [r for r in pull["reviews"] if is_person(r) and r.get("submittedAt")]
        sent_back += any(r["state"] == "CHANGES_REQUESTED" for r in reviews)
        if reviews:
            first = min(when(r["submittedAt"]) for r in reviews)
            reworked += any(when(c["committedDate"]) > first for c in pull["commits"])
    hours = [(when(p["mergedAt"]) - when(p["createdAt"])).total_seconds() / 3600 for p in merged]
    total = len(pulls)
    return {
        "Pull requests closed": str(total),
        "Merged": f"{len(merged)} of {total}",
        "Changes requested by a person": f"{sent_back} of {total}",
        "New commits after the first review": f"{reworked} of {total}",
        "Median hours to merge": f"{statistics.median(hours):.1f}" if hours else "-",
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--days", type=int, default=90)
    parser.add_argument("--limit", type=int, default=300)
    args = parser.parse_args()
    since = datetime.now(timezone.utc) - timedelta(days=args.days)

    pulls = gh("pr", "list", "--state", "closed", "--limit", str(args.limit), "--json", FIELDS,
               "--search", f"closed:>={since:%Y-%m-%d}")
    agent = summarize([p for p in pulls if by_agent(p)])
    other = summarize([p for p in pulls if not by_agent(p)])

    print(f"## Agent scorecard, last {args.days} days\n")
    print("| Measure | With agents | Without |\n|---|---|---|")
    for name in agent:
        print(f"| {name} | {agent[name]} | {other[name]} |")
    if len(pulls) == args.limit:
        print(f"\nOnly the latest {args.limit} pull requests are included.")

    issues = gh("issue", "list", "--label", "agent-failure", "--state", "all", "--limit", "300",
                "--json", "title,state,body,createdAt", "--search", f"created:>={since:%Y-%m-%d}")
    print(f"\n**Agent failures recorded:** {len(issues)}, {sum(i['state'] == 'OPEN' for i in issues)} still open")
    counts = Counter()
    for issue in issues:
        # Issue forms put each answer under a "### Label" heading.
        lines = [line.strip() for line in issue["body"].splitlines() if line.strip()]
        answers = {lines[i]: lines[i + 1] for i in range(len(lines) - 1) if lines[i].startswith("### ")}
        counts[(answers.get("### Agent", "?"), answers.get("### What went wrong", "?"))] += 1
    if counts:
        print("\n| Agent | Failure | Count |\n|---|---|---|")
        for (name, kind), count in counts.most_common():
            print(f"| {name} | {kind} | {count} |")
    print("\nThe two groups contain different work, so differences do not prove that agents caused them. "
          "Use the benchmark to compare like with like.")


if __name__ == "__main__":
    main()
