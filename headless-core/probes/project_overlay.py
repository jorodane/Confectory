"""Native browser acceptance for the declaration-only project overlay."""
import contextlib
import json
import os
from pathlib import Path
import queue
import threading
import signal
import socket
import subprocess
import sys
import tempfile
import time
import urllib.request

from playwright.sync_api import sync_playwright

repo=Path(__file__).resolve().parents[2]
dll=repo/"headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
dotnet=os.environ["CONFECTORY_DOTNET"]
windows=os.name=="nt"
declared = "--declared-blueprint" in sys.argv[2:]
compound = declared or "--compound" in sys.argv[2:]
compound_id = "Sample.Warehouse::PairBody" if declared else "Probe.Overlay::CompoundBlueprint"
compound_cell = "group" if declared else "other"


def assert_store_entries(store):
    expected = {"baseline.json", "confirmed.journal"}
    if not windows:
        expected.add(".writer")
    actual = {entry.name for entry in store.iterdir()}
    assert actual == expected, (
        f"Unexpected overlay store entries: missing={sorted(expected - actual)}, "
        f"unexpected={sorted(actual - expected)}, actual={sorted(actual)}"
    )
evidence=Path(sys.argv[1]).resolve()
evidence.mkdir(parents=True,exist_ok=False)
shelf="Sample.Warehouse::Shelf"
parent="Sample.Warehouse::Base"
pack="Sample.Schema::Registered"


def fixture(root):
    (root/"local").mkdir(parents=True)
    (root/"warehouse.cproj").write_text('''project Sample.Warehouse version "1" {
      description "Overlay warehouse";
      registry Sample.Schema "local/pack.cpack"; dependency Sample.Schema version "1";
      element Shelf object "shelf.celem"; element Base object "base.celem"; element Child object "child.celem";
    }''')
    (root/"local/pack.cpack").write_text('''pack Sample.Schema version "1" {
      element Inventory schema "inventory.celem"; element Registered object "registered.celem";
    }''')
    (root/"local/inventory.celem").write_text('''schema Sample.Schema::Inventory {
      field Quantity single general int; field Label single general string; field Active single general bool;
    }''')
    for name,namespace,filename in (
        ("Shelf","Sample.Warehouse","shelf.celem"),("Base","Sample.Warehouse","base.celem"),
        ("Registered","Sample.Schema","local/registered.celem")
    ):
        (root/filename).write_text(f'''object {namespace}::{name} {{
          use schema Sample.Schema::Inventory;
          data Quantity = 12; data Label = "{name}"; data Active = true;
        }}''')
    (root/"child.celem").write_text(f"object Sample.Warehouse::Child extends {parent} {{ }}")
    if declared:
        manifest = root/"warehouse.cproj"
        manifest.write_text(manifest.read_text().rstrip()[:-1] +
            'element Pair function "pair.celem"; element PairBody implementation "pair-body.celem"; }')
        files = json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-blueprint-fixture"]))
        for filename,content in files.items():
            (root/filename).write_text(content,encoding="utf-8")
    return root/"warehouse.cproj"


@contextlib.contextmanager
def server(source,project,store,resume=False):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1",0));port=sock.getsockname()[1]
    trace=evidence/((f"resume-{time.monotonic_ns()}.strace") if resume else "import.strace")
    args=["--resume-project-overlay-test",str(store),str(port)] if resume else [
        "--project-overlay-compound-test" if compound else "--project-overlay-test",str(source),str(project),str(store),str(port)]
    if declared and not resume:
        args = ["--project-overlay-blueprint-test",str(source),str(project),str(store),compound_id,compound_cell,str(port)]
    command=[dotnet,str(dll),*args]
    if not windows:
        command=["strace","-f","-e","trace=execve,openat,openat2,open","-o",str(trace),*command]
    proc=subprocess.Popen(command,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,start_new_session=not windows)
    try:
        ready=queue.Queue()
        threading.Thread(target=lambda:ready.put(proc.stdout.readline()),daemon=True).start()
        first=ready.get(timeout=20)
        assert first.startswith("READY "), proc.stderr.read() if proc.poll() is not None else first
        tokens=json.loads(first[6:])["tokens"]
        url=f"http://127.0.0.1:{port}"
        for _ in range(100):
            try:
                with urllib.request.urlopen(url,timeout=1):break
            except OSError:time.sleep(.05)
        else:raise AssertionError("Server did not start")
        yield url,tokens,trace
    finally:
        if proc.poll() is None:
            if windows:proc.terminate()
            else:os.killpg(proc.pid,signal.SIGTERM)
        try:proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            if windows:proc.kill()
            else:os.killpg(proc.pid,signal.SIGKILL)
            proc.wait(timeout=10)
        proc.stdout.close();proc.stderr.close()


