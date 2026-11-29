"""Compare legacy compiler/runtime selection with the headless module smoke.
Usage: python module_legacy_oracle.py REPO MODULE_SMOKE_ROOT NEW_ORACLE_ROOT
Requires the existing legacy CLI and target/dotnet Release builds.
Only copies synthetic fixtures; no user project or source is edited.
"""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

repo, source, destination = (Path(p).resolve() for p in sys.argv[1:])
destination.mkdir(parents=True, exist_ok=False)
for name in ("app", "lib"):
    shutil.copytree(source / name, destination / name)
app, lib = destination / "app", destination / "lib"
# The smoke deliberately ends with broken bodies; reset only this copied fixture.
(lib / "default.csbody").write_text("item.Count += (int)mood + calls.Other.Invoke(2); return item;")
(lib / "override-linux.csbody").write_text("item.Count += 200; return item;")
symbol = lambda s: "E" + hashlib.sha256(json.dumps(s, separators=(",", ":")).encode()).hexdigest()[:24]
prefix = "Confectory.Information." + symbol("Mod.Lib") + "."
payload, kind = prefix + symbol("Mod.Lib::Payload"), prefix + symbol("Mod.Lib::Mood")
sig = f"({payload}, {kind}) -> {payload}"
(app / "Oracle.celem").write_text("function Mod.App::Oracle () -> int { provide Mod.App::Oracle with Mod.App::OracleBody; }")
(app / "OracleBody.celem").write_text(
    "implementation Mod.App::OracleBody for Mod.App::Oracle () -> int { "
    f"import Mod.Lib::Adjust as Default {sig} in Mod.App::Default; "
    f"import Mod.Lib::Adjust as Explicit {sig} in Mod.App::Explicit; "
    f"import Mod.Lib::Adjust as InheritedDefault {sig} in Mod.App::InheritedDefault; "
    f"import Mod.Lib::Adjust as InheritedExplicit {sig} in Mod.App::InheritedExplicit; "
    f"import Mod.Lib::Adjust as ChildChoice {sig} in Mod.App::ChildChoice; "
    f"import Mod.Lib::Adjust as ForeignChild {sig} in Mod.App::ForeignChild; "
    "body common \"oracle.csbody\"; }")
(app / "oracle.csbody").write_text(
    f'var item = new {payload} {{ Count = 10, Text = "keep" }}; '
    f'var mood = {kind}Ids.FromId("ready"); '
    'var a = calls.Default.Invoke(item, mood); var b = calls.Explicit.Invoke(item, mood); '
    'var c = calls.InheritedDefault.Invoke(item, mood); var d = calls.InheritedExplicit.Invoke(item, mood); '
    'var e = calls.ChildChoice.Invoke(item, mood); var f = calls.ForeignChild.Invoke(item, mood); '
    'Console.WriteLine(a.Count + "," + b.Count + "," + c.Count + "," + d.Count + "," + e.Count + "," + f.Count); return 0;')
manifest = app / "project.cproj"
text = manifest.read_text().replace(
    "target portable Mod.App::Tool; target linux Mod.App::Tool;",
    f'registry Confectory.Build.DotNet "{(repo / "targets/dotnet/pack.cpack").as_posix()}"; '
    'dependency Confectory.Build.DotNet version "0.1.0"; '
    'target portable Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux; '
    'entry Mod.App::Oracle; element Oracle function "Oracle.celem"; element OracleBody implementation "OracleBody.celem";')
manifest.write_text(text)
dotnet = os.environ.get("CONFECTORY_DOTNET", "dotnet")
cli = repo / "src/Confectory.Cli/bin/Release/net10.0/Confectory.Cli.dll"
for target, expected in (("portable", "27,110,27,110,27,27"), ("linux", "27,210,27,210,27,27")):
    result = subprocess.run([dotnet, str(cli), "build", str(manifest), target], text=True, capture_output=True, timeout=180)
    (destination / f"{target}-build.log").write_text(result.stdout + result.stderr)
    if result.returncode:
        raise RuntimeError(f"legacy {target} build failed: {result.stderr[-2000:]} {result.stdout[-2000:]}")
    report = json.loads(result.stdout)
    run = subprocess.run(report["run"], text=True, capture_output=True, timeout=30)
    if run.returncode != 0 or run.stdout.strip() != expected:
        raise RuntimeError(f"legacy {target} mismatch: {run.returncode}, {run.stdout}, {run.stderr}")
    print(f"PASS legacy compiler/runtime {target}: {expected}", flush=True)
