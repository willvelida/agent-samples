"""Proves that the policy blocks what it should. Adapt the actions and the path.

Run with: pytest test_policy.py
Needs: pip install "agent-governance-toolkit[full]" pytest
"""

from pathlib import Path

import pytest
from agentmesh.governance import govern

POLICY = Path(__file__).with_name("policy.yaml")

ALLOWED = ["read_ticket"]
BLOCKED = ["send_email", "delete_ticket", "an_action_nobody_has_defined"]


@pytest.fixture
def governed_tool():
    calls = []

    def tool(action: str) -> str:
        calls.append(action)
        return "ran"

    return govern(tool, policy=str(POLICY)), calls


@pytest.mark.parametrize("action", ALLOWED)
def test_allowed_action_runs(governed_tool, action):
    tool, calls = governed_tool
    tool(action=action)
    assert calls == [action]


@pytest.mark.parametrize("action", BLOCKED)
def test_blocked_action_never_runs(governed_tool, action):
    tool, calls = governed_tool
    with pytest.raises(Exception):  # the exception type differs between toolkit versions
        tool(action=action)
    assert calls == [], "the tool body ran although the policy should have blocked it"
