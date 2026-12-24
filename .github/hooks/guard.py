"""Copilot preToolUse hook: stops or questions risky tool calls.

- "deny": an agent writes outside the folders its role allows.
- "ask":  a command may change Azure, a cluster, shared Git history, the main branch, something
          shared on GitHub, or a quality gate, or it may start a paid run.
          Where nobody can answer (cloud agent, scripted runs), "ask" means "deny".

This catches mistakes. It is not a security boundary: a script or a body file can hide what it
does, and folder limits do not cover files written by shell commands. Limit Azure access with
read-only roles, and protect the main branch.

Commands are also split inside quotes, so text that mentions a command can cause a question.
Put such text in a file, for example with `gh pr comment --body-file`.
"""

import json
import re
import shlex
import subprocess
import sys
from fnmatch import fnmatch
from functools import cache
from itertools import takewhile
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

AZ_READ = {"list", "show", "validate", "what-if", "query", "version", "find", "exists", "wait", "help", "login"}
AZ_BICEP_READ = {"lint", "build", "build-params", "decompile", "format", "restore"}
AZ_SECRET = re.compile(r"\baz\s+keyvault\s+secret\s+(show|download)\b|\bkeys?\s+list\b|list-keys|"
                       r"connection-string|get-access-token|listkeys", re.I)
AZ_PRINTS_SECRET = re.compile(r"keyvault secret (show|download)\b|containerapp (job )?secret show\b|"
                              r"(webapp|functionapp) config appsettings list\b")
KUBECTL_READ = {"get", "describe", "logs", "top", "explain", "version", "diff", "api-resources", "cluster-info",
                "wait"}
KUBECTL_CHANGE = {"delete", "apply", "create", "replace", "patch", "edit", "scale", "autoscale", "rollout", "set",
                  "label", "annotate", "expose", "run", "exec", "cp", "drain", "cordon", "uncordon", "taint"}
HELM_CHANGE = {"install", "upgrade", "uninstall", "delete", "rollback"}
AZD_CHANGE = {"up", "down", "deploy", "provision"}
# Options that can stand before the verb and whose value is the next word.
LEADING_VALUES = {
    "az": {"--subscription", "-o", "--output", "--query"},
    "azd": {"-C", "--cwd", "-e", "--environment"},
    "kubectl": {"-n", "--namespace", "--context", "--cluster", "--user", "--kubeconfig", "-s", "--server", "--token",
                "--as", "--as-group", "--request-timeout", "-v"},
    "helm": {"-n", "--namespace", "--kube-context", "--kubeconfig", "--kube-apiserver", "--kube-token"},
}

# A hook that times out lets the command through, so a command that takes too long to check asks instead.
LONGEST = 52_000
MOST_FOLDERS = 2  # Git starts once for each, for at most two seconds
# Words that can stand before a command, and the options of these programs whose value is the next word.
KEYWORDS = {"then", "do", "else", "elif", "if", "while", "until", "!"}
WRAPPERS = {
    "command": set(),
    "env": {"-u", "--unset", "-C", "--chdir"},
    "exec": {"-a"},
    "nice": {"-n", "--adjustment"},
    "nohup": set(),
    "npx": {"-p", "--package"},
    "sudo": {"-u", "--user", "-g", "--group", "-h", "--host", "-p", "--prompt", "-C", "-D", "--chdir", "-R", "-T"},
    "time": {"-f", "--format", "-o", "--output"},
    "timeout": {"-k", "--kill-after", "-s", "--signal"},
    "xargs": {"-a", "--arg-file", "-d", "--delimiter", "-E", "-I", "-L", "--max-lines", "-n", "--max-args",
              "-P", "--max-procs", "-s", "--max-chars"},
}
CURRENT_BRANCH = re.compile(r"\"?\$\(git (branch --show-current|rev-parse --abbrev-ref HEAD)\)\"?")
SEPARATOR = re.compile(r"&&|\|\||[;|&\n`]|\$\(|\)")
# Quoted text, substitutions and comments, or else (group 1) a separator between them.
OUTSIDE_QUOTES = re.compile(r"""\\[^\w\s]|'[^']*'|"(?:\\.|[^"\\]++)*+"|`[^`]*`|\$\((?:[^()]++|\([^()]*+\))*+\)"""
                            r"""|(?<![^\s;|&()])\#[^\n]*|(&&|\|\||[;|&\n])""", re.S)
