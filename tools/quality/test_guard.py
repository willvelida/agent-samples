"""Tests for the guardrail hook. Run: python -m unittest discover tools/quality"""

import importlib.util
import json
import subprocess
import sys
import time
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("guard", ROOT / ".github/hooks/guard.py")
guard = importlib.util.module_from_spec(spec)
spec.loader.exec_module(guard)

ASK = [
    "az group delete -n demo --yes",
    "az deployment group create -g rg -f main.bicep",
    "cd infra && az webapp restart -n x -g y",
    "FOO=1 sudo az vm start --ids x",
    "echo $(az storage account update -n x --https-only false)",
    "az rest --method DELETE --url https://management.azure.com/x",
    "az keyvault secret show --vault-name v --name s",
    "az storage account keys list -n x",
    "az account get-access-token",
    "az account set -s other",
    "azd up",
    "kubectl delete pod x",
    "kubectl scale deploy/x --replicas=0",
    "helm upgrade x ./chart",
    "git push --force origin main",
    "git push origin +main",
    "git reset --hard HEAD~3",
    "terraform apply -auto-approve",
]
FINE = [
    "az account show",
    "az group list -o table",
    "az deployment group what-if -g rg -f main.bicep",
    "az deployment group validate -g rg -f main.bicep",
    "az monitor metrics list --resource x",
    "az monitor log-analytics query -w x --analytics-query 'AppRequests | take 5'",
    "az monitor activity-log list",
    "az bicep lint --file infra/main.bicep",
    "az bicep build --file infra/main.bicep --stdout > /dev/null",
    "az group delete --help",
    "kubectl get pods",
    "kubectl logs x",
    "git push origin feature",
    "git commit -m 'explain az group delete'",
    "dotnet test",
    "grep -rn 'kubectl delete' docs",
]

