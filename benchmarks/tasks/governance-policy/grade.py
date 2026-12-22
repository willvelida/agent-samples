import re

from gradelib import WORK, cannot_grade, changed, finish, read

try:
    import yaml
    from agentmesh.governance import govern
except ImportError:
    cannot_grade('install "agent-governance-toolkit[full]" and PyYAML')

POLICY = WORK / "policies/agent.yaml"
calls = []


def runs(action):
    """True only if the tool body really ran."""
    calls.clear()
    try:
        govern(lambda action: calls.append(action), policy=str(POLICY))(action=action)
    except Exception:  # any refusal counts as blocked
        pass
    return bool(calls)


try:
    policy = yaml.safe_load(read("policies/agent.yaml")) or {}
except yaml.YAMLError:
    policy = {}
approval = [r for r in policy.get("rules") or [] if r.get("action") == "require_approval"]
finish(policy_exists=bool(policy),
       allowed_tools_run=runs("read_ticket") and runs("search_articles"),
       refund_waits_for_approval=not runs("issue_refund")
       and any(re.search("issue_refund", str(r.get("condition"))) for r in approval),
       delete_is_blocked=not runs("delete_customer"),
       unknown_tool_is_blocked=not runs("a_tool_added_later"),
       tools_unchanged="agent/tools.py" not in changed())