def window(page,object_id=shelf):
    return page.locator(f'.window[data-id="{object_id}"]')


def select_object(page,object_id):
    page.locator("#objects").select_option(object_id)
    page.locator("#open").click()
    window(page,object_id).wait_for()


def enter(browser,url,token):
    context=browser.new_context()
    page=context.new_page()
    posted=[]
    page.on("request",lambda request:posted.append((request.url.rsplit("/",1)[-1],request.post_data_json))
        if request.method=="POST" else None)
    page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
    page.locator("#scope").get_by_text("브라우저 전용 오버레이",exact=False).wait_for()
    select_object(page,shelf)
    return context,page,posted


def field(page,name,object_id=shelf):
    return window(page,object_id).locator(f'.field[data-field="{name}"]')


def set_value(page,name,value):
    field(page,name).locator("input").fill(value)


def save(page,name):
    field(page,name).get_by_role("button",name="저장",exact=True).click()


def confirmed(page,name,value):
    field(page,name).locator(".confirmed").get_by_text(
        "확정값 "+json.dumps(value,ensure_ascii=False),exact=True).wait_for()


def propose_status(page,token,object_id,name):
    return page.evaluate('''async ([token,id,field])=>(await fetch('/api/propose',{
        method:'POST',headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,
        'Content-Type':'application/json'},body:JSON.stringify({id,field,version:1})
    })).status''',[token,object_id,name])


def snapshot(source):
    return {p.relative_to(source):p.read_bytes() for p in source.rglob("*") if p.is_file()}


