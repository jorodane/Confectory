"""Native Windows acceptance for the opt-in disposable Save candidate."""
import argparse
import contextlib
import json
import os
import pathlib
import socket
import subprocess
import queue
import threading
import tempfile
import time
import urllib.error
import urllib.request
import uuid

from playwright.sync_api import sync_playwright


def main():
    if os.name != "nt":
        raise SystemExit("Native Windows is required")
    parser = argparse.ArgumentParser()
    parser.add_argument("--failure", choices=["competing-writer", "external-change", "read-only"],
                        default="competing-writer")
    failure = parser.parse_args().failure
    repo = pathlib.Path(__file__).resolve().parents[2]
    dll = repo / "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
    dotnet = os.environ.get("CONFECTORY_DOTNET", "dotnet")
    fixture = pathlib.Path(tempfile.gettempdir()) / ("confectory-win-test-" + uuid.uuid4().hex)
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    url = f"http://127.0.0.1:{port}"
    process = subprocess.Popen(
        [dotnet, str(dll), "--windows-save-test", str(fixture), str(port)],
        stdout=subprocess.PIPE, stdin=subprocess.DEVNULL, text=True)
    try:
        # Fixture startup emits READY; never echo its credentials.
        ready = queue.Queue()
        threading.Thread(target=lambda: ready.put(process.stdout.readline()), daemon=True).start()
        first = ready.get(timeout=30)
        assert first.startswith("READY "), "Windows test server refused startup"
        tokens = json.loads(first[6:])["tokens"]
        for _ in range(100):
            try:
                with urllib.request.urlopen(url, timeout=.5):
                    break
            except OSError:
                time.sleep(.05)
        else:
            raise RuntimeError("Windows test server did not listen")

        def request(token, path, body=None, expected=200, session=None):
            headers = {"Authorization": "Bearer " + token}
            if session:
                headers["X-Probe-Session"] = session
            if body is not None:
                headers["Content-Type"] = "application/json"
            req = urllib.request.Request(url+path, headers=headers,
                data=json.dumps(body).encode() if body is not None else None)
            try:
                with urllib.request.urlopen(req, timeout=30) as response:
                    status, payload = response.status, response.read()
            except urllib.error.HTTPError as error:
                status, payload = error.code, error.read()
            assert status == expected, (path, status, expected)
            return json.loads(payload) if payload else None

        def documents():
            return {p.name: p.read_bytes() for p in fixture.iterdir() if p.is_file()}

        original = documents()
        object_id = "Probe.App::Item0"
        with sync_playwright() as playwright:
            browser = playwright.chromium.launch(headless=True,
                executable_path=os.environ.get("CONFECTORY_BROWSER") or None)
            try:
                def enter(token):
                    context = browser.new_context()
                    page = context.new_page()
                    page.goto(url)
                    page.locator("#token").fill(token)
                    page.locator("#connect").click()
                    page.locator("#open").click()
                    page.wait_for_function("window.probe.allReady>0")
                    assert page.locator('.window[data-ready="1"]').count() == 6
                    return page

                def card(page):
                    return page.locator('.window[data-id="Probe.App::Item0"]')

                def expect_value(page, value):
                    page.wait_for_function(
                        "(v)=>document.querySelector('.window[data-id=\"Probe.App::Item0\"] input').value===v",
                        arg=str(value))

                writer = enter(tokens["writerA"])
                reader = enter(tokens["reader"])
                expect_value(writer, 0)
                expect_value(reader, 0)
                card(writer).get_by_role("button", name="점유", exact=True).click()
                card(writer).get_by_role("button", name="해제").wait_for()
                session = writer.evaluate("tabSession")
                current = request(tokens["writerA"], "/api/object/"+object_id)["value"]
                body = {"id": object_id, "field": "Count", "value": 7, "version": current["version"]}
                request(tokens["reader"], "/api/save", body, 403)
                request(tokens["writerA"], "/api/save", body, 409)
                card(writer).locator("input").fill("7")
                card(writer).get_by_role("button", name="저장").click()
                card(writer).locator("small").get_by_text("확정 저장").wait_for()
                expect_value(reader, 7)
                expect_value(enter(tokens["reader"]), 7)
                request(tokens["writerA"], "/api/save", body, 409, session)
                assert documents() == {**original, "item0.celem":
                    original["item0.celem"].replace(b"data Count = 0;", b"data Count = 7;")}
                assert request(tokens["writerA"], "/api/metrics")["commits"] == 1
                assert not list(fixture.rglob("*.dll"))
                # Each failure case gets a fresh server and fixture. The
                # external change remains on disk; the rejected Save adds none.
                target = fixture/"item1.celem"
                if failure == "external-change":
                    target.write_bytes(target.read_bytes()+b" ")
                elif failure == "read-only":
                    (fixture/"item0.celem").chmod(0o400)
                before = documents()
                writer_handle = open(target, "r+b") if failure == "competing-writer" else contextlib.nullcontext()
                with writer_handle:
                    card(writer).locator("input").fill("8")
                    with writer.expect_response(lambda r: r.url.endswith("/api/save")) as response:
                        card(writer).get_by_role("button", name="저장").click()
                    assert response.value.status == 409
                assert documents() == before
                assert card(writer).locator("input").input_value() == "8"
                expect_value(reader, 7)
                print("PASS native Windows six-window Save, reader delta/reopen, stale/role and", failure)
            finally:
                browser.close()
    finally:
        if process.poll() is None:
            process.terminate()
        process.wait(timeout=15)
        process.stdout.close()
        print("Disposable fixture evidence kept at:", fixture)


if __name__ == "__main__":
    main()
