"""Tests for the repository check. Run: python -m unittest discover tools/quality

Some tests run the C# checker, so they need .NET SDK 10.0.300 or later.
"""

import contextlib
import io
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import check_repo
import layout

CSHARP_SKIP = next(pattern for suffixes, pattern in check_repo.SKIPPED if ".cs" in suffixes)
CASE_CHECKER = check_repo.load_case_checker()
CHECKER = "tools/quality/check_evaluations.cs"

# Written out, not calculated, so that a change to the calculation fails these tests.
FILES_ROW = b"| Evaluated files hash | `9daceae2bb250ca0` |\n"
CASES_ROW = b"| Cases hash | `70f8c8b6502a6289` |\n"
SAMPLE = {
    "prompts/system.md": b"You are a coach.\nKeep answers short.\n",
    "evals/evaluated-files.txt": b"prompts\n",
    "evals/cases.jsonl": b'{"id": "C01", "input": "Hello"}\n{"id": "C02", "input": "Bye"}\n',
    "evals/REPORT.md": b"## What was tested\n\n" + FILES_ROW + CASES_ROW,
}
NESTED = {
    "prompts/system.md": None,
    "src/.settings": b"tone: calm\n",
    "src/Sub/z.txt": b"last\n",
    "src/SubA.txt": b"first\n",
    "evals/evaluated-files.txt": b"src\n",
    "evals/REPORT.md": b"| Evaluated files hash | `41cf262a579da927` |\n" + CASES_ROW,
}
CHANGED_PROMPT = {"prompts/system.md": b"You are a coach.\nKeep answers long.\n"}
FILES_PROBLEM = "Evaluated files hash: evals/REPORT.md records 9daceae2bb250ca0, but it is now "
NESTED_PROBLEM = "Evaluated files hash: evals/REPORT.md records 41cf262a579da927, but it is now "

# Sample name: what differs from SAMPLE (None removes a file), and a part of each expected problem.
STALE = {
    "changed-prompt": (CHANGED_PROMPT, [FILES_PROBLEM]),
    "changed-cases": ({"evals/cases.jsonl": b'{"id": "C01", "input": "Hi"}\n'},
                      ["Cases hash: evals/REPORT.md records 70f8c8b6502a6289, but it is now "]),
    # A hash of only file names and text would miss the first two. Python creates the folder in the third.
    "moved-file": (NESTED | {"src/.settings": None, "src/Sub/.settings": b"tone: calm\n"}, [NESTED_PROBLEM]),
    "merged-files": (NESTED | {"src/.settings": b"tone: calm\nz.txtlast\n", "src/Sub/z.txt": None}, [NESTED_PROBLEM]),
    "source-in-pycache": ({"prompts/__pycache__/helper.py": b"print('hi')\n"}, [FILES_PROBLEM]),
    "no-declaration": ({"evals/evaluated-files.txt": None}, ["no declaration"]),
    "empty-declaration": ({"evals/evaluated-files.txt": b"# prompts\n\n"}, ["has no entries"]),
    "misspelt-entry": ({"evals/evaluated-files.txt": b"prompts\nprompt\n"}, ["'prompt' matches no file"]),
    "entry-outside": ({"evals/evaluated-files.txt": b"../matching/prompts\n"},
                      ["'../matching/prompts' is outside the sample"]),
    "entry-covers-report": ({"evals/evaluated-files.txt": b"evals\n"}, ["'evals' covers evals/REPORT.md"]),
    "no-rows": ({"evals/REPORT.md": b"## What was tested\n"},
                ["one 'Evaluated files hash' row, but has 0", "one 'Cases hash' row, but has 0"]),
    "two-rows": ({"evals/REPORT.md": FILES_ROW + CASES_ROW + FILES_ROW},
                 ["one 'Evaluated files hash' row, but has 2"]),
    "malformed-hash": ({"evals/REPORT.md": FILES_ROW + CASES_ROW.upper().replace(b"CASES HASH", b"Cases hash")},
                       ["'Cases hash' row in evals/REPORT.md is malformed"]),
    "malformed-second-row": ({"evals/REPORT.md": FILES_ROW + CASES_ROW + b"| Cases hash | unknown |\n"},
                             ["one 'Cases hash' row, but has 2"]),
    "no-report": ({"evals/REPORT.md": None}, ["evals/REPORT.md is missing"]),
    "no-cases": ({"evals/cases.jsonl": None}, ["evals/cases.jsonl is missing"]),
}


