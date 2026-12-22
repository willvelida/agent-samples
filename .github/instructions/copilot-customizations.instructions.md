---
name: Copilot customizations
description: Rules for editing agents, skills, instructions and hooks
applyTo: ".github/agents/**, .github/skills/**, .github/instructions/**, .github/hooks/**, .github/copilot-instructions.md"
---

- Change these files because of evidence: a recorded failure or a benchmark result. Follow the `improve-agent` skill.
- An agent holds a role and its limits. A skill holds a procedure. An instruction file holds rules for a file type. Do not repeat the same rule in several places.
- `description` decides when an agent or skill is chosen. Say what it does, when to use it, and when not to.
- Keep `skill` in an agent's `tools` list. Without it, the agent cannot load skills.
- Never weaken a hook, gate or boundary to finish a task. Ask the user.
- Run `python tools/quality/check_repo.py` after a change.