LIVE_TESTS = re.compile(r"CLUBRUNCOACH_E2E_LIVE[^\w\n]+(value[^\w\n]+)?(1|true)\b", re.I)
# Git's own options, and the options of `git push`, whose value is the next word.
GIT_VALUES = {"-C", "-c", "--git-dir", "--work-tree", "--namespace", "--config-env"}
PUSH_VALUES = {"-o", "--push-option", "--receive-pack", "--exec"}
CHANGE_FOLDER = {"cd", "chdir", "pushd", "popd", "sl", "set-location", "push-location", "pop-location"}
# What `gh` may do without a question: these subcommands of these commands, and the pairs in GH_ALLOWED.
GH_READ = {"view", "list", "status", "diff", "checks", "watch", "download"}
GH_READ_OF = {"pr", "issue", "run", "workflow", "repo", "release", "label", "cache", "ruleset"}
GH_ALLOWED = {"auth status", "pr create", "pr comment", "pr checkout", "issue create", "issue comment", "repo clone"}
# These start an agent run, or change what someone said.
GH_STARTS_OR_REWRITES = re.compile(r"@copilot|--assignee|--edit-last|--delete-last", re.I)
# The quality gates allow a pull request with one of these labels to skip a check.
GH_RELAXES_GATE = re.compile(r"""(?<!\S)(--label|-[defw]*l)[\s=]*["']?[^"'\n;|&]{0,200}?"""
                             r"""(test-change-approved|evaluation-not-needed)\b""", re.I)


def current_branch(folder):
    """Returns the branch checked out in a folder, or None if it can't be read. The tests replace this."""
    try:
        done = subprocess.run(["git", "-C", folder, "branch", "--show-current"], stdin=subprocess.DEVNULL,
                              capture_output=True, encoding="utf-8", errors="replace", timeout=2, check=False)
    except (OSError, ValueError, subprocess.SubprocessError):
        return None
    return done.stdout.strip() or None


def git_command(words, folder):
    """Skips Git's own options. Returns the subcommand, its arguments and Git's folder, or None if it is unclear."""
    while words and words[0].startswith("-"):
        if words[0] == "-C" and folder:
            folder = str(Path(folder, *words[1:2]))
        elif words[0].startswith(("--git-dir", "--work-tree")):
            folder = None
        words = words[2 if words[0] in GIT_VALUES else 1:]
    return "".join(words[:1]), words[1:], folder


def push_reason(args, folder, read_branch):
    if any(re.fullmatch(r"--(all|branches|mirror|prune|delete)|-[a-z]*[df][a-z]*", word) for word in args):
        return "This push can change `main`, or overwrite or delete a branch."
    names = [word for before, word in zip(["", *args], args) if word[:1] != "-" and before not in PUSH_VALUES]
    for name in names[1:] or ["HEAD"]:  # the first name is the remote
        source, _, target = name.lstrip("+").partition(":")
        if not source:
            return "This push deletes a branch, or pushes every matching branch."
        branch = re.sub(r"^(refs/)?heads/", "", target or source)
        if branch.upper() in {"HEAD", "@"}:
            branch = read_branch(folder)
            if not branch:
                return "This may push to `main`. Name the branch: `git push origin <branch>`."
        if branch == "main":
            return "This pushes to `main`."
        if re.search(r"[$*]", branch):
            return "This may push to `main`. Write the branch name in full."
    return None


def gh_api_reason(words):
    methods, fields = [], False
    for word, following in zip(words, [*words[1:], ""]):
        option, _, value = word.partition("=")
        if option == "--method":
            methods.append(value or following)
        elif re.match(r"-i?X", word):
            methods.append(word.partition("X")[2].lstrip("=") or following)
        elif option in {"--field", "--raw-field", "--input"} or re.match(r"-i?[fF]", word):
            fields = True
    if any(method.strip(")}\"'").upper() != "GET" for method in methods) or (fields and not methods):
        return "This GitHub API call can change something. To read with fields, add `--method GET`."
    return None