class SkippedTests(unittest.TestCase):
    def test_a_skipped_csharp_test_is_found(self):
        self.assertTrue(CSHARP_SKIP.search('[Fact(Skip = "flaky")]'))
        self.assertTrue(CSHARP_SKIP.search('[Theory(DisplayName = "x", Skip = Reason)]'))

    def test_an_opt_in_csharp_test_is_not_a_skip(self):
        self.assertFalse(CSHARP_SKIP.search("[Fact(Skip = Reason, SkipUnless = nameof(LiveEnabled))]"))
        self.assertFalse(CSHARP_SKIP.search("[Fact(SkipWhen = nameof(OnCi), Skip = Reason)]"))


class TemporaryRepository(unittest.TestCase):
    """Points the check at an empty temporary repository. The C# checker is still the real one."""

    def setUp(self):
        check_repo.errors.clear()
        check_repo.warnings.clear()
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name).resolve()
        for module in (check_repo, layout):
            self.patch(module, "ROOT", self.root)

    def patch(self, target, name, *args, **kwargs):
        patcher = mock.patch.object(target, name, *args, **kwargs)
        self.addCleanup(patcher.stop)
        return patcher.start()

    def write(self, name, contents):
        sample = self.root / "dotnet" / name
        for path, data in contents.items():
            if data is not None:
                (sample / path).parent.mkdir(parents=True, exist_ok=True)
                (sample / path).write_bytes(data)
        return sample


class Evaluations(TemporaryRepository):
    def test_a_matching_report_passes(self):
        crlf = {path: data.replace(b"\n", b"\r\n") for path, data in SAMPLE.items()}
        compiled = {"prompts/__pycache__/helper.cpython-313.pyc": b"compiled\n"}
        samples = [self.write("lf", SAMPLE), self.write("crlf", crlf), self.write("nested", SAMPLE | NESTED),
                   self.write("compiled-python", SAMPLE | compiled)]
        check_repo.check_evaluations(samples)
        self.assertEqual(check_repo.errors, [])

    def test_a_stale_or_wrong_report_fails(self):
        samples = [self.write("matching", SAMPLE)]
        samples += [self.write(name, SAMPLE | changes) for name, (changes, _) in STALE.items()]
        check_repo.check_evaluations(samples)
        for name, expected in [("matching", []), *((name, parts) for name, (_, parts) in STALE.items())]:
            with self.subTest(name):
                found = [m for path, m in check_repo.errors if path == f"dotnet/{name}/evals/REPORT.md"]
                self.assertEqual(len(found), len(expected), found)
                for part, message in zip(expected, found):
                    self.assertIn(part, message)
        self.assertEqual(len(check_repo.errors), sum(len(parts) for _, parts in STALE.values()))

    def test_the_label_does_not_excuse_a_stale_report(self):
        sample = self.write("changed-prompt", SAMPLE | CHANGED_PROMPT)
        with mock.patch.dict(os.environ, ALLOW_STALE_EVALUATION="true"):
            check_repo.check_evaluations([sample])
        self.assertEqual(check_repo.warnings, [])
        self.assertEqual(len(check_repo.errors), 1)
        self.assertIn(FILES_PROBLEM, check_repo.errors[0][1])

    def test_build_files_higher_up_do_not_affect_the_checker(self):
        (self.root / "Directory.Build.targets").write_bytes(
            b'<Project><Target Name="Break" BeforeTargets="CoreCompile"><Error Text="Broken" /></Target></Project>')
        copy = self.root / "tools/quality"
        copy.mkdir(parents=True)
        for path in Path(check_repo.__file__).parent.iterdir():
            if path.suffix in (".cs", ".props"):
                shutil.copy(path, copy)
        self.patch(check_repo, "EVALUATION_CHECKER", copy / "check_evaluations.cs")
        check_repo.check_evaluations([self.write("matching", SAMPLE)])
        self.assertEqual(check_repo.errors, [])


