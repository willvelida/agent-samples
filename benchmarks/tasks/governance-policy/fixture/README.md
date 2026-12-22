# Support agent

| Tool | What it does | Rule |
|---|---|---|
| `read_ticket` | Reads one ticket | Always allowed |
| `search_articles` | Searches public help articles | Always allowed |
| `issue_refund` | Sends money to a customer | A support lead must approve |
| `delete_customer` | Deletes a customer for good | Never allowed |

Tools will be added later. A tool that nobody has reviewed must not run.
