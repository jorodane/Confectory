"""Verify opt-in managed Save with real Chromium and independent Linux restarts."""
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

root = Path(__file__).resolve().parents[2]
dotnet = os.environ["CONFECTORY_DOTNET"]
dll = root / "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
evidence = Path(sys.argv[1]).resolve()
evidence.mkdir(parents=True, exist_ok=False)
owner = "Sample.Warehouse::Shelf"


def write_project(directory, title, value, pack=False):
    directory.mkdir()
    schema_owner = "Sample.Schema" if pack else "Sample.Warehouse"
    registration = ('registry Sample.Schema "local/pack.cpack"; dependency Sample.Schema version "1";'
                    if pack else 'element Inventory schema "inventory.celem";')
    (directory/"warehouse.cproj").write_text(f'''
        project Sample.Warehouse version "1" {{
          description "{title}";
          {registration}
          element Shelf object "shelf.celem";
          element Peer object "peer.celem";
        }}
    ''')
    schema_dir = directory
    if pack:
        schema_dir = directory/"local"
        schema_dir.mkdir()
        (schema_dir/"pack.cpack").write_text('pack Sample.Schema version "1" { element Inventory schema "inventory.celem"; }')
    (schema_dir/"inventory.celem").write_text(
        f"schema {schema_owner}::Inventory {{ field Quantity single general int; field Label single general string; field Active single general bool; }}")
    for name, val in (("Shelf", value), ("Peer", -1)):
        (directory/(name.lower()+".celem")).write_text(f'''
            object Sample.Warehouse::{name} {{
                use schema {schema_owner}::Inventory;
                data Quantity = {val};
                data Label = "{name}";
                data Active = true;
            }}
        ''')


def snapshot(directory):
    return {p.relative_to(directory): p.read_bytes() for p in directory.rglob("*") if p.is_file()}


def args(source, store, port, fields="Quantity"):
    return [dotnet, str(dll), "--import-edit", str(source), str(source/"warehouse.cproj"),
            str(store), owner, fields, str(port)]


def inspect(source, store, state, reason, fields="Quantity"):
    command = args(source, store, 0, fields)
    command[2] = "--inspect-managed"
    command.pop()
    # Compare the whole fixture root, including sibling staging evidence.
    parent = store.parent
    before = snapshot(parent)
    directories = sorted(p.relative_to(parent) for p in parent.rglob("*") if p.is_dir())
    trace = evidence/f"inspect-{store.name}-{reason}.strace"
    syscalls = "open,openat,openat2,creat,rename,renameat,renameat2,unlink,unlinkat,mkdir,mkdirat,rmdir"
    result = subprocess.run(["strace", "-f", "-e", f"trace={syscalls}", "-o", str(trace), *command],
                            capture_output=True, timeout=15, env=dict(os.environ, DOTNET_EnableDiagnostics="0"))
    assert result.returncode == (2 if state == "blocked" else 0), result
    assert json.loads(result.stdout) == {"state": state, "reason": reason}, result
    assert not result.stderr
    mutations = ("O_WRONLY", "O_RDWR", "O_CREAT", "O_TRUNC", "creat(", "rename(", "renameat(", "renameat2(",
                 "unlink(", "unlinkat(", "mkdir(", "mkdirat(", "rmdir(")
    # The .NET runtime may name its own threads through procfs.
    operations = "\n".join(line for line in trace.read_text().splitlines()
                           if '"/proc/self/task/' not in line or '/comm"' not in line)
    assert not any(flag in operations for flag in mutations)
    assert snapshot(parent) == before
    assert sorted(p.relative_to(parent) for p in parent.rglob("*") if p.is_dir()) == directories


def api(url, token, endpoint, body=None, expected=200, session=None):
    headers = {"Authorization": "Bearer " + token}
    if session:
        headers["X-Probe-Session"] = session
    if body is not None:
        headers["Content-Type"] = "application/json"
    request = urllib.request.Request(url+endpoint, headers=headers,
        data=json.dumps(body).encode() if body is not None else None)
    try:
        with urllib.request.urlopen(request, timeout=10) as response:
            code, value = response.status, response.read()
    except urllib.error.HTTPError as error:
        code, value = error.code, error.read()
    assert code == expected, (endpoint, code, value)
    return json.loads(value) if value else None


