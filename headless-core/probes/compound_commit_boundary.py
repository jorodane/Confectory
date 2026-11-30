"""Exercise the existing CommitPlan and WriteAtomic in a disposable worker.

The adapter supplies a fixed two-write graph/receipt model and injects one
provider failure. The committed pack bodies are compiled unchanged.
"""
import hashlib
import json
import os
from pathlib import Path
import select
import subprocess
import tempfile

CHECKOUT = Path(__file__).resolve().parents[2]
DOTNET = os.environ["CONFECTORY_DOTNET"]
PACK = CHECKOUT / "packs/file-stream"
RETAINED = {"child.node.json": b'{"source":"return;"}\r\n',
            "tail.node.json": b'{"source":"return;"}\n'}
OLD_GRAPH = {
    "cells": [{"id": "before"},
              {"id": "other", "children": [
                  {"id": "child", "implementation": "child.node.json"},
                  {"id": "tail", "implementation": "tail.node.json"}]},
              {"id": "after"}],
    "routes": [["before", "other"], ["other", "after"]],
}
NEW_GRAPH = {"cells": [OLD_GRAPH["cells"][0], OLD_GRAPH["cells"][2]],
             "routes": [["before", "after"]]}
OLD = {"graph.json": json.dumps(OLD_GRAPH), "receipt.json": '{"removed":[]}'}
NEW = {"graph.json": json.dumps(NEW_GRAPH),
       "receipt.json": '{"removed":["other","other/child","other/tail"]}'}

with tempfile.TemporaryDirectory(prefix="confectory-compound-boundary-") as directory:
    root = Path(directory)
    worker = root / "worker"
    worker.mkdir()
    (worker / "Probe.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
        '<OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings>'
        '<Nullable>enable</Nullable></PropertyGroup></Project>')
    (worker / "NuGet.Config").write_text("<configuration><packageSources><clear/></packageSources></configuration>")
    atomic = (PACK / "WriteAtomic.csbody").read_text()
    lease = (PACK / "LeasePath.csbody").read_text()
    commit = (PACK / "CommitPlan.csbody").read_text()
    (worker / "Program.cs").write_text(
        """
var calls = new Providers(args[2]);
try
{
    Console.WriteLine(string.Join("|", Commit(args[0], args[1], calls)));
    return 0;
}
catch (AggregateException)
{
    Console.WriteLine("rollback reported");
    return 17;
}

static string[] Commit(string root, string plan, Providers calls)
{
""" + commit + """
}
sealed class Providers(string mode)
{
    int count;
    public Func<string, string> LeasePath => Lease;
    public Action<string, string> WriteAtomic => Write;
    static string Lease(string root)
    {
""" + lease + """
    }
    void Write(string path, string text)
    {
        if (++count == 2 && mode == "throw") throw new IOException("injected second write failure");
        Atomic(path, text);
        if (count == 1 && mode == "kill")
        {
            Console.WriteLine("first replacement complete");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        }
    }
    static void Atomic(string path, string text)
    {
""" + atomic + """
    }
}
""")
    subprocess.run([DOTNET, "build", str(worker / "Probe.csproj"), "-c", "Release", "--disable-build-servers"],
                   check=True, stdout=subprocess.DEVNULL, timeout=45)
    executable = worker / "bin/Release/net10.0/Probe.dll"

    def plan(before=OLD, after=NEW):
        writes = [{"path": name, "hash": hashlib.sha256(before[name].encode()).hexdigest(),
                   "text": text} for name, text in after.items()]
        checks = [{"path": name, "hash": hashlib.sha256(data).hexdigest()}
                  for name, data in RETAINED.items()]
        return json.dumps({"writes": writes, "checks": checks})

    for mode in ("complete", "throw", "kill", "conflict"):
        fixture = root / mode
        fixture.mkdir()
        for name, text in OLD.items():
            (fixture / name).write_text(text)
        for name, data in RETAINED.items():
            (fixture / name).write_bytes(data)
        if mode == "conflict":
            (fixture / "receipt.json").write_text("external")
        command = [DOTNET, str(executable), str(fixture), plan(), mode]
        if mode == "kill":
            # Rendezvous occurs after actual WriteAtomic and before the next write.
            with subprocess.Popen(command, stdout=subprocess.PIPE, text=True) as process:
                try:
                    assert select.select([process.stdout], [], [], 15)[0], "worker did not reach the boundary"
                    assert process.stdout.readline().strip() == "first replacement complete"
                finally:
                    if process.poll() is None:
                        process.kill()
                assert process.wait(timeout=15) < 0
        else:
            result = subprocess.run(command, capture_output=True, text=True, timeout=15)
            expected = {"complete": (0, "applied"), "throw": (17, "rollback reported"),
                        "conflict": (0, "conflict|receipt.json")}[mode]
            assert (result.returncode, result.stdout.strip()) == expected, result
        observed = {name: (fixture / name).read_text() for name in OLD}
        expected = {"complete": NEW, "throw": OLD,
                    "kill": {**OLD, "graph.json": NEW["graph.json"]},
                    "conflict": {**OLD, "receipt.json": "external"}}[mode]
        assert observed == expected, (mode, observed)
        print(mode, observed)

        assert all((fixture / name).read_bytes() == data for name, data in RETAINED.items())
        if mode == "kill":
            retry = subprocess.run(command[:4] + ["complete"], capture_output=True, text=True, timeout=15)
            assert (retry.returncode, retry.stdout.strip()) == (0, "conflict|graph.json"), retry
            assert {name: (fixture / name).read_text() for name in OLD} == observed
        if mode == "complete":
            # Model a new explicit restoration with the original retained-source hashes.
            child = fixture / "child.node.json"
            child.write_bytes(RETAINED[child.name] + b" ")
            undo = [DOTNET, str(executable), str(fixture), plan(NEW, OLD), "complete"]
            rejected = subprocess.run(undo, capture_output=True, text=True, timeout=15)
            assert (rejected.returncode, rejected.stdout.strip()) == (0, "conflict|child.node.json"), rejected
            assert {name: (fixture / name).read_text() for name in NEW} == NEW
            child.write_bytes(RETAINED[child.name])
            restored = subprocess.run(undo, capture_output=True, text=True, timeout=15)
            assert (restored.returncode, restored.stdout.strip()) == (0, "applied"), restored
            assert {name: (fixture / name).read_text() for name in OLD} == OLD
            assert all((fixture / name).read_bytes() == data for name, data in RETAINED.items())
            print("restore: modified retained source rejects; exact bytes permit one explicit restore")
