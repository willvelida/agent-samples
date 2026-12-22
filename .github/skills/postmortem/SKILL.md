---
name: postmortem
description: Writes a blameless postmortem from incident notes, logs and chat - timeline, impact, contributing factors and action items that can be checked. Use after an outage, a near miss, or a harmful action by an AI agent.
---

# Write a postmortem

The incident must be over. If users are still affected, restore service first.

1. **Collect** alerts, deployments, logs, metrics and chat. Convert all times to UTC and keep the source of each entry.
2. **Build the timeline**: start of impact, detection, response, mitigation, recovery. Mark gaps as gaps. Never fill one with a guess.
3. **Measure the impact** with the SLI: who, how many, how long, and error budget used. Write "not known" where the data is missing.
4. **Find contributing factors.** For each key moment ask what made that action reasonable at the time, what would have caught it sooner, and what made it worse. Expect several factors. Label each as confirmed or likely.
5. **Choose actions.** Prefer changes that remove the cause, then ones that detect it, then ones that shorten recovery. Each needs an owner, a priority, a due date and a check that proves it is done. Three that get done beat ten that do not.
6. **Write it** from [template.md](template.md) to `docs/postmortems/YYYY-MM-DD-<title>.md`.

## Rules

- Name roles, not people. Describe decisions, not mistakes.
- "Human error" is not a cause, and "be more careful" is not an action.
- If the owner or date was not given, write "To be assigned". Do not invent one.
- Redact secrets, customer names and personal data.
- If an AI agent took part, record its model, prompt version, tools used and which control should have stopped it. Add the case to its evaluation set.
