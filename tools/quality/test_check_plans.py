"""Tests for the check for private data in plans. Run: python -m unittest discover tools/quality

Every name here is invented. Values that look like credentials are built from parts, so that no secret scanner
takes this file for a leak.
"""

import contextlib
import io
import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path
from unittest import mock

import check_plans

USER_PATH, ID, EMAIL, HOST, CREDENTIAL = (
    "a local user path", "an ID", "an email address", "the host name of an Azure resource", "a credential")

GUID = "1b2c3d4e-5f60-4718-9a2b-3c4d5e6f7081"
KEY = "Ab1/" * 22
JWT = ".".join(["ey" + "JhbGciOiJub25lIn0", "ey" + "JzdWIiOiJ0cmFpbCJ9", "c2lnbmF0dXJl"])
SERVICES = ("openai.azure.com", "cognitiveservices.azure.com", "services.ai.azure.com", "search.windows.net",
            "vault.azure.net", "azurewebsites.net", "azurecontainerapps.io", "azurecr.io", "blob.core.windows.net",
            "database.windows.net")

# What it shows: the text.
PRIVATE = {
    USER_PATH: {
        "backslashes": r"Saved in C:\Users\robin\repo.",
        "escaped backslashes": r'"C:\\Users\\robin\\repo"',
        "slashes": "c:/users/robin/repo",
        "a file link": "[plan](file:///c%3A/Users/robin/plan.md)",
        "after an escaped new line": r'"done\nC:\\Users\\robin"',
        "a Windows runner": r"C:\Users\runneradmin",
        "macOS": "`/Users/robin/repo`",
        "Git Bash": "cd /c/Users/robin",
        "WSL": "cd /mnt/c/Users/robin",
        "Linux": "/home/robin/repo",
        "Linux after an escaped new line": r'"done\n/home/robin"',
        "a file link on Linux": "file:///home/robin/repo",
        "in a list of folders": "PATH=/usr/bin:/home/robin/bin",
        "in emphasis": "_/home/robin_ and more",
        "a name that starts like an exemption": "/home/runner-robin",
        "another name that starts like an exemption": "/home/sites",
        "after a web address": "See https://example.com/home/page and /home/robin.",
        "after a web address in a table": "|https://example.com|/home/robin/repo|",
    },
    ID: {
        "lower case": f"Tenant {GUID}.",
        "upper case": GUID.upper(),
        "in a portal link": f"https://portal.azure.com/#view/id/%2Fsubscriptions%2F{GUID}%2Foverview",
        "nearly zero": "00000000-0000-0000-0000-000000000001",
    },
    EMAIL: {
        "plain": "Ask robin@trailclub.io.",
        "with dots and a plus": "<robin.lee+club@mail.trailclub.co.nz>",
        "in emphasis": "_robin@trailclub.io_",
        "a domain that starts like an example": "robin@example.com.trailclub.io",
        "a domain that ends like an example": "robin@myexample.com",
        "a name that ends like an exemption": "legit@github.com",
        "a name that starts like an exemption": "noreply-robin@trailclub.io",
        "a domain that starts like GitHub": "git@github.com.trailclub.io",
    },
    HOST: {
        **{service: f"https://trail-club.{service}/x" for service in SERVICES},
        "upper case": "TRAIL.OPENAI.AZURE.COM",
        "with a region": "trail-a1b2.australiaeast-01.azurewebsites.net",
        "an app in an environment": "trail.happyhill-1a2b.australiaeast.azurecontainerapps.io",
        "the environment of a placeholder": "<app>.happyhill-1a2b.australiaeast.azurecontainerapps.io",
        "a private link of a named resource": "trail.privatelink.openai.azure.com",
        "in emphasis": "_trail.openai.azure.com_",
        "after a line break": "one<br>trail.openai.azure.com",
    },
    CREDENTIAL: {
        **{f"GitHub {prefix}": "gh" + prefix + "_" + "a1B2" * 9 for prefix in "pousr"},
        "GitHub fine-grained": "github" + "_pat_" + "a1B2" * 6 + "_" + "c3D4" * 14,
        "OpenAI": "key: sk" + "-" + "a1B2" * 12,
        "OpenAI project": "sk" + "-proj-" + "a1_-" * 12,
        "OpenAI after an escaped new line": "\\nsk" + "-svcacct-" + "a1B2" * 12,
        "AWS": "AK" + "IA" + "A1B2" * 4,
        "AWS temporary": "AS" + "IA" + "A1B2" * 4,
        "JSON Web Token": f"Authorization: Bearer {JWT}",
        "storage key": "AccountName=trail;Account" + f"Key={KEY}==;EndpointSuffix=x",
        "service bus key": "SharedAccessKeyName=send;shared" + f'accesskey="{KEY}="',
        **{f"private key {name}": "-----BEGIN " + name + "PRIVATE" + " KEY-----"
           for name in ("", "RSA ", "OPENSSH ", "ENCRYPTED ")},
        "PGP private key": "-----BEGIN PGP PRIVATE" + " KEY BLOCK-----",
    },
}

