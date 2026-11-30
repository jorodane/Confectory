"""Test operator-selected declaration import through Linux Chromium."""
import contextlib
import json
import os
from pathlib import Path
import select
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


def fixture(root, name, count, depot=False):
    root.mkdir()
    selected = root / "warehouse.cproj"
    registry = 'registry Sample.Types "types/pack.cpack"; dependency Sample.Types version "1";' if depot else ""
    schema = "Sample.Types::Counter" if depot else "Sample.Inventory::Counter"
    registration = "" if depot else 'element Counter schema "schema.celem";'
    selected.write_text(f'''project Sample.Inventory version "1" {{
      description "{name}";
      {registry} {registration}
      element Shelf object "shelf.celem";
    }}''')
    schema_text = f"schema {schema} {{ field Quantity single general int; field Label single general string; }}"
    if depot:
        (root/"types").mkdir()
        (root/"types/pack.cpack").write_text('pack Sample.Types version "1" { element Counter schema "schema.celem"; }')
        (root/"types/schema.celem").write_text(schema_text)
    else:
        (root/"schema.celem").write_text(schema_text)
    (root/"shelf.celem").write_text(f'''object Sample.Inventory::Shelf {{
      use schema {schema}; data Quantity = {count}; data Label = "{name}";
    }}''')
    (root/"unregistered.dll").write_bytes(b"Do not copy or open")
    (root/"unselected.cproj").write_text("Do not parse this manifest")
    return selected


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def command(root, manifest, port):
    return [dotnet, str(dll), "--import-readonly", str(root), str(manifest), str(port)]


def fetch(url, path, token="", method="GET", expected=200):
    req = urllib.request.Request(url + path, method=method, headers={"Authorization": "Bearer " + token})
    try:
        with urllib.request.urlopen(req, timeout=5) as response:
            code, data = response.status, response.read()
    except urllib.error.HTTPError as error:
        code, data = error.code, error.read()
    assert code == expected, (path, code, data)
    return data


@contextlib.contextmanager
def launch(root, manifest, label, temp_home):
    port = free_port()
    trace = evidence / (label + ".strace")
    env = dict(os.environ, TMPDIR=str(temp_home))
    args = ["strace", "-f", "-e", "trace=execve,openat,openat2,open", "-o", str(trace), *command(root, manifest, port)]
    with subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                          text=True, env=env, start_new_session=True) as process:
        try:
            assert select.select([process.stdout], [], [], 15)[0], "import startup timed out"
            ready = process.stdout.readline()
            assert ready.startswith("READY "), (ready, process.stderr.read() if process.poll() is not None else "")
            url = f"http://127.0.0.1:{port}"
            for _ in range(100):
                try:
                    fetch(url, "/")
                    break
                except OSError:
                    time.sleep(.05)
            else:
                raise AssertionError("import web host did not listen")
            yield url, json.loads(ready[6:])["token"]
        finally:
            if process.poll() is None:
                os.killpg(process.pid, 15)
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    os.killpg(process.pid, 9)
                    process.wait(timeout=5)
    lines = trace.read_text().splitlines()
    assert sum("execve(" in line for line in lines) == 1
    assert not any((".dll" in line and (str(root) in line or str(temp_home) in line)) or
                   "csc.dll" in line or "unregistered.dll" in line for line in lines)


def page(browser, url, token, name, value, schema):
    context = browser.new_context()
    screen = context.new_page()
    screen.goto(url)
    screen.locator("#token").fill(token)
    screen.get_by_role("button", name="프로젝트 열기").click()
    screen.locator("#project").get_by_text(name, exact=True).wait_for()
    assert screen.locator("#namespace").inner_text() == "Sample.Inventory"
    screen.locator("#schemas").get_by_text(schema, exact=True).wait_for()
    screen.locator("#schemas").get_by_text("Quantity · int", exact=True).wait_for()
    screen.locator("#objects").select_option("Sample.Inventory::Shelf")
    screen.locator("#fields dd").get_by_text(str(value), exact=True).wait_for()
    assert screen.locator('input:not([type="password"]),textarea,input[type="file"]').count() == 0
    return context, screen


def files(root):
    return {path.relative_to(root): path.read_bytes() for path in root.rglob("*") if path.is_file() and not path.is_symlink()}