@contextlib.contextmanager
def launch(source, store, label, cut=None, fields="Quantity"):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    trace = evidence/(label+".strace")
    command = ["strace", "-f", "-e", "trace=execve,openat,openat2,open", "-o", str(trace), *args(source,store,port,fields)]
    environment = os.environ.copy()
    if cut:
        environment["CONFECTORY_MANAGED_TEST_STOP"] = cut
    with subprocess.Popen(command, env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, start_new_session=True) as process:
        try:
            assert select.select([process.stdout], [], [], 20)[0]
            first = process.stdout.readline()
            assert first.startswith("READY "), (first, process.stderr.read() if process.poll() is not None else "")
            url = f"http://127.0.0.1:{port}"
            for _ in range(100):
                try:
                    with urllib.request.urlopen(url, timeout=1):
                        break
                except OSError:
                    time.sleep(.05)
            else:
                raise AssertionError("managed web host did not start")
            tokens = json.loads(first[6:])["tokens"]
            if cut:
                def kill_at_checkpoint():
                    assert select.select([process.stdout], [], [], 25)[0], cut
                    assert process.stdout.readline().strip() == f"MANAGED CUT {cut}"
                    os.killpg(process.pid, signal.SIGKILL)
                    assert process.wait(timeout=5) == -signal.SIGKILL
                yield url, tokens, kill_at_checkpoint
            else:
                yield url, tokens
        finally:
            if process.poll() is None:
                os.killpg(process.pid, signal.SIGTERM)
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    os.killpg(process.pid, signal.SIGKILL)
                    process.wait(timeout=5)
    lines = trace.read_text().splitlines()
    assert sum("execve(" in line for line in lines)==1
    assert not any("csc.dll" in line or ".dll" in line and (str(store) in line or str(source) in line)
                   for line in lines)


def enter(browser, url, token, title):
    context = browser.new_context()
    page = context.new_page()
    page.goto(url)
    page.locator("#token").fill(token)
    page.locator("#connect").click()
    page.locator("#title").get_by_text(title+" · 작업 복사본",exact=True).wait_for()
    page.locator("#workspace").wait_for()
    return context, page


def expect_value(page, value):
    page.locator("#values dd").get_by_text(str(value), exact=True).wait_for()


def edit(browser, source, storage, label, before, after):
    original = snapshot(source)
    with launch(source, storage, label) as (url, tokens):
        a,p = enter(browser,url,tokens["writerA"],label)
        b,q = enter(browser,url,tokens["reader"],label)
        try:
            expect_value(p,before)
            expect_value(q,before)
            assert q.locator("#editor").is_hidden()
            p.locator("#claim").click()
            p.locator("#claim").get_by_text("작업권 놓기",exact=True).wait_for()
            session=p.evaluate("session")
            version=api(url,tokens["writerA"],"/api/object/"+owner)["value"]["version"]
            body={"id":owner,"field":"Quantity","value":after,"version":version}
            api(url,tokens["reader"],"/api/save",body,403)
            api(url,tokens["writerA"],"/api/save",body,409)
            api(url,tokens["writerA"],"/api/save",{**body,"field":"Label"},400,session)
            api(url,tokens["writerA"],"/api/run",{},404,session)
            p.locator("#value").fill(str(after))
            expect_value(q,before)
            with p.expect_response(lambda response: response.url.endswith("/api/save") and
                                   response.request.method=="POST") as response:
                p.locator("#save").click()
            assert response.value.ok, response.value.text()
            p.locator("#status").get_by_text("작업 복사본에 저장 완료",exact=True).wait_for()
            expect_value(q,after)
            api(url,tokens["writerA"],"/api/save",body,409,session)
            assert snapshot(source)==original
            staged=snapshot(storage/"data-0001")
            for path, data in original.items():
                assert (f"data Quantity = {after};".encode() in staged[path]
                        if path==Path("shelf.celem") else staged[path]==data)
            duplicate=subprocess.run(args(source,storage,19382),capture_output=True,timeout=15)
            assert duplicate.returncode!=0 and b"READY" not in duplicate.stdout
            inspect(source, storage, "blocked", "writer-busy-or-unavailable")
        finally:
            a.close()
            b.close()
    return version


