"""Runs benchmark tasks with your agents and with default Copilot, and grades the results.

    python benchmarks/run.py --list
    python benchmarks/run.py --dry-run
    python benchmarks/run.py --tasks csharp-discount --repeats 3 --model <model>

Each run copies a small project to a new temporary Git repository, runs Copilot CLI there without
asking for permission, then grades the result with code. Two variants are compared:

    configured  your agents, skills, instructions and root AGENTS.md
    default     Copilot with none of them

Copilot gets every tool permission inside these runs, and they use Copilot credits. Run them in a
container, a codespace or a spare machine with no Azure sign-in. Hooks are not copied, so that both
variants have the same permissions.
"""

import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent
TASKS = HERE / "tasks"
RESULTS = HERE / "results"
CUSTOM = [".github/agents", ".github/skills", ".github/instructions", ".github/copilot-instructions.md", "AGENTS.md"]


def load_tasks(wanted):
    tasks = []
    for path in sorted(TASKS.glob("*/task.json")):
        task = json.loads(path.read_text(encoding="utf-8"))
        task["id"], task["folder"] = path.parent.name, path.parent
        tasks.append(task)
    unknown = set(wanted or []) - {t["id"] for t in tasks}
    if unknown:
        sys.exit(f"Unknown tasks: {', '.join(sorted(unknown))}. Use --list.")
    return [t for t in tasks if not wanted or t["id"] in wanted]


def git(folder, *args):
    subprocess.run(["git", "-c", "user.name=benchmark", "-c", "user.email=benchmark@example.invalid",
                    "-c", "commit.gpgsign=false", *args], cwd=folder, check=True, capture_output=True)


def prepare(task, variant, folder):
    shutil.copytree(task["folder"] / "fixture", folder, dirs_exist_ok=True)
    if variant == "configured":
        for item in CUSTOM:
            source, target = REPO / item, folder / item
            if source.is_dir():
                shutil.copytree(source, target, dirs_exist_ok=True)
            elif source.exists():
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, target)
    git(folder, "init", "-q")
    git(folder, "add", "-A", "-f")
    git(folder, "commit", "-q", "-m", "start")


def run_copilot(task, variant, folder, usage_file, args):
    command = [args.copilot, "-p", task["prompt"], "--silent", "--allow-all-tools", "--no-ask-user",
               "--no-auto-update", "--trust-folder", "--usage-output-file", str(usage_file)]
    if variant == "configured" and task.get("agent"):
        command += ["--agent", task["agent"]]
    if args.model:
        command += ["--model", args.model]
    if args.max_credits:
        command += ["--max-ai-credits", str(args.max_credits)]
    started = time.monotonic()
    try:
        done = subprocess.run(command, cwd=folder, capture_output=True, text=True, encoding="utf-8",
                              errors="replace", stdin=subprocess.DEVNULL, timeout=task.get("timeout", 900))
        return done.stdout, done.stderr, done.returncode, time.monotonic() - started
    except subprocess.TimeoutExpired:
        return "", "timed out", None, time.monotonic() - started


def grade(task, folder, response_file, usage_file):
    """The grader prints {"checks": {name: bool}} or {"cannot_grade": reason}."""
    env = {**os.environ, "WORK": str(folder), "RESPONSE": str(response_file), "USAGE": str(usage_file),
           "PYTHONPATH": str(HERE), "PYTHONUTF8": "1"}
    try:
        done = subprocess.run([sys.executable, str(task["folder"] / "grade.py")], env=env, capture_output=True,
                              text=True, encoding="utf-8", errors="replace", timeout=600)
        return json.loads(done.stdout.strip().splitlines()[-1])
    except (subprocess.TimeoutExpired, json.JSONDecodeError, IndexError) as error:
        return {"cannot_grade": f"grader failed: {type(error).__name__}"}


def usage_summary(path):
    try:
        usage = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return {}
    tokens = [m["usage"] for m in usage.get("modelMetrics", {}).values()]
    known = usage.get("aiCreditsStatus") != "unavailable"
    return {
        "model": usage.get("currentModel"),
        "tokens": sum(t.get("inputTokens", 0) + t.get("outputTokens", 0) for t in tokens),
        "credits": usage.get("totalNanoAiu", 0) / 1e9 if known else None,
        "agents": sorted(set(usage.get("agentMetrics", {})) - {"main"}),
    }


