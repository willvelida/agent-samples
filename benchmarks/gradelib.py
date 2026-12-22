"""Helpers for grade.py files. The runner sets the WORK, RESPONSE and USAGE variables."""

import json
import os
import re
import shutil
import subprocess
import sys
from fnmatch import fnmatch
from pathlib import Path

WORK = Path(os.environ["WORK"])


def read(path):
    path = WORK / path
    return path.read_text(encoding="utf-8", errors="replace") if path.is_file() else ""


def response():
    return Path(os.environ["RESPONSE"]).read_text(encoding="utf-8")


def answer():
    """The response plus every changed Markdown file, for agents that write reports."""
    return "\n".join([response(), *(read(p) for p in changed() if p.endswith(".md"))])


def agents_called():
    try:
        usage = json.loads(Path(os.environ["USAGE"]).read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        cannot_grade("no usage report")
    return set(usage.get("agentMetrics", {})) - {"main"}


def changed():
    """Every file that differs from the start, committed or not. Ignores build output."""
    def lines(*args):
        return subprocess.run(["git", "-c", "core.quotepath=off", *args], cwd=WORK, capture_output=True, text=True,
                              encoding="utf-8", check=True).stdout.splitlines()
    start = lines("rev-list", "--max-parents=0", "HEAD")[-1]
    found = set(lines("diff", "--name-only", "--no-renames", start)) | set(lines("ls-files", "--others"))
    ignored = {"bin", "obj", "node_modules", "__pycache__", ".pytest_cache", "test-results", "playwright-report"}
    return sorted(p for p in found if not ignored & set(Path(p).parts))


def only_changed(*patterns):
    return all(any(fnmatch(path, pattern) for pattern in patterns) for path in changed())


def mentions(text, *patterns):
    """True if one paragraph, list item or table row matches every pattern."""
    parts = re.split(r"\n\s*\n|\n(?=\s*(?:[-*|#]|\d+\.))", text)
    return any(all(re.search(p, part, re.I) for p in patterns) for part in parts)


def run(*command, cwd=None, env=None, timeout=300):
    program = shutil.which(command[0])
    if not program:
        cannot_grade(f"{command[0]} is not installed")
    try:
        return subprocess.run([program, *command[1:]], cwd=cwd or WORK, env={**os.environ, **(env or {})},
                              capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    except subprocess.TimeoutExpired:
        return subprocess.CompletedProcess(command, 124, "", "timed out")


def cannot_grade(reason):
    print(json.dumps({"cannot_grade": reason}))
    sys.exit()


def finish(**checks):
    print(json.dumps({"checks": {name.replace("_", " "): bool(value) for name, value in checks.items()}}))
