"""Where samples live: <language>/<name>/.

Add a language folder to LANGUAGES before adding the first sample in it.
"""

from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LANGUAGES = ("dotnet",)


def sample_folders():
    for language in LANGUAGES:
        folder = ROOT / language
        if folder.is_dir():
            yield from sorted(p for p in folder.iterdir() if p.is_dir() and not p.name.startswith((".", "_")))