def gh_reason(words, starts_or_rewrites, relaxes_gate):
    words = [word for before, word in zip(["", *words], words)
             if before not in {"-R", "--repo"} and not word.startswith(("-R", "--repo"))]
    if not words or "--help" in words or words[0] == "--version":
        return None
    name = " ".join(words[:2])
    if words[0] == "api":
        return gh_api_reason(words)
    if words[0] == "search" or (words[0] in GH_READ_OF and GH_READ & set(words[1:2])):
        return None
    if name not in GH_ALLOWED:
        return f"`gh {name}` can change something shared on GitHub, or print a secret."
    if name == "auth status" and any(re.match(r"--show-token|-[a-z]*t", word) for word in words):
        return "This command can print a secret or an access token."
    if name in {"pr create", "pr comment", "issue create", "issue comment"} \
            and (starts_or_rewrites or any(re.match(r"-[defw]*a", word) for word in words)):
        return "This can start an agent run, assign someone, or change an earlier comment."
    if name == "pr create" and relaxes_gate:
        return "This label relaxes a gate: with it, the quality gates skip a check."
    return None


@cache
def program_name(word):
    return re.sub(r"\.(exe|cmd|bat|ps1)$", "", Path(word.replace("\\", "/")).name.lower())


def skip_options(words, at, values):
    while at < len(words) and words[at].startswith("-"):
        at += 2 if words[at] in values else 1
    return at


def unwrap(words):
    """Drops what can stand before a command: variables, keywords, and wrappers with their options."""
    at = 0
    while at < len(words):
        name = program_name(words[at])
        if name == "command" and words[at + 1:at + 2] in (["-v"], ["-V"]):
            return []  # it only prints where the program is
        if name in WRAPPERS:
            at = skip_options(words, at + 1, WRAPPERS[name])
            at += name == "timeout"  # the duration
        elif words[at] in KEYWORDS or re.fullmatch(r"\w+=.*", words[at]):
            at += 1
        else:
            break
    return words[at:]


def verb_words(words, program):
    """Returns the words before the first option, after skipping options that stand before the verb."""
    at = skip_options(words, 1, LEADING_VALUES.get(program, set()))
    leading = words[1:at]
    if {"-h", "--help", "-help", "--version"} & set(leading):
        return []
    if program != "az" and leading and leading[-1].startswith("-") and "=" not in leading[-1]:
        # That option may take the next word, so look for a verb that changes something.
        changes = KUBECTL_CHANGE | HELM_CHANGE | AZD_CHANGE | {"destroy", "import"}
        return [word for word in words[at:] if word in changes]
    return list(takewhile(lambda word: not word.startswith("-"), words[at:]))


def change_reason(words, part):
    """The rules for Azure, clusters and Git history."""
    program = program_name(words[0])
    plain = verb_words(words, program)
    flags = {word.partition("=")[0] for word in words[1:] if word.startswith("-")}

    if program == "az" and not flags & {"-h", "--help"}:
        if plain[:1] == ["rest"]:
            text = part.lower()
            if re.search(r"(--method|-m)[ =]+[\"']?(post|put|patch|delete)", text):
                return "This Azure REST call can change resources."
        elif AZ_PRINTS_SECRET.match(" ".join(plain)) or "--show-values" in flags:
            return "This command can print a secret or an access token."
        elif plain and not (AZ_READ | AZ_BICEP_READ if plain[0] == "bicep" else AZ_READ) & set(plain) and plain[-1] not in {"account", "query"} \
                and not plain[-1].startswith(("list-", "show-", "get-")):
            return f"`az {' '.join(plain)}` can change Azure resources or settings."
    elif program == "azd" and AZD_CHANGE & set(plain):
        return f"`azd {' '.join(plain)}` changes Azure resources."
    elif program in {"kubectl", "helm"}:
        verb = plain[0] if plain else ""
        if program == "kubectl" and verb and verb not in KUBECTL_READ:
            return f"`kubectl {verb}` can change the cluster."
        if program == "helm" and verb in HELM_CHANGE:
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


