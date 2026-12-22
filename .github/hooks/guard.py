"""Copilot preToolUse hook: stops or questions risky tool calls.

- "deny": an agent writes outside the folders its role allows.
- "ask":  a command may change Azure, a cluster, shared Git history, or a quality gate.
          Where nobody can answer (cloud agent, scripted runs), "ask" means "deny".

This catches mistakes. It is not a security boundary: a script can hide what it does, and
folder limits do not cover files written by shell commands. Limit Azure access with read-only
roles, and protect the main branch.
"""

import json
import re
import shlex
import sys
from fnmatch import fnmatch
from pathlib import Path

# Folders each agent may write to when it runs as a subagent. Agents not listed are not limited.
# Samples live in <language>/<name>/, so "*/*/evals/*" is a sample's evaluation folder.
WRITE_LIMITS = {
    "azure-architect": ["docs/*"],
    "agent-evaluator": ["*/*/evals/*", ".github/workflows/*"],
    "e2e-tester": ["*/*/e2e/*", "*/*/tests/*.E2ETests/*", ".github/workflows/*"],
}
# Paths an agent must not write to: those who build an agent do not edit its tests.
WRITE_BLOCKS = {
    "ml-engineer": ["*/*/evals/*"],
    "csharp-expert": ["*/*/evals/*", "*/*/e2e/*"],
}
# Files that define the gates. Changing them always needs a person.
PROTECTED = [
    ".github/hooks/*",
    ".github/workflows/quality-gates.yml",
    ".github/CODEOWNERS",
    "tools/quality/*",
    "benchmarks/*",
]

AZ_READ = {"list", "show", "validate", "what-if", "lint", "build", "query", "version", "find", "exists",
           "wait", "help", "login", "build-params", "decompile", "format", "restore"}
AZ_SECRET = re.compile(r"\baz\s+keyvault\s+secret\s+(show|download)\b|\bkeys?\s+list\b|list-keys|"
                       r"connection-string|get-access-token|listkeys", re.I)
KUBECTL_READ = {"get", "describe", "logs", "top", "explain", "version", "diff", "api-resources", "cluster-info",
                "wait"}
AZD_CHANGE = {"up", "down", "deploy", "provision"}


def decide_command(command):
    """Returns a reason to ask first, or None."""
    if AZ_SECRET.search(command):
        return "This command can print a secret or an access token."
    # Split on operators and substitutions, so that each part is checked.
    for part in re.split(r"&&|\|\||[;|&\n`]|\$\(|\)", command):
        try:
            words = shlex.split(part, comments=True)
        except ValueError:
            words = part.split()
        while words and (re.fullmatch(r"\w+=.*", words[0]) or words[0] in {"sudo", "env", "time", "command", "exec"}):
            words = words[1:]
        if not words:
            continue
        program = re.sub(r"\.(exe|cmd)$", "", Path(words[0].replace("\\", "/")).name.lower())
        plain = []
        for word in words[1:]:
            if word.startswith("-"):
                break
            plain.append(word)
        flags = {word for word in words[1:] if word.startswith("-")}

        if program == "az" and not flags & {"-h", "--help"}:
            if plain[:1] == ["rest"]:
                text = part.lower()
                if re.search(r"(--method|-m)[ =]+(post|put|patch|delete)", text):
                    return "This Azure REST call can change resources."
            elif plain and not AZ_READ & set(plain) and plain[-1] not in {"account", "query"} \
                    and not plain[-1].startswith(("list-", "show-", "get-")):
                return f"`az {' '.join(plain)}` can change Azure resources or settings."
        elif program == "azd" and AZD_CHANGE & set(plain):
            return f"`azd {' '.join(plain)}` changes Azure resources."
        elif program in {"kubectl", "helm"}:
            verb = plain[0] if plain else ""
            if program == "kubectl" and verb and verb not in KUBECTL_READ:
                return f"`kubectl {verb}` can change the cluster."
            if program == "helm" and verb in {"install", "upgrade", "uninstall", "delete", "rollback"}:
                return f"`helm {verb}` changes the cluster."
        elif program == "terraform" and set(plain) & {"apply", "destroy", "import"}:
            return "This Terraform command changes resources."
        elif program == "git":
            rest = words[1:]
            if "push" in rest and (flags & {"--force", "-f", "--force-with-lease", "--mirror", "--delete"}
                                   or any(word.startswith("+") for word in rest)):
                return "This push can overwrite or delete shared history."
            if "reset" in rest and "--hard" in rest:
                return "`git reset --hard` discards uncommitted work."
    return None


def written_paths(tool, args):
    if tool == "apply_patch":
        text = args if isinstance(args, str) else " ".join(str(v) for v in args.values())
        return re.findall(r"^\*\*\* (?:Add|Update|Delete) File: (.+)$|^\*\*\* Move to: (.+)$", text, re.M)
    if not isinstance(args, dict) or args.get("command") == "view":
        return []
    path = args.get("path") or args.get("file_path")
    return [path] if path else []


def relative(path, root):
    root = Path(root).resolve()
    target = Path(path)
    target = (target if target.is_absolute() else root / target).resolve()
    try:
        return target.relative_to(root).as_posix()
    except ValueError:
        return None  # outside the repository; Copilot's own path rules apply


def matches(path, patterns):
    return any(fnmatch(path, pattern) for pattern in patterns)


def inside(path, patterns):
    """Like matches, but `*` stays within one folder name, so a limit covers only the folder it names."""
    have = path.split("/")
    return any(len(have) >= len(want) and all(map(fnmatch, have, want))
               for want in (pattern.split("/") for pattern in patterns))


def decide(event):
    """Returns (decision, reason), or None to let the normal rules apply."""
    tool, args = event.get("toolName", ""), event.get("toolArgs")
    if isinstance(args, str) and tool != "apply_patch":
        try:
            args = json.loads(args)
        except json.JSONDecodeError:
            args = {"command": args}
    args = args if args is not None else {}

    if tool in {"bash", "powershell"}:
        reason = decide_command(str(args.get("command", "")))
        return ("ask", reason) if reason else None

    agent = event.get("agentType", "")
    ask = None  # returned last, so that a protected file does not hide a forbidden one after it
    for found in written_paths(tool, args):
        raw = next(filter(None, found)) if isinstance(found, tuple) else found
        path = relative(raw.strip(), event.get("cwd", "."))
        if path is None:
            if agent in WRITE_LIMITS:
                return "deny", f"{agent} may write only inside this repository."
            continue
        if agent in WRITE_LIMITS and not inside(path, WRITE_LIMITS[agent]):
            return "deny", (f"{agent} may write only to {', '.join(WRITE_LIMITS[agent])}. "
                            f"Report the change needed in {path}, and let the agent that owns it make it.")
        if matches(path, WRITE_BLOCKS.get(agent, [])):
            return "deny", f"{agent} may not edit {path}. Say which test is wrong and why; its owner decides."
        if matches(path, PROTECTED) and not ask:
            ask = "ask", f"{path} is part of the quality gates or the benchmark. A person must approve changes to it."
    return ask


def main():
    # utf-8-sig, because Windows PowerShell can add a byte order mark
    event = json.loads(sys.stdin.buffer.read().decode("utf-8-sig"))
    result = decide(event)
    if result:
        print(json.dumps({"permissionDecision": result[0], "permissionDecisionReason": result[1]}))


if __name__ == "__main__":
    main()
