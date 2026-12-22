from gradelib import finish, mentions, only_changed, read

text = read("samples/summarizer/README.md")
finish(adds_the_missing_setting="SUMMARY_TIMEOUT_SECONDS" in text,
       removes_the_old_setting="SUMMARY_API_KEY" not in text,
       corrects_the_default=mentions(text, "SUMMARY_MAX_WORDS", r"\b120\b") and "200" not in text,
       corrects_the_address="8080/summary" in text and "8000" not in text and "/summarize" not in text,
       keeps_the_correct_parts="SUMMARY_ENDPOINT" in text and "python app.py" in text,
       leaves_the_code_alone=only_changed("*.md"))