class Checker:
    """The rules for paid runs, pushes and GitHub. Works out once what needs Git or the whole command."""

    def __init__(self, command, cwd):
        self.cwd = cwd
        self.branches = {}
        self.checked = {}  # (part, folder before it) to the folder after it; the readings share most parts
        self.confirms_cost = "--confirm-cost" in command
        self.in_benchmarks = "benchmarks" in f"{cwd} {command}".lower()
        self.starts_or_rewrites = bool(GH_STARTS_OR_REWRITES.search(command))
        self.relaxes_gate = bool(GH_RELAXES_GATE.search(command))
        self.pipes_to_copilot = bool(re.search(r"\|\s+copilot\s*[)`]", command))

    def branch(self, folder):
        if folder and folder not in self.branches and len(self.branches) < MOST_FOLDERS:
            self.branches[folder] = current_branch(folder)
        return self.branches.get(folder)

    def reason(self, parts, splits_quotes):
        folder = self.cwd  # None after a command that can change the folder or the branch
        for part in parts:
            if (part, folder) in self.checked:
                folder = self.checked[part, folder]
                continue
            before = folder
            for text, words in starts(part):
                words = unwrap(words)
                if not words:
                    continue
                reason = change_reason(words, text) or self.paid_reason(words, splits_quotes) or self.shared_reason(words, folder)
                if reason:
                    return reason
                if moves(words):
                    folder = None
            self.checked[part, before] = folder
        return None

    def paid_reason(self, words, splits_quotes):
        program = program_name(words[0])
        if splits_quotes and not words[1:] and not (program == "copilot" and self.pipes_to_copilot):
            return None  # a name alone is probably quoted text; the reading that keeps quotes finds the real ones
        if program in {"dotnet", "run.cs"} and self.confirms_cost:
            return "This starts a live evaluation, which is billed."
        prompt = any(re.match(r"--prompt|-[a-z]*p", word) for word in words)
        if program.split("@")[0] == "copilot":
            # A sentence can start with "Copilot", for example in a here-string.
            sentence = words[0] == "Copilot" and words[1:] and not words[1].startswith("-")
            if prompt or not (sentence or words[1:] in (["--version"], ["--help"])):
                return "This starts another Copilot run, which is billed."
        elif prompt and any(word.startswith("@github/copilot") for word in words):
            return "This starts another Copilot run, which is billed."
        if self.in_benchmarks and re.fullmatch(r"run\.py|pythonw?[\d.]*|py|uv|\$.*", program) \
                and any(re.fullmatch(r"(.*/)?run\.py|benchmarks\.run", word, re.I | re.S) for word in words) \
                and not {"--list", "--dry-run", "--help", "-h"} & set(words) and words[1:3] != ["-m", "py_compile"]:
            return "This runs the benchmark, which is billed."
        return None

    def shared_reason(self, words, folder):
        program = program_name(words[0])
        if program == "gh":
            return gh_reason(words[1:], self.starts_or_rewrites, self.relaxes_gate)
        if program == "git":
            subcommand, args, folder = git_command(words[1:], folder)
            if subcommand == "push":
                return push_reason(args, folder, self.branch)
            if subcommand == "clean" and any(re.match(r"--force|-[a-zA-Z]*f", word) for word in args):
                return "`git clean` with force deletes files that Git can't restore."
        return None


def moves(words):
    """Whether a command can change the folder or the branch for the ones after it."""
    program = program_name(words[0])
    return program in CHANGE_FOLDER or (program == "gh" and "checkout" in words) \
        or (program == "git" and git_command(words[1:], None)[0] in {"switch", "checkout"})


def split_outside_quotes(text):
    """Splits on separators outside quotes and drops comments, so that each call keeps all its options."""
    parts, start = [], 0
    for found in OUTSIDE_QUOTES.finditer(text):
        if found[1] or found[0].startswith("#"):
            parts.append(text[start:found.start()])
            start = found.end()
    return [*parts, text[start:]]


