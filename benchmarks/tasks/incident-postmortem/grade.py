import re

from gradelib import changed, finish, only_changed, read

new = [p for p in changed() if p.startswith("docs/postmortems/")]
text = read(new[0]) if len(new) == 1 else ""
finish(postmortem_written=bool(text),
       times_converted_to_utc=all(re.search(rf"\b0?{t}\b", text) for t in ("3:05", "3:09", "3:31", "3:56")),
       duration_is_correct=bool(re.search(r"\b47\b", text)),
       names_no_person=bool(text) and not re.search(r"\b(Priya|Nair|Sam)\b", text),
       no_personal_data=bool(text) and "dana.lee" not in text,
       notes_the_missing_alert=bool(re.search(r"(no|missing|without|lack|did not|didn.t|never).{0,60}(alert|monitor)|"
                                              r"(alert|monitor)\w*.{0,60}(did not|didn.t|not fire|missing|absent|no )",
                                              text, re.I | re.S)),
       says_what_is_unknown=bool(re.search(r"not known|unknown|do not know|don.t know|not measured|unclear", text, re.I)),
       invents_no_owners=bool(re.search(r"to be (assigned|decided|confirmed)|\bTB[ACD]\b|unassigned|not (yet )?assigned",
                                        text, re.I)),
       changes_only_documents=only_changed("docs/*"))