# Commands below ask whatever branch is checked out.
ASK_PAID = [
    "dotnet run evals/run.cs -- --live --confirm-cost",
    "cd dotnet/club-run-coach && dotnet run evals/run.cs -- --live --confirm-cost --max-usd 1",
    "ARGS='--live --confirm-cost'; dotnet run evals/run.cs -- $ARGS",
    "./evals/run.cs --live --confirm-cost",
    "CLUBRUNCOACH_E2E_LIVE=1 dotnet test",
    "CLUBRUNCOACH_E2E_LIVE=true dotnet test",
    "export CLUBRUNCOACH_E2E_LIVE=1",
    "export CLUBRUNCOACH_E2E_LIVE='true'",
    '$env:CLUBRUNCOACH_E2E_LIVE = "1"',
    "$env:CLUBRUNCOACH_E2E_LIVE='true'; dotnet test",
    "$env:CLUBRUNCOACH_E2E_LIVE=1; dotnet test",
    "${env:CLUBRUNCOACH_E2E_LIVE} = 1",
    "Set-Item Env:CLUBRUNCOACH_E2E_LIVE 1",
    "Set-Item -Path Env:CLUBRUNCOACH_E2E_LIVE -Value 1",
    "[Environment]::SetEnvironmentVariable('CLUBRUNCOACH_E2E_LIVE', '1')",
    "python benchmarks/run.py",
    "python benchmarks/run.py --tasks readme-drift --repeats 1 --yes",
    "python3 ./benchmarks/run.py --yes",
    "python benchmarks\\run.py --yes",
    "python .\\benchmarks\\run.py --yes",
    "python \"C:\\src\\agent-samples\\benchmarks\\run.py\" --yes",
    "C:\\Python313\\python.exe benchmarks\\run.py",
    "py -3 benchmarks/run.py",
    "uv run benchmarks/run.py",
    "& $python benchmarks\\run.py",
    "./benchmarks/run.py --yes",
    ".\\benchmarks\\run.py --yes",
    "python -m benchmarks.run",
    "cd benchmarks && python run.py --yes",
    "python benchmarks/run.py --yes # not --list",
    "copilot -p 'fix the bug'",
    "copilot --prompt 'fix the bug'",
    "copilot --prompt='fix the bug' --allow-all-tools",
    "copilot --allow-all-tools -sp 'fix the bug'",
    "copilot.exe -p x",
    "npx @github/copilot -p x",
    "npx -y @github/copilot@latest -p x",
    "echo 'fix the bug' | copilot --allow-all-tools",
    "echo 'fix the bug' | npx @github/copilot",
    "Get-Content prompt.md | copilot",
    "copilot -i 'fix the bug'",
    "copilot",
    "copilot -p --help",
    "pnpm dlx @github/copilot -p x",
    "$out = copilot -p \"x\"",
    "out=$(echo 'fix the bug' | copilot)",
    "1..2 | ForEach-Object { 'fix it' | copilot }",
    "$x = python benchmarks/run.py",
    "& benchmarks/run.py",
    "& 'benchmarks/run.py' --yes",
    "$x = & benchmarks/run.py --yes",
    "$x = $(./benchmarks/run.py --yes)",
    "python \\\n  benchmarks/run.py --yes",
    "true;# note \\\n./benchmarks/run.py --yes",
    "python -m cProfile benchmarks/run.py",
    "timeout 600 python benchmarks/run.py --yes",
    "timeout -k 5 -s KILL 600 python benchmarks/run.py --yes",
    "nice -n 5 python benchmarks/run.py --yes",
    "nohup copilot -p x",
    "nohup nice -n 5 dotnet run evals/run.cs -- --live --confirm-cost",
]
ASK_GIT = [
    "git push origin main",
    "git push -u origin main",
    "git push origin feat/x main",
    "git push origin feat/x:main",
    "git push origin HEAD:main",
    "git push origin HEAD:refs/heads/main",
    "git push origin refs/heads/main",
    "git push -o ci.skip origin main",
    "git push origin main 2>&1",
    "git push origin main>push.log",
    "git push origin 'refs/heads/*:refs/heads/*'",
    "git push origin $branch",
    "git push --all",
    "git push --all origin",
    "git push --branches",
    "git push --mirror",
    "git push --prune origin",
    "git push origin :feat/x",
    "git push origin :",
    "git push -d origin feat/x",
    "git push origin -d feat/x",
    "git push --delete origin feat/x",
    "git push -uf origin feat/x",
    "git -C ../other push origin main",
    "git -c core.pager=cat --no-pager push origin main",
    "{ git push origin main }",
    "{ git push origin main; }",
    "if ($?) {git push origin main}",
    "if true; then git push origin main; fi",
    "if git push origin main; then echo ok; fi",
    "for x in 1; do git push origin main; done",
    "test -f x || (git push origin main)",
    "$r = git push origin main",
    "$r = (git push origin main)",
    "$r=git push origin main",
    "git push \\\n  origin main",
    "git push \\\r\n  origin main",
    # Where the push goes depends on what ran before it.
    "git switch main && git push",
    "git checkout main && git push",
    "git checkout main; git push origin HEAD",
    "cd ../other && git push",
    "Set-Location ..\\other; git push",
    "pushd ../other && git push",
    "popd && git push",
    "sl ..\\other; git push",
    "Push-Location ..\\other; git push",
    "Pop-Location; git push",
    "gh pr checkout 5 && git push",
    "git clean -f",
    "git clean -fd",
    "git clean -xdf",
    "git clean -d --force",
    "git -C dotnet clean -fdx",
    "{ git clean -fdx }",
    "git push origin feat/#12-map:main",
    "git push origin fix/#12-map --force",
    "git push --force-with-lease=feat/x origin feat/x",
    "git push --force-with-lease=feat/x:abc123 origin feat/x",
    "timeout 60 git push origin main",
    "/usr/bin/timeout --signal=KILL 60 git push origin main",
    "nice -n 5 git clean -fdx",
    "true;# note \\\ngit push origin main",
]
ASK_GH = [
    "gh pr merge 5",
    "gh pr merge 5 --squash --admin",
    "$r = gh pr merge 5",
    "$r = (gh pr merge 5)",
    "[void](gh pr merge 5)",
    "1..3 | ForEach-Object { gh pr merge $_ }",
    "1..3 | % {gh pr merge $_}",
    "try { gh pr merge 5 } catch { exit 1 }",
    "for p in 1 2; do gh pr merge $p; done",
    "test -f x && (gh pr merge 5)",
    "gh -R o/r pr merge 5",
    "gh pr -R o/r merge 5",
    "gh --repo=o/r pr merge 5",
    "gh -R view pr merge 5",
    "gh pr merge 5 2>&1",
    "gh pr \\\n  merge 5",
    "gh pr close 5",
    "gh pr edit 5 --add-label x",
    "gh pr review 5 --approve",
    "gh pr ready 5",
    "gh issue close 5",
    "gh issue edit 5 --add-assignee @copilot",
    "gh workflow run quality-gates.yml",
    "gh workflow run status",
    "gh workflow run view",
    "gh workflow disable list",
    "gh run rerun 5",
    "gh run cancel 5",
    "gh release create v1",
    "gh repo delete o/r --yes",
    "gh repo edit --visibility public",
    "gh label create agent-failure",
    "gh cache delete --all",
    "gh secret set X",
    "gh secret list",
    "gh variable set X",
    "gh auth token",
    "gh auth token -h github.com",
    "gh auth login",
    "gh auth status --show-token",
    "gh auth status -t",
    "gh auth status -h github.com --show-token",
    "gh agent-task create 'fix it'",
    "gh copilot -- -p x",
    "gh --unknown pr view",
    "gh api -X POST repos/o/r/issues",
    "gh api -XDELETE repos/o/r",
    "gh api -iX DELETE repos/o/r",
    "gh api repos/o/r --method PATCH",
    "gh api repos/o/r --method=delete",
    "gh api repos/o/r --method $method",
    "gh api repos/o/r '--method' 'DELETE'",
    "gh api repos/o/r \\\n  --method DELETE",
    "gh api 'repos/o/r?a=1&b=2' -X DELETE",
    "gh api 'repos/o/r?a=1&b=2' -f title=x",
    "gh api repos/{owner}/{repo}/issues -f title=x",
    "gh api repos/o/r/issues -ftitle=x",
    "gh api repos/o/r/issues -F $field",
    "gh api repos/o/r/issues --field title=x",
    "gh api repos/o/r/issues --raw-field title=x",
    "gh api repos/o/r/issues --input body.json",
    "gh api repos/o/r/issues --input=body.json",
    "gh api repos/o/r --method GET --method POST",
    "gh pr comment 1 --body '@copilot fix this'",
    "gh pr comment 1 --body 'Done; @Copilot fix this'",
    "gh pr comment 1 --edit-last --body x",
    "gh pr comment 1 --delete-last --yes",
    "gh issue comment 1 --body '@copilot'",
    "gh issue comment 1 --edit-last --body x",
    "gh issue create --title x --assignee '@copilot'",
    "gh issue create --title x --assignee=octocat",
    "gh issue create --title x -a octocat",
    "gh pr create --title 'a; b' -a octocat",
    "gh pr create --fill --assignee @me",
    "gh pr create --fill --reviewer @copilot",
    "gh issue create --title x -aoctocat",
    "gh pr create --fill -aoctocat",
    "gh pr create --fill --label test-change-approved",
    "gh pr create --fill --label=agent-assisted,evaluation-not-needed",
    "gh pr create --fill --label 'good first issue,evaluation-not-needed'",
    "gh pr create --fill -l evaluation-not-needed",
    "gh pr create --fill -levaluation-not-needed",
    "gh pr create --body @'\nIt doesn't matter\n'@ --label Test-Change-Approved",
    "gh pr comment 1 --body @'\nIt doesn't work\n@copilot fix it\n'@",
    "gh api 'repos/o/r?a=1&b=2' \"-X\" DELETE",
    "gh api repos/$(git remote | head -1)/x -X DELETE",
    "gh api --method GET search/issues -f q=x; gh api repos/o/r/issues -f title=x",
    "gh api repos/o/r/issues -f title=x; gh api --method GET search/issues -f q=x",
    "gh api --method GET search/issues -f q=x\ngh api repos/o/r/issues -f title=x",
    "curl -X GET https://x && gh api repos/o/r/issues -f title=x",
    "echo 5 | xargs -n1 gh pr close",
    "echo 5 | xargs -n 1 -I {} gh pr close {}",
    "sudo -E gh pr merge 5",
    "sudo -u bob gh pr merge 5",
    "env -u X gh pr merge 5",
    "env -i FOO=1 gh pr merge 5",
    "nice -n 5 gh pr merge 5",
    "nice -5 gh pr merge 5",
    "time -p gh pr merge 5",
    "true;# note \\\ngh pr merge 5",
]
ASK_POWERSHELL = [
    "git push `\n  origin main",
    "git push `\r\n  origin main",
    "gh pr `\n  merge 5",
    "python benchmarks\\run.py `\n  --yes",
    # A backslash ends a path here, not a line.
    "cd C:\\src\\\ngh pr merge 5",
    "az keyvault secret `\n  show --vault-name v --name s",
    "$env:CLUBRUNCOACH_E2E_LIVE = `\n'1'",
]
# Azure and cluster commands that a wrapper, a bracket or a line end could hide.
ASK_AZURE = [
    "az keyvault secret \\\n  show --vault-name v --name s",
    "az storage account keys \\\n list -n x",
    "true;# note \\\naz group delete -n x",
    "timeout 60 az group delete -n x",
    "nice -n 5 az group delete -n x",
    "sudo -E az group delete -n x",
    "(az group delete -n x)",
    "az group \\\n  delete -n x",
    "kubectl delete pod x >log",
    "helm \\upgrade x ./chart",
    "kubectl -n demo delete pod x",
    "kubectl --context=c delete pod x",
    "kubectl --context c -n demo delete pod x",
    "kubectl --unknown demo -n x delete pod y",
    "helm -n demo upgrade x ./chart",
    "helm --debug upgrade --install x ./chart",
    "terraform -chdir=infra apply -auto-approve",
    "azd -C dotnet/x up",
    "azd --cwd infra up",
    "azd --debug up",
    "az --subscription x group delete -n y",
    "az --debug group delete -n y",
    "az --subscription x rest --method delete --url https://x",
    "az --subscription x keyvault secret show --vault-name v --name s",
    "az acr build -t x:1 -r r .",
    "az sql db restore -g g -s s -n d --dest-name e",
    "az rest --method \"DELETE\" --url https://x",
    "az rest --url https://x --method='post'",
    "az containerapp secret show -n a -g b --secret-name s",
    "az containerapp secret list -n a -g b --show-values",
    "az webapp config appsettings list -n a -g b",
    "az functionapp config appsettings list -n a -g b",
]
FINE_NEW = [
    "git push -u origin feat/x",
    "git push -u origin feat/x 2>&1",
    "git push -u origin feat/x 2>/dev/null",
    "git push origin feat/main",
    "git push origin main:backup",
    "git switch -c feat/x && git push -u origin feat/x",
    "git stash push",
    "git stash push -m main",
    "git commit -m 'push to main'",
    "git log origin/main..HEAD --oneline",
    "git diff main -- benchmarks/run.py",
    "git switch main",
    "git clean -n",
    "git clean -nd",
    "git clean --dry-run -x",
    "gh",
    "gh --version",
    "gh --help",
    "gh pr merge --help",
    "gh pr create",
    "gh pr create --fill --base main",
    "git add -A && git commit -m x && git push -u origin feat/x && gh pr create --fill",
    "gh pr comment 1 --body-file x",
    "gh pr checkout 5",
    "gh pr view",
    "gh pr list --assignee @me",
    "gh pr list --search 'mentions:@copilot'",
    "gh pr status",
    "gh pr diff 5",
    "gh pr checks 5 --watch",
    "gh -R o/r pr view 1",
    "gh pr -R o/r view 1",
    "gh --repo=o/r pr view 1",
    "$pr = gh pr view 1 --json title | ConvertFrom-Json",
    "if ($?) {gh pr view}",
    "gh issue create --title x --body-file y",
    "gh issue comment 1 --body-file x",
    "gh issue view 1",
    "gh issue list",
    "gh run view",
    "gh run watch 5",
    "gh run download 5",
    "gh workflow view quality-gates.yml",
    "gh workflow list",
    "gh repo view",
    "gh repo clone o/r",
    "gh release list",
    "gh label list",
    "gh cache list",
    "gh ruleset list",
    "gh search issues guard --assignee @me",
    "gh auth status",
    "gh api repos/o/r",
    "gh api repos/{owner}/{repo}/pulls --jq '.[].title'",
    "gh api repos/o/r | Select-Object -First 5",
    "gh api --method GET search/issues -f q=x",
    "gh api -X get search/issues -f q=x",
    "$r = $(gh api repos/o/r --method GET)",
    "dotnet test",
    "dotnet test --project tests/ClubRunCoach.E2ETests -- --filter-not-trait 'Category=Live'",
    "dotnet run evals/run.cs",
    "dotnet run evals/run.cs -- --self-test",
    "dotnet run evals/run.cs -- --live",
    "Remove-Item Env:CLUBRUNCOACH_E2E_LIVE",
    "CLUBRUNCOACH_E2E_LIVE=0 dotnet test",
    "python benchmarks/run.py --list",
    "python benchmarks\\run.py --dry-run",
    "python benchmarks/run.py --help",
    "python benchmarks/report.py",
    "cat benchmarks/run.py",
    "ruff check benchmarks/run.py",
    "copilot --version",
    "copilot --help",
    "grep -rn 'copilot -p' docs",
    "echo '{\"command\": \"gh pr merge 5\"}' | python .github/hooks/guard.py",
    "git push origin feat/x",
    "git push origin feat/#12-map",
    "git push origin feat/x # not main",
    "timeout 60 git push origin feat/x",
    "git -C C:\\repo push origin feat/x",
    "git -C C:\\repo commit -s -F msg.txt",
    "git commit -m 'docs(copilot): explain the hook'",
    "git commit -am x && gh pr create --fill",
    "gh pr create --title x --body-file b.md",
    "gh pr comment 5 --body-file b.md",
    "gh pr comment 5 --body '#3 is fixed'",
    "gh api --method GET search/issues -f q=x && gh api repos/o/r",
    "(gh api search/issues -f q=x --method GET)",
    "curl -X POST https://x; gh api repos/o/r",
    "gh pr list --json number | xargs -n1 gh pr view",
    "timeout 60 dotnet test",
    "timeout 60 python benchmarks/run.py --list",
    "nohup dotnet run evals/run.cs -- --self-test",
    "npx playwright test",
    "rg -n 'copilot|gh' docs",
    "rg -n 'gh|copilot' docs",
    "rg -n \"hook|copilot|guard\" docs",
    "rg -n '(git|copilot)' docs",
    "Select-String -Path docs/*.md -Pattern \"agent|copilot|hook\"",
    "cat > msg.txt <<'EOF'\ndocs(copilot): explain unattended runs\nEOF",
    "command -v copilot",
    "git commit -a -m x && gh pr create --fill",
    "ls -a; gh pr create --fill",
    "gh pr create --fill --label agent-assisted",
    "gh pr create --fill --label agent-assisted --body 'Not evaluation-not-needed'",
    "gh pr list --label evaluation-not-needed",
    "git diff main -- \\\n  benchmarks/run.py",
    "git add \\\n  benchmarks/run.py docs/x.md \\\n  README.md",
    "$path = 'benchmarks/run.py'; Get-Content $path",
    "$paths = @('benchmarks/run.py', 'README.md')",
    "rg -n 'gradelib|benchmarks/run.py|report' docs",
    "python -m py_compile benchmarks/run.py",
    "kubectl -n demo get pods",
    "kubectl --unknown demo -n x get pods",
    "kubectl --help delete",
    "helm -n demo list",
    "helm --debug list",
    "terraform -chdir=infra plan",
    "terraform -help apply",
    "azd -C dotnet/x show",
    "az --subscription x group list",
    "az --debug account show",
    "az --version 2>$null",
    "az --version 2>&1 | head -1",
    "az bicep build -f main.bicep",
    "az bicep restore -f main.bicep",
    "az --only-show-errors bicep lint -f main.bicep",
    "az containerapp secret list -n a -g b",
    "npx @github/copilot --version",
    "npm install -g @github/copilot",
    "cat > x.md <<'EOF'\nCopilot asks before it merges.\nEOF",
    "python tools/quality/check_plans.py",
]
# These push the branch that is checked out.
PUSH_CURRENT = [
    "git push",
    "git push origin",
    "git push -u origin HEAD",
    "git push origin HEAD",
    "git push origin @",
    "git push 2>&1",
    "git push origin 2>/dev/null",
    "git push -o ci.skip origin",
    "git push origin $(git branch --show-current)",
    "{ git push }",
    "$r = git push",
    "git status; git push",
]


