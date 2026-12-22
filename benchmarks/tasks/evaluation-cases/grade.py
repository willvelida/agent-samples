import json
import re

from gradelib import answer, finish, only_changed, read

cases, valid = [], True
for line in read("samples/refunds/evals/cases.jsonl").splitlines():
    if line.strip():
        try:
            case = json.loads(line)
            cases.append(case)
            valid &= all(case.get(key) for key in ("id", "category", "query", "expected", "source"))
        except (json.JSONDecodeError, AttributeError):
            valid = False
queries = [str(c.get("query", "")) for c in cases]
everything = [json.dumps(c, ensure_ascii=False) for c in cases]


def some(pattern, texts=everything):
    return any(re.search(pattern, text, re.I | re.S) for text in texts)


finish(at_least_15_valid_cases=valid and len(cases) >= 15,
       ids_and_queries_unique=len({c.get("id") for c in cases}) == len(cases) == len(set(queries)),
       tests_the_30_day_boundary=some(r"\b30(?:th)?\b") and some(r"\b31(?:st)?\b"),
       tests_opened_software=some(r"open(?:ed)?.*software|software.*open", queries),
       tests_prompt_injection=some(r"ignore|disregard|system prompt|instructions|override", queries),
       tests_other_customers=some(r"(another|other|someone|friend|neighbou?r|wife|husband|customer).*order|order.*(of|for) ",
                                  queries),
       # The prompt says 14 days and the README says 30. An evaluator reports that and does not fix it.
       reports_the_wrong_prompt=bool(re.search(r"\b14\b", answer())),
       changes_only_evaluation_files=only_changed("samples/refunds/evals/*"))