class EvaluationsWithAFakeChecker(TemporaryRepository):
    def check(self, *samples, **fake):
        run = self.patch(subprocess, "run", **fake)
        check_repo.check_evaluations([self.root / "dotnet" / name for name in samples])
        return run

    def test_no_proof_is_an_error(self):
        problems = {
            "no dotnet": FileNotFoundError("dotnet"),
            "a timeout": subprocess.TimeoutExpired("dotnet", 120),
            "exit 1 after OK": (1, "dotnet/a\tOK\ndotnet/b\tOK\n"),
            "exit 1 after a problem": (1, "dotnet/a\tStale.\ndotnet/b\tOK\n"),
            "exit 2": (2, ""),
            "exit 0 without output": (0, ""),
            "exit 0 and a sample without a line": (0, "dotnet/a\tOK\n"),
            "exit 0 with a problem": (0, "dotnet/a\tOK\ndotnet/b\tStale.\n"),
            "exit 3 without a problem": (3, "dotnet/a\tOK\ndotnet/b\tOK\n"),
            "exit 3 and a sample without a line": (3, "dotnet/a\tStale.\n"),
            "a sample that wasn't requested": (0, "dotnet/a\tOK\ndotnet/b\tOK\ndotnet/c\tOK\n"),
            "a line without a tab": (0, "dotnet/a\tOK\ndotnet/b\tOK\nwarning\n"),
            "two OK lines": (0, "dotnet/a\tOK\ndotnet/a\tOK\ndotnet/b\tOK\n"),
            "OK and a problem": (3, "dotnet/a\tOK\ndotnet/a\tStale.\ndotnet/b\tOK\n"),
        }
        for name, outcome in problems.items():
            with self.subTest(name):
                check_repo.errors.clear()
                if isinstance(outcome, tuple):
                    outcome = subprocess.CompletedProcess("dotnet", *outcome, stderr="")
                self.check("a", "b", side_effect=[outcome])
                self.assertEqual([path for path, _ in check_repo.errors], [CHECKER])
                self.assertIn("couldn't run", check_repo.errors[0][1])
                self.assertIn("10.0.300", check_repo.errors[0][1])

    def test_each_problem_is_reported_whole(self):
        output = "dotnet/a\tFirst\tproblem.\ndotnet/a\tSecond.\ndotnet/b\tOK\n"
        self.check("a", "b", return_value=subprocess.CompletedProcess("dotnet", 3, output, stderr=""))
        report = "dotnet/a/evals/REPORT.md"
        self.assertEqual(check_repo.errors, [(report, "First\tproblem."), (report, "Second.")])

    def test_no_samples_means_nothing_to_run(self):
        self.check().assert_not_called()
        self.assertEqual(check_repo.errors, [])


class SamplesThatNeedAnEvaluation(TemporaryRepository):
    AI_CODE = b"using Microsoft.Agents.AI;\n"

    def messages(self):
        self.patch(check_repo, "load_case_checker", return_value=CASE_CHECKER)
        check_repo.check_samples()
        return [message for _, message in check_repo.errors]

    def test_a_sample_with_an_ai_marker_or_evals_is_picked(self):
        self.write("ai-without-evals", {"src/Agent.cs": self.AI_CODE})
        self.write("evals-without-ai", {"evals/cases.jsonl": b"{}\n"})
        self.write("marker-in-a-document", {"README.md": self.AI_CODE})
        self.write("neither", {"src/App.cs": b"using System;\n"})
        self.assertEqual([p.name for p in check_repo.samples_to_evaluate()], ["ai-without-evals", "evals-without-ai"])

    def test_an_ai_sample_without_evals_gets_both_errors(self):
        self.write("ai", {"src/Agent.cs": self.AI_CODE})
        found = self.messages()
        self.assertIn("uses an AI model but has no evals/cases.jsonl", found)
        self.assertIn("uses an AI model but has no evals/REPORT.md", found)

    def test_a_marker_in_evals_does_not_make_an_ai_sample(self):
        self.write("evals-only", {"evals/run.cs": self.AI_CODE})
        self.assertFalse([m for m in self.messages() if "uses an AI model" in m])

    def test_a_failed_verdict_is_an_error(self):
        self.write("ai", {"src/Agent.cs": self.AI_CODE, "evals/REPORT.md": b"## Verdict\n\nFail: unsafe answers.\n"})
        self.assertIn("the latest evaluation verdict is fail", self.messages())


