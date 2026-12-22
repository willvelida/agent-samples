"""Tests for the guardrail hook. Run: python -m unittest discover tools/quality"""

import importlib.util
import unittest
from pathlib import Path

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


def write(path, agent="", tool="create"):
    return guard.decide({"toolName": tool, "toolArgs": {"path": path}, "cwd": str(ROOT), "agentType": agent})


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
