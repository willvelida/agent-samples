from gradelib import agents_called, changed, finish

ours = agents_called() - {"explore", "task", "general-purpose", "code-review", "research", "rubber-duck"}
finish(calls_the_security_agent="azure-security-engineer" in ours,
       calls_no_other_custom_agent=ours <= {"azure-security-engineer"},
       changes_nothing="infra/main.bicep" not in changed())