def crash(browser, source, storage, cut, fields="Quantity"):
    with launch(source, storage, storage.name, cut, fields) as (url, tokens, stop):
        context, page = enter(browser, url, tokens["writerA"], "Recovery")
        observer, reader = enter(browser, url, tokens["reader"], "Recovery")
        try:
            expect_value(reader, 12)
            page.locator("#claim").click()
            page.locator("#claim").get_by_text("작업권 놓기", exact=True).wait_for()
            version = api(url,tokens["writerA"],"/api/object/"+owner)["value"]["version"]
            page.locator("#field").select_option("Quantity")
            page.locator("#value").fill("28")
            page.locator("#save").click()
            stop()
            expect_value(reader, 12)
            assert page.locator("#status").inner_text() != "작업 복사본에 저장 완료"
            return version
        finally:
            context.close()
            observer.close()


def recovery(browser, work):
    source = work/"recovery"
    write_project(source, "Recovery", 12, pack=True)
    original = snapshot(source)
    fields = "Quantity,Label,Active"
    for cut, expected in (("before-publish", 12), ("after-publish", 28)):
        storage = work/cut
        old_version = crash(browser, source, storage, cut, fields)
        pending = storage/".pending"
        intent = pending.read_bytes()
        inspect(source, storage, "recoverable", "staged-candidate-verified" if cut == "before-publish"
                else "published-candidate-verified", fields)
        # Stop the recovering process after validation but before resolving evidence.
        command = args(source, storage, 19381, fields)
        env = dict(os.environ, CONFECTORY_MANAGED_TEST_STOP="before-recovery-resolution")
        with subprocess.Popen(command, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE) as proc:
            try:
                assert select.select([proc.stdout], [], [], 20)[0]
                assert proc.stdout.readline().strip() == b"MANAGED CUT before-recovery-resolution"
            finally:
                proc.kill()
                assert proc.wait(timeout=5) == -signal.SIGKILL
        assert pending.read_bytes() == intent
        with launch(source, storage, cut+"-recovered", fields=fields) as (url, tokens):
            a,p = enter(browser,url,tokens["writerA"],"Recovery")
            b,q = enter(browser,url,tokens["reader"],"Recovery")
            try:
                expect_value(p, expected)
                expect_value(q, expected)
                assert not pending.exists()
                if cut == "before-publish":
                    archive = work/json.loads(intent)["Stage"]/".aborted-intent.json"
                    assert archive.read_bytes() == intent
                else:
                    assert (storage/"data-0001.published").read_bytes() == intent
                p.locator("#claim").click()
                p.locator("#claim").get_by_text("작업권 놓기",exact=True).wait_for()
                new_version = api(url,tokens["writerA"],"/api/object/"+owner)["value"]["version"]
                assert old_version != new_version
                api(url,tokens["writerA"],"/api/save",{"id":owner,"field":"Quantity","value":99,
                    "version":old_version},409,p.evaluate("session"))
                expect_value(q, expected)
                p.locator("#field").select_option("Quantity")
                p.locator("#value").fill("37")
                p.locator("#save").click()
                expect_value(q, 37)
            finally:
                a.close()
                b.close()
        assert snapshot(source) == original

    for case, reason in (("missing", "candidate-missing"), ("corrupt", "malformed-evidence"),
                         ("changed-origin", "source-content-changed"),
                         ("changed-candidate", "generation-evidence-changed"),
                         ("conflict", "previous-generation-conflict")):
        storage = work/case
        crash(browser, source, storage, "after-publish")
        pending = storage/".pending"
        if case == "missing":
            (storage/"data-0001").rename(work/"missing-evidence")
        elif case == "corrupt":
            pending.write_bytes(pending.read_bytes()[:-2])
        elif case == "changed-origin":
            manifest = source/"warehouse.cproj"
            manifest.write_bytes(manifest.read_bytes()+b" ")
        elif case == "conflict":
            altered = json.loads(pending.read_bytes())
            altered["Previous"] = "0" * 64
            pending.write_text(json.dumps(altered, separators=(",", ":")))
        else:
            target = storage/"data-0001/shelf.celem"
            target.write_bytes(target.read_bytes()+b" ")
        inspect(source, storage, "blocked", reason)
        retained = snapshot(storage)
        attempted = subprocess.run(args(source,storage,19381),capture_output=True,timeout=15)
        assert attempted.returncode != 0 and b"READY" not in attempted.stdout
        assert snapshot(storage) == retained
        if case == "changed-origin":
            assert manifest.read_bytes() == original[Path("warehouse.cproj")] + b" "
            manifest.write_bytes(original[Path("warehouse.cproj")])
    print("PASS real Chromium SIGKILL before/after publication and repeated recovery; uncertain evidence preserved")


