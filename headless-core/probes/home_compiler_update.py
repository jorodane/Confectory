"""Exercise Home template re-admission in disposable stores after a Release build."""
import base64
import hashlib
import http.client
import json
import os
from pathlib import Path
import socket
import subprocess
import tempfile


def digest(data):
    return hashlib.sha256(data).hexdigest()


def approval(inputs):
    # Mirror the canonical identity of this simple, unmanaged template. Even
    # a self-consistent receipt must not make a foreign body into a template.
    payload = dict(
        format="approved-overlay-project-v1",
        selection={k[0].lower() + k[1:]: v for k, v in inputs["Selection"].items()},
        files=[dict(path=k, hash=digest(base64.b64decode(v)))
               for k, v in sorted(inputs["Files"].items())],
        tools=[dict(key=k, value=v) for k, v in sorted(inputs["ToolHashes"].items())])
    return digest(json.dumps(payload, sort_keys=True, separators=(",", ":")).encode())


def exercise(config, cases, create):
    dll = Path(__file__).resolve().parents[1] / "LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
    args = [os.getenv("CONFECTORY_DOTNET", "dotnet"), str(dll), "--local-project-home", str(config), str(port)]
    with subprocess.Popen(args, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) as host:
        try:
            line = host.stdout.readline()
            assert line.startswith("HOME_READY ")
            token = json.loads(line.split(" ", 1)[1])["token"]
            for case in cases:
                client = http.client.HTTPConnection("127.0.0.1", port, timeout=60)
                try:
                    request = {"id": case}
                    if create and case in ("renew", "pack", "notallowed"):
                        request["packs"] = ["Confectory.IntegerRange@1", "Confectory.IntegerOffset@1"]
                    client.request("POST", "/home/open-new" if create else "/home/open",
                                 json.dumps(request),
                                 {"Authorization": "Bearer " + token, "Origin": f"http://127.0.0.1:{port}",
                                  "Content-Type": "application/json"})
                    reply = client.getresponse()
                    reply.read()
                    expected = 200 if create or case in ("same", "renew", "plain") else 409
                    assert reply.status == expected, (case, reply.status, expected)
                    if not create:
                        print(case, reply.status)
                finally:
                    client.close()
        finally:
            try:
                messages, _ = host.communicate("quit\n", timeout=30)
                for line in messages.splitlines():
                    if line.startswith("HOME_ERROR "):
                        print(line)
            except subprocess.TimeoutExpired:
                host.kill()
                raise
        assert host.returncode == 0


def check(root, cases):
    rows = [dict(id=k, label=k, templateName="Test" + k, root=str(root / k),
                 store=str(root / (k + "-store")), frameRuntime=k != "plain") for k in cases]
    config = root / "catalog.json"
    config.write_text(json.dumps(dict(projects=rows)))
    exercise(config, cases, True)
    saved = {}
    for row in rows:
        case = row["id"]
        path = Path(row["store"]) / "baseline.json"
        baseline = json.loads(path.read_bytes())
        inputs = baseline["Reconstruction"]
        assert inputs["Approval"] == approval(inputs)
        if case != "same":
            inputs["ToolHashes"]["Confectory.Build.DotNet.dll"] = digest(b"previous compiler")
            modified = {"body": "main.csbody", "target": "build/linux.celem",
                        "pack": "packs/integer-offset/Compute.csbody", "manifest": "project.cproj"}
            if case in modified:
                key = modified[case]
                original = base64.b64decode(inputs["Files"][key])
                inputs["Files"][key] = base64.b64encode(original + b"\n").decode()
            if case == "wrong":
                row["templateName"] = "Other"
            if case == "external":
                del row["templateName"]
                row.update(projectFile=str(Path(row["root"]) / "project.cproj"), approval=inputs["Approval"])
            if case == "notallowed":
                row["frameRuntime"] = False
            if case != "broken":
                inputs["Approval"] = approval(inputs)
            path.write_bytes(json.dumps(baseline, separators=(",", ":")).encode())
            # A synthetic revision-zero fixture needs the matching journal
            # header. Existing history must never be rewritten on open.
            journal = path.with_name("confirmed.journal")
            assert journal.stat().st_size == 45
            if case != "scope":
                scope = "project-overlay-v1/" + digest(path.read_bytes()).upper()
                journal.write_bytes(b"CFCT-DELTA-1\n" + hashlib.sha256(scope.encode()).digest())
        for f in (path, path.with_name("confirmed.journal")):
            saved[f] = f.read_bytes()
    config.write_text(json.dumps(dict(projects=rows)))
    exercise(config, cases, False)
    assert all(f.read_bytes() == data for f, data in saved.items())


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="confectory-home-update-") as folder:
        root = Path(folder).resolve()
        check(root, ("same", "renew", "plain", "broken", "body", "target", "wrong", "scope"))
        check(root, ("pack", "manifest", "external", "notallowed"))