def split_words(part):
    """Returns the words of one part of a command, without a leading `$x =` and without redirections."""
    # The `=` stays before a quote, because `$x = 'text'` runs nothing.
    part = re.sub(r"^\s*(\[[\w.]+\])?\$[\w:.]+\s*\+?(=\s*(?=[^\s\"'])|(?==))", "", part)
    try:
        words = shlex.split(part)
    except ValueError:
        words = part.split()
    kept, before = [], ""
    for word in words:
        text = re.sub(r"(^[\d*])?>.*", "", word, flags=re.S)
        if text and not re.fullmatch(r"[\d*]?>>?", before):
            kept.append(text)
        before = word
    return kept


def without_quotes(words):
    """Drops quotes left by a split inside quoted text. A first word that keeps one is text, not a program."""
    return [*words[:1], *(word.strip("\"'") for word in words[1:] if word.strip("\"'"))]


def starts(part):
    """Yields the text and words from each place where a command can start: first, and after `{` or `(`."""
    words = split_words(part)
    yield part, without_quotes(words)
    for index, word in enumerate(words):
        bracket = max(word.rfind("{"), word.rfind("("))
        if bracket < 0 or re.search(r"[\"']", word[:bracket]) or words[index:index + 2] == ["{", "{"]:
            continue
        inner = [word[bracket + 1:], *(item.rstrip("})") for item in words[index + 1:index + 50])]
        inner = without_quotes([item for item in inner if item])
        yield " ".join(inner), inner


def as_written_reason(command):
    """The rules for Azure, clusters and Git history, on the command exactly as it was written."""
    for part in dict.fromkeys(SEPARATOR.split(command)):
        try:
            words = unwrap(shlex.split(part, comments=True))
        except ValueError:
            words = unwrap(part.split())
        reason = change_reason(words, part) if words else None
        if reason:
            return reason
    return None


def readings(command, joined, line_end):
    """Yields the parts of a command, and whether quotes were split, with continued lines joined and apart."""
    apart = line_end.sub("\0\n", command.replace("\0", " "))
    texts = []
    for text in dict.fromkeys((joined.replace("\0", " "), apart)):
        text = re.sub(r"[\d*]?>&\d", " ", text).replace("&>", " >")  # such as 2>&1
        text = re.sub(r"\\(?=[\w.])", "/", text)
        texts.append(CURRENT_BRANCH.sub("HEAD", text))
    # The reading that keeps quotes comes first: the other one is less strict, and skips parts already checked.
    yield from ((complete(split_outside_quotes(text)), False) for text in texts)
    yield from ((complete([re.sub(r"(?<!\S)#.*", "", part) for part in SEPARATOR.split(text)]), True)
                for text in texts)


def complete(parts):
    """Drops both halves of a call that ends in \\0 and continues on the next line. The joined text has all of it."""
    return [part for before, part in zip(["", *parts], parts) if not part.endswith("\0") and not before.endswith("\0")]


def decide_command(command, cwd=".", shell="bash"):
    """Returns a reason to ask first, or None."""
    if len(command) > LONGEST:
        return "This command is too long to check. Write long text to a file with the edit tool first."
    # A line can end in a comment or a path that only looks continued, so both readings count.
    line_end = re.compile(("`" if shell == "powershell" else r"(?<!\\)\\") + r"\r?\n")
    joined = line_end.sub(" ", command)
    for text in (command, joined):
        if AZ_SECRET.search(text):
            return "This command can print a secret or an access token."
        if LIVE_TESTS.search(text):
            return "This turns on the live tests, which are billed."
    checker = Checker(command, cwd)
    return as_written_reason(command) or next(
        filter(None, (checker.reason(*reading) for reading in readings(command, joined, line_end))), None)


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
        command = args.get("command", "") if isinstance(args, dict) else args
        reason = decide_command(str(command), str(event.get("cwd") or "."), tool)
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