PUBLIC = {
    "a path with a placeholder": r"C:\Users\<you>\repo, C:\\Users\\<you>, C:/Users/{name}, C:\Users\%USERNAME%",
    "another path with a placeholder": "/Users/<you>/repo, /home/$USER, /home/<you>, /home/*, /home/...",
    "a home folder without a name": r"C:\Users\ and /home/ and ~/repo and $HOME/repo",
    "the GitHub runner": "/home/runner/work, `/home/runner`, /home/runner.",
    "the App Service folder": "/home/site/wwwroot",
    "a web address": "https://example.com/home/page, https://<host>/home/page, https://example.com/?back=/home/page",
    "a relative path": "src/home/page.tsx, ../home/page, {root}/home/page",
    "an API route": "GET /users/robin, api.example.com/Users/robin, GET:/users/robin",
    "the empty ID": "00000000-0000-0000-0000-000000000000",
    "a commit and a hash": "259b2c8d0f1e2a3b4c5d6e7f8091a2b3c4d5e6f7 and `9daceae2bb250ca0`",
    "a noreply address": "noreply@github.com, no-reply@trailclub.io, 1234+robin@users.noreply.github.com",
    "a clone address": "git clone git@github.com:owner/repo.git, _git@github.com_",
    "example domains": "a@example.com, a@example.net, a@mail.example.org. a@trail.example, a@b.test, a@b.invalid, "
                       "a@b.localhost, a@localhost, _a@example.com_",
    "a version or a decorator": "react@18.2.0, actions/checkout@v4.2.2, @pytest.mark.skip, image@sha256:abc",
    **{f"a placeholder for {service}": f"https://<name>.{service}/, *.{service}, {{name}}.{service}, "
                                       f"${{name}}.{service}, $APP_NAME.{service}, trail-<id>.{service}, {service}, "
                                       f"<name>-trail.{service}, <name>.region-01.{service}"
       for service in SERVICES},
    "private link zones": "privatelink.openai.azure.com, <name>.privatelink.blob.core.windows.net, "
                          "privatelink.australiaeast.azurecontainerapps.io",
    "hosts that every customer shares": "management.azure.com, login.microsoftonline.com, learn.microsoft.com",
    "a longer domain": "trail.azurecr.io.example.com",
    "credentials that are only named": "ghp_, github_pat_, sk-, AKIA, eyJ, AccountKey=, SharedAccessKey=<key>, "
                                       "AccountKey=${KEY}, SharedAccessKeyName=RootManageSharedAccessKey",
    "words that look like a prefix": "task-management-for-the-whole-trail-club, risk-aaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    "a public key": "-----BEGIN PUBLIC KEY-----",
    "ordinary Markdown": "| [Plan](../2-y/plan.md#risks) | `dotnet test` | 10:30 | **done** |",
}


class Kinds(unittest.TestCase):
    def test_private_text_is_found_with_its_kind(self):
        for kind, examples in PRIVATE.items():
            for name, text in examples.items():
                with self.subTest(kind, example=name):
                    self.assertEqual(check_plans.kinds(text), [kind])

    def test_public_text_passes(self):
        for name, text in PUBLIC.items():
            with self.subTest(name):
                self.assertEqual(check_plans.kinds(text), [])

    def test_a_line_with_several_kinds_gives_each_once(self):
        text = f"robin@trailclub.io, kim@trailclub.io, {GUID}, /home/robin and C:\\Users\\robin"
        self.assertEqual(check_plans.kinds(text), [USER_PATH, ID, EMAIL])

    def test_a_long_line_with_many_dots_is_read_quickly(self):
        # It takes about 0.1 seconds, and took about a minute when the time grew with the square of the length.
        text = "1.2.3." * 6667
        start = time.perf_counter()
        self.assertEqual(check_plans.kinds(text), [])
        self.assertLess(time.perf_counter() - start, 10)
        self.assertEqual(check_plans.kinds(f"{text}trail.openai.azure.com"), [HOST])


