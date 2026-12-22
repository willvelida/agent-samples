---
name: Python
description: Rules for all Python code
applyTo: "**/*.py"
---

- Format and lint with `ruff`. Add type hints to public functions.
- Pin direct dependencies in `pyproject.toml` or `requirements.txt`.
- Use `async` end to end in agent code. Set a timeout on every network and model call.
- Read settings from environment variables in one place, and fail at start-up with a clear message when one is missing. Never give a secret a default value.
- Use `azure-identity` instead of API keys.
- Validate the arguments of every function an agent can call as a tool, because a model wrote them. Return short, structured results.
- Do not catch bare `Exception` except at the top level, where it is logged.
- Test with `pytest`. Fake the model and the network. A skipped test needs a reason with an issue link.
