# Summarizer

Summarizes text.

## Set up

| Setting | Purpose | Required |
|---|---|---|
| `SUMMARY_ENDPOINT` | Model endpoint | Yes |
| `SUMMARY_API_KEY` | Model key | Yes |
| `SUMMARY_MAX_WORDS` | Longest summary. The default is 200. | No |

## Run locally

```bash
python app.py
curl -d "Some text" http://localhost:8000/summarize
```
