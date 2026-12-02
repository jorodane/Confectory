"""End-to-end approved project reconstruction, using the existing browser probe."""
import base64
import contextlib
import json
import os
from pathlib import Path
import queue
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.request

from playwright.sync_api import sync_playwright

repo = Path(__file__).resolve().parents[2]
dll = repo / "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
dotnet = os.environ["CONFECTORY_DOTNET"]
windows = os.name == "nt"
evidence = Path(sys.argv[1]).resolve()
evidence.mkdir(parents=True, exist_ok=False)
object_id = "Sample.Warehouse::Settings"
graph_id = "Sample.Warehouse::PairBody"


def snapshot(root):
    return {p.relative_to(root): p.read_bytes() for p in root.rglob("*") if p.is_file()}


@contextlib.contextmanager
def server(source, store, resume=False):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = str(sock.getsockname()[1])
    args = ["--resume-project-overlay-test", str(store), port] if resume else [
        "--project-overlay-reconstruction-test", str(source), str(source / "project.cproj"), str(store), port]
    command = [dotnet, str(dll), *args]
    trace = evidence / f"server-{time.monotonic_ns()}.strace"
    if not windows:
        command = ["strace", "-f", "-e", "trace=execve,openat,openat2,open", "-o", str(trace), *command]
    proc = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                            text=True, start_new_session=not windows)
    try:
        ready = queue.Queue()
        threading.Thread(target=lambda: ready.put(proc.stdout.readline()), daemon=True).start()
        line = ready.get(timeout=30)
        assert line.startswith("READY "), proc.stderr.read() if proc.poll() is not None else "No READY"
        tokens = json.loads(line[6:])["tokens"]
        url = f"http://127.0.0.1:{port}"
        for _ in range(100):
            try:
                with urllib.request.urlopen(url, timeout=1):
                    break
            except OSError:
                time.sleep(.05)
        else:
            raise AssertionError("Server did not start")
        yield url, tokens, trace
    finally:
        if proc.poll() is None:
            if windows:
                proc.terminate()
            else:
                os.killpg(proc.pid, signal.SIGTERM)
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            if windows:
                proc.kill()
            else:
                os.killpg(proc.pid, signal.SIGKILL)
            proc.wait(timeout=10)
        proc.stdout.close()
        proc.stderr.close()


def connect(browser, url, token):
    context = browser.new_context()
    page = context.new_page()
    page.goto(url)
    page.locator("#token").fill(token)
    page.locator("#connect").click()
    page.locator("#scope").get_by_text("브라우저 전용 오버레이", exact=False).wait_for()
    for id in (object_id, graph_id):
        page.locator("#objects").select_option(id)
        page.locator("#open").click()
        page.locator(f'.window[data-id="{id}"]').wait_for()
    return context, page


def field(page, id, name):
    return page.locator(f'.window[data-id="{id}"] .field[data-field="{name}"]')


def confirmed(page, id, name, text):
    field(page, id, name).locator(".confirmed").get_by_text(text, exact=True).wait_for()


def build(store, revision, expected, count):
    before = snapshot(store)
    result = subprocess.run([dotnet, str(dll), "--build-overlay-reconstruction-test", str(store), str(revision)],
                            capture_output=True, text=True, timeout=180)
    assert result.returncode == 0, result.stderr
    receipt = json.loads(result.stdout)
    output = Path(receipt["output"])
    try:
        assert receipt["revision"] == revision and receipt["count"] == count
        assert receipt["stdout"].splitlines() == expected, receipt["stdout"]
        assert receipt["report"]["artifactLayout"] == "pack-assemblies-v2"
        assert set(receipt["report"]["includedPacks"]) == {"Sample.Math", "Sample.Warehouse"}
        assert receipt["report"]["statistics"]["targetInvocations"]["compile-pack"] == 2
        assert json.loads((output / "reconstruction-receipt.json").read_text(encoding="utf-8")) == receipt
        run = subprocess.run(receipt["report"]["run"], capture_output=True, text=True, timeout=30, check=True)
        assert run.stdout.splitlines() == expected
        print(f"PASS final pack build and packaged Run revision {revision}: {expected}")
    finally:
        shutil.rmtree(output)
    assert snapshot(store) == before


with tempfile.TemporaryDirectory(prefix="confectory-reconstruction-test-") as folder, sync_playwright() as pw:
    root = Path(folder)
    source, store = root / "source", root / "store"
    fixture = json.loads(subprocess.check_output([dotnet, str(dll), "--emit-overlay-reconstruction-fixture"]))
    for filename, content in fixture.items():
        path = source / filename
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(base64.b64decode(content))
    original = snapshot(source)
    changed = source / "main.csbody"
    changed.write_bytes(changed.read_bytes() + b"\n// unapproved edit")
    refused = subprocess.run([dotnet, str(dll), "--project-overlay-reconstruction-test", str(source),
                              str(source / "project.cproj"), str(store), "8765"], capture_output=True, timeout=30)
    assert refused.returncode != 0 and not store.exists() and b"exact approved fixture inputs" in refused.stderr
    changed.write_bytes(original[Path("main.csbody")])
    with server(source, store):
        pass
    build(store, 0, ["compound child", "count=14; pair=11"], 7)
    browser = pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
                                 (None if windows else "/usr/bin/chromium"), headless=True,
                                 args=[] if windows else ["--no-sandbox"])
    try:
        with server(source, store, resume=True) as (url, tokens, trace):
            a, p = connect(browser, url, tokens["writerA"])
            b, q = connect(browser, url, tokens["reader"])
            try:
                field(p, object_id, "Count").locator("input").fill("19")
                field(p, object_id, "Count").get_by_role("button", name="저장", exact=True).click()
                confirmed(q, object_id, "Count", "확정값 19")
                field(p, graph_id, "group").locator("select").select_option("false")
                field(p, graph_id, "group").get_by_role("button", name="복합 셀 삭제 저장").click()
                confirmed(q, graph_id, "group", "복합 셀 제거")
                field(p, object_id, "Count").locator("input").fill("99")  # deliberately unsaved
                assert snapshot(source) == original
            finally:
                a.close()
                b.close()
        source.rename(root / "offline-source")
        build(store, 2, ["count=38; pair=11"], 19)
        before = snapshot(store)
        stale = subprocess.run([dotnet, str(dll), "--build-overlay-reconstruction-test", str(store), "1"],
                               capture_output=True, timeout=30)
        assert stale.returncode != 0 and b"Exact current confirmed overlay revision required" in stale.stderr
        assert snapshot(store) == before
        with server(source, store, resume=True) as (url, tokens, trace):
            a, p = connect(browser, url, tokens["writerA"])
            b, q = connect(browser, url, tokens["reader"])
            try:
                confirmed(p, object_id, "Count", "확정값 19")
                confirmed(p, graph_id, "group", "복합 셀 제거")
                field(p, graph_id, "group").locator("select").select_option("true")
                field(p, graph_id, "group").get_by_role("button", name="그룹 Undo 저장").click()
                confirmed(q, graph_id, "group", "복합 셀 포함")
            finally:
                a.close()
                b.close()
        build(store, 3, ["compound child", "count=38; pair=11"], 19)
        assert snapshot(root / "offline-source") == original
    finally:
        browser.close()
    if not windows:
        for trace in evidence.glob("*.strace"):
            lines = trace.read_text().splitlines()
            assert sum("execve(" in line for line in lines) == 1
            assert not any(".dll" in line and ("csc.dll" in line or str(root) in line) for line in lines)
        print("PASS Save and restart: no compiler process or project DLL open")
print("PASS approved inputs, exact revision, unsaved isolation, source preservation and group Undo")