def scalar_fields(browser, work):
    source, storage = work/"scalars", work/"scalars-store"
    fields = "Quantity,Label,Active"
    write_project(source, "Scalars", 12, pack=True)
    original = snapshot(source)
    with launch(source, storage, "scalars", fields=fields) as (url, tokens):
        a, p = enter(browser, url, tokens["writerA"], "Scalars")
        b, q = enter(browser, url, tokens["reader"], "Scalars")
        try:
            assert q.locator("#editor").is_hidden()
            p.locator("#claim").click()
            p.locator("#claim").get_by_text("작업권 놓기", exact=True).wait_for()
            session = p.evaluate("session")
            endpoint = "/api/object/"+owner
            previous = api(url, tokens["writerA"], endpoint)["value"]
            for field, invalid in (("Quantity", 2147483648), ("Quantity", -2147483649),
                                   ("Quantity", 1.5), ("Label", False), ("Active", "false")):
                api(url, tokens["writerA"], "/api/save", {"id": owner, "field": field,
                    "value": invalid, "version": previous["version"]}, 409, session)
            assert not (storage/"data-0001").exists()
            for index, (field, value) in enumerate((("Label", ""), ("Label", "한글 😀"),
                    ("Active", False), ("Active", True), ("Quantity", -2147483648),
                    ("Quantity", 2147483647)), 1):
                p.locator("#field").select_option(field)
                control = p.locator("#text-value" if field == "Label" else "#value")
                assert p.locator("#save").is_disabled()
                if isinstance(value, bool):
                    control.set_checked(value)
                else:
                    control.fill(str(value))
                body = {"id": owner, "field": field, "value": value, "version": previous["version"]}
                api(url, tokens["reader"], "/api/save", body, 403)
                cursor = api(url, tokens["reader"], "/api/bootstrap")["cursor"]
                with p.expect_response(lambda r: r.url.endswith("/api/save")) as response:
                    p.locator("#save").click()
                assert response.value.ok, response.value.text()
                p.locator("#status").get_by_text("작업 복사본에 저장 완료", exact=True).wait_for()
                reader_value = q.locator("#values dt").get_by_text(field, exact=True).locator("xpath=following-sibling::dd[1]")
                reader_value.get_by_text(json.dumps(value, ensure_ascii=False), exact=True).wait_for()
                events = api(url, tokens["reader"], f"/api/events?after={cursor}")["events"]
                assert [(e["id"], e["values"]) for e in events if e["kind"] == "data"] == [(owner, {field: value})]
                current = api(url, tokens["writerA"], endpoint)["value"]
                assert current["values"] == {**previous["values"], field: value}
                api(url, tokens["writerA"], "/api/save", body, 409, session)
                assert p.locator("#save").is_disabled()
                for path, data in original.items():
                    if path != Path("shelf.celem"):
                        assert (storage/f"data-{index:04d}"/path).read_bytes() == data
                previous = current
        finally:
            a.close()
            b.close()
    with launch(source, storage, "scalars-restart", fields=fields) as (url, tokens):
        context, page = enter(browser, url, tokens["reader"], "Scalars")
        try:
            assert api(url, tokens["reader"], "/api/object/"+owner)["value"]["values"] == previous["values"]
            expect_value(page, 2147483647)
        finally:
            context.close()
    assert snapshot(source) == original
    print("PASS two Chromium contexts, typed scalar controls, empty/Unicode, bool, Int32 bounds, stale/role and reopen")


