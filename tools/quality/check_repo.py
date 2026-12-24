"""Repository quality checks: Copilot customizations, samples, evaluation reports, weakened tests and published plans.

    python tools/quality/check_repo.py                      # check the files
    python tools/quality/check_repo.py --base origin/main   # also check what a change did

Needs .NET SDK 10.0.300 or later, to check that each evaluation report is about the current files.

Environment, set by the workflow from pull request labels:
    ALLOW_STALE_EVALUATION=true   prompts or policies may change without a new evaluation report,
                                  but the hashes in the report must still match
    ALLOW_TEST_CHANGES=true       evaluation cases may be removed
"""

import argparse
import importlib.util
import json
import os
import re
import subprocess
import sys
from pathlib import Path

import yaml

import check_plans
from layout import LANGUAGES, ROOT, sample_folders

AI_MARKERS = ("agent_framework", "Microsoft.Agents.AI", "azure.ai.projects", "Azure.AI.Projects",
              "Azure.AI.OpenAI", "openai")
CODE = {".py", ".cs", ".csproj", ".ts", ".js", ".toml", ".txt"}
SKIP_DIRS = {"node_modules", "bin", "obj", ".venv", ".git", "fixture", "test-results", "playwright-report"}
README_ALWAYS = ["What it shows", "Prerequisites", "Set up", "Run locally", "Limitations"]
README_AZURE = ["Deploy to Azure", "Cost", "Clean up"]
REPORT_HEADINGS = ["Verdict", "What was tested", "Results by category", "Failures", "Not tested", "How to rerun"]

errors, warnings = [], []


def report(kind, path, message):
    (errors if kind == "error" else warnings).append((path, message))


def rel(path):
    return Path(path).relative_to(ROOT).as_posix()


def files(folder):
    for path in sorted(folder.rglob("*")):
        if path.is_file() and not SKIP_DIRS & set(path.relative_to(ROOT).parts):
            yield path


def read(path):
    return path.read_text(encoding="utf-8", errors="replace")


def front_matter(path):
    match = re.match(r"---\r?\n(.*?)\r?\n---\r?\n(.*)", read(path), re.S)
    if not match:
        report("error", rel(path), "no front matter")
        return None, ""
    try:
        data = yaml.safe_load(match[1])
    except yaml.YAMLError as error:
        report("error", rel(path), f"front matter is not valid YAML: {str(error).splitlines()[0]}")
        return None, ""
    return (data if isinstance(data, dict) else {}), match[2]


def headings(text):
    text = re.sub(r"```.*?```", "", text, flags=re.S)
    return {h.strip().lower() for h in re.findall(r"^#{1,6}\s+(.+?)\s*#*$", text, re.M)}


# --- Copilot customizations -------------------------------------------------------------

def check_customizations():
    agent_files = {p.name.removesuffix(".agent.md"): p for p in (ROOT / ".github/agents").glob("*.agent.md")}
    skill_files = {p.parent.name: p for p in (ROOT / ".github/skills").glob("*/SKILL.md")}

    for name, path in agent_files.items():
        data, body = front_matter(path)
        if data is None:
            continue
        if data.get("name", name) != name:
            report("error", rel(path), f"name '{data['name']}' differs from the file name")
        if not data.get("description"):
            report("error", rel(path), "no description, so Copilot cannot choose this agent")
        if len(body) > 30000:
            report("error", rel(path), f"{len(body)} characters; keep agents under 30,000")
        tools = data.get("tools")
        if isinstance(tools, list) and "*" not in tools and "skill" not in tools:
            report("error", rel(path), "'skill' is not in tools, so this agent cannot load skills")
        handoffs = data.get("handoffs") or []
        if len(handoffs) > 5:
            report("error", rel(path), "more than five handoffs; VS Code offers at most five")
        for handoff in handoffs:
            if handoff.get("agent") not in agent_files:
                report("error", rel(path), f"handoff to unknown agent '{handoff.get('agent')}'")
        section = re.search(r"^## Skills\n(.*?)(?=^## |\Z)", body, re.S | re.M)
        for skill in re.findall(r"^- `([a-z0-9-]+)`", section[1] if section else "", re.M):
            if skill not in skill_files:
                report("error", rel(path), f"refers to unknown skill '{skill}'")

    for name, path in skill_files.items():
        data, _ = front_matter(path)
        if data is None:
            continue
        if data.get("name") != name:
            report("error", rel(path), f"name '{data.get('name')}' differs from the folder name")
        length = len(data.get("description") or "")
        if not 1 <= length <= 1024:
            report("error", rel(path), f"description has {length} characters; use 1 to 1,024")

    for path in (ROOT / ".github/instructions").rglob("*.instructions.md"):
        data, _ = front_matter(path)
        if data is not None and not data.get("applyTo"):
            report("error", rel(path), "no applyTo, so the file is never applied automatically")

    for path in (ROOT / ".github/hooks").glob("*.json"):
        try:
            json.loads(read(path))
        except json.JSONDecodeError as error:
            report("error", rel(path), f"not valid JSON: {error.msg}")

    owners = ROOT / ".github/CODEOWNERS"
    if owners.exists() and "@YOUR-GITHUB-NAME" in read(owners):
        report("warning", rel(owners), "replace @YOUR-GITHUB-NAME, or code owner reviews do nothing")