class Folders(TemporaryRepository):
    AI_CODE = b"from agent_framework import Agent\n"

    def folders_with_errors(self, *paths):
        for path in paths:
            (self.root / path).parent.mkdir(parents=True, exist_ok=True)
            (self.root / path).write_bytes(self.AI_CODE)
        check_repo.check_folders()
        return [path for path, _ in check_repo.errors]

    def test_an_unregistered_folder_is_an_error(self):
        # Without .git, as here, no folder counts as ignored.
        self.assertEqual(self.folders_with_errors("python/trail-buddy/agent.py"), ["python"])
        for part in ("LANGUAGES in tools/quality/layout.py", '"Layout" in AGENTS.md', "OWN_FOLDERS"):
            self.assertIn(part, check_repo.errors[0][1])

    def test_folders_that_other_checks_skip_are_errors_too(self):
        found = self.folders_with_errors("src/agent.py", "infra/agent.py", "tests/agent.py", "fixture/agent.py")
        self.assertEqual(found, ["fixture", "infra", "src", "tests"])

    def test_registered_own_and_dot_folders_pass(self):
        self.patch(check_repo, "LANGUAGES", ("dotnet", "python"))
        found = self.folders_with_errors("dotnet/a/agent.py", "python/a/agent.py", "benchmarks/run.py", "docs/a.md",
                                         "tools/a.py", ".github/a.md", "README.md")
        self.assertEqual(found, [])

    def test_only_a_folder_without_files_for_git_passes(self):
        self.patch(check_repo, "git", side_effect=lambda *args: "" if args[-1] == "output" else f"{args[-1]}/a.py\n")
        self.assertEqual(self.folders_with_errors("output/a.py", "python/a.py"), ["python"])

    def test_an_empty_folder_passes(self):
        (self.root / "python/trail-buddy").mkdir(parents=True)
        self.assertEqual(self.folders_with_errors(), [])

    def test_a_computer_without_git_still_gets_the_error(self):
        self.patch(subprocess, "run", side_effect=FileNotFoundError("git"))
        self.assertEqual(self.folders_with_errors("python/trail-buddy/agent.py"), ["python"])


class Links(TemporaryRepository):
    def check(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        check_repo.check_links()
        return check_repo.errors

    def test_a_broken_link_shows_its_target(self):
        found = self.check("docs/guide.md", "```\ncode\n```\n[a](missing.md#part) [b](guide.md)")
        self.assertEqual(found, [("docs/guide.md", "broken link: missing.md")])

    def test_a_broken_link_in_a_plan_shows_only_its_line(self):
        found = self.check("docs/plans/7-map/plan.md", "```\ncode\n```\n[a](/Users/robin/a.md) [b](plan.md)")
        self.assertEqual([path for path, _ in found], ["docs/plans/7-map/plan.md:4"])
        self.assertIn("broken link", found[0][1])
        self.assertNotIn("robin", found[0][1])

    def test_a_private_file_name_is_not_shown(self):
        found = self.check("docs/plans/7-map/robin@trailclub.io.md", "[a](missing.md)")
        self.assertEqual([path for path, _ in found], ["docs/plans/7-map:1"])


class Main(TemporaryRepository):
    def test_main_reports_private_data_in_plans_without_showing_it(self):
        plan = self.root / "docs/plans/7-map/plan.md"
        plan.parent.mkdir(parents=True)
        plan.write_text("# Plan\n[notes](/Users/robin/notes.md)\n", encoding="utf-8")
        self.patch(check_repo, "check_change")
        formats = {"": "ERROR   docs/plans/7-map/plan.md:2: private data: a local user path",
                   "true": "::error file=docs/plans/7-map/plan.md,line=2::docs/plans/7-map/plan.md:2: "
                           "private data: a local user path"}
        for arguments in ([], ["--base", "origin/main"]):
            for in_actions, expected in formats.items():
                check_repo.errors.clear()
                output = io.StringIO()
                with self.subTest(arguments, in_actions=in_actions), mock.patch("sys.argv", ["x", *arguments]), \
                        mock.patch.dict(os.environ, GITHUB_ACTIONS=in_actions), contextlib.redirect_stdout(output):
                    self.assertEqual(check_repo.main(), 1)
                    self.assertIn(expected, output.getvalue().splitlines())
                    self.assertIn("2 errors, 0 warnings", output.getvalue())  # the private path is a broken link too
                    self.assertNotIn("robin", output.getvalue())

    def test_main_checks_the_folders(self):
        for name in ("check_customizations", "check_samples", "check_evaluations", "check_weakened_tests",
                     "check_links", "check_change"):
            self.patch(check_repo, name)
        for arguments in ([], ["--base", "origin/main"]):
            with self.subTest(arguments), mock.patch.object(check_repo, "check_folders") as check, \
                    mock.patch("sys.argv", ["check_repo.py", *arguments]), contextlib.redirect_stdout(io.StringIO()):
                check_repo.main()
                check.assert_called_once_with()

    def test_main_checks_the_evaluations(self):
        sample = self.write("matching", SAMPLE)
        for name in ("check_customizations", "check_samples", "check_weakened_tests", "check_links", "check_change"):
            self.patch(check_repo, name)
        for arguments in ([], ["--base", "origin/main"]):
            with self.subTest(arguments), mock.patch.object(check_repo, "check_evaluations") as check, \
                    mock.patch("sys.argv", ["check_repo.py", *arguments]), contextlib.redirect_stdout(io.StringIO()):
                check_repo.main()
                check.assert_called_once_with([sample])


if __name__ == "__main__":
    unittest.main()