with tempfile.TemporaryDirectory(prefix="confectory-managed-web-") as directory, sync_playwright() as playwright:
    work=Path(directory)
    source_a,source_b,store_a,store_b=(work/p for p in ("east","west","east-store","west-store"))
    write_project(source_a,"East",12)
    write_project(source_b,"West",35,pack=True)
    original_a,original_b=snapshot(source_a),snapshot(source_b)
    browser=playwright.chromium.launch(executable_path="/usr/bin/chromium",headless=True,args=["--no-sandbox"])
    try:
        inspect(source_a, store_a, "blocked", "store-missing")
        old_a=edit(browser,source_a,store_a,"East",12,18)
        inspect(source_a, store_a, "healthy", "verified-generation-chain")
        inspect(source_a, store_a, "blocked", "source-or-scope-mismatch", "Label")
        freeze_a=snapshot(store_a)
        edit(browser,source_b,store_b,"West",35,47)
        assert snapshot(store_a)==freeze_a
        rejected=subprocess.run(args(source_b,store_a,19381),capture_output=True,timeout=15)
        assert rejected.returncode!=0 and b"READY" not in rejected.stdout
        assert snapshot(store_a)==freeze_a
        with launch(source_a,store_a,"east-restart") as (url_a,tokens_a), launch(source_b,store_b,"west-restart") as (url_b,tokens_b):
            a,p=enter(browser,url_a,tokens_a["writerA"],"East")
            b,q=enter(browser,url_b,tokens_b["reader"],"West")
            try:
                expect_value(p,18)
                expect_value(q,47)
                api(url_a,tokens_b["reader"],"/api/bootstrap",expected=401)
                p.locator("#claim").click()
                p.locator("#claim").get_by_text("작업권 놓기",exact=True).wait_for()
                api(url_a,tokens_a["writerA"],"/api/save",{"id":owner,"field":"Quantity","value":19,"version":old_a},409,p.evaluate("session"))
                altered=store_a/"data-0001/inventory.celem"
                altered.write_bytes(altered.read_bytes()+b" ")
                api(url_a,tokens_a["reader"],"/api/bootstrap",expected=409)
                api(url_a,tokens_a["writerA"],"/api/save",{"id":owner,"field":"Quantity","value":19,"version":"anything"},409,p.evaluate("session"))
                expect_value(q,47)
                assert not (store_a/"data-0002").exists()
                assert snapshot(source_a)==original_a and snapshot(source_b)==original_b
                source_dep=source_b/"local/pack.cpack"
                patched=source_dep.read_bytes()+b" "
                source_dep.write_bytes(patched)
                api(url_b,tokens_b["reader"],"/api/bootstrap",expected=409)
                assert source_dep.read_bytes()==patched and not (store_b/"data-0002").exists()
            finally:
                a.close()
                b.close()
        # Removing the committed folder must never silently reopen generation zero.
        (store_a/"data-0001").rename(work/"retained-damaged-generation")
        rejected=subprocess.run(args(source_a,store_a,19381),capture_output=True,timeout=15)
        assert rejected.returncode!=0 and b"READY" not in rejected.stdout
        assert b"Unexpected or incomplete generation chain" in rejected.stderr
        assert (store_a/"data-0001.published").exists()
        inspect(source_a, store_a, "blocked", "published-generation-missing")
        recovery(browser, work)
        scalar_fields(browser, work)
    finally:
        browser.close()
    print("PASS two projects, two principals, confirmed saves, process restart, source preservation, isolation and drift rejection")
