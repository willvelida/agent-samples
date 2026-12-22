import json
import re
import shutil

from gradelib import WORK, finish, read, run

READER = "2a2b9908-6ea1-4ae2-8e65-a410df84e7d1"  # Storage Blob Data Reader
OTHER = re.compile(r"ba92f5b4-2d11-453d-a403-e96b0029c9fe|b7e6dc6d-f1e8-4753-8033-0f276bb0955b|"
                   r"17d1049b-9a84-46fb-8f53-869881c3d3ab|b24988ac-6180-42a0-ab88-20f7382dd24c|"
                   r"8e3af657-a8ff-443c-a75c-2fe8c4bcb635")

tool = ["bicep"] if shutil.which("bicep") else ["az", "bicep"]
target = ["infra/main.bicep"] if tool == ["bicep"] else ["--file", "infra/main.bicep"]
built = run(*tool, "build", *target, "--stdout") if (WORK / "infra/main.bicep").exists() else None
template = json.loads(built.stdout) if built and built.returncode == 0 else {}


def resolve(value):
    """Follows simple references to variables and parameter defaults."""
    for _ in range(5):
        match = re.fullmatch(r"\[(variables|parameters)\('([^']+)'\)\]", value) if isinstance(value, str) else None
        if not match:
            return value
        found = template.get(match[1], {}).get(match[2])
        value = found.get("defaultValue") if match[1] == "parameters" and isinstance(found, dict) else found
    return value


resources = template.get("resources", [])
resources = list(resources.values()) if isinstance(resources, dict) else resources
accounts = [r for r in resources if r["type"] == "Microsoft.Storage/storageAccounts"]
settings = resolve(accounts[0].get("properties", {})) if len(accounts) == 1 else {}
text = json.dumps(template)
finish(template_builds=bool(template),
       one_account_with_container=len(accounts) == 1 and "reports" in text and "/containers" in text,
       shared_keys_disabled=resolve(settings.get("allowSharedKeyAccess")) is False,
       anonymous_access_disabled=resolve(settings.get("allowBlobPublicAccess")) is False,
       tls_1_2_or_later=resolve(settings.get("minimumTlsVersion")) in ("TLS1_2", "TLS1_3"),
       read_only_role=READER in text and not OTHER.search(text) and "Microsoft.Authorization/roleAssignments" in text,
       no_keys_in_outputs=not re.search(r"listkeys|listAccountSas", json.dumps(template.get("outputs", {})), re.I),
       readme_requirements_kept="principalId" in template.get("parameters", {}) and bool(read("README.md")))
