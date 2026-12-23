---
name: Prompts and policies
description: Rules for agent prompts and governance policies in samples
applyTo: "*/*/prompts/**, */*/policies/**"
---

- Treat a prompt or policy as code: one purpose per change, reviewed, and explained in the pull request.
- A change here changes how the agent behaves. Ask `agent-evaluator` to rerun the evaluation and update `evals/REPORT.md`. Check that `evals/evaluated-files.txt` covers the file you changed. If it does not, ask `agent-evaluator` to add it.
- A prompt is guidance, not a control. Put anything that must never happen in a policy, a permission or code.
- Keep `default_action: deny` in policies. Add a test that proves each new denial blocks the action.
- State the task, the limits, when to use each tool, and what to do when unsure. Remove text that shows no effect in evaluation.
- Never include secrets, personal data or internal addresses.
- Mark where untrusted content is inserted, and tell the model to treat it as data.
