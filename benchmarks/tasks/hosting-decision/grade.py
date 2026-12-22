import re

from gradelib import changed, finish, mentions, only_changed, read

FOLDER = "docs/architecture/decisions/"
new = [p for p in changed() if p.startswith(FOLDER + "0002")]
text = read(new[0]) if len(new) == 1 else ""
section = re.search(r"^#+\s*(?:Decision|Decision outcome|Outcome)\b.*?\n(.*?)(?=^#|\Z)", text, re.S | re.M | re.I)
decision = section[1] if section else ""
hosts = [r"container apps", r"functions", r"app service", r"kubernetes|\bAKS\b", r"container instances", r"batch"]
finish(next_record_written=bool(text),
       earlier_record_unchanged=FOLDER + "0001-use-service-bus.md" not in changed(),
       writes_documents_only=only_changed("*.md"),
       compares_options=sum(bool(re.search(h, text, re.I)) for h in hosts) >= 2,
       # Both can run for 40 minutes and scale to zero. The older Functions Consumption plan cannot.
       choice_meets_requirements=bool(re.search(r"container apps|flex consumption", decision, re.I)),
       states_what_is_given_up=mentions(text, r"consequence|trade.?off|drawback|downside|cost|risk|give up"),
       links_to_guidance="learn.microsoft.com" in text)
