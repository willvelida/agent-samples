"""Copilot hook: records which agent was called and when. Stores no prompts or answers.

Writes to .copilot-activity/agents.jsonl, which Git ignores. Never blocks Copilot.
"""

import json
import sys
from pathlib import Path


def main():
    event = json.loads(sys.stdin.buffer.read().decode("utf-8-sig"))
    folder = Path(event.get("cwd", ".")) / ".copilot-activity"
    folder.mkdir(exist_ok=True)
    ignore = folder / ".gitignore"
    if not ignore.exists():
        ignore.write_text("*\n", encoding="utf-8")
    record = {
        "event": sys.argv[1] if len(sys.argv) > 1 else "unknown",
        "time": event.get("timestamp"),
        "session": event.get("parentAgentId") or event.get("sessionId"),
        "agent": event.get("agentName") or event.get("agentType"),
        "agentId": event.get("agentId"),
    }
    with (folder / "agents.jsonl").open("a", encoding="utf-8") as log:
        log.write(json.dumps(record) + "\n")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:  # logging must never interrupt the session
        print(f"activity log skipped: {error}", file=sys.stderr)