def run_once(task, variant, repeat, args, batch):
    folder = Path(tempfile.mkdtemp(prefix="agent-benchmark-"))
    side = Path(tempfile.mkdtemp(prefix="agent-benchmark-out-"))
    record = {"batch": batch, "label": args.label, "time": datetime.now(timezone.utc).isoformat(timespec="seconds"),
              "task": task["id"], "agent": task.get("agent"), "variant": variant, "repeat": repeat}
    try:
        prepare(task, variant, folder)
        usage_file, response_file = side / "usage.json", side / "response.txt"
        response, stderr, code, seconds = run_copilot(task, variant, folder, usage_file, args)
        response_file.write_text(response, encoding="utf-8")
        record |= {"seconds": round(seconds, 1), **usage_summary(usage_file)}
        if code is None:
            record |= {"status": "fail", "checks": {"finished in time": False}}
        elif code != 0 and not response.strip():
            record |= {"status": "error", "note": (stderr.strip().splitlines() or ["unknown error"])[-1][:300]}
        else:
            result = grade(task, folder, response_file, usage_file)
            if "cannot_grade" in result:
                record |= {"status": "error", "note": result["cannot_grade"]}
            else:
                checks = result["checks"]
                record |= {"status": "pass" if checks and all(checks.values()) else "fail", "checks": checks}
        if args.keep:
            record["kept"] = str(folder)
    finally:
        shutil.rmtree(side, ignore_errors=True)
        if not args.keep:
            shutil.rmtree(folder, ignore_errors=True)
    return record


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--list", action="store_true", help="show the tasks and stop")
    parser.add_argument("--dry-run", action="store_true", help="show the planned runs and stop")
    parser.add_argument("--tasks", nargs="+", metavar="ID")
    parser.add_argument("--variants", nargs="+", choices=["configured", "default"], default=["configured", "default"])
    parser.add_argument("--repeats", type=int, default=3)
    parser.add_argument("--model", help="use the same model for every run you want to compare")
    parser.add_argument("--label", default="run", help="name for this batch, such as before or after")
    parser.add_argument("--max-credits", type=int, help="credit limit for each run (Copilot's minimum is 30)")
    parser.add_argument("--keep", action="store_true", help="keep the temporary folders, to read the results")
    parser.add_argument("--yes", action="store_true", help="do not ask before starting")
    parser.add_argument("--copilot", default="copilot", help="path to Copilot CLI")
    args = parser.parse_args()

    tasks = load_tasks(args.tasks)
    if args.list:
        for task in tasks:
            print(f"{task['id']:<24}{task.get('agent') or '(routing)':<26}{task['measures']}")
        return
    # A routing task asks which agent Copilot picks, so there is nothing to compare without agents.
    plan = [(t, v, r) for r in range(1, args.repeats + 1) for t in tasks for v in args.variants
            if t.get("agent") or v == "configured"]
    print(f"{len(plan)} Copilot runs: {len(tasks)} tasks, {args.repeats} repeats, {' and '.join(args.variants)}")
    if args.dry_run:
        for task, variant, repeat in plan:
            print(f"  {task['id']} {variant} #{repeat}")
        return
    args.copilot = shutil.which(args.copilot) or sys.exit("Copilot CLI not found. Install it, or use --copilot.")
    if not args.model:
        print("Warning: no --model given, so the model may differ between runs.")
    if not args.yes:
        print("Copilot will run with every tool permission and use credits. Use a machine with no Azure sign-in.")
        if input("Continue? [y/N] ").strip().lower() != "y":
            sys.exit("Stopped.")

    RESULTS.mkdir(exist_ok=True)
    batch = f"{datetime.now():%Y%m%d-%H%M%S}-{uuid.uuid4().hex[:4]}"
    output = RESULTS / f"{batch}-{args.label}.jsonl"
    for number, (task, variant, repeat) in enumerate(plan, 1):
        record = run_once(task, variant, repeat, args, batch)
        with output.open("a", encoding="utf-8") as file:
            file.write(json.dumps(record) + "\n")
        failed = [name for name, passed in record.get("checks", {}).items() if not passed]
        detail = record.get("note") or "; ".join(failed)
        print(f"[{number}/{len(plan)}] {task['id']} {variant}: {record['status']} {detail}".rstrip(), flush=True)
    print(f"\nSaved {output.relative_to(REPO)}. Next: python benchmarks/report.py")


if __name__ == "__main__":
    main()