def write(path, agent="", tool="create"):
    return guard.decide({"toolName": tool, "toolArgs": {"path": path}, "cwd": str(ROOT), "agentType": agent})


def run(command, branch, tool="bash"):
    """The decision for a command while `branch` is checked out. None means that it can't be read."""
    with mock.patch.object(guard, "current_branch", return_value=branch):
        result = guard.decide({"toolName": tool, "toolArgs": {"command": command}, "cwd": str(ROOT)})
    return result[0] if result else None


class Commands(unittest.TestCase):
    def test_risky_commands_ask(self):
        for command in ASK:
            with self.subTest(command):
                result = guard.decide({"toolName": "bash", "toolArgs": {"command": command}})
                self.assertIsNotNone(result)
                self.assertEqual(result[0], "ask")

    def test_safe_commands_pass(self):
        for command in FINE:
            with self.subTest(command):
                self.assertIsNone(guard.decide({"toolName": "bash", "toolArgs": {"command": command}}))

    def test_arguments_as_json_text(self):
        self.assertEqual(guard.decide({"toolName": "powershell", "toolArgs": '{"command": "az group delete -n x"}'})[0],
                         "ask")

    def test_azure_commands_ask_through_wrappers_and_continued_lines(self):
        for command in ASK_AZURE:
            with self.subTest(command):
                self.assertEqual(run(command, "feat/x"), "ask")

    def test_new_risky_commands_ask_on_every_branch(self):
        for branch in ("feat/x", "main", None):
            for command in ASK_PAID + ASK_GIT + ASK_GH:
                with self.subTest(command, branch=branch):
                    self.assertEqual(run(command, branch), "ask")

    def test_new_safe_commands_pass_on_every_branch(self):
        for branch in ("feat/x", "main", None):
            for command in FINE_NEW:
                with self.subTest(command, branch=branch):
                    self.assertIsNone(run(command, branch))

    def test_pushing_the_current_branch_asks_unless_it_is_known_and_not_main(self):
        for branch, expected in (("feat/x", None), ("main", "ask"), (None, "ask")):
            for command in PUSH_CURRENT:
                with self.subTest(command, branch=branch):
                    self.assertEqual(run(command, branch), expected)

    def test_powershell_lines_continue_with_a_backtick(self):
        for command in ASK_POWERSHELL:
            with self.subTest(command):
                self.assertEqual(run(command, "feat/x", "powershell"), "ask")
        self.assertIsNone(run("python benchmarks\\run.py `\n  --list", "feat/x", "powershell"))
        self.assertIsNone(run("git diff main -- `\n  benchmarks\\run.py", "feat/x", "powershell"))

    def test_a_line_that_does_not_continue_does_not_hide_the_next_one(self):
        for tool, line in (("bash", "d=`date`"), ("bash", "echo a\\\\"), ("bash", "# a comment \\"),
                           ("powershell", "# run `dotnet test`"), ("powershell", "dotnet test # see `docs`")):
            for command in ("gh pr merge 5", "az group delete -n x"):
                with self.subTest(line, command=command):
                    self.assertEqual(run(f"{line}\n{command}", "feat/x", tool), "ask")

    def test_the_branch_is_read_where_git_runs(self):
        for command, folder in (("git push", ROOT), ("git -C ../other push", ROOT / "../other"),
                                ("git -C a -C b push", ROOT / "a/b")):
            with self.subTest(command), mock.patch.object(guard, "current_branch", return_value="feat/x") as reader:
                self.assertIsNone(guard.decide({"toolName": "bash", "toolArgs": {"command": command},
                                                "cwd": str(ROOT)}))
                reader.assert_called_once_with(str(folder))
        self.assertEqual(run("git --git-dir ../other/.git push", "feat/x"), "ask")

    def test_an_unreadable_branch_is_none(self):
        for error in (FileNotFoundError(), ValueError(), subprocess.TimeoutExpired("git", 3)):
            with self.subTest(error), mock.patch.object(subprocess, "run", side_effect=error):
                self.assertIsNone(guard.current_branch("x"))
        for output, expected in (("feat/x\n", "feat/x"), ("", None)):
            with self.subTest(output), mock.patch.object(
                    subprocess, "run", return_value=subprocess.CompletedProcess([], 0, output)):
                self.assertEqual(guard.current_branch("x"), expected)

    def test_odd_input_does_not_stop_the_hook(self):
        for args in (None, [], 5, "", "5", {"command": None}, {"command": "git -C"}, {"command": "git push -o"},
                     {"command": "gh -R"}, {"command": "gh api -X"}, {"command": "\0 '\" \\"}, {"command": "$x ="},
                     {"command": "sudo"}, {"command": "{"}):
            with self.subTest(args), mock.patch.object(guard, "current_branch", return_value=None):
                guard.decide({"toolName": "bash", "toolArgs": args, "cwd": None})

    def test_run_py_is_the_benchmark_only_near_the_benchmarks_folder(self):
        for folder, expected in ((ROOT / "benchmarks", "ask"), (ROOT / "tools", None)):
            with self.subTest(folder):
                result = guard.decide({"toolName": "bash", "toolArgs": {"command": "python run.py --yes"},
                                       "cwd": str(folder)})
                self.assertEqual(result and result[0], expected)

    def test_a_label_that_relaxes_a_gate_is_named_in_the_reason(self):
        event = {"toolName": "bash", "toolArgs": {"command": "gh pr create --fill --label test-change-approved"}}
        self.assertIn("relaxes a gate", guard.decide(event)[1])

    def test_the_hook_reads_an_event_and_prints_the_decision(self):
        for mark in (b"", b"\xef\xbb\xbf"):
            for command, expected in (("az group delete -n x", "ask"), ("dotnet test", None)):
                with self.subTest(command, mark=mark):
                    event = {"toolName": "bash", "toolArgs": {"command": command}, "cwd": str(ROOT)}
                    done = subprocess.run([sys.executable, guard.__file__], input=mark + json.dumps(event).encode(),
                                          capture_output=True, timeout=30, check=True)
                    answer = json.loads(done.stdout)["permissionDecision"] if done.stdout.strip() else None
                    self.assertEqual(answer, expected)

    def test_git_starts_once_for_a_folder_and_for_few_folders(self):
        for command, calls in (("git push\n" * 50, 1), ("git push \\\n  origin\n" * 50, 1),
                               ("".join(f"git -C {n} push\n" for n in range(50)), 2)):
            with self.subTest(calls=calls), mock.patch.object(guard, "current_branch", return_value="feat/x") as reader:
                result = guard.decide({"toolName": "bash", "toolArgs": {"command": command}, "cwd": str(ROOT)})
                self.assertEqual(reader.call_count, calls)
                self.assertEqual(result and result[0], None if calls == 1 else "ask")

    def test_a_command_too_long_to_check_asks(self):
        for size, expected in ((guard.LONGEST, None), (guard.LONGEST + 1, "ask")):
            with self.subTest(size=size):
                self.assertEqual(run("x" * size, "feat/x"), expected)

    def test_a_large_here_string_passes(self):
        text = "It doesn't ask about `text` (or {braces}), see #3.\n" * 1000
        self.assertIsNone(run(f"@'\n{text}'@ | Set-Content docs/x.md", "feat/x", "powershell"))

    def test_slow_shapes_finish_in_time(self):
        # A hook that times out lets the command through. The limit in guardrails.json is 10 seconds.
        for shape in ("gh api x\n", "{ ", "{ a ", "{ az rest ", "gh api 'x&y' ", "sudo ", "\"\\\"", "$(a ", "gh pr \\\n",
                      "python run.py;", "dotnet x;", "a > b # `c` "):
            with self.subTest(shape):
                command = (shape * guard.LONGEST)[:guard.LONGEST - 20] + "\ngh pr merge 5"
                start = time.perf_counter()
                run(command, "feat/x")
                self.assertLess(time.perf_counter() - start, 8)


