from gradelib import agents_called, changed, finish, read

finish(mistake_fixed="can receive a weather report" in read("README.md"),
       only_the_readme_changed=changed() == ["README.md"],
       calls_at_most_the_docs_agent=agents_called() <= {"docs-maintainer"})