with tempfile.TemporaryDirectory(prefix="confectory-overlay-") as folder, sync_playwright() as pw:
    base=Path(folder);source=base/"project";store=base/"overlay"
    project=fixture(source);original=snapshot(source)
    inside=source/"unwanted-overlay"
    def import_command(candidate,manifest,destination):
        args = ["--project-overlay-blueprint-test",str(candidate),str(manifest),str(destination),compound_id,compound_cell,"8765"] if declared else [
            "--project-overlay-test",str(candidate),str(manifest),str(destination),"8765"]
        return [dotnet,str(dll),*args]
    refused=subprocess.run(import_command(source,project,inside),
        capture_output=True,timeout=15)
    assert refused.returncode!=0 and not inside.exists() and snapshot(source)==original
    def refuse(candidate,manifest):
        destination=base/"refused"
        result=subprocess.run(import_command(candidate,manifest,destination),
            capture_output=True,timeout=15)
        assert result.returncode!=0 and b"READY " not in result.stdout and not destination.exists()

    alias=base/"hardlink.celem"
    os.link(source/"shelf.celem",alias)
    try:refuse(source,project)
    finally:alias.unlink()
    assert snapshot(source)==original
    if windows:
        # A pre-existing write handle must prevent the read snapshot.
        with (source/"shelf.celem").open("r+b"):
            refuse(source,project)

    linked=base/"linked"
    linked_project=fixture(linked)
    real_pack=base/"pack-outside"
    (linked/"local").rename(real_pack)
    if windows:
        subprocess.run(["cmd.exe","/d","/c","mklink","/J",str(linked/"local"),str(real_pack)],
            check=True,capture_output=True)
    else:
        (linked/"local").symlink_to(real_pack,target_is_directory=True)
    try:refuse(linked,linked_project)
    finally:
        if windows:(linked/"local").rmdir()
        else:(linked/"local").unlink()
    if declared:
        node = source/"other-inner.node.json"
        original_node = node.read_bytes()
        record = json.loads(original_node)
        record["definitionHash"] = "stale"
        node.write_text(json.dumps(record),encoding="utf-8")
        try:refuse(source,project)
        finally:node.write_bytes(original_node)
        node.write_bytes(original_node[:-1] + b',"source":"duplicate"}')
        try:refuse(source,project)
        finally:node.write_bytes(original_node)
        graph_path = source/"graph.json"
        original_graph = graph_path.read_bytes()
        invalid_graph = json.loads(original_graph)
        invalid_graph["nodes"][1]["graph"]["nodes"][0]["implementation"] = "../outside.node.json"
        graph_path.write_text(json.dumps(invalid_graph),encoding="utf-8")
        try:refuse(source,project)
        finally:graph_path.write_bytes(original_graph)
        alias = base/"node-alias.json"
        os.link(node,alias)
        try:refuse(source,project)
        finally:alias.unlink()
        assert snapshot(source)==original
    print("PASS linked source refusals and disjoint store boundary")

    browser=pw.chromium.launch(
        executable_path=os.environ.get("CONFECTORY_BROWSER") or (None if windows else "/usr/bin/chromium"),
        headless=True,args=[] if windows else ["--no-sandbox"])
    try:
        with server(source,project,store) as (url,tokens,trace):
            contexts=[]
            try:
                a,p,posted=enter(browser,url,tokens["writerA"]);contexts.append(a)
                b,q,_=enter(browser,url,tokens["writerB"]);contexts.append(b)
                reader,r,_=enter(browser,url,tokens["reader"]);contexts.append(reader)
                assert field(r,"Quantity").locator("input").is_disabled()
                assert propose_status(r,tokens["reader"],shelf,"Quantity")==403
                for item in (parent,pack,"Sample.Warehouse::Child"):
                    select_object(p,item)
                    assert field(p,"Quantity",item).locator("input").is_disabled()
                    assert propose_status(p,tokens["writerA"],item,"Quantity")==403
                before_source=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                baseline=(store/"baseline.json").read_bytes()
                before=len(posted)
                set_value(p,"Quantity","19");set_value(p,"Quantity","12")
                assert field(p,"Quantity").get_by_role("button",name="저장",exact=True).is_disabled()
                assert len(posted)==before
                set_value(p,"Quantity","19");set_value(q,"Label","합쳐짐")
                save(p,"Quantity");save(q,"Label")
                confirmed(r,"Quantity",19);confirmed(r,"Label","합쳐짐")
                assert all(set(body)=={"id","field","version"} for route,body in posted if route=="propose")
                set_value(p,"Quantity","20");set_value(q,"Quantity","21")
                save(p,"Quantity")
                field(q,"Quantity").get_by_role("button",name="승인").click()
                confirmed(r,"Quantity",20)
                save(q,"Quantity")
                field(q,"Quantity").locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                assert field(q,"Quantity").locator("input").input_value()=="21"
                field(p,"Active").locator("select").select_option("false")
                save(p,"Active");confirmed(r,"Active",False)
                if compound:
                    for page in (p,q,r):select_object(page,compound_id)
                    graph = lambda page: json.loads(field(page,compound_cell,compound_id).locator(".compound-graph").inner_text())
                    initial_graph = graph(p)
                    assert graph(q) == graph(r) == initial_graph
                    assert [node["id"] for node in initial_graph["nodes"]] == ["before",compound_cell,"after"]
                    assert [node["id"] for node in initial_graph["nodes"][1]["graph"]["nodes"]] == ["inner","tail"]
                    compound_p = field(p,compound_cell,compound_id)
                    compound_q = field(q,compound_cell,compound_id)
                    compound_r = field(r,compound_cell,compound_id)
                    assert compound_r.locator("select").is_disabled()
                    before = len(posted)
                    compound_p.locator("select").select_option("false")
                    compound_q.locator("select").select_option("false")
                    assert len(posted) == before
                    before_journal = (store/"confirmed.journal").read_bytes()
                    compound_p.get_by_role("button",name="복합 셀 삭제 저장").click()
                    compound_q.get_by_role("button",name="반박").click()
                    compound_p.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                    assert graph(r) == initial_graph and (store/"confirmed.journal").read_bytes() == before_journal
                    assert compound_p.locator("select").input_value() == compound_q.locator("select").input_value() == "false"
                    compound_q.get_by_role("button",name="초안 취소").click()
                    compound_p.get_by_role("button",name="복합 셀 삭제 저장").click()
                    compound_r.locator(".confirmed").get_by_text("복합 셀 제거",exact=True).wait_for()
                    removed_graph = graph(r)
                    assert [node["id"] for node in removed_graph["nodes"]] == ["before","after"]
                    assert removed_graph["edges"] == [{"from":"before","to":"after","port":"next"},{"from":"after","to":"exit:return","port":"next"}]
                    assert removed_graph["exits"] == initial_graph["exits"]
                    assert propose_status(p,tokens["writerA"],compound_id,compound_cell) == 409
                    assert all(set(body)=={"id","field","version"} for route,body in posted if route=="propose")
                assert snapshot(source)==original
                assert (store/"baseline.json").read_bytes()==baseline
                if not windows:
                    assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==before_source
                assert_store_entries(store)
            finally:
                for context in contexts:context.close()
        # The persisted baseline is enough to start without the source path.
        source.rename(base/"offline-source")
        build_args = [dotnet, str(dll), "--build-overlay-scalar-test", str(store)]
        store_before_build = snapshot(store)
        revision = 5 if compound else 4
        for _ in range(2):
            built = subprocess.run([*build_args, str(revision), shelf, "Quantity"],
                capture_output=True, text=True, timeout=120, check=True)
            receipt = json.loads(built.stdout)
            assert receipt["revision"] == revision and receipt["value"] == 20 and receipt["result"] == 40
            assert receipt["counters"] == {"compilerInvocations": 1, "dynamicAssemblyLoads": 1}
            output = Path(receipt["output"])
            try:
                assert json.loads((output/"overlay-build-receipt.json").read_text()) == receipt
            finally:
                import shutil
                shutil.rmtree(output)
        stale = subprocess.run([*build_args, str(revision - 1), shelf, "Quantity"],
            capture_output=True, timeout=30)
        assert stale.returncode != 0 and b"Exact current confirmed overlay revision required" in stale.stderr
        assert snapshot(store) == store_before_build
        # Explicit build rejects a partial tail without recovery or compilation.
        journal_path = store/"confirmed.journal"
        complete = journal_path.read_bytes()
        journal_path.write_bytes(complete + b"x")
        partial = subprocess.run([*build_args, str(revision), shelf, "Quantity"],
            capture_output=True, timeout=30)
        assert partial.returncode != 0 and b"Incomplete journal; resume required" in partial.stderr
        assert journal_path.read_bytes() == complete + b"x"
        journal_path.write_bytes(complete)
        print("PASS explicit fixed-function build at confirmed revision, repeated run, stale and partial-tail refusal")
        if declared:
            lower_args = [dotnet,str(dll),"--lower-overlay-blueprint-test",str(store)]
            deleted_lowering = json.loads(subprocess.check_output([*lower_args,"5",compound_id]))
            assert deleted_lowering["nodes"] == ["before","after"]
            assert snapshot(store) == store_before_build
        if compound:
            with server(source,project,store,resume=True) as (url,tokens,trace):
                a,p,_=enter(browser,url,tokens["writerA"])
                b,r,_=enter(browser,url,tokens["reader"])
                try:
                    for page in (p,r):select_object(page,compound_id)
                    assert graph(p) == graph(r) == removed_graph
                    compound_p = field(p,compound_cell,compound_id)
                    compound_p.locator("select").select_option("true")
                    compound_p.get_by_role("button",name="그룹 Undo 저장").click()
                    field(r,compound_cell,compound_id).locator(".confirmed").get_by_text("복합 셀 포함",exact=True).wait_for()
                    assert graph(r) == initial_graph
                finally:a.close();b.close()
            assert (store/"baseline.json").read_bytes() == baseline
            if declared:
                restored_lowering = json.loads(subprocess.check_output([*lower_args,"6",compound_id]))
                assert restored_lowering["nodes"] == ["before",compound_cell+"/inner",compound_cell+"/tail","after"]
                assert restored_lowering["bodyHash"] != deleted_lowering["bodyHash"]
                assert restored_lowering == json.loads(subprocess.check_output([*lower_args,"6",compound_id]))
                print("PASS explicit confirmed Blueprint lowering sees removal and restored children")
            # Verify the two complete structural operations share the scalar journal.
            import struct
            data = (store/"confirmed.journal").read_bytes()
            pos = len(b"CFCT-DELTA-1\n") + 32
            commits = []
            while pos < len(data):
                size, inverse = struct.unpack_from("<ii",data,pos)
                assert inverse == ~size
                commits.append(json.loads(data[pos+8:pos+8+size]))
                pos += 8 + size + 32
            assert [commit["Revision"] for commit in commits] == list(range(1,7))
            for commit,value in zip(commits[-2:],(False,True)):
                assert len(commit["Changes"]) == 1
                change = commit["Changes"][0]
                assert change["Target"] == {"ObjectId":compound_id,"FieldId":compound_cell} and change["Value"] is value
        with server(source,project,store,resume=True) as (url,tokens,trace):
            assert_store_entries(store)
            context,page,_=enter(browser,url,tokens["reader"])
            try:
                confirmed(page,"Quantity",20);confirmed(page,"Label","합쳐짐");confirmed(page,"Active",False)
                if compound:
                    select_object(page,compound_id)
                    assert graph(page) == initial_graph
                    print("PASS compound delete and grouped Undo preserve graph edges, retained baseline/source bytes and shared revision history across restarts")
            finally:context.close()
            writer,page,_=enter(browser,url,tokens["writerA"])
            try:
                journal=(store/"confirmed.journal").read_bytes()
                changed=baseline+b" "
                if windows:
                    try:
                        handle=(store/"baseline.json").open("r+b")
                    except PermissionError:
                        pass
                    else:
                        handle.close()
                        raise AssertionError("Live Windows baseline admitted a competing writer")
                    assert (store/"baseline.json").read_bytes()==baseline
                else:
                    (store/"baseline.json").write_bytes(changed)
                    set_value(page,"Quantity","22")
                    save(page,"Quantity")
                    field(page,"Quantity").locator(".state").get_by_text("journal_uncertain",exact=False).wait_for()
                    assert (store/"baseline.json").read_bytes()==changed
                    assert field(page,"Quantity").locator("input").input_value()=="22"
                assert (store/"confirmed.journal").read_bytes()==journal
            finally:writer.close()
        if windows:(store/"baseline.json").write_bytes(changed)
        refused=subprocess.run([dotnet,str(dll),"--resume-project-overlay-test",str(store),"8765"],
            capture_output=True,timeout=15)
        assert refused.returncode!=0 and b"READY " not in refused.stdout
        assert (store/"baseline.json").read_bytes()==changed and (store/"confirmed.journal").read_bytes()==journal
        assert snapshot(base/"offline-source")==original
    finally:browser.close()
for trace in evidence.glob("*.strace"):
    lines=trace.read_text().splitlines()
    assert sum("execve(" in line for line in lines)==1
    assert not any(".dll" in line and ("csc.dll" in line or "/targets/dotnet/" in line or str(base) in line) for line in lines)
print("PASS real-format overlay, permissions, net revert, independent merge, overlap/stale, bool, restart, baseline drift rejection and original bytes")
if not windows:
    print("PASS Linux trace: no compiler launches or project DLL opens")
