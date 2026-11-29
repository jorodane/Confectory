"""Synthetic manifest-last recovery boundary counterexample, not a creator.

Runs the unchanged FileStream CommitPlan through the actual legacy .NET
Builder. A killed child leaves a simulated pending intent and unregistered
payload. The existing shared-lease writer can commit after the child dies,
without checking that intent. No real project, source or editor is touched.
"""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time

repo, root = (Path(p).resolve() for p in sys.argv[1:])
root.mkdir(parents=True, exist_ok=False)
dotnet = os.environ["CONFECTORY_DOTNET"]
demo = repo / "headless-core/LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"
target, writer = root / "target", root / "writer"
target.mkdir()
writer.mkdir()
metadata = target / ".confectory"
metadata.mkdir()
manifest = target / "project.cproj"
before = 'project Probe.Target version "1" { element Settings schema "settings.celem"; element Existing object "existing.celem"; }'
after = before.replace('version "1" {', 'version "1" { description "unrelated peer writer";')
manifest.write_text(before)
(target / "settings.celem").write_text('schema Probe.Target::Settings { field Count single general long; }')
(target / "existing.celem").write_text('object Probe.Target::Existing { use schema Probe.Target::Settings; data Count = 7; }')
plan = json.dumps({"writes": [{"path": "project.cproj", "hash": hashlib.sha256(before.encode()).hexdigest(), "text": after}], "checks": []})
def q(s): return json.dumps(str(s), ensure_ascii=True)
writer_manifest = writer / "project.cproj"
writer_manifest.write_text('project Probe.Writer version "1" { entry Probe.Writer::Main; '
    'registry Confectory.FileStream ' + q(repo / "packs/file-stream/pack.cpack") +
    '; dependency Confectory.FileStream version "0.1.0"; registry Confectory.Build.DotNet ' +
    q(repo / "targets/dotnet/pack.cpack") +
    '; dependency Confectory.Build.DotNet version "0.1.0"; target portable Confectory.Build.DotNet::Portable; '
    'element Main function "main.celem"; element MainBody implementation "main-body.celem"; }')
(writer / "main.celem").write_text('function Probe.Writer::Main () -> int { provide Probe.Writer::Main with Probe.Writer::MainBody; provide Confectory.FileStream::WriteAtomic with Confectory.FileStream::WriteAtomicBody; }')
(writer / "main-body.celem").write_text('implementation Probe.Writer::MainBody for Probe.Writer::Main () -> int { import Confectory.FileStream::CommitPlan as CommitPlan (string,string) -> string[]; body common "main.csbody"; }')
(writer / "main.csbody").write_text('var result=calls.CommitPlan.Invoke(' + q(target) + ',' + q(plan) +
    '); Console.WriteLine(string.Join(",",result)); return result.Length==1 && result[0]=="applied" ? 0 : 1;')
def inspect(path):
    return json.loads(subprocess.check_output([dotnet, str(demo), "inspect-source", str(path)], text=True))
revision = inspect(writer_manifest)["Revision"]
build = subprocess.run([dotnet, str(demo), "build-final", str(writer_manifest), "portable", revision], text=True, capture_output=True, timeout=180)
(root / "writer-build.log").write_text(build.stdout + build.stderr)
if build.returncode:
    raise RuntimeError(build.stderr)
report = json.loads(build.stdout)

# This deliberately does not implement a creation journal. It models the
# state that a manifest-last creator would leave just before registration.
child_code = """
import fcntl, os, pathlib, sys, time
root=pathlib.Path(sys.argv[1]); metadata=root/'.confectory'
with open(metadata/'source-transaction.lock','a+b') as lease:
    fcntl.flock(lease,fcntl.LOCK_EX)
    for path,data in [(metadata/'simulated-create-intent.pending',b'pending fixture only'),(root/'Orphan.celem',b'object Probe.Target::Orphan { }')]:
        with open(path,'xb') as stream:
            stream.write(data);stream.flush();os.fsync(stream.fileno())
    for path in [metadata,root]:
        fd=os.open(path,os.O_DIRECTORY);os.fsync(fd);os.close(fd)
    print('ready',flush=True)
    time.sleep(120)
"""
child = subprocess.Popen([sys.executable, "-c", child_code, str(target)], stdout=subprocess.PIPE, text=True)
peer = None
try:
    assert child.stdout.readline().strip() == "ready"
    assert all(row["Declaration"]["Id"] != "Probe.Target::Orphan" for row in inspect(manifest)["Elements"])
    assert manifest.read_text() == before
    peer = subprocess.Popen(report["run"], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    time.sleep(0.8)
    assert peer.poll() is None, "existing writer did not wait on cooperative lease"
    assert manifest.read_text() == before, "peer must not write while creator holds lease"
    child.kill()
    child.wait(timeout=10)
    assert child.returncode < 0
    out, err = peer.communicate(timeout=20)
    (root / "writer-run.log").write_text(out + err)
    assert peer.returncode == 0 and out.strip() == "applied", (peer.returncode, out, err)
    assert manifest.read_text() == after
    assert (metadata / "simulated-create-intent.pending").read_bytes() == b"pending fixture only"
    assert (target / "Orphan.celem").read_text() == "object Probe.Target::Orphan { }"
    assert all(row["Declaration"]["Id"] != "Probe.Target::Orphan" for row in inspect(manifest)["Elements"])
    print("PASS manifest-only reader excludes unregistered payload")
    print("PASS actual existing CommitPlan waited for lease, then wrote manifest after child SIGKILL with pending evidence still present")
    print("BLOCKER shared lease alone cannot enforce startup recovery across existing cooperating writers")
finally:
    for process in (child, peer):
        if process is not None and process.poll() is None:
            process.kill()
            process.wait(timeout=10)