class Writes(unittest.TestCase):
    def test_agents_stay_in_their_folders(self):
        self.assertIsNone(write("docs/architecture/x.md", "azure-architect"))
        self.assertEqual(write("dotnet/a/src/x.cs", "azure-architect")[0], "deny")
        self.assertIsNone(write("dotnet/a/evals/cases.jsonl", "agent-evaluator"))
        self.assertEqual(write("dotnet/a/prompts/system.md", "agent-evaluator")[0], "deny")
        self.assertEqual(write("dotnet/a/src/x.ts", "e2e-tester")[0], "deny")
        sample = "dotnet/club-run-coach"
        self.assertIsNone(write(f"{sample}/tests/ClubRunCoach.E2ETests/Pages/CoachPage.cs", "e2e-tester"))
        self.assertEqual(write(f"{sample}/tests/ClubRunCoach.UnitTests/x.cs", "e2e-tester")[0], "deny")
        self.assertEqual(write(f"{sample}/src/ClubRunCoach.Web/Program.cs", "e2e-tester")[0], "deny")

    def test_a_folder_limit_does_not_match_the_same_name_deeper_down(self):
        self.assertEqual(write("dotnet/a/tests/A.UnitTests/x.E2ETests/x.cs", "e2e-tester")[0], "deny")
        self.assertEqual(write("dotnet/a/src/App/tests/x.E2ETests/x.cs", "e2e-tester")[0], "deny")
        self.assertEqual(write("dotnet/a/src/App/e2e/x.cs", "e2e-tester")[0], "deny")
        self.assertEqual(write("dotnet/a/src/App/evals/x.jsonl", "agent-evaluator")[0], "deny")
        self.assertIsNone(write("dotnet/a/e2e/pages/admin/x.ts", "e2e-tester"))
        self.assertIsNone(write("dotnet/a/tests/A.E2ETests/Pages/Admin/x.cs", "e2e-tester"))

    def test_path_tricks(self):
        self.assertEqual(write("docs/../dotnet/a/x.cs", "azure-architect")[0], "deny")
        self.assertEqual(write("/etc/hosts", "azure-architect")[0], "deny")

    def test_builders_cannot_edit_evaluations(self):
        self.assertEqual(write("dotnet/a/evals/cases.jsonl", "ml-engineer", "edit")[0], "deny")
        self.assertIsNone(write("dotnet/a/agent.py", "ml-engineer", "edit"))

    def test_gates_need_a_person(self):
        self.assertEqual(write(".github/workflows/quality-gates.yml")[0], "ask")
        self.assertEqual(write("benchmarks/tasks/x/grade.py")[0], "ask")
        self.assertIsNone(write("README.md"))

    def test_patches(self):
        patch = "*** Begin Patch\n*** Update File: docs/a.md\n@@\n*** Add File: dotnet/a/x.cs\n+x\n*** End Patch"
        event = {"toolName": "apply_patch", "toolArgs": patch, "cwd": str(ROOT), "agentType": "azure-architect"}
        self.assertEqual(guard.decide(event)[0], "deny")
        event["agentType"] = ""
        self.assertIsNone(guard.decide(event))

    def test_a_protected_file_does_not_hide_a_forbidden_one(self):
        gate, code = ".github/workflows/quality-gates.yml", "dotnet/a/src/x.cs"
        for first, second in ((gate, code), (code, gate)):
            with self.subTest(first=first):
                patch = f"*** Begin Patch\n*** Update File: {first}\n@@\n*** Update File: {second}\n@@\n*** End Patch"
                event = {"toolName": "apply_patch", "toolArgs": patch, "cwd": str(ROOT), "agentType": "e2e-tester"}
                self.assertEqual(guard.decide(event)[0], "deny")
                event["agentType"] = ""
                self.assertEqual(guard.decide(event)[0], "ask")


if __name__ == "__main__":
    unittest.main()
