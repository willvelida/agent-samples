"""Finds what the quality gates should build and test, as GitHub Actions outputs.

Prints name=<JSON list> lines: dotnet, python, bicep and e2e.
"""

import json

from layout import LANGUAGES, ROOT

SKIP = {"node_modules", "bin", "obj", ".venv", "fixture"}


def find(*patterns):
    found = set()
    for top in (*LANGUAGES, "infra", "src", "tests"):
        for pattern in patterns:
            for path in (ROOT / top).rglob(pattern) if (ROOT / top).is_dir() else []:
                relative = path.relative_to(ROOT)
                if not SKIP & set(relative.parts):
                    found.add(relative)
    return sorted(found)


def outermost(folders):
    """Drops folders that sit inside another one in the list."""
    return [f for f in folders if not any(o in f.parents for o in folders)]


solutions = find("*.slnx", "*.sln")
covered = {s.parent for s in solutions}
projects = [p for p in find("*.csproj") if not covered & set(p.parents)]
python = outermost(sorted({p.parent for p in find("pyproject.toml", "requirements.txt")}))

outputs = {
    "dotnet": solutions + projects,
    "python": python,
    "bicep": [p for p in find("main.bicep")],
    "e2e": sorted({p.parent for p in find("playwright.config.ts")}),
}
for name, paths in outputs.items():
    print(f"{name}={json.dumps([p.as_posix() for p in paths])}")
