"""Opt-in Linux web store shift: actual tabs, restarts and process-kill cuts."""
import contextlib
import json
import os
from pathlib import Path
import select
import signal
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

from playwright.sync_api import sync_playwright

repo = Path(__file__).resolve().parents[2]
dotnet = os.environ["CONFECTORY_DOTNET"]
dll = repo / "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
evidence = Path(sys.argv[1]).resolve()
evidence.mkdir(parents=True, exist_ok=False)
store_api = "/api/compound-store"
lease_id = "compound-structure"


def request(url, token, path, body=None, expected=200, session=None):
    headers = {"Authorization": "Bearer " + token}
    if session:
        headers["X-Probe-Session"] = session
    if body is not None:
        headers["Content-Type"] = "application/json"
    call = urllib.request.Request(url + path, data=None if body is None else json.dumps(body).encode(), headers=headers)
    try:
        with urllib.request.urlopen(call, timeout=10) as response:
            code, raw = response.status, response.read()
    except urllib.error.HTTPError as error:
        code, raw = error.code, error.read()
    assert code == expected, (path, code, raw)
    return json.loads(raw) if raw else None


def inputs(root):
    source, store = root / "run", root / "private"
    for command, path in (("--prepare-blueprint", source), ("--prepare-compound-store", store)):
        subprocess.run([dotnet, str(dll), command, str(path)], check=True, timeout=20)
    return source, store


def deadline_line(process):
    assert select.select([process.stdout], [], [], 20)[0], "server response timed out"
    return process.stdout.readline().strip()


@contextlib.contextmanager
def launch(source, store, cut=None, trace=None):
    with socket.socket() as port_socket:
        port_socket.bind(("127.0.0.1", 0))
        port = port_socket.getsockname()[1]
    command = [dotnet, str(dll), "--compound-web", str(store), str(source), str(port)]
    if trace:
        command = ["strace", "-f", "-e", "trace=execve,openat,openat2,open", "-o", str(trace), *command]
    env = dict(os.environ)
    env.pop("CONFECTORY_COMPOUND_TEST_STOP", None)
    if cut:
        env["CONFECTORY_COMPOUND_TEST_STOP"] = cut
    process = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
                               start_new_session=True, env=env)
    try:
        ready = deadline_line(process)
        assert ready.startswith("READY "), (ready, process.stderr.read() if process.poll() is not None else "")
        url = f"http://127.0.0.1:{port}"
        for _ in range(100):
            try:
                with urllib.request.urlopen(url, timeout=1):
                    break
            except OSError:
                time.sleep(.05)
        else:
            raise AssertionError("server did not listen")
        yield process, url, json.loads(ready[6:])["tokens"]
    finally:
        if process.poll() is None:
            os.killpg(process.pid, signal.SIGTERM)
            try:
                process.wait(timeout=5)
            except subprocess.TimeoutExpired:
                os.killpg(process.pid, signal.SIGKILL)
                process.wait(timeout=5)
        process.stdout.close()
        process.stderr.close()


def open_page(browser, url, token):
    context = browser.new_context()
    page = context.new_page()
    page.goto(url)
    page.locator("#token").fill(token)
    page.locator("#connect").click()
    page.locator("#open").click()
    page.locator("#compound-saved-open").click()
    page.locator("#compound-saved-structure li").first.wait_for()
    return context, page


def graph(page):
    return page.locator("#compound-saved-structure").inner_html()


def no_build(trace, offset):
    with trace.open("rb") as stream:
        stream.seek(offset)
        lines = stream.read().splitlines()
    assert all(b"execve(" not in line for line in lines)
    assert not [line for line in lines if b".dll" in line and b"/shared/Microsoft." not in line]


def browser_flow(browser, root):
    source, store = inputs(root)
    source_bytes = {p: p.read_bytes() for p in source.rglob("*") if p.is_file()}
    children = {p: p.read_bytes() for p in (store/"original").iterdir()}
    trace = evidence/"web.strace"
    with launch(source, store, trace=trace) as (_, url, tokens):
        a, p = open_page(browser, url, tokens["writerA"])
        b, q = open_page(browser, url, tokens["reader"])
        try:
            original = graph(p)
            assert graph(q) == original
            assert p.locator("#compound-saved-delete").is_disabled()
            p.locator("#compound-saved-claim").click()
            p.get_by_text("구조 작업권 놓기", exact=True).wait_for()
            session = p.evaluate("tabSession")
            deletion = {"generation": 0, "command": "delete"}
            request(url, tokens["reader"], store_api, deletion, 403)
            request(url, tokens["writerA"], store_api, deletion, 409)
            request(url, tokens["writerA"], store_api, {**deletion, "graph": {}}, 400, session)
            request(url, tokens["writerA"], store_api, {"command": "delete"}, 400, session)
            dialog = p.locator("#compound-saved-confirm")
            p.locator("#compound-saved-delete").click()
            dialog.get_by_role("button", name="취소").click()
            assert graph(p) == graph(q) == original
            unrelated = p.locator('.window[data-id="Probe.App::Item0"] input').input_value()
            offset = trace.stat().st_size
            p.locator("#compound-saved-delete").click()
            dialog.get_by_role("button", name="삭제 저장", exact=True).click()
            q.locator("#compound-saved-status").get_by_text("확정 구조 1",exact=True).wait_for()
            p.locator("#compound-saved-status").get_by_text("확정 구조 1",exact=True).wait_for()
            deleted = graph(q)
            assert deleted == graph(p) and 'data-cell="other"' not in deleted and "next → after" in deleted
            assert p.locator('.window[data-id="Probe.App::Item0"] input').input_value() == unrelated
            assert all(path.read_bytes() == data for path, data in children.items())
            request(url, tokens["writerA"], store_api, deletion, 409, session)
            no_build(trace, offset)
        finally:
            a.close()
            b.close()
    undo_trace = evidence/"undo.strace"
    with launch(source, store, trace=undo_trace) as (_, url, tokens):
        a, p = open_page(browser, url, tokens["writerA"])
        b, q = open_page(browser, url, tokens["reader"])
        try:
            assert graph(p) == graph(q) == deleted
            p.locator("#compound-saved-claim").click()
            p.get_by_text("구조 작업권 놓기", exact=True).wait_for()
            offset = undo_trace.stat().st_size
            p.locator("#compound-saved-undo").click()
            q.locator("#compound-saved-status").get_by_text("확정 구조 2",exact=True).wait_for()
            p.locator("#compound-saved-status").get_by_text("확정 구조 2",exact=True).wait_for()
            assert graph(p) == graph(q) == original
            assert p.locator("#compound-saved-undo").is_hidden()
            no_build(undo_trace, offset)
            assert all(path.read_bytes() == expected for path, expected in children.items())
            assert {p: p.read_bytes() for p in source.rglob("*") if p.is_file()} == source_bytes
        finally:
            a.close()
            b.close()
    print("PASS two Chromium tabs, authoritative deletion, restart, grouped Undo, isolation and trace-clean saves", flush=True)