with tempfile.TemporaryDirectory(prefix="confectory-import-probe-") as directory, sync_playwright() as playwright:
    work = Path(directory)
    a, b, temp_home = work/"a", work/"b", work/"scratch"
    temp_home.mkdir()
    alpha = fixture(a, "동부 창고", 17)
    beta = fixture(b, "서부 창고", 29, depot=True)
    before_a, before_b = files(a), files(b)
    browser = playwright.chromium.launch(executable_path="/usr/bin/chromium", headless=True, args=["--no-sandbox"])
    try:
        with launch(a, alpha, "a", temp_home) as (url_a, token_a), launch(b, beta, "b", temp_home) as (url_b, token_b):
            context_a, screen_a = page(browser, url_a, token_a, "동부 창고", 17, "Sample.Inventory::Counter")
            context_b, screen_b = page(browser, url_b, token_b, "서부 창고", 29, "Sample.Types::Counter")
            assert "29" not in screen_a.locator("#fields dd").all_inner_texts()
            assert "17" not in screen_b.locator("#fields dd").all_inner_texts()
            for path in ("/api/run", "/api/save", "/api/body", "/api/compound-store"):
                fetch(url_a, path, token_a, "POST", 404)
            fetch(url_a, "/api/import", token_b, expected=401)
            fetch(url_a, "/api/import", expected=401)
            fetch(url_a, "/api/import", token_a, "POST", 405)
            copies = list(temp_home.glob("confectory-readonly-import-*"))
            assert len(copies) == 2
            assert all(not (copy/"unregistered.dll").exists() and not (copy/"unselected.cproj").exists() for copy in copies)
            assert files(a) == before_a and files(b) == before_b

            # Replace a selected source with identical bytes. A fresh request
            # must no longer publish the affected imported snapshot.
            altered = a/"shelf.celem"
            substitute = a/"replacement"
            substitute.write_bytes(altered.read_bytes())
            substitute.replace(altered)
            screen_a.locator("#objects").select_option("")
            screen_a.locator("#objects").select_option("Sample.Inventory::Shelf")
            screen_a.locator("#status").get_by_text("운영자가 다시 가져와야 합니다", exact=False).wait_for()
            assert screen_a.locator("#details").is_hidden()
            fetch(url_a, "/api/import", token_a, expected=409)
            fetch(url_b, "/api/import", token_b)
            beta_copy = next(copy for copy in copies if (copy/"types").exists())
            copy_data = beta_copy/"shelf.celem"
            copy_data.chmod(0o600)
            copy_data.write_bytes(copy_data.read_bytes()+b" ")
            fetch(url_b, "/api/import", token_b, expected=409)
            assert files(a) == before_a and files(b) == before_b
            context_a.close()
            context_b.close()
        assert not list(temp_home.iterdir())
    finally:
        browser.close()
    print("PASS Chromium independent projects, local pack schema, values, private copies, read-only routes and source drift", flush=True)

    def refuse(root, selected, reason, outside=None, temporary=None):
        before = files(root)
        port = free_port()
        log = evidence/f"refuse-{root.name}.strace"
        result = subprocess.run(["strace", "-f", "-e", "trace=openat,openat2,open", "-o", str(log),
                                 *command(root, selected, port)],
                                capture_output=True, text=True, timeout=20, env=dict(os.environ, TMPDIR=str(temporary or temp_home)))
        assert result.returncode != 0 and "READY" not in result.stdout, result
        assert "Import refused" in result.stderr and reason in result.stderr, result.stderr
        assert files(root) == before and not list(temp_home.iterdir())
        if outside is not None:
            assert str(outside) not in log.read_text()

    outside = work/"outside.cpack"
    outside.write_text('pack Forbidden.External version "1" {}')
    for case, statement, reason in (
        ("external", 'registry Forbidden.External "../outside.cpack";', "in-root relative"),
        ("absolute", f'registry Forbidden.External "{outside}";', "in-root relative"),
        ("missing-file", 'element Shelf object "missing.celem";', "file is missing"),
        ("missing", 'dependency Forbidden.External version "1";', "not registered"),
        ("url", 'registry Forbidden.External "https://example.invalid/pack.cpack";', "in-root relative"),
        ("executable", 'element Tool buildtarget "tool.celem";', "schema and object"),
    ):
        source = work/case
        source.mkdir()
        selected = source/"project.cproj"
        selected.write_text(f'project Refusal.Sample version "1" {{ {statement} }}')
        refuse(source, selected, reason, outside)
    source = work/"link"
    selected = fixture(source, "Link", 1)
    (source/"schema.celem").unlink()
    (source/"schema.celem").symlink_to(outside)
    refuse(source, selected, "source file", outside)
    refuse(source, alpha, "in-root relative", alpha)
    refuse(a, alpha, "disjoint", temporary=a)
    assert not list(a.glob("confectory-readonly-import-*"))
    print("PASS root/path, executable, external registry, missing dependency and symlink refusals", flush=True)