# --- Folders ----------------------------------------------------------------------------

# The top-level folders that aren't for samples. The other checks don't look for samples in them.
OWN_FOLDERS = {"benchmarks", "docs", "tools"}


def can_reach_ci(folder):
    """Whether Git tracks a file in the folder, or would add one. Without Git, any file counts."""
    if not any(path.is_file() for path in folder.rglob("*")):
        return False
    return git("ls-files", "--cached", "--others", "--exclude-standard", "--", folder.name) != ""


def check_folders():
    """Fails for an unknown top-level folder, because the other checks would silently skip a sample in it."""
    for folder in sorted(p for p in ROOT.iterdir() if p.is_dir() and not p.name.startswith(".")):
        if folder.name not in OWN_FOLDERS and folder.name not in LANGUAGES and can_reach_ci(folder):
            report("error", folder.name,
                   "unknown top-level folder, so samples in it aren't checked; add it to LANGUAGES in "
                   "tools/quality/layout.py and follow \"Layout\" in AGENTS.md, or, if it isn't for samples, "
                   "add it to OWN_FOLDERS in tools/quality/check_repo.py")


# --- Samples ----------------------------------------------------------------------------

def load_case_checker():
    path = ROOT / ".github/skills/agent-evaluation/check_cases.py"
    spec = importlib.util.spec_from_file_location("check_cases", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def uses_ai(sample):
    return any(marker in read(p) for p in files(sample)
               if p.suffix in CODE and "evals" not in p.parts for marker in AI_MARKERS)


def check_samples():
    samples = list(sample_folders())
    if not samples:
        return
    cases = load_case_checker()
    catalog = read(ROOT / "README.md") if (ROOT / "README.md").exists() else ""

    for sample in samples:
        if rel(sample) not in catalog:
            report("error", "README.md", f"the sample catalog does not link to {rel(sample)}")
        contents = list(files(sample))

        readme = sample / "README.md"
        if not readme.exists():
            report("error", rel(sample), "no README.md")
        else:
            needed = list(README_ALWAYS)
            if any(p.suffix == ".bicep" for p in contents):
                needed += README_AZURE
            missing = [h for h in needed if h.lower() not in headings(read(readme))]
            if missing:
                report("error", rel(readme), f"missing sections: {', '.join(missing)}")

        if uses_ai(sample):
            case_file, result = sample / "evals/cases.jsonl", sample / "evals/REPORT.md"
            if not case_file.exists():
                report("error", rel(sample), "uses an AI model but has no evals/cases.jsonl")
            else:
                found, notes, _ = cases.check(case_file)
                for message in found:
                    report("error", rel(case_file), message)
                for message in notes:
                    report("warning", rel(case_file), message)
            if not result.exists():
                report("error", rel(sample), "uses an AI model but has no evals/REPORT.md")
            else:
                missing = [h for h in REPORT_HEADINGS if h.lower() not in headings(read(result))]
                if missing:
                    report("error", rel(result), f"missing sections: {', '.join(missing)}")
                verdict = re.search(r"^##\s+Verdict\s*\n(.*?)(?=^##\s|\Z)", read(result), re.S | re.M | re.I)
                text = (verdict[1] if verdict else "").strip().lower()
                if text.startswith("fail"):
                    report("error", rel(result), "the latest evaluation verdict is fail")
                elif not text or "not yet evaluated" in text:
                    report("warning", rel(result), "this sample has not been evaluated yet")


# --- Evaluation reports -----------------------------------------------------------------

EVALUATION_CHECKER = Path(__file__).resolve().parent / "check_evaluations.cs"


def samples_to_evaluate():
    return [sample for sample in sample_folders() if (sample / "evals").is_dir() or uses_ai(sample)]


def check_evaluations(samples):
    """Fails when a report isn't about the current files. Only the C# checker calculates the hashes."""
    if not samples:
        return
    found, unexpected, failure = {rel(sample): [] for sample in samples}, [], None
    try:
        result = subprocess.run(["dotnet", "run", "--file", str(EVALUATION_CHECKER), "--", *found], cwd=ROOT,
                                capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
    except (OSError, subprocess.TimeoutExpired) as error:
        failure = str(error)
    else:
        for line in result.stdout.splitlines():
            sample, tab, message = line.partition("\t")
            if tab and sample in found:
                found[sample].append(message)
            else:
                unexpected.append(line)
        # Passes only on proof: one OK line or some problems for every sample, and the exit code that goes with them.
        proven = all(lines == ["OK"] or (lines and "OK" not in lines) for lines in found.values())
        stale = any(lines != ["OK"] for lines in found.values())
        if unexpected or not proven or result.returncode != (3 if stale else 0):
            details = unexpected or result.stderr.strip().splitlines()[-1:]
            failure = ": ".join([f"exit code {result.returncode}", *details[:1]])

    if failure:
        report("error", "tools/quality/check_evaluations.cs",
               f"couldn't run, so no evaluation report was checked; it needs .NET SDK 10.0.300 or later ({failure})")
        return
    for sample, lines in found.items():
        for message in lines:
            if message != "OK":
                report("error", f"{sample}/evals/REPORT.md", message)


# --- Weakened tests ---------------------------------------------------------------------

ONLY = re.compile(r"\b(?:test|it|describe)(?:\.describe)?\.only\s*\(")
SKIPPED = [
    ({".ts", ".js", ".tsx"}, re.compile(r"\b(?:test|it|describe)(?:\.describe)?\.(?:skip|fixme)\s*\(")),
    # SkipUnless and SkipWhen run the test when a condition is met, such as an opt-in variable.
    ({".cs"}, re.compile(r"\[\s*(?:Fact|Theory)\s*\((?![^\]]*\bSkip(?:Unless|When)\s*=).*\bSkip\s*=|\[\s*Ignore\b")),
    ({".py"}, re.compile(r"@pytest\.mark\.(?:skip|xfail)\b|\bpytest\.skip\s*\(")),
]
ISSUE = re.compile(r"(?:https?://\S+/issues/\d+|#\d+)")


def check_weakened_tests():
    for folder in [ROOT / language for language in LANGUAGES] + [ROOT / "tests"]:
        if not folder.is_dir():
            continue
        for path in files(folder):
            for suffixes, pattern in SKIPPED:
                if path.suffix not in suffixes:
                    continue
                lines = read(path).splitlines()
                for number, line in enumerate(lines, 1):
                    if path.suffix != ".cs" and path.suffix != ".py" and ONLY.search(line):
                        report("error", f"{rel(path)}:{number}", "test.only stops every other test from running")
                    if pattern.search(line) and not ISSUE.search(line + (lines[number - 2] if number > 1 else "")):
                        report("error", f"{rel(path)}:{number}", "skipped test without an issue link")


# --- Links ------------------------------------------------------------------------------

def check_links():
    candidates = [p for p in ROOT.glob("*.md")]
    for folder in ("docs", *LANGUAGES, ".github", "benchmarks"):
        if (ROOT / folder).is_dir():
            candidates += [p for p in files(ROOT / folder) if p.suffix == ".md"]
    for path in candidates:
        # Without code, but with its line breaks, so that the line numbers stay right.
        text = re.sub(r"```.*?```|`[^`\n]*`", lambda code: "\n" * code[0].count("\n"), read(path), flags=re.S)
        for link in re.finditer(r"\]\(([^)\s]+)\)", text):
            target = link[1].split("#")[0]
            if not target or re.match(r"[a-z][a-z0-9+.-]*:", target, re.I) or "<" in target:
                continue
            base = ROOT if target.startswith("/") else path.parent
            if (base / target.lstrip("/")).exists():
                continue
            if rel(path).startswith(f"{check_plans.FOLDER}/"):
                line = text.count("\n", 0, link.start()) + 1
                report("error", f"{check_plans.shown(path, ROOT)}:{line}",
                       "broken link; its target isn't shown, because it can hold private data and logs are public")
            else:
                report("error", rel(path), f"broken link: {target}")


# --- Published plans --------------------------------------------------------------------

def check_published_plans():
    for place, message in check_plans.find(ROOT):
        report("error", place, message)


# --- What a change did ------------------------------------------------------------------

def git(*args):
    try:
        result = subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True, encoding="utf-8")
    except OSError:
        return None  # Git isn't installed
    return result.stdout if result.returncode == 0 else None


def check_change(base):
    listing = git("diff", "--name-only", "--no-renames", f"{base}...HEAD")
    if listing is None:
        report("error", base, "cannot compare with this base; fetch it first")
        return
    changed = listing.splitlines()
    by_sample = {}
    sample_path = re.compile(rf"((?:{'|'.join(map(re.escape, LANGUAGES))})/[^/]+)/(.+)")
    for path in changed:
        match = sample_path.fullmatch(path)
        if match:
            by_sample.setdefault(match[1], set()).add(match[2])

    for folder, paths in sorted(by_sample.items()):
        if not (ROOT / folder).is_dir():
            continue  # the sample was deleted
        behaviour = [p for p in paths if p.startswith(("prompts/", "policies/"))]
        if behaviour and "evals/REPORT.md" not in paths:
            kind = "warning" if os.environ.get("ALLOW_STALE_EVALUATION") == "true" else "error"
            report(kind, folder, f"{behaviour[0]} changed but evals/REPORT.md did not; rerun the evaluation")
        code = [p for p in paths if not p.startswith(("evals/", "e2e/")) and not p.endswith(".md")]
        if code and "README.md" not in paths:
            report("warning", folder, "code changed but the README did not; check that it still matches")

        if "evals/cases.jsonl" in paths:
            before = case_ids(git("show", f"{base}:{folder}/evals/cases.jsonl") or "")
            current = ROOT / folder / "evals/cases.jsonl"
            removed = before - case_ids(read(current) if current.exists() else "")
            if removed:
                kind = "warning" if os.environ.get("ALLOW_TEST_CHANGES") == "true" else "error"
                report(kind, folder, f"evaluation cases removed: {', '.join(sorted(removed)[:5])}")


def case_ids(text):
    found = set()
    for line in text.splitlines():
        try:
            found.add(str(json.loads(line)["id"]))
        except (json.JSONDecodeError, KeyError, TypeError):
            pass
    return found


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--base", help="compare with this Git reference")
    args = parser.parse_args()

    check_customizations()
    check_folders()
    check_samples()
    check_evaluations(samples_to_evaluate())
    check_weakened_tests()
    check_links()
    check_published_plans()
    if args.base:
        check_change(args.base)

    in_actions = os.environ.get("GITHUB_ACTIONS") == "true"
    for kind, found in (("error", errors), ("warning", warnings)):
        for path, message in found:
            if in_actions:
                file, _, line = path.partition(":")
                print(f"::{kind} file={file}{',line=' + line if line else ''}::{path}: {message}")
            else:
                print(f"{kind.upper():<8}{path}: {message}")
    print(f"\n{len(errors)} errors, {len(warnings)} warnings")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