def crash_flow(root, cut, expected, operation="delete"):
    source, store = inputs(root)
    generation = 0 if operation == "delete" else 1
    if generation == 1:
        with launch(source, store) as (_, url, tokens):
            token = tokens["writerA"]
            session = request(url, token, "/api/bootstrap")["session"]
            request(url, token, "/api/claim", {"id": lease_id}, session=session)
            request(url, token, store_api, {"generation": 0, "command": "delete"}, session=session)
    with launch(source, store, cut=cut) as (process, url, tokens):
        try:
            # Use a separate caller while the actual HTTP commit worker is paused.
            from concurrent.futures import ThreadPoolExecutor
            token = tokens["writerA"]
            session = request(url, token, "/api/bootstrap")["session"]
            request(url, token, "/api/claim", {"id": lease_id}, session=session)
            with ThreadPoolExecutor() as callers:
                def save():
                    try:
                        request(url, token, store_api, {"generation": generation, "command": operation}, session=session)
                    except (OSError, urllib.error.URLError):
                        return
                    raise AssertionError("Interrupted save acknowledged success")
                result = callers.submit(save)
                try:
                    assert deadline_line(process) == "COMPOUND CUT " + cut
                finally:
                    process.kill()
                    process.wait(timeout=10)
                result.result(timeout=15)
        finally:
            assert process.poll() is not None
    if cut == "published":
        env = dict(os.environ, CONFECTORY_COMPOUND_TEST_STOP="receipt-written")
        with subprocess.Popen([dotnet, str(dll), "--compound-web", str(store), str(source), "19382"],
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=env) as recovery:
            try:
                assert deadline_line(recovery) == "COMPOUND CUT receipt-written"
            finally:
                if recovery.poll() is None:
                    recovery.kill()
                recovery.wait(timeout=10)
    with launch(source, store) as (_, url, tokens):
        result = request(url, tokens["reader"], store_api)
        assert result["generation"] == expected
        assert result["canUndo"] == (expected == 1)
        assert any(cell["id"] == "other" for cell in result["graph"]["nodes"]) == (expected != 1)
    print("PASS", operation, "restart after", cut, "version", expected, flush=True)


def conflict_flow(root):
    source, store = inputs(root)
    with launch(source, store) as (_, url, tokens):
        second = subprocess.run([dotnet, str(dll), "--compound-web", str(store), str(source), "19381"],
                                capture_output=True, timeout=10)
        assert second.returncode != 0 and b"READY" not in second.stdout
        token = tokens["writerA"]
        session = request(url, token, "/api/bootstrap")["session"]
        request(url, token, "/api/claim", {"id": lease_id}, session=session)
        child = store/"original/other-inner.node.json"
        external = child.read_bytes() + b"external"
        child.write_bytes(external)
        request(url, token, store_api, expected=409)
        request(url, token, store_api, {"generation": 0, "command": "delete"}, 409, session)
        assert child.read_bytes() == external and not (store/"1.snapshot").exists()
    # Same-byte replacement on a different inode must also fail after a restart.
    source, store = inputs(root/"replacement")
    child = store/"original/other-tail.node.json"
    replacement = store/"replacement"
    replacement.write_bytes(child.read_bytes())
    replacement.chmod(0o600)
    replacement.replace(child)
    result = subprocess.run([dotnet, str(dll), "--compound-web", str(store), str(source), "19381"],
                            capture_output=True, timeout=10)
    assert result.returncode != 0 and b"READY" not in result.stdout
    print("PASS exclusive server ownership, external bytes and same-byte inode replacement fail-closed", flush=True)


with tempfile.TemporaryDirectory(prefix="confectory-compound-web-") as work, sync_playwright() as playwright:
    root = Path(work)
    browser = playwright.chromium.launch(executable_path="/usr/bin/chromium", headless=True, args=["--no-sandbox"])
    try:
        browser_flow(browser, root/"browser")
    finally:
        browser.close()
    for cut, generation in (("stage-written", 0), ("staged", 0), ("published", 1),
                            ("receipt-written", 1), ("receipt", 1)):
        crash_flow(root/cut, cut, generation)
    crash_flow(root/"undo-staged", "staged", 1, "undo")
    crash_flow(root/"undo-published", "published", 2, "undo")
    conflict_flow(root/"conflict")
