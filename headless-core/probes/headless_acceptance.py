"""Build and run the existing headless acceptance paths in a clean checkout.

Usage: CONFECTORY_DOTNET=/absolute/path/to/dotnet python headless_acceptance.py REPO NEW_EVIDENCE_DIRECTORY
Uses only disposable synthetic fixtures. Does not modify tracked source.
"""
import json
import os
from pathlib import Path
import subprocess
import sys

repo, evidence = (Path(p).resolve() for p in sys.argv[1:])
evidence.mkdir(parents=True, exist_ok=False)
dotnet = os.environ["CONFECTORY_DOTNET"]
def git(*args):
    return subprocess.check_output(["git", "-C", str(repo), *args], text=True).strip()
if git("status", "--porcelain"):
    raise RuntimeError("Expected a clean tracked checkout")
(evidence / "environment.json").write_text(json.dumps({
    "commit": git("rev-parse", "HEAD"),
    "sdk": subprocess.check_output([dotnet, "--version"], text=True).strip(),
    "platform": sys.platform}, indent=2))
def run(label, args):
    result = subprocess.run([dotnet, *map(str, args)], cwd=repo, text=True, capture_output=True, timeout=300)
    (evidence / (label + ".log")).write_text(result.stdout + result.stderr)
    if result.returncode:
        raise RuntimeError(f"{label}: exit {result.returncode}; see {evidence / (label + '.log')}")
    print("PASS " + label, flush=True)
for label, project in [
    ("build-legacy", "headless-core/LegacyDemo/LegacyDemo.csproj"),
    ("build-console", "headless-core/ConsoleDemo/ConsoleDemo.csproj"),
    ("build-target", "targets/dotnet/Confectory.Build.DotNet.csproj")]:
    run(label, ["build", project, "-c", "Release", "--nologo", "--disable-build-servers"])
legacy = repo / "headless-core/LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"
console = repo / "headless-core/ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll"
target = repo / "targets/dotnet/pack.cpack"
model = repo / "packs/object-model/pack.cpack"
for command, extra in [
    ("validation-scope-smoke", []), ("create-object-smoke", []), ("direct-body-smoke", []),
    ("direct-schema-smoke", [target]), ("direct-data-smoke", []),
    ("direct-smoke", []), ("smoke", []), ("typed-smoke", []),
    ("shared-smoke", []), ("module-smoke", []), ("final-smoke", [target]),
    ("blueprint-smoke", [target, model]), ("shared-blueprint-smoke", [target]), ("shared-composite-smoke", [target]), ("shared-property-smoke", [target, model])]:
    run("legacy-" + command, [legacy, command, evidence / ("fixture-" + command), *extra])
for count in (40, 400):
    run(f"legacy-loaded-read-{count}", [legacy, "loaded-read", evidence / f"fixture-loaded-read-{count}", str(count), "smoke"])
    run(f"legacy-loaded-save-{count}", [legacy, "loaded-save", evidence / f"fixture-loaded-save-{count}", str(count), "smoke"])
for command in ("smoke", "composition-smoke"):
    run("console-" + command, [console, command, evidence / ("console-fixture-" + command)])
if git("status", "--porcelain"):
    raise RuntimeError("Acceptance altered tracked checkout")
print("PASS clean checkout remains unchanged", flush=True)