class Plans(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name).resolve()

    def write(self, name, text, encoding="utf-8"):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(text if isinstance(text, bytes) else text.encode(encoding))
        return path

    def run_main(self):
        output = io.StringIO()
        with mock.patch.object(check_plans, "ROOT", self.root), contextlib.redirect_stdout(output):
            code = check_plans.main()
        return code, output.getvalue()

    def test_a_finding_has_the_file_the_line_and_the_kind(self):
        self.write("docs/plans/7-map/plan.md", f"# Plan\r\n\r\nrobin@trailclub.io\r\n```\r\n{GUID}\r\n```\r\n")
        self.assertEqual(list(check_plans.find(self.root)), [
            ("docs/plans/7-map/plan.md:3", f"private data: {EMAIL}"),
            ("docs/plans/7-map/plan.md:5", f"private data: {ID}")])

    def test_every_text_file_below_the_folder_is_read(self):
        names = ["README.md", "7-map/plan.md", "7-map/.notes", "7-map/data.json", "7-map/bin/log.txt",
                 "7-map/fixture/a/b.yml"]
        for name in names:
            self.write(f"docs/plans/{name}", GUID)
        self.write("docs/plans/7-map/windows.txt", GUID, "utf-16")
        self.write("docs/plans/7-map/latin.txt", f"caf\u00e9 {GUID}", "latin-1")
        found = {location for location, _ in check_plans.find(self.root)}
        self.assertEqual(found, {f"docs/plans/{name}:1" for name in [*names, "7-map/windows.txt", "7-map/latin.txt"]})

    def test_other_folders_and_binary_files_are_not_read(self):
        self.write("docs/guide.md", GUID)
        self.write("docs/plans-old/plan.md", GUID)
        self.write("docs/plans/7-map/map.png", b"\x89PNG\r\n\x1a\n\x00\x00" + GUID.encode())
        self.assertEqual(list(check_plans.find(self.root)), [])

    def test_a_private_file_name_is_found_and_not_shown(self):
        self.write("docs/plans/7-map/robin@trailclub.io.md", f"\n{GUID}")
        self.write(f"docs/plans/x-{GUID}/plan.md", "Fine.")
        self.assertEqual(list(check_plans.find(self.root)), [
            ("docs/plans/7-map", f"private data in a file or folder name: {EMAIL}"),
            ("docs/plans/7-map:2", f"private data: {ID}"),
            ("docs/plans", f"private data in a file or folder name: {ID}")])

    def test_the_output_never_holds_what_was_found(self):
        examples = [text for group in PRIVATE.values() for text in group.values()]
        self.write("docs/plans/7-map/plan.md", "\n".join(examples))
        code, output = self.run_main()
        self.assertEqual(code, 1)
        self.assertEqual(len(output.splitlines()), len(examples) + 1)
        for word in ("robin", "trail", "happyhill", "runneradmin", GUID, KEY, JWT, "a1B2", "A1B2", "BEGIN"):
            self.assertNotIn(word.lower(), output.lower())

    def test_findings_give_exit_code_1_and_a_count(self):
        self.write("docs/plans/7-map/plan.md", f"{GUID}\n")
        self.write("docs/plans/7-map/review.md", "Fine.\n")
        code, output = self.run_main()
        self.assertEqual(code, 1)
        self.assertEqual(output.splitlines()[0], f"docs/plans/7-map/plan.md:1: private data: {ID}")
        self.assertTrue(output.splitlines()[1].startswith("1 findings in 2 files."))

    def test_clean_plans_and_no_plans_give_exit_code_0(self):
        self.assertEqual(self.run_main(), (0, "0 findings in 0 files\n"))
        self.write("docs/plans/7-map/plan.md", "\n".join(PUBLIC.values()))
        self.assertEqual(self.run_main(), (0, "0 findings in 1 files\n"))

    def test_it_runs_from_any_folder_and_without_packages(self):
        script = self.root / "tools/quality/check_plans.py"
        script.parent.mkdir(parents=True)
        shutil.copy(check_plans.__file__, script)
        self.write("docs/plans/7-map/plan.md", GUID)
        # -I and -S leave only the standard library: no installed packages, and not even the files beside the script.
        for folder in (self.root, script.parent, self.root / "docs"):
            with self.subTest(folder.name):
                result = subprocess.run([sys.executable, "-I", "-S", str(script)], cwd=folder, capture_output=True,
                                        text=True, timeout=60)
                self.assertEqual((result.returncode, result.stderr), (1, ""))
                self.assertIn(f"docs/plans/7-map/plan.md:1: private data: {ID}", result.stdout)

    def test_a_file_name_that_the_output_cannot_encode_is_escaped(self):
        script = self.root / "tools/quality/check_plans.py"
        script.parent.mkdir(parents=True)
        shutil.copy(check_plans.__file__, script)
        self.write("docs/plans/7-\u8a08\u753b/plan.md", GUID)
        result = subprocess.run([sys.executable, str(script)], capture_output=True, text=True, timeout=60,
                                env={**os.environ, "PYTHONIOENCODING": "cp1252"})
        self.assertEqual((result.returncode, result.stderr), (1, ""))
        self.assertIn(f"docs/plans/7-\\u8a08\\u753b/plan.md:1: private data: {ID}", result.stdout)
        self.assertNotIn(GUID, result.stdout)


if __name__ == "__main__":
    unittest.main()
