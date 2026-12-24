"""Fails for private data in published plans: every text file below docs/plans/.

    python tools/quality/check_plans.py

Run it before each commit of a plan. It uses only the standard library, so it also runs where the packages
and the .NET SDK that check_repo.py needs are missing.

Each finding is one line: the file, the line and the kind. The text itself is never shown, because the logs of a
public repository are public. If a file or folder name is private, the folder above it is shown instead.
The exit code is 1 if there are findings. check_repo.py reports the same findings as errors.
"""

import re
import sys
from collections.abc import Iterator
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FOLDER = "docs/plans"

# A path or token can follow an escaped new line in JSON, such as "\n/home/name".
ESCAPE = r"(?<=\\[nrt])"
SLASH = r"(?:[\\/]|%5C|%2F)+"
LABEL = r"[a-z0-9][a-z0-9-]*"
DOMAIN_END = r"(?![a-z0-9-]|\.[a-z0-9])"
# Domains reserved for examples (RFC 2606), so no real account can use one.
EXAMPLE_DOMAIN = r"(?:[\w-]+\.)*(?:example\.(?:com|net|org)|example|invalid|test|localhost)" + DOMAIN_END
NOREPLY_DOMAIN = r"(?:[\w-]+\.)*noreply\.github\.com" + DOMAIN_END
AZURE_SERVICE = (r"(?:(?:openai|cognitiveservices|services\.ai)\.azure\.com"
                 r"|(?:search|blob\.core|database)\.windows\.net"
                 r"|vault\.azure\.net|azurewebsites\.net|azurecontainerapps\.io|azurecr\.io)")

# It ends at a | too, because a table can have no spaces around its cells.
WEB_ADDRESS = re.compile(r"https?://(?:<[^<>\s]*>|[^\s<>()\"'`|])+", re.I)
VARIABLE = re.compile(r"\$(?:env:)?\w+", re.I)

# Kind, what to replace with a placeholder before the search, and what to search for.
PATTERNS = [
    ("a local user path", None, re.compile(rf"(?:(?<![a-z0-9])|{ESCAPE})[a-z](?::|%3A){SLASH}users{SLASH}\w", re.I)),
    # Case matters, because /users/name is often an API route.
    ("a local user path", WEB_ADDRESS, re.compile(
        rf"(?:(?<![A-Za-z0-9.~)}}])|{ESCAPE})"
        r"(?:(?:(?:/mnt)?/[a-z])?/Users/\w|/home/(?!(?:runner|site)(?![\w-]|\.\w))\w)")),
    ("an ID", None, re.compile(
        r"(?!0{8}-(?:0{4}-){3}0{12}(?![0-9a-f]))[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}", re.I)),
    ("an email address", None, re.compile(
        rf"(?<![\w.+-])(?!_*(?:no-?reply@|git@github\.com{DOMAIN_END}))[\w.+-]+"
        rf"@(?!{EXAMPLE_DOMAIN}|{NOREPLY_DOMAIN})[\w-]+(?:\.[\w-]+)*\.[a-z]{{2,}}(?![a-z0-9])", re.I)),
    # In <app>.<region>.azurecontainerapps.io, one name after a placeholder can be a region. Two include a real name.
    # The limit of 10 keeps a long line fast. It misses no longer name, because the search also starts after each dot.
    ("the host name of an Azure resource", VARIABLE, re.compile(
        rf"(?<![a-z0-9-])(?!privatelink)(?:(?<!\.)|{LABEL}\.)(?:{LABEL}\.){{1,10}}{AZURE_SERVICE}{DOMAIN_END}", re.I)),
    ("a credential", None, re.compile(
        r"gh[pousr]_[A-Za-z0-9]{36}|github_pat_\w{22}"
        rf"|(?:(?<![A-Za-z0-9])|{ESCAPE})sk-(?:(?:proj|svcacct|admin|None)-[\w-]{{20}}|[A-Za-z0-9]{{20}})"
        r"|(?<![A-Z0-9])A[KS]IA[A-Z0-9]{16}(?![A-Z0-9])"
        r"|eyJ[\w-]{10,}\.[\w-]{10}"
        r"|(?i:AccountKey|SharedAccessKey)\s*=\s*[\"']?[A-Za-z0-9+/%]{20}"
        r"|-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY")),
]


def kinds(text: str) -> list[str]:
    """The kinds of private data in a line, each once."""
    found = (kind for kind, ignored, pattern in PATTERNS
             if pattern.search(ignored.sub("<>", text) if ignored else text))
    return list(dict.fromkeys(found))


def shown(path: Path, root: Path) -> str:
    """The path to show for a file: its own, or the nearest folder above it without private data in its name."""
    path = path.relative_to(root)
    while kinds(path.as_posix()):
        path = path.parent
    return path.as_posix()


def text_of(path: Path) -> str | None:
    """The text of a file, or None if it isn't a text file."""
    data = path.read_bytes()
    if data.startswith((b"\xff\xfe", b"\xfe\xff")):  # Windows PowerShell redirects output as UTF-16
        return data.decode("utf-16", errors="replace")
    return None if b"\0" in data else data.decode("utf-8", errors="replace")


def plan_files(root: Path) -> list[Path]:
    return sorted(path for path in (root / FOLDER).rglob("*") if path.is_file())


def find(root: Path) -> Iterator[tuple[str, str]]:
    """The place and the message of each finding. Neither holds the private text."""
    for path in plan_files(root):
        place = shown(path, root)
        for kind in kinds(path.relative_to(root).as_posix()):
            yield place, f"private data in a file or folder name: {kind}"
        for number, line in enumerate((text_of(path) or "").splitlines(), 1):
            for kind in kinds(line):
                yield f"{place}:{number}", f"private data: {kind}"


def main() -> int:
    found = list(find(ROOT))
    for place, message in found:
        print(f"{place}: {message}")
    advice = ". Use a role name or a placeholder such as <name> instead. The text isn't shown, because logs are public."
    print(f"{len(found)} findings in {len(plan_files(ROOT))} files{advice if found else ''}")
    return 1 if found else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(errors="backslashreplace")  # a file name can hold characters that the output can't
    sys.exit(main())
