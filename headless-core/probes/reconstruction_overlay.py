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
approved = "--approved" in sys.argv[2:]
approval = None
project_name = "selected.cproj" if approved else "project.cproj"
evidence = Path(sys.argv[1]).resolve()
evidence.mkdir(parents=True, exist_ok=False)
object_id = "Sample.Warehouse::Settings"
graph_id = "Sample.Warehouse::PairBody"


def snapshot(root):
    return {p.relative_to(root): p.read_bytes() for p in root.rglob("*") if p.is_file()}


@contextlib.contextmanager
def server(source, store, resume=False, selection=None, project=None, authored=False, children=False, schema_fields=False, dynamic_fields=False, object_schema=None, pair_anchor=None, integrated=False, trace_enabled=True, ready_timeout=30, port_override=None):
    if port_override is None:
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = str(sock.getsockname()[1])
    else:
        port = str(port_override)
    args = ["--resume-project-overlay-test", str(store), port] if resume else [
        "--project-overlay-reconstruction-test", str(source), str(source / "project.cproj"), str(store), port]
    if approved and not resume:
        args = ["--project-overlay-approved-test", str(source), str(project or source / project_name), str(store),
                approval, port, *(selection if selection is not None else [graph_id, "group"])]
        if authored:
            args.append("--authored")
        if children:
            args.append("--compound-children")
        if schema_fields:
            args.append("--schema-fields")
        if dynamic_fields:
            args.append("--dynamic-fields")
        if object_schema:
            args.append("--object-create="+object_schema)
        if pair_anchor:
            args.append("--schema-object-create="+pair_anchor)
    if integrated and not resume:
        assert approved
        args = ["--project-overlay-approved-test", str(source), str(project or source / project_name), str(store), approval, port, "--integrated"]
    command = [dotnet, str(dll), *args]
    trace = evidence / f"{'resume' if resume else 'import'}-{time.monotonic_ns()}.strace"
    if not windows and trace_enabled:
        command = ["strace", "-f", "-e", "trace=execve,openat,openat2,open", "-o", str(trace), *command]
    proc = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                            text=True, start_new_session=not windows)
    try:
        ready = queue.Queue()
        threading.Thread(target=lambda: ready.put(proc.stdout.readline()), daemon=True).start()
        line = ready.get(timeout=ready_timeout)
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


def build(store, revision, expected, count, execute=True):
    before = snapshot(store)
    args = [dotnet, str(dll), "--build-overlay-reconstruction-test", str(store), str(revision)]
    if approved:
        args = [dotnet, str(dll), "--run-overlay-approved-test" if execute else "--build-overlay-approved-test",
                str(store), str(revision), approval]
    result = subprocess.run(args,
                            capture_output=True, text=True, timeout=180)
    assert result.returncode == 0, result.stderr
    receipt = json.loads(result.stdout)
    output = Path(receipt["output"])
    try:
        assert receipt["revision"] == revision and receipt["executed"] == execute
        if approved:
            assert receipt["approval"] == approval and receipt["count"] is None
        else:
            assert receipt["count"] == count
        if execute:
            assert receipt["stdout"].splitlines() == expected, receipt["stdout"]
        else:
            assert receipt["stdout"] is None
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


def authored_acceptance(root, pw):
    global approval
    source = root / "authored-source"
    shutil.copytree(root / "offline-source", source)
    store = root / "authored-store"
    inspect = [dotnet, str(dll), "--inspect-overlay-reconstruction", str(source),
               str(source / project_name), str(store), graph_id, "group", "--authored", "--compound-children"]
    info = json.loads(subprocess.check_output(inspect))
    approval = info["approval"]
    assert info["authored"] and info["compoundChildren"] and not store.exists()
    refused = subprocess.run([dotnet,str(dll),"--project-overlay-approved-test",str(source),
        str(source / project_name),str(store),approval,"8765",graph_id,"group"],capture_output=True,timeout=30)
    assert refused.returncode != 0 and b"approval digest differs" in refused.stderr and not store.exists()
    original = snapshot(source)
    implementation = "Sample.Warehouse::MainBody"
    main = (source / "main.csbody").read_text(encoding="utf-8")
    edited = main.replace('"; label=" + label', '"; code=" + label')
    assert edited != main
    browser = pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
                                 (None if windows else "/usr/bin/chromium"), headless=True,
                                 args=[] if windows else ["--no-sandbox"])

    def open_body(page):
        page.locator("#objects").select_option(implementation)
        page.locator("#open").click()
        page.locator(f'.window[data-id="{implementation}"]').wait_for()
        return field(page, implementation, "body:common")

    def save_text(row, text):
        row.locator("textarea").fill(text)
        row.get_by_role("button", name="저장", exact=True).click()

    def review(revision):
        result = json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",
            str(store),str(revision),approval]))
        assert result["revision"] == revision and result["sourceApproval"]
        return result

    def command(revision, code_digest=None, run=False):
        args = [dotnet,str(dll),"--run-overlay-approved-test" if run else "--build-overlay-approved-test",
                str(store),str(revision),approval,"portable"]
        if code_digest is not None:
            args.append(code_digest)
        return subprocess.run(args,capture_output=True,text=True,timeout=180)

    try:
        with server(source, store, authored=True, children=True) as (url,tokens,trace):
            a,p = connect(browser,url,tokens["writerA"])
            b,q = connect(browser,url,tokens["writerB"])
            c,r = connect(browser,url,tokens["reader"])
            try:
                body_p,body_q,body_r = (open_body(page) for page in (p,q,r))
                assert body_r.locator("textarea").is_disabled()
                assert p.locator('#objects option[value="Sample.Math::DoubleBody"]').count() == 0
                for page in (p,q,r):
                    assert field(page,graph_id,"node:group/inner").count() == 1
                    assert field(page,graph_id,"node:group/tail").count() == 1
                assert field(r,graph_id,"node:group/inner").locator("textarea").is_disabled()
                posted = []
                p.on("request", lambda request: posted.append((request.url.rsplit("/",1)[-1],request.post_data_json))
                     if request.method == "POST" else None)
                before = snapshot(store)
                body_p.locator("textarea").fill(edited)
                body_p.locator("textarea").fill(main)
                assert body_p.get_by_role("button",name="저장",exact=True).is_disabled() and not posted
                body_q.locator("textarea").fill("return 0;")
                body_p.locator("textarea").fill(edited)
                assert not posted and body_r.locator("textarea").input_value() == main
                body_p.get_by_role("button",name="저장",exact=True).click()
                body_q.get_by_role("button",name="반박").click()
                body_p.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store) == before and body_p.locator("textarea").input_value() == edited
                assert body_q.locator("textarea").input_value() == "return 0;"
                assert posted and all(route == "propose" and set(data) == {"id","field","version"} for route,data in posted)
                body_p.get_by_role("button",name="저장",exact=True).click()
                body_q.get_by_role("button",name="승인").click()
                confirmed(r,implementation,"body:common","확정값 "+json.dumps(edited,ensure_ascii=False))
                assert body_q.locator("textarea").input_value() == "return 0;"
                body_q.get_by_role("button",name="저장",exact=True).click()
                body_q.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                body_q.get_by_role("button",name="초안 취소").click()
                # The unaffected node and the selected structural group are
                # different targets. No descendant text target exists.
                node_p = field(p,graph_id,"node:before")
                group_q = field(q,graph_id,"group")
                node_p.locator("textarea").fill("return 21;")
                group_q.locator("select").select_option("false")
                node_p.get_by_role("button",name="저장",exact=True).click()
                group_q.get_by_role("button",name="복합 셀 삭제 저장").click()
                confirmed(r,graph_id,"node:before",'확정값 "return 21;"')
                confirmed(r,graph_id,"group","복합 셀 제거")
                assert all(set(data) == {"id","field","version"} for route,data in posted if route == "propose")
                assert snapshot(source)==original
            finally:
                a.close(); b.close(); c.close()
        offline = root / "authored-offline"
        source.rename(offline)
        before = snapshot(store)
        reviewed = review(3)
        assert len(reviewed["changes"]) == 2
        assert {row["text"] for row in reviewed["changes"]} == {edited,"return 21;"}
        digest = reviewed["sourceApproval"]
        rejected = command(3,run=True)
        assert rejected.returncode != 0 and "Exact confirmed authored source approval required" in rejected.stderr
        result = command(3,digest,run=True)
        assert result.returncode == 0, result.stderr
        first = json.loads(result.stdout)
        first_output = Path(first["output"])
        try:
            assert first["stdout"].splitlines() == ["count=27; pair=21; code=initial"]
            assert (first_output/"main.csbody").read_bytes() == edited.encode("utf-8")
            assert (first_output/"before.node.json").read_bytes() == original[Path("before.node.json")].replace(b'"return 11;"',b'"return 21;"')
            assert (first_output/"other-inner.node.json").read_bytes() == original[Path("other-inner.node.json")]
            assert snapshot(store)==before
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p = connect(browser,url,tokens["writerA"])
                b,r = connect(browser,url,tokens["reader"])
                try:
                    body_p,body_r = open_body(p),open_body(r)
                    assert body_p.locator("textarea").input_value() == edited
                    assert field(p,graph_id,"node:before").locator("textarea").input_value() == "return 21;"
                    save_text(body_p,"return + ;")
                    confirmed(r,implementation,"body:common",'확정값 "return + ;"')
                finally:a.close(); b.close()
            invalid = review(4)
            before = snapshot(store)
            failed = command(4,invalid["sourceApproval"])
            assert failed.returncode != 0 and "error CS" in failed.stderr
            assert snapshot(store)==before
            old = subprocess.run(first["report"]["run"],capture_output=True,text=True,timeout=30,check=True)
            assert old.stdout.splitlines() == ["count=27; pair=21; code=initial"]
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p = connect(browser,url,tokens["writerA"])
                b,r = connect(browser,url,tokens["reader"])
                try:
                    body_p,body_r = open_body(p),open_body(r)
                    assert body_p.locator("textarea").input_value() == "return + ;"
                    save_text(body_p,edited)
                    confirmed(r,implementation,"body:common","확정값 "+json.dumps(edited,ensure_ascii=False))
                finally:a.close(); b.close()
            corrected = review(5)
            assert corrected["sourceApproval"] != digest
            stale = command(5,digest,run=True)
            assert stale.returncode != 0 and "Exact confirmed authored source approval required" in stale.stderr
            result = command(5,corrected["sourceApproval"],run=True)
            assert result.returncode == 0, result.stderr
            receipt = json.loads(result.stdout)
            try:
                assert receipt["stdout"].splitlines() == ["count=27; pair=21; code=initial"]
                assert snapshot(offline)==original
            finally:shutil.rmtree(receipt["output"])

            retained = 'Console.WriteLine("child retained"); return;'
            tail = 'Console.WriteLine("tail retained"); return;'
            parked = 'Console.WriteLine("parked draft"); return;'
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p = connect(browser,url,tokens["writerA"])
                b,q = connect(browser,url,tokens["writerB"])
                c,r = connect(browser,url,tokens["reader"])
                try:
                    gp,gq = field(p,graph_id,"group"),field(q,graph_id,"group")
                    cp,cq = field(p,graph_id,"node:group/inner"),field(q,graph_id,"node:group/inner")
                    tq = field(q,graph_id,"node:group/tail")
                    assert cp.locator("textarea").is_disabled()
                    gp.locator("select").select_option("true")
                    gp.get_by_role("button",name="그룹 Undo 저장").click()
                    confirmed(r,graph_id,"group","복합 셀 포함")  # rev 6
                    # Sibling source changes have a common structural guard
                    # but do not reserve each other's target.
                    cp.locator("textarea").fill(retained)
                    tq.locator("textarea").fill(tail)
                    cp.get_by_role("button",name="저장",exact=True).click()
                    tq.get_by_role("button",name="저장",exact=True).click()
                    confirmed(r,graph_id,"node:group/inner","확정값 "+json.dumps(retained,ensure_ascii=False))
                    confirmed(r,graph_id,"node:group/tail","확정값 "+json.dumps(tail,ensure_ascii=False))  # rev 7/8
                    # A deletion sees the other client's local child draft
                    # without disclosing that draft or its value to the server.
                    cq.locator("textarea").fill(parked)
                    posted = []
                    notices = []
                    p.on("request",lambda request:posted.append((request.url.rsplit("/",1)[-1],request.post_data_json))
                         if request.method=="POST" else None)
                    def observe_notice(response):
                        if "/api/events?" in response.url and response.ok:
                            notices.extend(response.json().get("events", []))
                    q.on("response",observe_notice)
                    before = snapshot(store)
                    gp.locator("select").select_option("false")
                    gp.get_by_role("button",name="복합 셀 삭제 저장").click()
                    gq.get_by_role("button",name="반박").click()
                    gp.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                    assert snapshot(store)==before and cq.locator("textarea").input_value()==parked
                    assert posted and all(route=="propose" and set(body)=={"id","field","version","basis"} for route,body in posted)
                    assert {item["field"] for item in posted[0][1]["basis"]}=={"node:group/inner","node:group/tail"}
                    assert all(set(item)=={"id","field","version"} for item in posted[0][1]["basis"])
                    proposal = next(event for event in notices if event["kind"]=="proposal" and event["field"]=="group")
                    assert set(proposal)=={"kind","proposal","id","field","version","participant","vote","affected"}
                    assert {item["field"] for item in proposal["affected"]}=={"group","node:group/inner","node:group/tail"}
                    assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                    # The proof is complete; do not parse polling responses
                    # after the context is intentionally closed.
                    q.remove_listener("response",observe_notice)
                    gp.get_by_role("button",name="복합 셀 삭제 저장").click()
                    gq.get_by_role("button",name="승인").click()
                    confirmed(r,graph_id,"group","복합 셀 제거")  # rev 9
                    assert cq.locator("textarea").is_disabled() and cq.locator("textarea").input_value()==parked
                    denied = p.evaluate("""async ([token,id]) => (await fetch('/api/propose',{method:'POST',
                        headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                        body:JSON.stringify({id,field:'node:group/inner',version:2})})).status""",[tokens["writerA"],graph_id])
                    assert denied == 409
                    gp.locator("select").select_option("true")
                    gp.get_by_role("button",name="그룹 Undo 저장").click()
                    gq.get_by_role("button",name="승인").click()
                    confirmed(r,graph_id,"group","복합 셀 포함")  # rev 10
                    assert cq.locator("textarea").input_value()==parked
                    cq.get_by_role("button",name="저장",exact=True).click()
                    cq.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                    cq.get_by_role("button",name="기준 갱신").click()
                    assert cq.locator("textarea").input_value()==parked
                    cq.get_by_role("button",name="초안 취소").click()
                    assert cq.locator("textarea").input_value()==retained
                    gp.locator("select").select_option("false")
                    gp.get_by_role("button",name="복합 셀 삭제 저장").click()
                    confirmed(r,graph_id,"group","복합 셀 제거")  # rev 11
                finally:a.close();b.close();c.close()
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p = connect(browser,url,tokens["writerA"])
                b,r = connect(browser,url,tokens["reader"])
                try:
                    child = field(p,graph_id,"node:group/inner")
                    assert child.locator("textarea").is_disabled()
                    assert child.locator("textarea").input_value()==retained
                    group = field(p,graph_id,"group")
                    group.locator("select").select_option("true")
                    group.get_by_role("button",name="그룹 Undo 저장").click()
                    confirmed(r,graph_id,"group","복합 셀 포함")  # rev 12
                    assert child.locator("textarea").input_value()==retained
                finally:a.close();b.close()
            # Each structural operation is exactly one journal frame, and
            # neither delete nor Undo modifies the confirmed child fields.
            import struct
            data=(store/"confirmed.journal").read_bytes()
            pos=len(b"CFCT-DELTA-1\n")+32
            commits=[]
            while pos<len(data):
                size,inverse=struct.unpack_from("<ii",data,pos)
                assert inverse==~size
                commits.append(json.loads(data[pos+8:pos+8+size]))
                pos+=8+size+32
            assert [commit["Revision"] for commit in commits]==list(range(1,13))
            for revision in (6,9,10,11,12):
                changes=commits[revision-1]["Changes"]
                assert len(changes)==1 and changes[0]["Target"]=={"ObjectId":graph_id,"FieldId":"group"}
            restored=review(12)
            result=command(12,restored["sourceApproval"],run=True)
            assert result.returncode==0,result.stderr
            receipt=json.loads(result.stdout)
            try:
                assert receipt["stdout"].splitlines()==["child retained","tail retained","count=27; pair=21; code=initial"]
                assert snapshot(offline)==original
            finally:shutil.rmtree(receipt["output"])
            print("PASS overlapping child rebuttal/consent, parked draft, sibling merge, stale guard, retained confirmed child across grouped Undo and restart")
        finally:shutil.rmtree(first_output)
        print("PASS authored body/node: local-only drafts, conflict/stale, group boundary, exact review, invalid compile, previous artifact and restart")
    finally:
        browser.close()


def schema_acceptance(root, pw):
    global approval
    source=root/"schema-source"
    shutil.copytree(root/"offline-source",source)
    project=source/project_name
    manifest=project.read_text(encoding="utf-8").rstrip()
    registrations=[]
    for name,kind,body in [
        ("AuxSchema","schema","field Existing single general string;"),
        ("Aux","object",'use schema Sample.Warehouse::AuxSchema; data Existing = "old";'),
        ("FlagSchema","schema","field Existing single general bool;"),
        ("Flag","object","use schema Sample.Warehouse::FlagSchema; data Existing = true;"),
        ("SharedSchema","schema","field Existing single general int;"),
        ("SharedA","object","use schema Sample.Warehouse::SharedSchema; data Existing = 1;"),
        ("SharedB","object","use schema Sample.Warehouse::SharedSchema; data Existing = 2;"),
        ("ParentSchema","schema","field Existing single general int;"),
        ("ParentObject","object","use schema Sample.Warehouse::ParentSchema; data Existing = 3;"),
        ("ForeignSetting","object","use schema Sample.Math::ForeignSchema; data Existing = 4;")
    ]:
        filename="element-"+name+".celem"
        (source/filename).write_text(f"{kind} Sample.Warehouse::{name} {{ {body} }}",encoding="utf-8")
        registrations.append(f'element {name} {kind} "{filename}";')
        if kind=="object":registrations.append(f"always Sample.Warehouse::{name};")
    (source/"ChildObject.celem").write_text("object Sample.Warehouse::ChildObject extends Sample.Warehouse::ParentObject { }",encoding="utf-8")
    registrations.append('element ChildObject object "ChildObject.celem";')
    project.write_text(manifest[:-1]+"\n"+"\n".join(registrations)+"\n}",encoding="utf-8")
    math=source/"math/pack.cpack"
    math.write_text(math.read_text(encoding="utf-8").rstrip()[:-1]+' element ForeignSchema schema "foreign-schema.celem"; }',encoding="utf-8")
    (source/"math/foreign-schema.celem").write_text("schema Sample.Math::ForeignSchema { field Existing single general int; }",encoding="utf-8")
    original=snapshot(source)
    store=root/"schema-store"
    info=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),
        str(store),graph_id,"group","--schema-fields"]))
    approval=info["approval"]
    assert info["schemaFields"] and not store.exists()
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    settings="Sample.Warehouse::Settings"
    aux="Sample.Warehouse::Aux"
    flag="Sample.Warehouse::Flag"
    def slot(page,owner,schema):
        return field(page,owner,"schema:add:Sample.Warehouse::"+schema)
    def open_object(page,id):
        page.locator("#objects").select_option(id)
        page.locator("#open").click()
        page.locator(f'.window[data-id="{id}"]').wait_for()
    def draft(row,name,type,value):
        row.locator('[data-part="name"]').fill(name)
        row.locator('[data-part="type"]').select_option(type)
        row.locator('[data-part="value"]').fill(value)
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def expect_added(page,owner,schema,name,type,value):
        confirmed(page,owner,"schema:add:Sample.Warehouse::"+schema,
            "확정값 "+json.dumps({"name":name,"type":type,"value":value},ensure_ascii=False,separators=(",",":")))
    try:
        with server(source,store,schema_fields=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            b,q=connect(browser,url,tokens["writerB"])
            c,r=connect(browser,url,tokens["reader"])
            try:
                for page in (p,q,r):
                    for id in (aux,flag):open_object(page,id)
                for name in ("SharedA","SharedB","ParentObject","ChildObject","ForeignSetting"):
                    id="Sample.Warehouse::"+name
                    open_object(p,id)
                    assert p.locator(f'.window[data-id="{id}"] .field[data-field^="schema:add:"]').count()==0
                rowp,rowq=slot(p,settings,"SettingsSchema"),slot(q,settings,"SettingsSchema")
                assert slot(r,settings,"SettingsSchema").locator('[data-part="name"]').is_disabled()
                source_reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                before=snapshot(store)
                draft(rowp,"Count","int","99");save(rowp)
                rowp.locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                assert snapshot(store)==before
                rowp.get_by_role("button",name="초안 취소").click()
                posted=[]
                p.on("request",lambda request:posted.append((request.url.rsplit("/",1)[-1],request.post_data_json))
                    if request.method=="POST" else None)
                draft(rowp,"Bonus","int","42")
                draft(rowq,"Other","int","99")
                assert not posted
                save(rowp)
                rowq.get_by_role("button",name="반박").click()
                rowp.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before
                assert posted and all(route=="propose" and set(body)=={"id","field","version"} for route,body in posted)
                assert posted[0][1]["id"]==settings and posted[0][1]["field"]=="schema:add:Sample.Warehouse::SettingsSchema"
                save(rowp)
                rowq.get_by_role("button",name="승인").click()
                expect_added(r,settings,"SettingsSchema","Bonus","int",42)
                assert rowq.locator('[data-part="name"]').input_value()=="Other" and rowq.locator('[data-part="name"]').is_disabled()
                rowq.get_by_role("button",name="초안 취소").click()
                # The fixed target is one atomic declaration+value addition.
                # Existing scalar edits and additions to other schemas are disjoint.
                field(q,settings,"Count").locator("input").fill("17")
                draft(slot(p,aux,"AuxSchema"),"Memo","string","한글")
                save(slot(p,aux,"AuxSchema"))
                save(field(q,settings,"Count"))
                expect_added(r,aux,"AuxSchema","Memo","string","한글")
                confirmed(r,settings,"Count","확정값 17")
                draft(slot(p,flag,"FlagSchema"),"Enabled","bool","false")
                save(slot(p,flag,"FlagSchema"))
                expect_added(r,flag,"FlagSchema","Enabled","bool",False)
                for version,code in ((1,"stale_revision"),(2,"schema_slot_used")):
                    result=p.evaluate("""async ([token,id,version]) => {const response=await fetch('/api/propose',{
                        method:'POST',headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                        body:JSON.stringify({id,field:'schema:add:Sample.Warehouse::SettingsSchema',version})});
                        return [response.status,(await response.json()).code]}""",[tokens["writerA"],settings,version])
                    assert result==[409,code]
                assert snapshot(source)==original
                if not windows:
                    assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==source_reads
            finally:a.close();b.close();c.close()
        offline=root/"schema-offline"
        source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            try:
                for id in(aux,flag):open_object(p,id)
                expect_added(p,settings,"SettingsSchema","Bonus","int",42)
                expect_added(p,aux,"AuxSchema","Memo","string","한글")
                expect_added(p,flag,"FlagSchema","Enabled","bool",False)
                confirmed(p,settings,"Count","확정값 17")
                assert slot(p,settings,"SettingsSchema").locator('[data-part="name"]').is_disabled()
            finally:a.close()
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"4",approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            for owner,schema,name,type,value in ((settings,"SettingsSchema","Bonus","int",42),
                (aux,"AuxSchema","Memo","string","한글"),(flag,"FlagSchema","Enabled","bool",False)):
                assert elements["Sample.Warehouse::"+schema]["schemaFields"][name]["type"]==type
                assert elements[owner]["typedData"][name]["scalar"]==value
            assert elements[settings]["typedData"]["Count"]["scalar"]==17
            assert snapshot(offline)==original and snapshot(store)==before
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes()
        pos=len(b"CFCT-DELTA-1\n")+32
        commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos)
            assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]))
            pos+=8+size+32
        assert len(commits)==4 and all(len(commit["Changes"])==1 for commit in commits)
        assert sum(change["Target"]["FieldId"].startswith("schema:add:") for commit in commits for change in commit["Changes"])==3
        print("PASS schema and initial value atomic addition, int/string/bool, overlap/stale, shared/inherited/foreign scope, restart and actual Build catalog")
    finally:browser.close()



def dynamic_schema_acceptance(root, pw):
    global approval
    source=root/"dynamic-source"
    shutil.copytree(root/"offline-source",source)
    store=root/"dynamic-store"
    original=snapshot(source)
    info=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(source/project_name),str(store),graph_id,"group","--schema-fields","--dynamic-fields"]))
    approval=info["approval"]
    assert info["dynamicFields"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def form(page):return field(page,object_id,"schema:add:Sample.Warehouse::SettingsSchema")
    def draft(row,name,kind,value):
        row.locator('[data-part="name"]').fill(name)
        row.locator('[data-part="type"]').select_option(kind)
        row.locator('[data-part="value"]').fill(value)
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,name,value):
        confirmed(page,object_id,name,"확정값 "+json.dumps(value,ensure_ascii=False,separators=(",",":")))
    try:
        with server(source,store,schema_fields=True,dynamic_fields=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            b,q=connect(browser,url,tokens["writerB"])
            c,r=connect(browser,url,tokens["reader"])
            try:
                before=snapshot(store)
                posted=[];notices=[]
                def receive(response):
                    if "/api/events?" in response.url and response.ok:
                        try: notices.extend(response.json()["events"])
                        except Exception as error:
                            if "has been closed" not in str(error): raise
                for page in (p,q,r):page.on("response",receive)
                for page in (p,q):
                    page.on("request",lambda request:posted.append((request.url.rsplit("/",1)[-1],request.post_data_json))
                        if request.method=="POST" else None)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                draft(form(p),"Bonus","int","42")
                draft(form(q),"Memo","string","한글")
                assert not posted
                save(form(p));save(form(q))
                confirm(r,"Bonus",42);confirm(r,"Memo","한글")
                confirm(p,"Bonus",42);confirm(q,"Memo","한글")
                assert all(set(body)=={"id","field","version"} for route,body in posted if route=="propose")
                assert {body["field"] for route,body in posted if route=="propose"}=={"Bonus","Memo"}
                assert form(p).locator('[data-part="name"]').input_value()==""
                assert form(q).locator('[data-part="name"]').input_value()==""
                bonus=field(p,object_id,"Bonus")
                peer_bonus=field(q,object_id,"Bonus")
                bonus.locator("input").fill("43")
                peer_bonus.locator("input").fill("99")
                before=snapshot(store)
                save(bonus)
                peer_bonus.get_by_role("button",name="반박").click()
                bonus.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before
                save(bonus)
                peer_bonus.get_by_role("button",name="승인").click()
                confirm(q,"Bonus",43)
                assert peer_bonus.locator("input").input_value()=="99"
                save(peer_bonus)
                peer_bonus.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                peer_bonus.get_by_role("button",name="초안 취소").click()
                draft(form(p),"Enabled","bool","true")
                draft(form(q),"Enabled","bool","false")
                before=snapshot(store);posted.clear()
                save(form(p))
                form(q).get_by_role("button",name="반박").click()
                form(p).locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before
                assert not any(route=="submit" for route,body in posted)
                assert form(q).locator('[data-part="value"]').input_value()=="false"
                save(form(p))
                form(q).get_by_role("button",name="승인").click()
                confirm(r,"Enabled",True);confirm(q,"Enabled",True)
                assert form(q).locator('[data-part="value"]').input_value()=="false"
                save(form(q))
                form(q).locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                form(q).get_by_role("button",name="초안 취소").click()
                enabled=field(q,object_id,"Enabled")
                enabled.locator("select").select_option("false");save(enabled)
                confirm(p,"Enabled",False)
                assert notices and all(set(event)=={"kind","proposal","id","field","version","participant","vote"}
                    for event in notices if event["kind"]!="committed")
                assert any(event["kind"]=="proposal" and event["field"]=="Enabled" for event in notices)
                assert field(r,object_id,"Bonus").locator("input").is_disabled()
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"dynamic-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            try:
                confirm(p,"Bonus",43);confirm(p,"Memo","한글");confirm(p,"Enabled",False)
                bonus=field(p,object_id,"Bonus");bonus.locator("input").fill("44");save(bonus)
                confirm(p,"Bonus",44)
            finally:a.close()
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"6",approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            for name,kind,value in (("Bonus","int",44),("Memo","string","한글"),("Enabled","bool",False)):
                assert elements["Sample.Warehouse::SettingsSchema"]["schemaFields"][name]["type"]==kind
                assert elements[object_id]["typedData"][name]["scalar"]==value
            assert snapshot(offline)==original and snapshot(store)==before
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;changes=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commit=json.loads(data[pos+8:pos+8+size]);assert len(commit["Changes"])==1
            changes.extend(commit["Changes"]);pos+=8+size+32
        assert len(changes)==6
        assert [(change["BaseVersion"],change["Value"]["value"]) for change in changes if change["Target"]["FieldId"]=="Bonus"]==[(0,42),(1,43),(2,44)]
        print("PASS dynamic fields: concurrent distinct additions, same-name rebuttal/approval, editable values, stale/restart, actual Build catalog")
    finally:browser.close()


def object_creation_acceptance(root,pw):
    global approval
    source=root/"creation-source"
    project_dir=source/"nested"/"project"
    shutil.copytree(root/"offline-source",project_dir)
    schema=project_dir/"settings-schema.celem"
    schema_text=schema.read_text(encoding="utf-8")
    if "field Label " not in schema_text:
        schema_text=schema_text.replace("int;","int; field Label single general string;")
    schema.write_text(schema_text.rstrip()[:-1]+" field Enabled single general bool; }",encoding="utf-8")
    main=project_dir/"main.csbody"
    main.write_text(main.read_text(encoding="utf-8").replace("return 0;",
        'foreach (var element in catalog.RootElement.GetProperty("elements").EnumerateArray()) '
        'if (element.GetProperty("id").GetString() == "Sample.Warehouse::Created") '
        'Console.WriteLine("created=" + element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32()); return 0;'),encoding="utf-8")
    project=project_dir/project_name
    text=project.read_text(encoding="utf-8").rstrip()
    project.write_text(text[:-1]+' element Reserved schema "overlay-object-Collision.celem"; }',encoding="utf-8")
    (project_dir/"overlay-object-Collision.celem").write_text(
        "schema Sample.Warehouse::Reserved { field Dummy single general int; }",encoding="utf-8")
    original=snapshot(source)
    store=root/"creation-store"
    schema_id="Sample.Warehouse::SettingsSchema"
    args=[dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),
        str(store),graph_id,"group"]
    rejected=subprocess.run([*args,"--schema-fields","--object-create="+schema_id],capture_output=True,timeout=30)
    assert rejected.returncode!=0 and b"separate approval scopes" in rejected.stderr and not store.exists()
    approval=json.loads(subprocess.check_output([*args,"--object-create="+schema_id]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def id(name):return "Sample.Warehouse::"+name
    def form(page):return field(page,object_id,"object:new")
    def draft(page,name,count,label,enabled):
        row=form(page);row.locator('[data-part="name"]').fill(name)
        row.locator('[data-initial-field="Count"]').fill(str(count))
        row.locator('[data-initial-field="Label"]').fill(label)
        row.locator('[data-initial-field="Enabled"]').select_option(str(enabled).lower())
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def listed(page,name):page.locator("#objects option").get_by_text(id(name),exact=True).wait_for(state="attached")
    def open_new(page,name):
        listed(page,name);page.locator("#objects").select_option(id(name));page.locator("#open").click()
        page.locator(f'.window[data-id="{id(name)}"]').wait_for()
    def confirm(page,name,field_name,value):
        confirmed(page,id(name),field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    try:
        with server(source,store,object_schema=schema_id,project=project) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            l=browser.new_context();limited=l.new_page();limited.goto(url)
            limited.locator("#token").fill(tokens["limited"]);limited.locator("#connect").click();limited.locator("#workspace").wait_for()
            try:
                r.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                r.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                posts=[];notices=[]
                def receive(response):
                    if "/api/events?" in response.url and response.ok:
                        try:notices.extend(response.json()["events"])
                        except Exception as error:
                            if "has been closed" not in str(error):raise
                for page in(p,q,r):
                    page.on("response",receive)
                    page.on("request",lambda request:posts.append((request.url.rsplit("/",1)[-1],request.post_data_json)) if request.method=="POST" else None)
                source_reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                draft(p,"Created",3,"한글",True);draft(q,"Second",8,"other",False)
                assert not posts
                save(form(p));save(form(q))
                for page in (p,q,r):
                    for name in ("Created","Second"):listed(page,name)
                assert form(p).locator('[data-part="name"]').input_value()=="" and form(q).locator('[data-part="name"]').input_value()==""
                assert {body["field"] for route,body in posts if route=="propose"}=={"object:create:Created","object:create:Second"}
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert limited.locator("#objects option").get_by_text(id("Created"),exact=True).count()==0
                denied=limited.evaluate("""async ([token,id])=>{const r=await fetch('/api/open',{method:'POST',headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify({id})});return r.status}""",[tokens["limited"],id("Created")])
                assert denied==403
                draft(p,"Third",10,"left",True);draft(q,"Third",20,"right",False)
                before=snapshot(store);posts.clear();save(form(p))
                form(q).get_by_role("button",name="반박").click()
                form(p).locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert form(q).locator('[data-initial-field="Count"]').input_value()=="20"
                save(form(p));form(q).get_by_role("button",name="승인").click()
                listed(r,"Third");listed(q,"Third")
                assert form(q).locator('[data-initial-field="Count"]').input_value()=="20"
                save(form(q));form(q).locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                form(q).get_by_role("button",name="초안 취소").click()
                assert notices and all(set(event)=={"kind","proposal","id","field","version","participant","vote"}
                    for event in notices if event["kind"] in ("proposal","ready","cancelled"))
                assert all(set(event)=={"kind","id"} for event in notices if event["kind"]=="object-created")
                # Exact duplicate submission is idempotent, with changed value rejected.
                original_submit=next(body for route,body in posts if route=="submit")
                before=snapshot(store)
                def replay(body):
                    return p.evaluate("""async ([token,body])=>{const r=await fetch('/api/submit',{method:'POST',
                        headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                        body:JSON.stringify(body)});return r.status}""",[tokens["writerA"],body])
                assert replay(original_submit)==200
                assert replay({**original_submit,"value":{**original_submit["value"],"Count":999}})==409
                assert snapshot(store)==before
                # Invalid initial type never produces a partial registered object.
                draft(p,"Invalid",2,"bad",False)
                def invalid_type(route):
                    body=route.request.post_data_json;body["value"]["Count"]="not an integer"
                    route.continue_(post_data=json.dumps(body))
                p.route("**/api/submit",invalid_type)
                save(form(p));form(p).locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                p.unroute("**/api/submit",invalid_type)
                assert snapshot(store)==before and p.locator("#objects option").get_by_text(id("Invalid"),exact=True).count()==0
                assert form(p).locator('[data-initial-field="Count"]').input_value()=="2"
                form(p).get_by_role("button",name="초안 취소").click()
                # The new targets are real, independently editable fields.
                for page in (p,q,r):open_new(page,"Created");confirm(page,"Created","Count",3)
                confirm(r,"Created","Label","한글");confirm(r,"Created","Enabled",True)
                assert field(r,id("Created"),"Count").locator("input").is_disabled()
                row=field(p,id("Created"),"Count");row.locator("input").fill("9");save(row)
                confirm(q,"Created","Count",9);confirm(r,"Created","Count",9)
                before=snapshot(store)
                for name in ("Settings","Collision"):
                    draft(p,name,99,"duplicate",False);save(form(p))
                    form(p).locator(".state").get_by_text("거부 403",exact=False).wait_for()
                    form(p).get_by_role("button",name="초안 취소").click()
                assert snapshot(store)==before and snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==source_reads
            finally:a.close();b.close();c.close();l.close()
        offline=root/"creation-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            try:
                for name,count in (("Created",9),("Second",8),("Third",10)):
                    open_new(p,name);confirm(p,name,"Count",count)
                row=field(p,id("Created"),"Count");row.locator("input").fill("11");save(row);confirm(p,"Created","Count",11)
            finally:a.close()
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"5",approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            for name,count,label,enabled in (("Created",11,"한글",True),("Second",8,"other",False),("Third",10,"left",True)):
                fields=elements[id(name)]["typedData"]
                assert fields["Count"]["scalar"]==count and fields["Label"]["scalar"]==label and fields["Enabled"]["scalar"]==enabled
            assert "created=11" in receipt["stdout"]
            assert snapshot(offline)==original and snapshot(store)==before
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        assert len(commits)==5
        for commit in commits[:3]:
            assert len(commit["Changes"])==4 and all(change["BaseVersion"]==0 for change in commit["Changes"])
            assert commit["Changes"][0]["Target"]["FieldId"].startswith("object:create:")
        assert all(len(commit["Changes"])==1 for commit in commits[3:])
        print("PASS object creation: concurrent independent IDs, target-only same-ID rebuttal/consent, typed atomic fields, permissions, restart and actual Build/Run")
    finally:browser.close()


def schema_object_creation_acceptance(root,pw):
    global approval
    source=root/"pair-source"
    shutil.copytree(root/"offline-source",source)
    project=source/project_name
    manifest=project.read_text(encoding="utf-8").rstrip()
    project.write_text(manifest[:-1]+' element Aanchor object "aanchor.celem"; }',encoding="utf-8")
    (source/"aanchor.celem").write_text("object Sample.Warehouse::Aanchor { }",encoding="utf-8")
    main=source/"main.csbody"
    main.write_text(main.read_text(encoding="utf-8").replace("return 0;",
        'foreach (var element in catalog.RootElement.GetProperty("elements").EnumerateArray()) '
        'if (element.GetProperty("id").GetString() == "Sample.Warehouse::Newobject") '
        'Console.WriteLine("newobject=" + element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32()); return 0;'),encoding="utf-8")
    original=snapshot(source)
    store=root/"pair-store"
    args=[dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),graph_id,"group"]
    refused=subprocess.run([*args,"--schema-object-create=Sample.Math::Double"],capture_output=True,timeout=30)
    assert refused.returncode!=0 and not store.exists()
    approval=json.loads(subprocess.check_output([*args,"--schema-object-create="+object_id]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def id(name):return "Sample.Warehouse::"+name
    def form(page):return field(page,object_id,"object:new")
    def draft(page,schema,name,fields):
        row=form(page);row.locator('[data-part="schema-name"]').fill(schema);row.locator('[data-part="name"]').fill(name)
        for index,(field_name,kind,value) in enumerate(fields):
            row.locator(f'[data-field-name="{index}"]').fill(field_name)
            row.locator(f'[data-field-type="{index}"]').select_option(kind)
            row.locator(f'[data-field-value="{index}"]').fill(str(value).lower() if isinstance(value,bool) else str(value))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def listed(page,name):page.locator("#objects option").get_by_text(id(name),exact=True).wait_for(state="attached")
    def open_new(page,name,schema):
        listed(page,name);page.locator("#objects").select_option(id(name));page.locator("#open").click()
        page.locator(f'.window[data-id="{id(name)}"] .schema-id').get_by_text(id(schema),exact=True).wait_for()
    def confirm(page,name,field_name,value):
        confirmed(page,id(name),field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    first=[("Count","int",4),("Label","string","한글"),("Enabled","bool",True)]
    second=[("Other","bool",False)]
    try:
        with server(source,store,pair_anchor=object_id) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            l=browser.new_context();limited=l.new_page();limited.goto(url)
            limited.locator("#token").fill(tokens["limited"]);limited.locator("#connect").click()
            limited.locator("#workspace").wait_for()
            assert limited.locator("#objects option").get_by_text(object_id,exact=True).count()==1
            limited.locator("#objects").select_option(object_id);limited.locator("#open").click();form(limited).wait_for()
            try:
                posts=[];notices=[];limited_notices=[]
                def receive_limited(response):
                    if "/api/events?" in response.url and response.ok:
                        try:limited_notices.extend(response.json()["events"])
                        except Exception as error:
                            if "has been closed" not in str(error):raise
                limited.on("response",receive_limited)
                def receive(response):
                    if "/api/events?" in response.url and response.ok:
                        try:notices.extend(response.json()["events"])
                        except Exception as error:
                            if "has been closed" not in str(error):raise
                for page in(p,q,r):
                    page.on("response",receive)
                    page.on("request",lambda request:posts.append((request.url.rsplit("/",1)[-1],request.post_data_json)) if request.method=="POST" else None)
                source_reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                draft(p,"Newschema","Newobject",first);draft(q,"Otherschema","Otherobject",second)
                assert not posts
                save(form(p));save(form(q))
                for page in(p,q,r):
                    for name in ("Newobject","Otherobject"):listed(page,name)
                for page in(p,q):page.wait_for_function("""()=>document.querySelector('.field[data-field="object:new"] [data-part="name"]').value===''""")
                assert {body["field"] for route,body in posts if route=="propose"}=={"pair:create:Newschema:Newobject","pair:create:Otherschema:Otherobject"}
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                # Different pair keys still overlap when either declaration ID coincides.
                draft(p,"Sharedname","Thirdobject",first);draft(q,"Sharedname","Fourthobject",second)
                before=snapshot(store);posts.clear();save(form(p))
                form(q).get_by_role("button",name="반박").wait_for()
                for target in ("pair:create:Sharedname:Fourthobject","pair:create:Another:Sharedname"):
                    status=q.evaluate("""async ([token,id,target])=>{const response=await fetch('/api/propose',{method:'POST',
                        headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                        body:JSON.stringify({id,field:target,version:0})});return response.status}""",[tokens["writerB"],object_id,target])
                    assert status==409
                form(q).get_by_role("button",name="반박").click()
                form(p).locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                save(form(p));form(q).get_by_role("button",name="승인").click()
                listed(r,"Thirdobject");listed(q,"Thirdobject")
                assert form(q).locator('[data-part="name"]').input_value()=="Fourthobject"
                save(form(q));form(q).locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                form(q).get_by_role("button",name="초안 취소").click()
                # Exact retry must never create an extra schema, object or field.
                original_submit=next(body for route,body in posts if route=="submit")
                before=snapshot(store)
                def replay(body):
                    return p.evaluate("""async ([token,body])=>{const response=await fetch('/api/submit',{method:'POST',
                        headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                        body:JSON.stringify(body)});return response.status}""",[tokens["writerA"],body])
                assert replay(original_submit)==200
                rejected={**original_submit,"value":[{**original_submit["value"][0],"value":999},*original_submit["value"][1:]]}
                assert replay(rejected)==409 and snapshot(store)==before
                # Cross-kind reuse of either confirmed name is also stale.
                for schema,name in (("Newobject","Another"),("Another","Newschema")):
                    draft(p,schema,name,second);save(form(p))
                    form(p).locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                    form(p).get_by_role("button",name="초안 취소").click()
                # No malformed or duplicate definitions may create any declaration.
                before=snapshot(store)
                draft(p,"Invalidschema","Invalidobject",first)
                def invalid(route):
                    body=route.request.post_data_json;body["value"][1]["name"]="Count"
                    route.continue_(post_data=json.dumps(body))
                p.route("**/api/submit",invalid);save(form(p))
                form(p).locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                p.unroute("**/api/submit",invalid)
                assert snapshot(store)==before
                form(p).get_by_role("button",name="초안 취소").click()
                # Namespace and registered element names cannot be forged.
                for target in ("pair:create:Sample.Math::Injected:Newname","pair:create:Settings:Newname","pair:create:Injected\n:Newname"):
                    code=p.evaluate("""async ([token,id,target])=>{const response=await fetch('/api/propose',{method:'POST',
                        headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                        body:JSON.stringify({id,field:target,version:0})});return response.status}""",[tokens["writerA"],object_id,target])
                    assert code==403
                assert not limited_notices
                assert limited.locator("#objects option").get_by_text(id("Newobject"),exact=True).count()==0
                assert all(set(event)=={"kind","proposal","id","field","version","participant","vote"}
                    for event in notices if event["kind"] in ("proposal","ready","cancelled"))
                for page in(p,q,r):open_new(page,"Newobject","Newschema");confirm(page,"Newobject","Count",4)
                confirm(r,"Newobject","Label","한글");confirm(r,"Newobject","Enabled",True)
                assert field(r,id("Newobject"),"Count").locator("input").is_disabled()
                open_new(q,"Otherobject","Otherschema");confirm(q,"Otherobject","Other",False)
                row=field(p,id("Newobject"),"Count");row.locator("input").fill("9");save(row)
                confirm(q,"Newobject","Count",9);confirm(r,"Newobject","Count",9)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==source_reads
            finally:a.close();b.close();c.close();l.close()
        offline=root/"pair-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            try:
                open_new(p,"Newobject","Newschema");confirm(p,"Newobject","Count",9)
                open_new(p,"Otherobject","Otherschema");confirm(p,"Otherobject","Other",False)
                open_new(p,"Thirdobject","Sharedname");confirm(p,"Thirdobject","Count",4)
                row=field(p,id("Newobject"),"Count");row.locator("input").fill("11");save(row);confirm(p,"Newobject","Count",11)
            finally:a.close()
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"5",approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            for schema,name,rows in (("Newschema","Newobject",[("Count","int",11),*first[1:]]),
                ("Otherschema","Otherobject",second),("Sharedname","Thirdobject",first)):
                for field_name,kind,value in rows:
                    assert elements[id(schema)]["schemaFields"][field_name]["type"]==kind
                    assert elements[id(name)]["typedData"][field_name]["scalar"]==value
            assert "newobject=11" in receipt["stdout"] and snapshot(offline)==original and snapshot(store)==before
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        assert len(commits)==5
        for commit in commits[:3]:
            changes=commit["Changes"];assert changes[0]["Target"]["FieldId"].startswith("pair:create:")
            assert len(changes)==3+len(changes[0]["Value"]) and all(change["BaseVersion"]==0 for change in changes)
            assert [change["Target"]["FieldId"] for change in changes[1:3]]==["$declaration","$declaration"]
        assert all(len(commit["Changes"])==1 for commit in commits[3:])
        print("PASS atomic new schema+object: independent pairs, overlapping declaration IDs, typed edits, restart and real Build/Run")
    finally:browser.close()


def schema_reuse_acceptance(root,pw):
    global approval
    source=root/"reuse-source"
    shutil.copytree(root/"offline-source",source)
    project=source/project_name
    manifest=project.read_text(encoding="utf-8").rstrip()
    project.write_text(manifest[:-1]+' element Original schema "original-schema.celem"; element Localobject object "localobject.celem"; }',encoding="utf-8")
    (source/"original-schema.celem").write_text("schema Sample.Warehouse::Original { field Existing single general int; }",encoding="utf-8")
    (source/"localobject.celem").write_text("object Sample.Warehouse::Localobject { use schema Sample.Warehouse::Original; data Existing = 7; }",encoding="utf-8")
    main=source/"main.csbody"
    main.write_text(main.read_text(encoding="utf-8").replace("return 0;",
        'foreach (var element in catalog.RootElement.GetProperty("elements").EnumerateArray()) '
        'if (element.GetProperty("id").GetString() == "Sample.Warehouse::Firstobject" || element.GetProperty("id").GetString() == "Sample.Warehouse::Secondobject") '
        'Console.WriteLine(element.GetProperty("id").GetString() + "=" + element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32()); return 0;'),encoding="utf-8")
    original=snapshot(source);store=root/"reuse-store"
    args=[dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),graph_id,"group"]
    approval=json.loads(subprocess.check_output([*args,"--schema-object-create="+object_id]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def id(name):return "Sample.Warehouse::"+name
    def form(page):return field(page,object_id,"object:new")
    def draft(page,mode,schema,name=None):
        row=form(page);row.locator('[data-part="mode"]').select_option(mode)
        row.locator('[data-part="schema-name"]').fill(schema)
        if name is not None:row.locator('[data-part="name"]').fill(name)
        return row
    def definition(row,index,name,kind,value):
        row.locator(f'[data-field-name="{index}"]').fill(name)
        row.locator(f'[data-field-type="{index}"]').select_option(kind)
        row.locator(f'[data-field-value="{index}"]').fill(str(value).lower() if isinstance(value,bool) else str(value))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page):page.wait_for_function("""()=>document.querySelector('.field[data-field="object:new"] [data-part="schema-name"]').value===''""")
    def listed(page,name):page.locator("#objects option").get_by_text(id(name),exact=True).wait_for(state="attached")
    def open_new(page,name):
        listed(page,name);page.locator("#objects").select_option(id(name));page.locator("#open").click()
        page.locator(f'.window[data-id="{id(name)}"]').wait_for()
    def confirm(page,name,field_name,value):
        confirmed(page,id(name),field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    try:
        with server(source,store,pair_anchor=object_id) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda request:posts.append((request.url.rsplit("/",1)[-1],request.post_data_json)) if request.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                source_reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                for target in ("schema:field:Original:Extra","schema:field:Sample.Math::Foreign:Extra"):
                    refused=p.evaluate("""async ([token,id,target])=>{const response=await fetch('/api/propose',{method:'POST',
                        headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                        body:JSON.stringify({id,field:target,version:0})});return response.status}""",[tokens["writerA"],object_id,target])
                    assert refused==403
                posts.clear()
                row=draft(p,"pair","Newschema","Firstobject");definition(row,0,"Count","int",3);definition(row,1,"Name","string","첫번째")
                assert not posts;save(row);listed(r,"Firstobject");ready(p)
                for page in(p,q,r):open_new(page,"Firstobject");confirm(page,"Firstobject","Count",3)
                # This authored fixture reads Count from the linked catalog.
                before=snapshot(store)
                refused=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'schema:remove:Newschema:Count',version:0})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerA"],object_id])
                assert refused==[409,"reference_unverified"] and snapshot(store)==before
                refused=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'object:presence:Newschema:Firstobject',version:0})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerA"],object_id])
                assert refused==[409,"reference_unverified"] and snapshot(store)==before
                # Sole-consumer field addition is atomic, and already-open object updates.
                row=draft(p,"field","Newschema");definition(row,0,"Bonus","bool",True)
                save(row);confirm(q,"Firstobject","Bonus",True);confirm(r,"Firstobject","Bonus",True);ready(p)
                # A stale schema definition cannot authorize a reuse.
                stale=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'reuse:create:Newschema:Staleobject',version:0})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerA"],object_id])
                assert stale==[409,"stale_revision"]
                # A competing schema evolution and reuse of that schema overlap.
                row=draft(p,"reuse","Newschema","Secondobject")
                row.locator('[data-initial-field="Count"]').fill("7");row.locator('[data-initial-field="Name"]').fill("두번째")
                row.locator('[data-initial-field="Bonus"]').select_option("false")
                other=draft(q,"field","Newschema");definition(other,0,"Extra","int",5)
                before=snapshot(store);posts.clear();save(row)
                other.get_by_role("button",name="반박").wait_for()
                conflict=q.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'schema:field:Newschema:Extra',version:1})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerB"],object_id])
                assert conflict==[409,"active_target_conflict"]
                other.get_by_role("button",name="반박").click();row.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                save(row);other.get_by_role("button",name="승인").click();listed(r,"Secondobject");ready(p)
                assert other.locator('[data-field-name="0"]').input_value()=="Extra"
                confirmed_store=snapshot(store)
                save(other);other.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                assert snapshot(store)==confirmed_store and confirmed_store!=before
                other.get_by_role("button",name="초안 취소").click()
                # Additional unrelated creation can proceed independently.
                row=draft(p,"reuse","Newschema","Thirdobject")
                row.locator('[data-initial-field="Count"]').fill("8")
                row.locator('[data-initial-field="Name"]').fill("third")
                unrelated=draft(q,"pair","Otherkind","Otherobject");definition(unrelated,0,"Flag","bool",True)
                save(row);save(unrelated)
                listed(r,"Thirdobject");listed(r,"Otherobject");ready(p);ready(q)
                # Existing consumers have independent values and dirty input.
                for page in(p,q,r):
                    for name,count in (("Secondobject",7),("Thirdobject",8)):
                        open_new(page,name);confirm(page,name,"Count",count);confirm(page,name,"Bonus",False)
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                first=field(p,id("Firstobject"),"Count");first.locator("input").fill("11")
                second=field(q,id("Secondobject"),"Count");second.locator("input").fill("22")
                # A shared schema field is one atomic change covering all three,
                # even when a writer has only a consumer window open.
                row=draft(p,"field","Newschema");definition(row,0,"Extra","int",5)
                before_shared=snapshot(store)
                save(row)
                for page in(p,q,r):
                    for name in ("Firstobject","Secondobject","Thirdobject"):confirm(page,name,"Extra",5)
                ready(p)
                assert first.locator("input").input_value()=="11" and second.locator("input").input_value()=="22"
                assert snapshot(store)!=before_shared
                expected={(object_id,"schema:field:Newschema:Extra"),(id("Newschema"),"Extra"),
                    *((id(name),"Extra") for name in ("Firstobject","Secondobject","Thirdobject"))}
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="schema:field:Newschema:Extra")
                assert {(item["id"],item["field"]) for item in proposal["affected"]}==expected
                batches=[event["fields"] for event in notices if event["kind"]=="fields-created" and
                    any(item["field"]=="Extra" for item in event["fields"])]
                assert batches and all({(item["id"],item["field"],item["value"]) for item in batch}==
                    {(id(name),"Extra",5) for name in ("Firstobject","Secondobject","Thirdobject")} for batch in batches)
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert any(route=="vote" and body.get("field")=="schema:field:Newschema:Extra" and body.get("approve") for route,body in posts)
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert all(set(event)==({"kind","proposal","id","field","version","participant","vote","affected"} if event.get("field","").startswith("schema:field:") else
                    {"kind","proposal","id","field","version","participant","vote"}) for event in notices if event["kind"] in ("proposal","ready","cancelled"))
                # Old schema-view creation must fail without writing.
                stale=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'reuse:create:Newschema:Staleobject',version:3})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerA"],object_id])
                assert stale==[409,"stale_revision"]
                save(first);save(second)
                confirm(r,"Firstobject","Count",11);confirm(r,"Secondobject","Count",22)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==source_reads
            finally:a.close();b.close();c.close()
        offline=root/"reuse-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            try:
                for name,count,bonus in (("Firstobject",11,True),("Secondobject",22,False),("Thirdobject",8,False)):
                    open_new(p,name);confirm(p,name,"Count",count);confirm(p,name,"Bonus",bonus);confirm(p,name,"Extra",5)
                row=field(p,id("Firstobject"),"Bonus");row.locator("select").select_option("false");save(row)
                confirm(p,"Firstobject","Bonus",False)
                row=field(p,id("Secondobject"),"Extra");row.locator("input").fill("12");save(row)
                confirm(p,"Secondobject","Extra",12)
            finally:a.close()
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"10",approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            assert set(elements[id("Newschema")]["schemaFields"])=={"Count","Name","Bonus","Extra"}
            for name,count in (("Firstobject",11),("Secondobject",22),("Thirdobject",8)):
                assert elements[id(name)]["typedData"]["Count"]["scalar"]==count and elements[id(name)]["typedData"]["Bonus"]["scalar"] is False
                assert elements[id(name)]["typedData"]["Extra"]["scalar"]==(12 if name=="Secondobject" else 5)
            assert "Sample.Warehouse::Firstobject=11" in receipt["stdout"] and "Sample.Warehouse::Secondobject=22" in receipt["stdout"]
            assert snapshot(offline)==original and snapshot(store)==before
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        extra=next(commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]=="schema:field:Newschema:Extra")
        assert len(extra["Changes"])==5
        assert {change["Target"]["ObjectId"] for change in extra["Changes"] if change["Target"]["FieldId"]=="Extra"}=={id(name) for name in ("Firstobject","Secondobject","Thirdobject")}
        assert all(change["Value"]==5 and change["BaseVersion"]==0 for change in extra["Changes"] if change["Target"]["FieldId"]=="Extra")
        print("PASS shared schema field transaction, exact consumer targets, consumer-only vote, independent drafts, stale creation, restart and actual Build/Run")
    finally:browser.close()


def imported_shared_schema_acceptance(root,pw):
    global approval
    source=root/"imported-shared-source"
    shutil.copytree(root/"offline-source",source)
    project=source/project_name
    manifest=project.read_text(encoding="utf-8").rstrip()
    project.write_text(manifest[:-1]+'''
        element SharedSchema schema "shared-schema.celem";
        element SharedOne object "shared-one.celem";
        element SharedTwo object "shared-two.celem";
        always Sample.Warehouse::SharedOne; always Sample.Warehouse::SharedTwo;
        element Uncertain schema "uncertain-schema.celem";
        element UncertainOne object "uncertain-one.celem";
        element UncertainTwo object "uncertain-two.celem";
        element UncertainChild object "uncertain-child.celem";
        always Sample.Warehouse::UncertainChild;
    }''',encoding="utf-8")
    def id(name):return "Sample.Warehouse::"+name
    for name in ("Shared","Uncertain"):
        (source/(name.lower()+"-schema.celem")).write_text(f"schema {id(name+'Schema' if name=='Shared' else name)} {{ field Count single general int; field Label single general string; }}",encoding="utf-8")
        for suffix,count in (("One",3),("Two",7)):
            (source/(name.lower()+"-"+suffix.lower()+".celem")).write_text(
                f'object {id(name+suffix)} {{ use schema {id(name+"Schema" if name=="Shared" else name)}; data Count = {count}; data Label = "{suffix}"; }}',encoding="utf-8")
    (source/"uncertain-child.celem").write_text(f"object {id('UncertainChild')} extends {id('UncertainOne')} {{ }}",encoding="utf-8")
    main=source/"main.csbody"
    main.write_text(main.read_text(encoding="utf-8").replace("return 0;",
        'foreach (var element in catalog.RootElement.GetProperty("elements").EnumerateArray()) '
        'if (element.GetProperty("id").GetString() == "Sample.Warehouse::SharedOne" || element.GetProperty("id").GetString() == "Sample.Warehouse::SharedTwo") '
        'Console.WriteLine(element.GetProperty("id").GetString() + "=" + element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32()); return 0;'),encoding="utf-8")
    original=snapshot(source);store=root/"imported-shared-store"
    args=[dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),graph_id,"group","--schema-object-create="+object_id]
    approval=json.loads(subprocess.check_output(args))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def open_shared(page):
        for name in ("SharedOne","SharedTwo"):
            page.locator("#objects").select_option(id(name));page.locator("#open").click()
            page.locator(f'.window[data-id="{id(name)}"]').wait_for()
    def draft(page,name,kind,value):
        row=field(page,object_id,"object:new")
        row.locator('[data-part="mode"]').select_option("field")
        row.locator('[data-part="schema-name"]').fill("SharedSchema")
        row.locator('[data-field-name="0"]').fill(name);row.locator('[data-field-type="0"]').select_option(kind)
        row.locator('[data-field-value="0"]').fill(str(value).lower() if isinstance(value,bool) else str(value))
        return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page):page.wait_for_function("""()=>document.querySelector('.field[data-field="object:new"] [data-part="schema-name"]').value===''""")
    def confirm(page,name,field_name,value):confirmed(page,id(name),field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def propose(page,token,target,version):
        return page.evaluate("""async ([token,id,target,version])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
            body:JSON.stringify({id,field:target,version})});return [response.status,(await response.json().catch(()=>({}))).code??null]}""",
            [token,object_id,target,version])
    try:
        with server(source,store,pair_anchor=object_id) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                for page in(p,q,r):open_shared(page)
                before=snapshot(store)
                for denied in ("schema:field:Uncertain:Extra","schema:remove:SharedSchema:Count","object:presence:SharedSchema:SharedOne","reuse:create:SharedSchema:Newobject"):
                    assert propose(p,tokens["writerA"],denied,0)[0]==403,denied
                assert snapshot(store)==before
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                source_reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                # Two local drafts collide on the same imported schema field;
                # a rebuttal publishes no value and writes no journal frame.
                row=draft(p,"Extra","int",5);other=draft(q,"Extra","int",9)
                assert not any(route in ("propose","submit") for route,body in posts)
                prior=snapshot(store);posts.clear();save(row)
                other.get_by_role("button",name="반박").wait_for()
                other.get_by_role("button",name="반박").click()
                row.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==prior and not any(route=="submit" for route,body in posts)
                assert row.locator('[data-field-value="0"]').input_value()=="5"
                assert other.locator('[data-field-value="0"]').input_value()=="9"
                other.get_by_role("button",name="초안 취소").click()
                row.get_by_role("button",name="초안 취소").click()
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                first=field(p,id("SharedOne"),"Count");first.locator("input").fill("11")
                second=field(q,id("SharedTwo"),"Count");second.locator("input").fill("22")
                posts.clear();notices.clear()
                row=draft(p,"Extra","int",5)
                assert not posts
                save(row)
                for page in(p,q,r):
                    for name in ("SharedOne","SharedTwo"):confirm(page,name,"Extra",5)
                ready(p)
                assert first.locator("input").input_value()=="11" and second.locator("input").input_value()=="22"
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="schema:field:SharedSchema:Extra")
                assert {(item["id"],item["field"]) for item in proposal["affected"]}=={
                    (object_id,"schema:field:SharedSchema:Extra"),(id("SharedSchema"),"Extra"),(id("SharedOne"),"Extra"),(id("SharedTwo"),"Extra")}
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert any(route=="vote" and body.get("field")=="schema:field:SharedSchema:Extra" and body.get("approve") for route,body in posts)
                assert propose(p,tokens["writerA"],"schema:field:SharedSchema:Other",0)==[409,"stale_revision"]
                save(first);save(second)
                confirm(r,"SharedOne","Count",11);confirm(r,"SharedTwo","Count",22)
                new=field(q,id("SharedTwo"),"Extra");new.locator("input").fill("12");save(new);confirm(r,"SharedTwo","Extra",12)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==source_reads
            finally:a.close();b.close();c.close()
        offline=root/"imported-shared-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);open_shared(p)
            try:
                confirm(p,"SharedOne","Count",11);confirm(p,"SharedTwo","Count",22)
                confirm(p,"SharedOne","Extra",5);confirm(p,"SharedTwo","Extra",12)
                row=draft(p,"Flag","bool",True);save(row)
                confirm(p,"SharedOne","Flag",True);confirm(p,"SharedTwo","Flag",True);ready(p)
            finally:a.close()
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"5",approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            assert set(elements[id("SharedSchema")]["schemaFields"])=={"Count","Label","Extra","Flag"}
            for name,count,extra in (("SharedOne",11,5),("SharedTwo",22,12)):
                data=elements[id(name)]["typedData"]
                assert data["Count"]["scalar"]==count and data["Extra"]["scalar"]==extra and data["Flag"]["scalar"] is True
            assert "Sample.Warehouse::SharedOne=11" in receipt["stdout"] and "Sample.Warehouse::SharedTwo=22" in receipt["stdout"]
            assert snapshot(offline)==original and snapshot(store)==before
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        assert len(commits)==5
        extra=commits[0]["Changes"]
        assert len(extra)==4
        assert {change["Target"]["ObjectId"] for change in extra if change["Target"]["FieldId"]=="Extra"}=={id("SharedOne"),id("SharedTwo")}
        assert all(change["Value"]==5 and change["BaseVersion"]==0 for change in extra if change["Target"]["FieldId"]=="Extra")
        print("PASS imported shared schema exact consumer transaction, inherited refusal, target-only vote, independent edits, restart and actual Build/Run")
    finally:browser.close()


def schema_removal_acceptance(root,pw):
    global approval
    source=root/"removal-source"
    shutil.copytree(root/"offline-source",source)
    project=source/project_name
    tool="compiler" if (source/"compiler/pack.cpack").exists() else "target"
    # Closed proof: no external pack, Blueprint, authored editing, or
    # dynamic catalog consumers. The real entry is a literal-return body.
    project.write_text(f"""project Sample.Warehouse version "1" {{
      standalone true; entry Sample.Warehouse::Main;
      registry Confectory.Build.DotNet "{tool}/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
      target portable Confectory.Build.DotNet::Portable;
      element SettingsSchema schema "settings-schema.celem"; element Settings object "settings.celem";
      always Sample.Warehouse::Settings;
      element Main function "main.celem"; element MainBody implementation "main-body.celem";
    }}""",encoding="utf-8")
    (source/"main-body.celem").write_text('implementation Sample.Warehouse::MainBody for Sample.Warehouse::Main () -> int { body common "main.csbody"; }',encoding="utf-8")
    (source/"main.csbody").write_text("return 0;",encoding="utf-8")
    original=snapshot(source);store=root/"removal-store"
    args=[dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--schema-object-create="+object_id]
    approval=json.loads(subprocess.check_output(args))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def id(name):return "Sample.Warehouse::"+name
    def form(page):return field(page,object_id,"object:new")
    def open_id(page,object_id):
        page.locator("#objects option").get_by_text(object_id,exact=True).wait_for(state="attached")
        page.locator("#objects").select_option(object_id);page.locator("#open").click()
        page.locator(f'.window[data-id="{object_id}"]').wait_for()
    def enter(url,token):
        ctx=browser.new_context();page=ctx.new_page();page.goto(url);page.locator("#token").fill(token)
        page.locator("#connect").click();page.locator("#scope").get_by_text("브라우저 전용 오버레이",exact=False).wait_for()
        open_id(page,object_id);return ctx,page
    def draft(page,mode,name=None):
        row=form(page);row.locator('[data-part="mode"]').select_option(mode)
        row.locator('[data-part="schema-name"]').fill("Newschema")
        if name is not None:row.locator('[data-part="name"]').fill(name)
        return row
    def define(row,index,name,kind,value):
        row.locator(f'[data-field-name="{index}"]').fill(name)
        row.locator(f'[data-field-type="{index}"]').select_option(kind)
        row.locator(f'[data-field-value="{index}"]').fill(str(value))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page):page.wait_for_function("""()=>document.querySelector('.field[data-field="object:new"] [data-part="schema-name"]').value===''""")
    def confirm(page,name,field_name,value):confirmed(page,id(name),field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def build_state(revision,removed):
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["executed"]
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            assert set(elements[id("Newschema")]["schemaFields"])==({"Label","Transient"} if removed else {"Count","Label","Transient"})
            for name,count,label in (("Firstobject",11,"one"),("Secondobject",22,"independent")):
                data=elements[id(name)]["typedData"]
                assert data["Label"]["scalar"]==label and data["Transient"]["scalar"]==(3 if name=="Firstobject" else 4)
                if removed:assert "Count" not in data
                else:assert data["Count"]["scalar"]==count
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
    try:
        with server(source,store,selection=[],pair_anchor=object_id) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda request:posts.append((request.url.rsplit("/",1)[-1],request.post_data_json)) if request.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                row=draft(p,"pair","Firstobject");define(row,0,"Count","int",1);define(row,1,"Label","string","one");define(row,2,"Transient","int",3)
                assert not posts;save(row);ready(p)
                row=draft(p,"reuse","Secondobject")
                row.locator('[data-initial-field="Count"]').fill("2");row.locator('[data-initial-field="Label"]').fill("two");row.locator('[data-initial-field="Transient"]').fill("4")
                save(row);ready(p)
                for page in(p,q,r):
                    for name in ("Firstobject","Secondobject"):open_id(page,id(name))
                row=field(p,id("Firstobject"),"Count");row.locator("input").fill("11");save(row);confirm(r,"Firstobject","Count",11)
                row=field(q,id("Secondobject"),"Count");row.locator("input").fill("22");save(row);confirm(r,"Secondobject","Count",22)
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                dirty=field(q,id("Secondobject"),"Count");dirty.locator("input").fill("99")
                independent=field(q,id("Secondobject"),"Label");independent.locator("input").fill("independent")
                row=draft(p,"remove");row.locator('[data-field-name="0"]').fill("Count")
                before=snapshot(store);posts.clear();save(row)
                dirty.get_by_role("button",name="반박").click()
                row.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert dirty.locator("input").input_value()=="99"
                save(row);dirty.get_by_role("button",name="승인").click()
                field(r,id("Firstobject"),"Count").wait_for(state="detached")
                field(r,id("Secondobject"),"Count").wait_for(state="detached")
                dirty.locator(".confirmed").get_by_text("필드 제거됨",exact=True).wait_for()
                assert dirty.locator("input").input_value()=="99" and dirty.locator("input").is_disabled()
                assert independent.locator("input").input_value()=="independent"
                ready(p)
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="schema:remove:Newschema:Count")
                expected={(object_id,"schema:remove:Newschema:Count"),(id("Newschema"),"Count"),(id("Firstobject"),"Count"),(id("Secondobject"),"Count")}
                assert {(item["id"],item["field"]) for item in proposal["affected"]}==expected
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                # A removed field cannot be changed using an old target version.
                stale=q.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'Count',version:2})});return response.status}""",[tokens["writerB"],id("Secondobject")])
                assert stale==403
                before=snapshot(store)
                # New consumers would make exact restoration ambiguous.
                refused=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'reuse:create:Newschema:Thirdobject',version:2})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerA"],object_id])
                assert refused==[409,"pending_field_undo"] and snapshot(store)==before
                stale=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'schema:remove:Newschema:Transient',version:1})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerA"],object_id])
                assert stale==[409,"stale_revision"] and snapshot(store)==before
                save(independent);confirm(r,"Secondobject","Label","independent")
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"removal-offline";source.rename(offline)
        build_state(6,True)
        with server(source,store,resume=True,selection=[]) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"])
            try:
                for name in ("Firstobject","Secondobject"):
                    open_id(p,id(name));assert field(p,id(name),"Count").count()==0
                row=draft(p,"restore");row.locator('[data-field-name="0"]').fill("Count")
                save(row);confirm(p,"Firstobject","Count",11);confirm(p,"Secondobject","Count",22);ready(p)
                confirm(p,"Secondobject","Label","independent")
                # Undo restores last confirmed values; old version cannot save.
                stale=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'Count',version:2})});return response.status}""",[tokens["writerA"],id("Secondobject")])
                assert stale==409
                # A still-open client parks its own local input while a second
                # field is removed and restored, without turning it into saved data.
                for name in ("Firstobject","Secondobject"):open_id(q,id(name))
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                dirty=field(q,id("Secondobject"),"Transient");dirty.locator("input").fill("99")
                row=draft(p,"remove");row.locator('[data-field-name="0"]').fill("Transient");save(row)
                dirty.get_by_role("button",name="승인").click()
                dirty.locator(".confirmed").get_by_text("필드 제거됨",exact=True).wait_for();ready(p)
                row=draft(p,"restore");row.locator('[data-field-name="0"]').fill("Transient");save(row)
                dirty.get_by_role("button",name="승인").click();confirm(q,"Secondobject","Transient",4);ready(p)
                assert dirty.locator("input").input_value()=="99" and not dirty.locator("input").is_disabled()
                save(dirty);dirty.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                assert dirty.locator("input").input_value()=="99"
                dirty.get_by_role("button",name="초안 취소").click()
                assert dirty.locator("input").input_value()=="4"
            finally:a.close();b.close()
        build_state(9,False)
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        deletion=next(commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]=="schema:remove:Newschema:Count")
        undo=next(commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]=="schema:restore:Newschema:Count")
        assert len(deletion["Changes"])==5 and len(undo["Changes"])==4
        assert {change["Target"]["ObjectId"]:change["Value"] for change in deletion["Changes"] if change["Target"]["FieldId"]=="Count"}=={id("Firstobject"):None,id("Secondobject"):None}
        assert {change["Target"]["ObjectId"]:change["Value"] for change in undo["Changes"] if change["Target"]["FieldId"]=="Count"}=={id("Firstobject"):11,id("Secondobject"):22}
        print("PASS closed-reference field removal, atomic archive/Undo, consumer-only draft rebuttal/consent, stale/restart and actual Build/Run")
    finally:browser.close()


def object_removal_acceptance(root,pw):
    global approval
    source=root/"object-removal-source";shutil.copytree(root/"offline-source",source)
    project=source/project_name
    tool="compiler" if (source/"compiler/pack.cpack").exists() else "target"
    project.write_text(f"""project Sample.Warehouse version "1" {{
      standalone true; entry Sample.Warehouse::Main;
      registry Confectory.Build.DotNet "{tool}/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
      target portable Confectory.Build.DotNet::Portable;
      element SettingsSchema schema "settings-schema.celem"; element Settings object "settings.celem";
      always Sample.Warehouse::Settings;
      element Main function "main.celem"; element MainBody implementation "main-body.celem";
    }}""",encoding="utf-8")
    (source/"main-body.celem").write_text('implementation Sample.Warehouse::MainBody for Sample.Warehouse::Main () -> int { body common "main.csbody"; }',encoding="utf-8")
    (source/"main.csbody").write_text("return 0;",encoding="utf-8")
    original=snapshot(source);store=root/"object-removal-store"
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(project),str(store),"--schema-object-create="+object_id]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def id(name):return "Sample.Warehouse::"+name
    def form(page):return field(page,object_id,"object:new")
    def listed(page,name):return page.locator("#objects option").get_by_text(id(name),exact=True)
    def open_id(page,object_id):
        page.locator("#objects option").get_by_text(object_id,exact=True).wait_for(state="attached")
        page.locator("#objects").select_option(object_id);page.locator("#open").click()
        page.locator(f'.window[data-id="{object_id}"]').wait_for()
    def enter(url,token):
        ctx=browser.new_context();page=ctx.new_page();page.goto(url);page.locator("#token").fill(token)
        page.locator("#connect").click();page.locator("#scope").get_by_text("브라우저 전용 오버레이",exact=False).wait_for()
        open_id(page,object_id);return ctx,page
    def draft(page,mode,name):
        row=form(page);row.locator('[data-part="mode"]').select_option(mode)
        row.locator('[data-part="schema-name"]').fill("Newschema")
        if name is not None:row.locator('[data-part="name"]').fill(name)
        return row
    def define(row,index,name,kind,value):
        row.locator(f'[data-field-name="{index}"]').fill(name);row.locator(f'[data-field-type="{index}"]').select_option(kind)
        row.locator(f'[data-field-value="{index}"]').fill(str(value))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page):page.wait_for_function("""()=>document.querySelector('.field[data-field="object:new"] [data-part="schema-name"]').value===''""")
    def confirm(page,name,field_name,value):confirmed(page,id(name),field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def build_state(revision,deleted):
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["executed"]
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            assert set(elements[id("Newschema")]["schemaFields"])==({"Count","Label"} if deleted else {"Count","Label","Bonus"})
            assert elements[id("Secondobject")]["typedData"]["Count"]["scalar"]==22
            assert elements[id("Secondobject")]["typedData"]["Label"]["scalar"]=="independent"
            assert elements[id("Thirdobject")]["typedData"]["Count"]["scalar"]==3
            if deleted:assert id("Firstobject") not in elements
            else:
                assert elements[id("Firstobject")]["typedData"]["Count"]["scalar"]==33
                assert elements[id("Firstobject")]["typedData"]["Label"]["scalar"]=="one"
                assert all(elements[id(name)]["typedData"]["Bonus"]["scalar"]==5 for name in ("Firstobject","Secondobject","Thirdobject"))
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
    try:
        with server(source,store,selection=[],pair_anchor=object_id) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda request:posts.append((request.url.rsplit("/",1)[-1],request.post_data_json)) if request.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                row=draft(p,"pair","Firstobject");define(row,0,"Count","int",1);define(row,1,"Label","string","one")
                assert not posts;save(row);ready(p)
                original_create=next(body for route,body in posts if route=="submit")
                row=draft(p,"reuse","Secondobject");row.locator('[data-initial-field="Count"]').fill("2")
                row.locator('[data-initial-field="Label"]').fill("two");save(row);ready(p)
                for page in(p,q,r):
                    for name in ("Firstobject","Secondobject"):open_id(page,id(name))
                row=field(p,id("Firstobject"),"Count");row.locator("input").fill("11");save(row);confirm(r,"Firstobject","Count",11)
                row=field(q,id("Secondobject"),"Count");row.locator("input").fill("22");save(row);confirm(r,"Secondobject","Count",22)
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                dirty=field(q,id("Firstobject"),"Count");dirty.locator("input").fill("99")
                independent=field(q,id("Secondobject"),"Label");independent.locator("input").fill("independent")
                row=draft(p,"delete-object","Firstobject")
                before=snapshot(store);posts.clear();save(row)
                dirty.get_by_role("button",name="반박").click();row.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert dirty.locator("input").input_value()=="99"
                save(row);dirty.get_by_role("button",name="승인").click()
                listed(r,"Firstobject").wait_for(state="detached");dirty.locator(".confirmed").get_by_text("필드 제거됨",exact=True).wait_for()
                assert dirty.locator("input").input_value()=="99" and dirty.locator("input").is_disabled()
                assert independent.locator("input").input_value()=="independent";ready(p)
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="object:presence:Newschema:Firstobject")
                expected={(object_id,"object:presence:Newschema:Firstobject"),(id("Newschema"),"$consumer:"+id("Firstobject")),
                    (id("Firstobject"),"$presence"),(id("Firstobject"),"Count"),(id("Firstobject"),"Label")}
                assert {(item["id"],item["field"]) for item in proposal["affected"]}==expected
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                before=snapshot(store)
                blocked=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'schema:field:Newschema:Bonus',version:2})});
                    return [response.status,(await response.json()).code]}""",[tokens["writerA"],object_id])
                assert blocked==[409,"pending_object_undo"] and snapshot(store)==before
                # Delayed exact creation replay cannot re-advertise a deleted object.
                replay=p.evaluate("""async ([token,body])=>{const response=await fetch('/api/submit',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify(body)});return [response.status,(await response.json()).createdId]}""",[tokens["writerA"],original_create])
                assert replay==[200,None] and snapshot(store)==before
                original_refused=p.evaluate("""async ([token,id])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field:'object:presence:SettingsSchema:Settings',version:0})});return response.status}""",[tokens["writerA"],object_id])
                assert original_refused==403 and snapshot(store)==before
                save(independent);confirm(r,"Secondobject","Label","independent")
                row=draft(p,"reuse","Thirdobject")
                row.locator('[data-initial-field="Count"]').fill("3");row.locator('[data-initial-field="Label"]').fill("three")
                save(row);ready(p);open_id(p,id("Thirdobject"));confirm(p,"Thirdobject","Count",3)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"object-removal-offline";source.rename(offline);build_state(7,True)
        with server(source,store,resume=True,selection=[]) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"])
            try:
                assert listed(p,"Firstobject").count()==0
                open_id(p,id("Secondobject"));confirm(p,"Secondobject","Count",22)
                open_id(p,id("Thirdobject"));confirm(p,"Thirdobject","Count",3)
                row=draft(p,"restore-object","Firstobject");save(row);ready(p)
                for page in(p,q):open_id(page,id("Firstobject"));confirm(page,"Firstobject","Count",11)
                row=field(p,id("Firstobject"),"Count");row.locator("input").fill("33");save(row);confirm(q,"Firstobject","Count",33)
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                dirty=field(q,id("Firstobject"),"Count");dirty.locator("input").fill("77")
                row=draft(p,"delete-object","Firstobject");save(row);dirty.get_by_role("button",name="승인").click()
                dirty.locator(".confirmed").get_by_text("필드 제거됨",exact=True).wait_for();ready(p)
                row=draft(p,"restore-object","Firstobject");save(row);dirty.get_by_role("button",name="승인").click()
                confirm(q,"Firstobject","Count",33);ready(p)
                assert dirty.locator("input").input_value()=="77"
                save(dirty);dirty.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                dirty.get_by_role("button",name="초안 취소").click();assert dirty.locator("input").input_value()=="33"
                row=draft(p,"field",None);define(row,0,"Bonus","int",5);save(row)
                confirm(p,"Firstobject","Bonus",5);confirm(p,"Secondobject","Bonus",5);confirm(p,"Thirdobject","Bonus",5);ready(p)
            finally:a.close();b.close()
        build_state(12,False)
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        lifecycle=[commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]=="object:presence:Newschema:Firstobject"]
        assert [(commit["Changes"][0]["BaseVersion"],commit["Changes"][0]["Value"]) for commit in lifecycle]==[(0,False),(1,True),(2,False),(3,True)]
        assert [next(change["Value"] for change in commit["Changes"] if change["Target"]["FieldId"]=="Count") for commit in lifecycle]==[None,11,None,33]
        print("PASS object delete and repeated grouped Undo, original schema edge, consumer index, independent drafts, restart and actual Build/Run")
    finally:browser.close()

def imported_object_removal_acceptance(root,pw):
    global approval
    source=root/"imported-removal-source";shutil.copytree(root/"offline-source",source)
    project=source/project_name
    tool="compiler" if (source/"compiler/pack.cpack").exists() else "target"
    project.write_text(f"""project Sample.Warehouse version "1" {{
      description "Imported removal acceptance";
      standalone true; entry Sample.Warehouse::Main;
      registry Confectory.Build.DotNet "{tool}/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
      target portable Confectory.Build.DotNet::Portable;
      element SettingsSchema schema "settings-schema.celem"; element Settings object "settings.celem";
      always Sample.Warehouse::Settings;
      element Main function "main.celem"; element MainBody implementation "main-body.celem";
      element SharedSchema schema "shared-schema.celem";
      element SharedOne object "shared-one.celem"; element SharedTwo object "shared-two.celem";
      always Sample.Warehouse::SharedOne; always Sample.Warehouse::SharedTwo;
      element RefSchema schema "ref-schema.celem";
      element RefOne object "ref-one.celem"; element RefTwo object "ref-two.celem";
      element HolderSchema schema "holder-schema.celem"; element Holder object "holder.celem";
      always Sample.Warehouse::Holder; always Sample.Warehouse::RefTwo;
    }}""",encoding="utf-8")
    (source/"main-body.celem").write_text('implementation Sample.Warehouse::MainBody for Sample.Warehouse::Main () -> int { body common "main.csbody"; }',encoding="utf-8")
    (source/"main.csbody").write_text("return 0;",encoding="utf-8")
    def id(name):return "Sample.Warehouse::"+name
    for prefix in ("Shared","Ref"):
        (source/(prefix.lower()+"-schema.celem")).write_text(f"schema {id(prefix+'Schema')} {{ field Count single general int; field Label single general string; }}",encoding="utf-8")
        for suffix,count in (("One",3),("Two",7)):
            (source/(prefix.lower()+"-"+suffix.lower()+".celem")).write_text(
                f'object {id(prefix+suffix)} {{ use schema {id(prefix+"Schema")}; data Count = {count}; data Label = "{suffix}"; }}',encoding="utf-8")
    (source/"holder-schema.celem").write_text(f"schema {id('HolderSchema')} {{ field Link single reference {id('RefSchema')}; }}",encoding="utf-8")
    (source/"holder.celem").write_text(f"object {id('Holder')} {{ use schema {id('HolderSchema')}; data Link = {id('RefOne')}; }}",encoding="utf-8")
    original=snapshot(source);store=root/"imported-removal-store"
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(project),str(store),"--schema-object-create="+object_id]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def listed(page,name):return page.locator("#objects option").get_by_text(id(name),exact=True)
    def open_id(page,object_id):
        page.locator("#objects option").get_by_text(object_id,exact=True).wait_for(state="attached")
        page.locator("#objects").select_option(object_id);page.locator("#open").click()
        page.locator(f'.window[data-id="{object_id}"]').wait_for()
    def enter(url,token):
        ctx=browser.new_context();page=ctx.new_page();page.goto(url);page.locator("#token").fill(token)
        page.locator("#connect").click();page.locator("#scope").get_by_text("브라우저 전용 오버레이",exact=False).wait_for()
        open_id(page,object_id);return ctx,page
    def draft(page,mode,name):
        row=field(page,object_id,"object:new");row.locator('[data-part="mode"]').select_option(mode)
        row.locator('[data-part="schema-name"]').fill("SharedSchema")
        if name is not None:row.locator('[data-part="name"]').fill(name)
        return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page):page.wait_for_function("""()=>document.querySelector('.field[data-field="object:new"] [data-part="schema-name"]').value===''""")
    def confirm(page,name,field_name,value):confirmed(page,id(name),field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def propose(page,token,target,version):
        return page.evaluate("""async ([token,id,target,version])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
            body:JSON.stringify({id,field:target,version})});return [response.status,(await response.json().catch(()=>({}))).code??null]}""",
            [token,object_id,target,version])
    def build_state(revision,deleted,count):
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable"],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["executed"]
            catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
            elements={row["id"]:row for row in catalog["elements"]}
            assert set(elements[id("SharedSchema")]["schemaFields"])=={"Count","Label","Bonus"}
            assert elements[id("SharedTwo")]["typedData"]["Count"]["scalar"]==22
            assert elements[id("SharedTwo")]["typedData"]["Label"]["scalar"]=="independent"
            assert elements[id("SharedTwo")]["typedData"]["Bonus"]["scalar"]==5
            assert id("RefOne") in elements and id("Holder") in elements
            if deleted:
                assert id("SharedOne") not in elements
                assert not (Path(receipt["output"])/"shared-one.celem").exists()
                manifest=(Path(receipt["output"])/project_name).read_text(encoding="utf-8")
                assert "element SharedOne " not in manifest and "always Sample.Warehouse::SharedOne;" not in manifest
            else:
                assert elements[id("SharedOne")]["typedData"]["Count"]["scalar"]==count
                assert elements[id("SharedOne")]["typedData"]["Label"]["scalar"]=="One"
                assert elements[id("SharedOne")]["typedData"]["Bonus"]["scalar"]==8
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
    try:
        with server(source,store,selection=[],pair_anchor=object_id) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                for page in(p,q,r):
                    for name in ("SharedOne","SharedTwo"):open_id(page,id(name))
                before=snapshot(store)
                for target in ("object:presence:RefSchema:RefOne","object:presence:SettingsSchema:Settings","object:presence:SharedSchema:RefOne"):
                    assert propose(p,tokens["writerA"],target,0)[0]==403
                assert snapshot(store)==before
                row=draft(p,"field",None)
                row.locator('[data-field-name="0"]').fill("Bonus");row.locator('[data-field-value="0"]').fill("5")
                save(row);confirm(r,"SharedOne","Bonus",5);ready(p)
                row=field(p,id("SharedOne"),"Bonus");row.locator("input").fill("8");save(row);confirm(r,"SharedOne","Bonus",8)
                row=field(p,id("SharedOne"),"Count");row.locator("input").fill("11");save(row);confirm(r,"SharedOne","Count",11)
                row=field(q,id("SharedTwo"),"Count");row.locator("input").fill("22");save(row);confirm(r,"SharedTwo","Count",22)
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                dirty=field(q,id("SharedOne"),"Count");dirty.locator("input").fill("99")
                independent=field(q,id("SharedTwo"),"Label");independent.locator("input").fill("independent")
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception:
                                pass
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                row=draft(p,"delete-object","SharedOne")
                before=snapshot(store);save(row);dirty.get_by_role("button",name="반박").click()
                row.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                save(row);dirty.get_by_role("button",name="승인").click()
                listed(r,"SharedOne").wait_for(state="detached");dirty.locator(".confirmed").get_by_text("필드 제거됨",exact=True).wait_for()
                assert dirty.locator("input").input_value()=="99" and dirty.locator("input").is_disabled()
                assert independent.locator("input").input_value()=="independent";ready(p)
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="object:presence:SharedSchema:SharedOne")
                assert {(item["id"],item["field"]) for item in proposal["affected"]}=={
                    (object_id,"object:presence:SharedSchema:SharedOne"),(id("SharedSchema"),"$consumer:"+id("SharedOne")),
                    (id("SharedOne"),"$presence"),*((id("SharedOne"),name) for name in ("Count","Label","Bonus"))}
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                save(independent);confirm(r,"SharedTwo","Label","independent")
                assert propose(p,tokens["writerA"],"schema:field:SharedSchema:Extra",2)==[409,"pending_object_undo"]
                assert propose(p,tokens["writerA"],"object:presence:SharedSchema:SharedOne",1)==[409,"stale_revision"]
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"imported-removal-offline";source.rename(offline)
        build_state(6,True,11)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"])
            try:
                assert listed(p,"SharedOne").count()==0
                open_id(p,id("SharedTwo"));confirm(p,"SharedTwo","Count",22);confirm(p,"SharedTwo","Label","independent")
                row=draft(p,"restore-object","SharedOne");save(row);ready(p)
                for page in(p,q):open_id(page,id("SharedOne"));confirm(page,"SharedOne","Count",11);confirm(page,"SharedOne","Bonus",8)
                row=field(p,id("SharedOne"),"Count");row.locator("input").fill("33");save(row);confirm(q,"SharedOne","Count",33)
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                dirty=field(q,id("SharedOne"),"Count");dirty.locator("input").fill("77")
                row=draft(p,"delete-object","SharedOne");save(row);dirty.get_by_role("button",name="승인").click();ready(p)
                listed(q,"SharedOne").wait_for(state="detached")
                row=draft(p,"restore-object","SharedOne");save(row);dirty.get_by_role("button",name="승인").click();ready(p)
                confirm(q,"SharedOne","Count",33);confirm(q,"SharedOne","Bonus",8)
                assert dirty.locator("input").input_value()=="77"
                save(dirty);dirty.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                dirty.get_by_role("button",name="초안 취소").click();assert dirty.locator("input").input_value()=="33"
            finally:a.close();b.close()
        build_state(10,False,33)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,id("SharedOne"));confirm(p,"SharedOne","Count",33);confirm(p,"SharedOne","Bonus",8)
            finally:a.close()
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        lifecycle=[commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]=="object:presence:SharedSchema:SharedOne"]
        assert [(commit["Changes"][0]["BaseVersion"],commit["Changes"][0]["Value"]) for commit in lifecycle]==[(0,False),(1,True),(2,False),(3,True)]
        assert [next(change["Value"] for change in commit["Changes"] if change["Target"]["FieldId"]=="Count") for commit in lifecycle]==[None,11,None,33]
        assert [len(commit["Changes"]) for commit in lifecycle]==[6,5,6,5]
        assert [next(change["Value"]["Cycle"] for change in commit["Changes"] if change["Target"]["FieldId"]=="$object-archive") for commit in lifecycle[::2]]==[1,3]
        print("PASS imported object delete/repeated grouped Undo, reference refusal, added fields, independent drafts, restart and actual Build/Run")
    finally:browser.close()


def blueprint_insertion_acceptance(root,pw):
    global approval
    source=root/"insertion-source";shutil.copytree(root/"offline-source",source)
    project=source/project_name;store=root/"insertion-store"
    original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(project),str(store),graph_id,"group","--authored","--compound-children"]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    slot="insert:after:exit:return"
    inserted='Console.WriteLine("inserted"); return;'
    corrected='Console.WriteLine("inserted edited"); return;'
    unrelated='Console.WriteLine("after edited"); return;'
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,name,text):confirmed(page,graph_id,name,"확정값 "+json.dumps(text,ensure_ascii=False))
    def view(page):return json.loads(field(page,graph_id,"group").locator("pre").inner_text())
    def review(revision):
        data=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        assert data["revision"]==revision and data["sourceApproval"]
        return data
    def command(revision,digest=None,run=True):
        args=[dotnet,str(dll),"--run-overlay-approved-test" if run else "--build-overlay-approved-test",str(store),str(revision),approval,"portable"]
        if digest:args.append(digest)
        return subprocess.run(args,capture_output=True,text=True,timeout=180)
    def check_graph(graph,node,present=True):
        expected=json.loads(original[Path("graph.json")])
        if not present:
            group=next(item for item in expected["nodes"] if item["id"]=="group")
            expected["nodes"].remove(group)
            expected["edges"]=[{"from":"before","to":"after","port":"next"},{"from":"after","to":"exit:return","port":"next"}]
        assert graph["entry"]==expected["entry"] and graph["exits"]==expected["exits"]
        assert [item for item in graph["nodes"] if item["id"]!=node]==expected["nodes"]
        assert graph["nodes"][-1]["id"]==node and graph["nodes"][-1]["signature"]=={"args":[],"return":"void"}
        expected_edges=[edge for edge in expected["edges"] if edge["from"]!="after"]
        assert sorted(graph["edges"],key=lambda edge:edge["from"])==sorted(expected_edges+[
            {"from":"after","to":node,"port":"next"},{"from":node,"to":"exit:return","port":"next"}],key=lambda edge:edge["from"])
    try:
        with server(source,store,authored=True,children=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                x,y,z=(field(page,graph_id,slot) for page in (p,q,r))
                x.locator("textarea").wait_for()
                assert z.locator("textarea").is_disabled() and x.locator("textarea").input_value()==""
                assert view(p)==json.loads(original[Path("graph.json")])
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                x.locator("textarea").fill(inserted);y.locator("textarea").fill("return;")
                assert not posts;before=snapshot(store);save(x)
                y.get_by_role("button",name="반박").click()
                x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert x.locator("textarea").input_value()==inserted and y.locator("textarea").input_value()=="return;"
                # Same exact target is reserved until the other writer votes.
                save(x);y.get_by_role("button",name="승인").wait_for()
                conflict=q.evaluate("""async ([token,id,field])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify({id,field,version:0})});return [response.status,(await response.json()).code]}""",[tokens["writerB"],graph_id,slot])
                assert conflict==[409,"active_target_conflict"]
                other=field(q,graph_id,"node:after");other.locator("textarea").fill(unrelated);save(other)
                y.get_by_role("button",name="승인").click()
                confirm(r,slot,inserted);confirm(r,"node:after",unrelated)
                p.wait_for_function("""()=>document.querySelector('.compound-graph').textContent.includes('Inserted code cell')""")
                node=next(item["id"] for item in view(p)["nodes"] if item.get("intent")=="Inserted code cell")
                target="node:"+node
                for page in(p,q,r):
                    confirm(page,target,inserted);check_graph(view(page),node)
                assert y.locator("textarea").input_value()=="return;" and y.locator("textarea").is_disabled()
                assert field(r,graph_id,target).locator("textarea").is_disabled()
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert all(set(event)=={"kind","proposal","id","field","version","participant","vote"} for event in notices if event["kind"]=="proposal")
                row=field(p,graph_id,target);row.locator("textarea").fill(corrected);save(row);confirm(r,target,corrected)
                gp=field(p,graph_id,"group");gp.locator("select").select_option("false");gp.get_by_role("button",name="복합 셀 삭제 저장").click()
                confirmed(r,graph_id,"group","복합 셀 제거");check_graph(view(r),node,False)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"insertion-offline";source.rename(offline)
        first=review(4);assert any(change["target"]["fieldId"]==target and change["text"]==corrected for change in first["changes"])
        assert command(4).returncode!=0
        result=command(4,first["sourceApproval"]);assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()[:2]==["after edited","inserted edited"]
            reconstructed=json.loads((Path(receipt["output"])/"graph.json").read_text(encoding="utf-8"));check_graph(reconstructed,node,False)
            node_file=reconstructed["nodes"][-1]["implementation"]
            record=json.loads((Path(receipt["output"])/node_file).read_text(encoding="utf-8"))
            assert record["node"]==node and record["source"]==corrected
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"])
                try:
                    confirm(p,target,corrected);check_graph(view(p),node,False)
                    assert field(p,graph_id,slot).locator("textarea").is_disabled()
                    gp=field(p,graph_id,"group");gp.locator("select").select_option("true");gp.get_by_role("button",name="그룹 Undo 저장").click()
                    confirmed(q,graph_id,"group","복합 셀 포함");check_graph(view(q),node)
                    row=field(p,graph_id,target);row.locator("textarea").fill("DefinitelyMissingSymbol(); return;");save(row);confirm(q,target,"DefinitelyMissingSymbol(); return;")
                finally:a.close();b.close()
            invalid=review(6);bad=command(6,invalid["sourceApproval"],run=False)
            assert bad.returncode!=0 and ("error CS" in bad.stderr or "error CS" in bad.stdout),(bad.returncode,bad.stderr,bad.stdout)
            old=subprocess.run(receipt["report"]["run"],capture_output=True,text=True,timeout=30,check=True)
            assert old.stdout==receipt["stdout"] and snapshot(offline)==original
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p=connect(browser,url,tokens["writerA"])
                try:
                    row=field(p,graph_id,target);row.locator("textarea").fill(corrected);save(row);confirm(p,target,corrected)
                finally:a.close()
            final=review(7);result=command(7,final["sourceApproval"]);assert result.returncode==0,result.stderr
            last=json.loads(result.stdout)
            try:
                assert "inserted edited" in last["stdout"] and "after edited" in last["stdout"]
                check_graph(json.loads((Path(last["output"])/"graph.json").read_text(encoding="utf-8")),node)
                assert snapshot(offline)==original
            finally:shutil.rmtree(last["output"])
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        insertion=next(commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]==slot)
        assert len(insertion["Changes"])==2 and [row["Target"]["FieldId"] for row in insertion["Changes"]]==[slot,target]
        assert all(row["BaseVersion"]==0 and row["Value"]==inserted for row in insertion["Changes"])
        print("PASS native Blueprint serial insertion, same-position rebuttal/approval, independent source edits, replay, group removal/Undo, exact approved Build/Run and invalid source fallback")
    finally:browser.close()


def blueprint_lifecycle_acceptance(root,pw):
    global approval
    source=root/"cell-lifecycle-source";store=root/"cell-lifecycle-store"
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-blueprint-lifecycle-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    (source/"project.cproj").rename(source/project_name)
    project=source/project_name;original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(project),str(store),graph_id,"group","--authored","--compound-children"]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    slot_a="insert:after:middle";slot_b="insert:middle:tailRoot"
    text_a='Console.WriteLine("cell A"); return;';text_b='Console.WriteLine("cell B"); return;'
    a_latest='Console.WriteLine("A latest"); return;';b_latest='Console.WriteLine("B latest"); return;'
    a_second='Console.WriteLine("A second"); return;';finish='Console.WriteLine("finish latest"); return;'
    def f(page,name):return field(page,graph_id,name)
    def confirm(page,name,text):confirmed(page,graph_id,name,"확정값 "+json.dumps(text,ensure_ascii=False))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def presence(page,node,value):
        row=f(page,"cell:presence:"+node);row.locator("select").select_option("true" if value else "false")
        row.get_by_role("button",name="셀 Undo 저장" if value else "셀 삭제 저장").click();return row
    def confirm_presence(page,node,present):
        confirmed(page,graph_id,"cell:presence:"+node,"셀 포함" if present else "셀 제거")
    def view(page):return json.loads(f(page,"group").locator("pre").inner_text())
    def sequence(graph):
        links={edge["from"]:edge["to"] for edge in graph["edges"]}
        result=[];next=graph["entry"]
        while next in links:
            assert next not in result;result.append(next);next=links[next]
        assert next=="exit:return" and len(result)==len(graph["nodes"])
        return result
    def check(page,node_a,node_b,include_a,include_finish):
        expected=["before","group","after"]+([node_a] if include_a else [])+["middle",node_b,"tailRoot"]+(["finish"] if include_finish else [])
        page.wait_for_function("""expected=>{const g=JSON.parse(document.querySelector('.compound-graph').textContent);
            const links=new Map(g.edges.map(e=>[e.from,e.to]));let result=[],n=g.entry;
            while(links.has(n)&&result.length<=g.nodes.length){result.push(n);n=links.get(n)}
            return JSON.stringify(result)===JSON.stringify(expected)}""",arg=expected)
        assert sequence(view(page))==expected
    def propose(page,token,target,version,basis=None):
        body={"id":graph_id,"field":target,"version":version}
        if basis is not None:body["basis"]=basis
        return page.evaluate("""async ([token,body])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
            body:JSON.stringify(body)});return [response.status,(await response.json().catch(()=>({}))).code??null]}""",[token,body])
    def build_state(revision,node_a,node_b,deleted):
        before=snapshot(store)
        reviewed=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable",reviewed["sourceApproval"]],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["executed"]
            expected=["compound child"]+(["B latest"] if deleted else ["A second","B latest","finish latest"])
            assert receipt["stdout"].splitlines()[:-1]==expected,receipt["stdout"]
            graph=json.loads((Path(receipt["output"])/"graph.json").read_text(encoding="utf-8"))
            assert sequence(graph)==["before","group","after"]+([] if deleted else [node_a])+["middle",node_b,"tailRoot"]+([] if deleted else ["finish"])
            # Removed nodes keep their authored records in the private tree.
            assert json.loads((Path(receipt["output"])/("overlay-cell-"+node_a+".node.json")).read_text(encoding="utf-8"))["source"]==(a_latest if deleted else a_second)
            assert json.loads((Path(receipt["output"])/"finish.node.json").read_text(encoding="utf-8"))["source"]==finish
            assert snapshot(offline)==original and snapshot(store)==before
        finally:shutil.rmtree(receipt["output"])
    try:
        with server(source,store,authored=True,children=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                ins=f(p,slot_a);middle=f(q,"cell:presence:middle")
                middle.locator("select").select_option("false");ins.locator("textarea").fill(text_a)
                assert not posts;before=snapshot(store);save(ins)
                f(q,slot_a).get_by_role("button",name="반박").click()
                ins.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert middle.locator("select").input_value()=="false"
                middle.get_by_role("button",name="초안 취소").click()
                other=f(q,slot_b);other.locator("textarea").fill(text_b)
                save(ins);save(other);confirm(r,slot_a,text_a);confirm(r,slot_b,text_b)
                p.wait_for_function("""()=>JSON.parse(document.querySelector('.compound-graph').textContent).nodes.filter(n=>n.intent==='Inserted code cell').length===2""")
                graph=view(p);links={edge["from"]:edge["to"] for edge in graph["edges"]}
                node_a=links["after"];node_b=links["middle"];assert node_a!=node_b and links[node_a]=="middle" and links[node_b]=="tailRoot"
                ta,tb="node:"+node_a,"node:"+node_b
                for page in(p,q,r):
                    confirm(page,ta,text_a);confirm(page,tb,text_b);check(page,node_a,node_b,True,True)
                before=snapshot(store)
                assert propose(p,tokens["writerA"],"cell:presence:middle",0)[0]==409 and snapshot(store)==before
                aa=f(p,ta);aa.locator("textarea").fill(a_latest);save(aa);confirm(r,ta,a_latest)
                ff=f(q,"node:finish");ff.locator("textarea").fill(finish);save(ff);confirm(r,"node:finish",finish)
                dirty=f(q,ta);dirty.locator("textarea").fill("return;")
                independent=f(q,tb);independent.locator("textarea").fill(b_latest)
                row=presence(p,node_a,False);f(q,"cell:presence:"+node_a).get_by_role("button",name="반박").click()
                row.locator(".state").get_by_text("제안 취소",exact=False).wait_for();assert dirty.locator("textarea").input_value()=="return;"
                row.get_by_role("button",name="셀 삭제 저장").click()
                f(q,"cell:presence:"+node_a).get_by_role("button",name="승인").click()
                confirm_presence(r,node_a,False);check(r,node_a,node_b,False,True)
                assert dirty.locator("textarea").input_value()=="return;" and dirty.locator("textarea").is_disabled()
                assert independent.locator("textarea").input_value()==b_latest
                save(independent);confirm(r,tb,b_latest)
                presence(p,"finish",False);confirm_presence(r,"finish",False);check(r,node_a,node_b,False,False)
                assert propose(p,tokens["writerA"],"insert:tailRoot:finish",0)[0]==409
                assert propose(p,tokens["writerA"],ta,2)[0]==409
                lifecycle=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="cell:presence:"+node_a)
                assert {(item["id"],item["field"]) for item in lifecycle["affected"]}=={
                    (graph_id,ta),(graph_id,"cell:presence:"+node_a),(graph_id,"insert:after:"+node_a),(graph_id,"insert:"+node_a+":middle")}
                assert all(set(item)=={"id","field","version"} for item in lifecycle["affected"])
                assert all(set(body)<={"id","field","version","basis"} for route,body in posts if route=="propose")
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"cell-lifecycle-offline";source.rename(offline)
        build_state(7,node_a,node_b,True)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"])
            try:
                check(p,node_a,node_b,False,False);confirm(p,ta,a_latest);confirm(p,"node:finish",finish)
                assert f(p,ta).locator("textarea").is_disabled() and f(p,"node:finish").locator("textarea").is_disabled()
                presence(p,node_a,True);confirm_presence(q,node_a,True);confirm(q,ta,a_latest)
                presence(p,"finish",True);confirm_presence(q,"finish",True);check(q,node_a,node_b,True,True)
                aa=f(p,ta);aa.locator("textarea").fill(a_second);save(aa);confirm(q,ta,a_second)
                dirty=f(q,ta);dirty.locator("textarea").fill("return;")
                presence(p,node_a,False);f(q,"cell:presence:"+node_a).get_by_role("button",name="승인").click()
                confirm_presence(q,node_a,False)
                presence(p,node_a,True);f(q,"cell:presence:"+node_a).get_by_role("button",name="승인").click()
                confirm_presence(q,node_a,True);check(q,node_a,node_b,True,True)
                assert dirty.locator("textarea").input_value()=="return;"
                save(dirty);dirty.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                dirty.get_by_role("button",name="초안 취소").click();assert dirty.locator("textarea").input_value()==a_second
            finally:a.close();b.close()
        build_state(12,node_a,node_b,False)
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        lifecycle=[commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]=="cell:presence:"+node_a]
        assert [(commit["Changes"][0]["BaseVersion"],commit["Changes"][0]["Value"]) for commit in lifecycle]==[(0,False),(1,True),(2,False),(3,True)]
        assert all(len(commit["Changes"])==1 for commit in lifecycle)
        print("PASS two independent native insertion positions, inserted and existing serial cell delete/repeated Undo, adjacent overlap, retained latest text, stale draft and actual Build/Run")
    finally:browser.close()


def function_creation_acceptance(root,pw):
    global approval
    source=root/"function-creation-source";store=root/"function-creation-store"
    shutil.copytree(root/"offline-source",source);project=source/project_name;original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(project),str(store),graph_id,"group","--authored"]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    caller="Sample.Warehouse::MainBody"
    def id(name):return "Sample.Warehouse::"+name
    def open_id(page,object_id):
        page.locator("#objects option").get_by_text(object_id,exact=True).wait_for(state="attached")
        page.locator("#objects").select_option(object_id);page.locator("#open").click()
        page.locator(f'.window[data-id="{object_id}"]').wait_for()
    def form(page):return field(page,caller,"function:new")
    def draft(page,name,parameters,returns,text):
        row=form(page);row.locator('[data-part="function-name"]').fill(name)
        row.locator('[data-part="return-type"]').select_option(returns)
        for i,(param,kind) in enumerate(parameters):
            row.locator(f'[data-parameter-name="{i}"]').fill(param)
            row.locator(f'[data-parameter-type="{i}"]').select_option(kind)
        row.locator('[data-part="function-source"]').fill(text);return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page):page.wait_for_function("""()=>document.querySelector('.field[data-field="function:new"] [data-part="function-name"]').value===''""")
    def confirm(page,object_id,name,text):confirmed(page,object_id,name,"확정값 "+json.dumps(text,ensure_ascii=False))
    def propose(page,token,target,version=0):
        return page.evaluate("""async ([token,id,field,version])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
            body:JSON.stringify({id,field,version})});return [response.status,(await response.json().catch(()=>({}))).code??null]}""",
            [token,caller,target,version])
    def review(revision):
        data=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        assert data["revision"]==revision and data["sourceApproval"]
        assert {(row["id"],row["implementation"],row["signature"],row["caller"]) for row in data["functionDeclarations"]}=={
            (id("Adjust"),id("Adjust_Body"),"(int value, int amount) -> int",caller),
            (id("Choose"),id("Choose_Body"),"(bool flag, string name) -> string",caller)}
        return data
    def command(revision,digest=None,run=True):
        args=[dotnet,str(dll),"--run-overlay-approved-test" if run else "--build-overlay-approved-test",str(store),str(revision),approval,"portable"]
        if digest:args.append(digest)
        return subprocess.run(args,capture_output=True,text=True,timeout=180)
    add="return value + amount;";multiply="return value * amount;"
    choose='return flag ? name : "no";'
    main='Console.WriteLine(calls.Adjust.Invoke(4, 3)); Console.WriteLine(calls.Choose.Invoke(true, "hello")); return 0;'
    try:
        with server(source,store,authored=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                for page in(p,q,r):open_id(page,caller)
                assert form(r).locator('[data-part="function-name"]').is_disabled()
                before=snapshot(store)
                for denied in ("function:create:Main","function:create:Double","function:create:Adjust_Body","function:create:lower"):
                    assert propose(p,tokens["writerA"],denied)[0]==403
                assert propose(r,tokens["reader"],"function:create:Denied")[0]==403
                # The native parser rejects a reserved C# parameter even
                # after target-only negotiation. It writes no journal frame.
                invalid=draft(p,"Invalid",[("for","int")],"int","return 0;")
                save(invalid);invalid.locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                assert snapshot(store)==before
                invalid.get_by_role("button",name="초안 취소").click()
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                x=draft(p,"Adjust",[("value","int"),("amount","int")],"int",add)
                y=draft(q,"Adjust",[("value","int")],"int","return value;")
                assert not posts;save(x);y.get_by_role("button",name="반박").click()
                x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert x.locator('[data-part="function-source"]').input_value()==add and y.locator('[data-part="function-source"]').input_value()=="return value;"
                y.get_by_role("button",name="초안 취소").click()
                y=draft(q,"Choose",[("flag","bool"),("name","string")],"string",choose)
                save(x);save(y);ready(p);ready(q)
                for page in(p,q,r):
                    for name in ("Adjust","Choose","Adjust_Body","Choose_Body"):
                        page.locator("#objects option").get_by_text(id(name),exact=True).wait_for(state="attached")
                    confirm(page,caller,"import:Adjust",f"import {id('Adjust')} as Adjust (int, int) -> int;")
                    confirm(page,caller,"import:Choose",f"import {id('Choose')} as Choose (bool, string) -> string;")
                    assert field(page,caller,"import:Adjust").locator("input").is_disabled()
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="function:create:Adjust")
                assert {(item["id"],item["field"]) for item in proposal["affected"]}=={
                    (caller,"function:create:Adjust"),(id("Adjust"),"$contract"),(id("Adjust_Body"),"body:common"),(caller,"import:Adjust")}
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert propose(p,tokens["writerA"],"function:create:Adjust")==[409,"stale_revision"]
                limited_context=browser.new_context();limited=limited_context.new_page()
                try:
                    limited.goto(url);limited.locator("#token").fill(tokens["limited"]);limited.locator("#connect").click()
                    limited.locator("#scope").get_by_text("브라우저 전용 오버레이",exact=False).wait_for()
                    assert limited.locator('#objects option[value="Sample.Warehouse::Adjust"]').count()==0
                    denied=limited.evaluate("""async ([token,id])=>{const response=await fetch('/api/open',{method:'POST',
                        headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify({id})});
                        return response.status}""",[tokens["limited"],id("Adjust_Body")])
                    assert denied==403
                finally:limited_context.close()
                for page in(p,q,r):
                    open_id(page,id("Adjust"));confirm(page,id("Adjust"),"$contract","(int value, int amount) -> int")
                    assert field(page,id("Adjust"),"$contract").locator("input").is_disabled()
                    open_id(page,id("Adjust_Body"));confirm(page,id("Adjust_Body"),"body:common",add)
                assert field(r,id("Adjust_Body"),"body:common").locator("textarea").is_disabled()
                row=field(p,id("Adjust_Body"),"body:common");row.locator("textarea").fill(multiply);save(row);confirm(r,id("Adjust_Body"),"body:common",multiply)
                body=field(q,caller,"body:common");body.locator("textarea").fill(main);save(body);confirm(r,caller,"body:common",main)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"function-creation-offline";source.rename(offline)
        verified=review(4);assert command(4).returncode!=0
        result=command(4,verified["sourceApproval"]);assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==["12","hello"]
            output=Path(receipt["output"])
            assert f"function {id('Adjust')} (int value, int amount) -> int" in (output/"overlay-function-Adjust.celem").read_text(encoding="utf-8")
            assert f"implementation {id('Adjust_Body')} for {id('Adjust')}" in (output/"overlay-function-Adjust-body.celem").read_text(encoding="utf-8")
            assert "import Sample.Warehouse::Adjust as Adjust (int, int) -> int;" in (output/"main-body.celem").read_text(encoding="utf-8")
            assert (output/"overlay-function-Adjust.csbody").read_text(encoding="utf-8")==multiply
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"])
                try:
                    for page in(p,q):
                        open_id(page,caller);open_id(page,id("Adjust_Body"));confirm(page,id("Adjust_Body"),"body:common",multiply)
                        confirm(page,caller,"body:common",main)
                    row=field(p,id("Adjust_Body"),"body:common");row.locator("textarea").fill("return DefinitelyMissingSymbol;");save(row);confirm(q,id("Adjust_Body"),"body:common","return DefinitelyMissingSymbol;")
                finally:a.close();b.close()
            invalid=review(5);bad=command(5,invalid["sourceApproval"],run=False)
            assert bad.returncode!=0 and "error CS" in bad.stderr,(bad.stderr,bad.stdout)
            old=subprocess.run(receipt["report"]["run"],capture_output=True,text=True,timeout=30,check=True)
            assert old.stdout==receipt["stdout"] and snapshot(offline)==original
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p=connect(browser,url,tokens["writerA"])
                try:
                    open_id(p,id("Adjust_Body"));row=field(p,id("Adjust_Body"),"body:common");row.locator("textarea").fill(add);save(row)
                    confirm(p,id("Adjust_Body"),"body:common",add)
                finally:a.close()
            final=review(6);result=command(6,final["sourceApproval"]);assert result.returncode==0,result.stderr
            last=json.loads(result.stdout)
            try:assert last["stdout"].splitlines()==["7","hello"] and snapshot(offline)==original
            finally:shutil.rmtree(last["output"])
        finally:shutil.rmtree(receipt["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        assert len(commits)==6
        for commit in commits[:2]:
            changes=commit["Changes"];name=changes[0]["Target"]["FieldId"].split(":")[-1]
            assert len(changes)==4 and [(row["Target"]["ObjectId"],row["Target"]["FieldId"]) for row in changes]==[
                (caller,"function:create:"+name),(id(name),"$contract"),(id(name+"_Body"),"body:common"),(caller,"import:"+name)]
            assert all(row["BaseVersion"]==0 for row in changes)
        print("PASS native local typed function/implementation/entry import atomic creation, disjoint merge, target-only conflict, body edits, restart and actual Build/Run")
    finally:browser.close()


def target_body_acceptance(root,pw):
    global approval
    source=root/"target-body-source";store=root/"target-body-store"
    shutil.copytree(root/"offline-source",source);project=source/project_name
    text=project.read_text(encoding="utf-8").rstrip()
    project.write_text(text[:-1]+' target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux; }',encoding="utf-8")
    original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(project),str(store),graph_id,"group","--authored"]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    caller="Sample.Warehouse::MainBody";impl="Sample.Warehouse::Targetcalc_Body";contract="Sample.Warehouse::Targetcalc"
    common="return value + 1;";initial_windows="return value + 10;";later_windows="return value + 11;";linux="return value + 20;"
    main='Console.WriteLine("calc=" + calls.Targetcalc.Invoke(5)); return 0;'
    specialized_main='Console.WriteLine("entry windows"); Console.WriteLine("calc=" + calls.Targetcalc.Invoke(5)); return 0;'
    invalid="return DefinitelyMissingSymbol;"
    def open_id(page,object_id):
        page.locator("#objects option").get_by_text(object_id,exact=True).wait_for(state="attached")
        page.locator("#objects").select_option(object_id);page.locator("#open").click()
        page.locator(f'.window[data-id="{object_id}"]').wait_for()
    def open_bodies(page):
        open_id(page,caller);open_id(page,impl)
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,object_id,name,text):confirmed(page,object_id,name,"확정값 "+json.dumps(text,ensure_ascii=False))
    def review(revision):
        data=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        assert data["revision"]==revision and data["sourceApproval"]
        assert data["functionDeclarations"][0]["signature"]=="(int value) -> int"
        return data
    def command(revision,target,digest,run=True):
        return subprocess.run([dotnet,str(dll),"--run-overlay-approved-test" if run else "--build-overlay-approved-test",
            str(store),str(revision),approval,target,digest],capture_output=True,text=True,timeout=180)
    def build(revision,target,digest,expected,keep=False):
        before=snapshot(store);result=command(revision,target,digest)
        if target=="linux" and windows:
            assert result.returncode!=0 and "requires a Linux host" in result.stderr;return None
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==expected,(target,receipt["stdout"])
            assert receipt["target"]==target and receipt["revision"]==revision and receipt["executed"]
            assert snapshot(offline)==original and snapshot(store)==before
            if keep:return receipt
        finally:
            if not keep:shutil.rmtree(receipt["output"])
    try:
        with server(source,store,authored=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                for page in(p,q,r):open_id(page,caller)
                creation=field(p,caller,"function:new")
                creation.locator('[data-part="function-name"]').fill("Targetcalc")
                creation.locator('[data-parameter-name="0"]').fill("value")
                creation.locator('[data-part="function-source"]').fill(common);save(creation)
                p.wait_for_function("""()=>document.querySelector('.field[data-field="function:new"] [data-part="function-name"]').value===''""")
                for page in(p,q,r):
                    open_id(page,impl)
                    confirm(page,impl,"body:common",common)
                    assert field(page,impl,"body:windows").locator("textarea").input_value()==""
                    assert field(page,impl,"body:linux").locator("textarea").input_value()==""
                assert field(r,impl,"body:windows").locator("textarea").is_disabled()
                body=field(p,caller,"body:common");body.locator("textarea").fill(main);save(body);confirm(r,caller,"body:common",main)
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                x=field(p,impl,"body:windows");y=field(q,impl,"body:windows")
                x.locator("textarea").fill(initial_windows);y.locator("textarea").fill("return 0;")
                assert not posts;before=snapshot(store);save(x)
                y.get_by_role("button",name="반박").click();x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                save(x);y.get_by_role("button",name="승인").click();confirm(r,impl,"body:windows",initial_windows)
                assert y.locator("textarea").input_value()=="return 0;"
                save(y);y.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                y.get_by_role("button",name="초안 취소").click();assert y.locator("textarea").input_value()==initial_windows
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert all(set(notice)=={"kind","proposal","id","field","version","participant","vote"} for notice in notices if notice["kind"]=="proposal")
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"target-body-offline";source.rename(offline)
        initial=review(3)
        assert {(row["implementation"],row["target"]) for row in initial["targetBodies"]}=={(impl,"windows")}
        build(3,"portable",initial["sourceApproval"],["calc=6"])
        build(3,"windows",initial["sourceApproval"],["calc=15"])
        build(3,"linux",initial["sourceApproval"],["calc=6"])
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                for page in(p,q,r):open_bodies(page);confirm(page,impl,"body:windows",initial_windows)
                x=field(p,impl,"body:windows");y=field(q,impl,"body:linux")
                x.locator("textarea").fill(later_windows);y.locator("textarea").fill(linux)
                save(x);save(y);confirm(r,impl,"body:windows",later_windows);confirm(r,impl,"body:linux",linux)
                # Also specialize an originally registered common C# implementation.
                body=field(p,caller,"body:windows");body.locator("textarea").fill(specialized_main);save(body)
                confirm(r,caller,"body:windows",specialized_main)
            finally:a.close();b.close();c.close()
        verified=review(6)
        assert {(row["implementation"],row["target"]) for row in verified["targetBodies"]}=={(impl,"windows"),(impl,"linux"),(caller,"windows")}
        build(6,"portable",verified["sourceApproval"],["calc=6"])
        old=build(6,"windows",verified["sourceApproval"],["entry windows","calc=16"],True)
        build(6,"linux",verified["sourceApproval"],["calc=25"])
        try:
            output=Path(old["output"])
            declaration=(output/"overlay-function-Targetcalc-body.celem").read_text(encoding="utf-8")
            assert f"implementation {impl} for {contract} (int value) -> int" in declaration
            assert all(f"body {variant} " in declaration for variant in ("common","windows","linux"))
            assert (output/"overlay-target-Targetcalc_Body-windows.csbody").read_text(encoding="utf-8")==later_windows
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p=connect(browser,url,tokens["writerA"])
                try:
                    open_bodies(p);confirm(p,impl,"body:common",common);confirm(p,impl,"body:windows",later_windows);confirm(p,impl,"body:linux",linux)
                    row=field(p,impl,"body:windows");row.locator("textarea").fill(invalid);save(row);confirm(p,impl,"body:windows",invalid)
                finally:a.close()
            rejected=review(7);before=snapshot(store);bad=command(7,"windows",rejected["sourceApproval"],False)
            assert bad.returncode!=0 and "error CS" in bad.stderr,(bad.stderr,bad.stdout)
            assert snapshot(store)==before
            old_run=subprocess.run(old["report"]["run"],capture_output=True,text=True,timeout=30,check=True)
            assert old_run.stdout==old["stdout"]
            build(7,"portable",rejected["sourceApproval"],["calc=6"])
            build(7,"linux",rejected["sourceApproval"],["calc=25"])
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p=connect(browser,url,tokens["writerA"])
                try:
                    open_bodies(p);row=field(p,impl,"body:windows");row.locator("textarea").fill(later_windows);save(row)
                    confirm(p,impl,"body:windows",later_windows)
                finally:a.close()
            corrected=review(8);build(8,"windows",corrected["sourceApproval"],["entry windows","calc=16"])
            assert snapshot(offline)==original
        finally:shutil.rmtree(old["output"])
        import struct
        data=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(data):
            size,inverse=struct.unpack_from("<ii",data,pos);assert inverse==~size
            commits.append(json.loads(data[pos+8:pos+8+size]));pos+=8+size+32
        for target in ("body:windows","body:linux"):
            changes=[row for commit in commits for row in commit["Changes"] if row["Target"]=={"ObjectId":impl,"FieldId":target}]
            assert changes[0]["BaseVersion"]==0 and all(row["BaseVersion"]==index for index,row in enumerate(changes))
        print("PASS native local target-body additions, common fallback, disjoint/overlap/stale, restart, portable/windows/Linux selection and invalid specialized no fallback")
    finally:browser.close()


def catalog_integration_acceptance(root,pw):
    global approval
    source=root/"catalog-integration-source";store=root/"catalog-integration-store"
    shutil.copytree(root/"offline-source",source);project=source/project_name
    text=project.read_text(encoding="utf-8").rstrip()
    project.write_text(text[:-1]+'''
        element SharedSchema schema "shared-schema.celem";
        element SharedOne object "shared-one.celem"; element SharedTwo object "shared-two.celem";
        always Sample.Warehouse::SharedOne; always Sample.Warehouse::SharedTwo;
    }''',encoding="utf-8")
    (source/"shared-schema.celem").write_text("schema Sample.Warehouse::SharedSchema { field Count single general int; }",encoding="utf-8")
    (source/"shared-one.celem").write_text("object Sample.Warehouse::SharedOne { use schema Sample.Warehouse::SharedSchema; data Count = 3; }",encoding="utf-8")
    (source/"shared-two.celem").write_text("object Sample.Warehouse::SharedTwo { use schema Sample.Warehouse::SharedSchema; data Count = 4; }",encoding="utf-8")
    original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),
        str(project),str(store),graph_id,"group","--authored","--compound-children","--schema-object-create="+object_id]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def id(name):return "Sample.Warehouse::"+name
    caller=id("MainBody");schema=id("Newkind");new_object=id("Newitem");function=id("Calculate");implementation=id("Calculate_Body")
    def open_id(page,object_id,kind):
        option=page.locator("#objects option").get_by_text(object_id,exact=True)
        option.wait_for(state="attached")
        if kind:page.wait_for_function("""([id,kind])=>[...document.querySelector('#objects').options].some(option=>option.value===id&&option.dataset.kind===kind)""",arg=[object_id,kind])
        page.locator("#objects").select_option(object_id);page.locator("#open").click()
        row=page.locator(f'.window[data-id="{object_id}"]');row.wait_for()
        if kind:assert row.get_attribute("data-kind")==kind
    def obj_form(page):return field(page,object_id,"object:new")
    def function_form(page):return field(page,caller,"function:new")
    def object_draft(page,mode,schema_name,name=None,field_name="Count",field_type="int",value="3"):
        row=obj_form(page);row.locator('[data-part="mode"]').select_option(mode)
        row.locator('[data-part="schema-name"]').fill(schema_name)
        if name is not None:row.locator('[data-part="name"]').fill(name)
        row.locator('[data-field-name="0"]').fill(field_name)
        row.locator('[data-field-type="0"]').select_option(field_type)
        row.locator('[data-field-value="0"]').fill(value);return row
    def function_draft(page,name):
        row=function_form(page);row.locator('[data-part="function-name"]').fill(name)
        row.locator('[data-parameter-name="0"]').fill("value")
        row.locator('[data-part="function-source"]').fill("return value + 1;");return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page,which):
        page.wait_for_function("""selector=>document.querySelector(selector).value===''""",
            arg='.field[data-field="object:new"] [data-part="schema-name"]' if which=="object" else '.field[data-field="function:new"] [data-part="function-name"]')
    def confirm(page,object_id,name,text):confirmed(page,object_id,name,"확정값 "+json.dumps(text,ensure_ascii=False))
    def definition(page,id):
        return json.loads(field(page,id,"$definition").locator("textarea").input_value())
    def propose(page,token,id,field,version=0):
        return page.evaluate("""async ([token,id,field,version])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
            body:JSON.stringify({id,field,version})});return [response.status,(await response.json().catch(()=>({}))).code??null]}""",[token,id,field,version])
    def catalog_assert(page):
        for key,kind in ((object_id,"object"),(id("SettingsSchema"),"schema"),(id("Main"),"function"),(caller,"implementation"),(graph_id,"blueprint")):
            assert page.locator(f'#objects option[value="{key}"]').get_attribute("data-kind")==kind
    body='Console.WriteLine("calc=" + calls.Calculate.Invoke(4) + "; pair=" + calls.Pair.Invoke()); return 0;'
    inserted='Console.WriteLine("integrated cell"); return;'
    try:
        with server(source,store,authored=True,children=True,pair_anchor=object_id) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"]);b,q=connect(browser,url,tokens["writerB"]);c,r=connect(browser,url,tokens["reader"])
            try:
                for page in(p,q,r):catalog_assert(page)
                assert "create-schema-object" in p.locator(f'#objects option[value="{object_id}"]').get_attribute("title")
                assert "create-function" in p.locator(f'#objects option[value="{caller}"]').get_attribute("title")
                assert "blueprint-structure" in p.locator(f'#objects option[value="{graph_id}"]').get_attribute("title")
                assert "create-function" not in r.locator(f'#objects option[value="{caller}"]').get_attribute("title")
                open_id(p,id("SettingsSchema"),"schema");open_id(p,id("Main"),"function")
                assert definition(p,id("SettingsSchema"))["fields"][0]["name"]=="Count"
                assert definition(p,id("Main"))["signature"]=="() -> int"
                assert field(p,id("SettingsSchema"),"$definition").locator("textarea").is_disabled()
                open_id(q,caller,"implementation");open_id(r,caller,"implementation")
                q.locator(f'.window[data-id="{object_id}"]').get_by_role("button",name="닫기",exact=True).click()
                q.locator(f'.window[data-id="{object_id}"]').wait_for(state="detached")
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                x=object_draft(p,"pair","Newkind","Sharedname");y=function_draft(q,"Sharedname")
                assert not posts;before=snapshot(store);save(x)
                y.get_by_role("button",name="반박").wait_for()
                assert propose(q,tokens["writerB"],caller,"function:create:Sharedname")==[409,"active_target_conflict"]
                y.get_by_role("button",name="반박").click();x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert x.locator('[data-part="name"]').input_value()=="Sharedname" and y.locator('[data-part="function-name"]').input_value()=="Sharedname"
                x.locator('[data-part="name"]').fill("Newitem");y.locator('[data-part="function-name"]').fill("Calculate")
                save(x);save(y);ready(p,"object");ready(q,"function")
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="pair:create:Newkind:Sharedname")
                assert {(item["id"],item["field"]) for item in proposal["affected"] if item["field"]=="$declaration"}=={(id("Newkind"),"$declaration"),(id("Sharedname"),"$declaration")}
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert propose(q,tokens["writerB"],caller,"function:create:Newitem")==[409,"stale_revision"]
                assert propose(p,tokens["writerA"],object_id,"pair:create:Calculate:Other")==[409,"stale_revision"]
                for page in(p,q,r):
                    open_id(page,new_object,"object");confirm(page,new_object,"Count",3)
                    open_id(page,schema,"schema");assert definition(page,schema)["fields"]==[{"name":"Count","type":"int","kind":"general","cardinality":"single"}]
                    open_id(page,function,"function");confirm(page,function,"$contract","(int value) -> int")
                    open_id(page,implementation,"implementation");confirm(page,implementation,"body:common","return value + 1;")
                x=field(p,new_object,"Count");y=field(q,implementation,"body:common")
                x.locator("input").fill("17");y.locator("textarea").fill("return value * 2;");save(x);save(y)
                confirm(r,new_object,"Count",17);confirm(r,implementation,"body:common","return value * 2;")
                row=field(p,object_id,"Count");row.locator("input").fill("16");save(row);confirm(r,object_id,"Count",16)
                row=object_draft(p,"field","Newkind",field_name="Flag",field_type="bool",value="true");save(row)
                confirm(r,new_object,"Flag",True);ready(p,"object")
                r.wait_for_function("""id=>JSON.parse(document.querySelector('.window[data-id="'+id+'"] .field[data-field="$definition"] textarea').value).fields.some(f=>f.name==='Flag')""",arg=schema)
                assert propose(p,tokens["writerA"],object_id,"object:presence:Newkind:Newitem",1)==[409,"reference_unverified"]
                open_id(p,id("SharedSchema"),"schema");open_id(r,id("SharedOne"),"object");open_id(r,id("SharedTwo"),"object")
                row=object_draft(p,"field","SharedSchema",field_name="Extra",value="5");save(row)
                confirm(r,id("SharedOne"),"Extra",5);confirm(r,id("SharedTwo"),"Extra",5);ready(p,"object")
                p.wait_for_function("""id=>JSON.parse(document.querySelector('.window[data-id="'+id+'"] .field[data-field="$definition"] textarea').value).fields.some(f=>f.name==='Extra')""",arg=id("SharedSchema"))
                slot=field(p,graph_id,"insert:after:exit:return");slot.locator("textarea").fill(inserted);save(slot)
                confirm(r,graph_id,"insert:after:exit:return",inserted)
                row=field(q,caller,"body:common");row.locator("textarea").fill(body);save(row);confirm(r,caller,"body:common",body)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"catalog-integration-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=connect(browser,url,tokens["writerA"])
            try:
                catalog_assert(p);open_id(p,new_object,"object");confirm(p,new_object,"Count",17);confirm(p,new_object,"Flag",True)
                open_id(p,schema,"schema");assert {row["name"] for row in definition(p,schema)["fields"]}=={"Count","Flag"}
                open_id(p,implementation,"implementation");confirm(p,implementation,"body:common","return value * 2;")
                open_id(p,caller,"implementation");confirm(p,caller,"body:common",body)
                confirm(p,graph_id,"insert:after:exit:return",inserted)
                limited_context=browser.new_context();limited=limited_context.new_page()
                try:
                    limited.goto(url);limited.locator("#token").fill(tokens["limited"]);limited.locator("#connect").click()
                    limited.locator("#scope").get_by_text("브라우저 전용 오버레이",exact=False).wait_for()
                    assert all(limited.locator(f'#objects option[value="{key}"]').count()==0 for key in (new_object,schema,function,implementation))
                finally:limited_context.close()
            finally:a.close()
        # One semantic history, one exact explicit reconstruction.
        import struct
        raw=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(raw):
            size,inverse=struct.unpack_from("<ii",raw,pos);assert inverse==~size
            commits.append(json.loads(raw[pos+8:pos+8+size]));pos+=8+size+32
        assert [commit["Revision"] for commit in commits]==list(range(1,10))
        revision=commits[-1]["Revision"]
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable",review["sourceApproval"]],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==["compound child","integrated cell","calc=8; pair=11"]
            elements={row["id"]:row for row in json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))["elements"]}
            assert elements[new_object]["typedData"]["Count"]["scalar"]==17 and elements[new_object]["typedData"]["Flag"]["scalar"] is True
            assert elements[object_id]["typedData"]["Count"]["scalar"]==16
            assert all(elements[id(name)]["typedData"]["Extra"]["scalar"]==5 for name in ("SharedOne","SharedTwo"))
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
        print("PASS common catalog: existing schema/function/object/Blueprint, cross-kind declaration claim, independent creation/edits, shared schema evolution, replay and actual Build/Run")
    finally:browser.close()


def auto_integrated_acceptance(root,pw):
    global approval
    source=root/"auto-integrated-source";store=root/"auto-integrated-store"
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        target=source/name;target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(base64.b64decode(content))
    project=source/"project.cproj";original=snapshot(source)
    inspect=[dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--integrated"]
    info=json.loads(subprocess.check_output(inspect));assert info==json.loads(subprocess.check_output(inspect))
    approval=info["approval"]
    def id(name):return "Integrated.App::"+name
    anchor=id("Anchorone");other=id("Other");schema=id("PairSchema");graph=id("FirstBody");bonus=id("BonusBody");second=id("SecondBody")
    assert info["integrated"] and info["derivedAnchor"]==anchor and info["implementation"]==graph and info["cell"]=="group"
    assert info["blueprints"]==[{"id":graph,"cell":"group"},{"id":second,"cell":"group"}]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token)
        with page.expect_response(lambda response:response.url.endswith("/api/connect")) as response:
            page.locator("#connect").click()
        payload=response.value.json();page.locator("#workspace").wait_for()
        return context,page,payload
    def open_id(page,target):
        page.locator("#objects").select_option(target)
        with page.expect_response(lambda response:response.url.endswith("/api/open")) as response:
            page.locator("#open").click()
        payload=response.value.json();page.locator(f'.window[data-id="{target}"]').wait_for()
        assert payload["id"]==target and "schemas" not in payload and "schemaEdits" not in payload
        return payload
    def confirm(page,target,name,value):confirmed(page,target,name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def schema_view(page,target):return json.loads(field(page,target,"$definition").locator("textarea").input_value())
    inserted='Console.WriteLine("first inserted"); return;'
    inserted_second='Console.WriteLine("second inserted"); return;'
    first_child='Console.WriteLine("first child"); return;'
    second_child='Console.WriteLine("second child"); return;'
    second_latest='Console.WriteLine("second latest"); return;'
    slot_name="insert:after:exit:return";child_name="node:group/tail"
    def graph_view(page,target):
        return page.evaluate("""target=>{const saved=windows.get(target).fields.get('group').saved;
            return {version:saved.graphRevision,graph:saved.graph}}""",target)
    def wait_graph(page,target,version):
        page.wait_for_function("""([target,version])=>windows.get(target)?.fields.get('group').saved.graphRevision===version""",arg=[target,version])
        return graph_view(page,target)
    def group_save(page,target,value):
        row=field(page,target,"group");row.locator("select").select_option("true" if value else "false")
        row.get_by_role("button",name="그룹 Undo 저장" if value else "복합 셀 삭제 저장").click()
    def run_revision(revision,lines,first_present):
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        before=snapshot(store)
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable",review["sourceApproval"]],
            capture_output=True,text=True,timeout=180)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==lines,receipt["stdout"]
            elements={row["id"]:row for row in json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))["elements"]}
            assert elements[anchor]["typedData"]["Count"]["scalar"]==17
            assert elements[other]["typedData"]["Name"]["scalar"]=="한글 fixture"
            assert all(elements[id(name)]["typedData"]["Extra"]["scalar"] is True for name in ("Anchorone","Anchortwo"))
            out=Path(receipt["output"])
            first_graph=json.loads((out/"alpha/graph.json").read_text(encoding="utf-8"))
            second_graph=json.loads((out/"beta/graph.json").read_text(encoding="utf-8"))
            assert any(node["id"]=="group" for node in first_graph["nodes"])==first_present
            assert any(node["id"]=="group" for node in second_graph["nodes"])
            first_node=next(node for node in first_graph["nodes"] if node.get("intent")=="Inserted code cell")
            second_node=next(node for node in second_graph["nodes"] if node.get("intent")=="Inserted code cell")
            assert first_node["id"]!=second_node["id"]
            assert json.loads((out/"alpha"/first_node["implementation"]).read_text(encoding="utf-8"))["source"]==inserted
            assert json.loads((out/"beta"/second_node["implementation"]).read_text(encoding="utf-8"))["source"]==inserted_second
            assert json.loads((out/"alpha/other-tail.node.json").read_text(encoding="utf-8"))["source"]==first_child
            assert json.loads((out/"beta/other-tail.node.json").read_text(encoding="utf-8"))["source"]==second_latest
            for target in (graph,second):
                lower=json.loads(subprocess.check_output([dotnet,str(dll),"--lower-overlay-blueprint-test",str(store),str(revision),target]))
                assert (("group/tail" in lower["nodes"])==(target==second or first_present))
                assert (first_node if target==graph else second_node)["id"] in lower["nodes"]
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])

    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p,boot=enter(url,tokens["writerA"]);b,q,boot_b=enter(url,tokens["writerB"])
            c,r,boot_r=enter(url,tokens["reader"]);d,limited,boot_l=enter(url,tokens["limited"])
            try:
                assert all(boot["integrated"] and set(item)=={"id","version","definition"} for item in boot["schemas"])
                assert {item["id"] for item in boot["schemas"]}=={id("BaseSchema"),schema,id("OtherSchema"),"Integrated.Lib::ExternalSchema"}
                assert {item["id"] for item in boot["schemaEdits"]}=={schema}
                assert not boot_l["schemas"] and not boot_l["schemaEdits"]
                assert all("fields" not in item and "value" not in item for item in boot["catalog"])
                entries={entry["id"]:entry for entry in boot["catalog"]}
                assert entries[anchor]["canWrite"] and entries[anchor]["owner"]=="Integrated.App"
                assert not entries[id("Base")]["canWrite"] and entries[id("Child")]["inherited"] and not entries[id("Child")]["canWrite"]
                assert entries["Integrated.Lib::External"]["ownership"]=="registered-pack" and not entries["Integrated.Lib::External"]["canWrite"]
                assert entries["pack:Integrated.Lib"]["kind"]=="pack"
                assert entries[graph]["kind"]==entries[id("SecondBody")]["kind"]=="blueprint" and entries[second]["canWrite"]
                assert all(not item["canWrite"] for item in boot_r["catalog"])
                assert len(boot_l["catalog"])==1
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                assert open_id(p,schema)["schemaVersion"]==next(item["version"] for item in boot["schemas"] if item["id"]==schema)
                assert schema_view(p,schema)["fields"][0]["name"]=="Count"
                for target in (anchor,other,bonus,graph):open_id(p,target)
                for target in (anchor,other,bonus,graph,second,id("Anchortwo")):open_id(r,target)
                for target in (id("Child"),"Integrated.Lib::External","Integrated.Lib::ExternalBody","pack:Integrated.Lib",id("SecondBody")):open_id(q,target)
                assert field(q,id("Child"),"Count").locator("input").is_disabled()
                assert field(q,"Integrated.Lib::External","Count").locator("input").is_disabled()
                assert field(q,"Integrated.Lib::ExternalBody","$definition").locator("textarea").is_disabled()
                assert not field(q,second,child_name).locator("textarea").is_disabled()
                assert field(r,second,child_name).locator("textarea").is_disabled()
                assert graph_view(p,graph)["version"]==graph_view(q,second)["version"]==1
                assert graph_view(p,graph)["graph"]==json.loads(original[Path("alpha/graph.json")])
                assert graph_view(q,second)["graph"]==json.loads(original[Path("beta/graph.json")])
                open_id(q,other);open_id(q,bonus)
                posts=[];notices=[]
                for page in (p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                x=field(p,anchor,"Count");y=field(q,other,"Name")
                x.locator("input").fill("17");y.locator("input").fill("한글 fixture")
                assert not posts;save(x);save(y);confirm(r,anchor,"Count",17);confirm(r,other,"Name","한글 fixture")
                x=field(p,bonus,"body:common");x.locator("textarea").fill("return 7;");save(x);confirm(r,bonus,"body:common","return 7;")
                form=field(p,anchor,"object:new");form.locator('[data-part="mode"]').select_option("field")
                form.locator('[data-part="schema-name"]').fill("PairSchema")
                form.locator('[data-field-name="0"]').fill("Extra");form.locator('[data-field-type="0"]').select_option("bool")
                form.locator('[data-field-value="0"]').fill("true");save(form)
                confirm(r,anchor,"Extra",True);confirm(r,id("Anchortwo"),"Extra",True)
                # q had neither the anchor nor this schema open. It must see
                # the new schema descriptor and structural editor metadata.
                q.wait_for_function("""id=>schemaBootstrap.get(id)?.definition.fields.some(f=>f.name==='Extra')""",arg=schema)
                assert "schemaVersion" in open_id(q,schema) and {f["name"] for f in schema_view(q,schema)["fields"]}=={"Count","Extra"}
                open_id(q,anchor)
                assert q.evaluate("schemaEditBootstrap.get('PairSchema').fields.Extra")=="bool"
                # Coincident node and edge IDs are separate semantic targets.
                x=field(p,graph,child_name);y=field(q,second,child_name)
                before_posts=len(posts);x.locator("textarea").fill(first_child);y.locator("textarea").fill(second_child)
                assert len(posts)==before_posts
                save(x);save(y);confirm(r,graph,child_name,first_child);confirm(r,second,child_name,second_child)
                assert graph_view(r,graph)["version"]==graph_view(r,second)["version"]==1
                x=field(p,graph,slot_name);y=field(q,second,slot_name)
                x.locator("textarea").fill(inserted);y.locator("textarea").fill(inserted_second);save(x);save(y)
                confirm(r,graph,slot_name,inserted);confirm(r,second,slot_name,inserted_second)
                first_view=wait_graph(r,graph,2);second_view=wait_graph(r,second,2)
                assert first_view["graph"]["nodes"][-1]["id"]!=second_view["graph"]["nodes"][-1]["id"]
                # Open both in the same client. A second-graph draft with the
                # same child ID must not become an overlap of the first graph.
                open_id(q,graph)
                y=field(q,second,child_name);y.locator("textarea").fill(second_latest)
                before_posts=len(posts);group_save(p,graph,False)
                confirmed(r,graph,"group","복합 셀 제거")
                deleted_view=wait_graph(r,graph,3)
                assert not any(node["id"]=="group" for node in deleted_view["graph"]["nodes"])
                assert graph_view(r,second)==second_view
                assert y.locator("textarea").input_value()==second_latest
                assert all(route!="submit" or body["id"]==graph for route,body in posts[before_posts:])
                save(y);confirm(r,second,child_name,second_latest)
                assert graph_view(r,second)==second_view
                assert all(all(item["id"]==event["id"] for item in event.get("affected",[]))
                    for event in notices if event.get("kind")=="proposal" and event.get("id") in (graph,second))
                assert all(set(body)=={"id","field","version"} or set(body)=={"id","field","version","basis"} for route,body in posts if route=="propose")
                assert all("value" not in event for event in notices if event.get("kind")=="proposal")
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close();d.close()
        offline=root/"auto-integrated-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p,boot=enter(url,tokens["writerA"])
            try:
                assert any(item["id"]==schema and any(f["name"]=="Extra" for f in item["definition"]["fields"]) for item in boot["schemas"])
                for target in (anchor,other,bonus,graph,second,id("Anchortwo")):open_id(p,target)
                confirm(p,anchor,"Count",17);confirm(p,other,"Name","한글 fixture")
                confirm(p,anchor,"Extra",True);confirm(p,id("Anchortwo"),"Extra",True)
                confirm(p,bonus,"body:common","return 7;");confirm(p,graph,slot_name,inserted)
                confirm(p,second,slot_name,inserted_second);confirm(p,graph,child_name,first_child);confirm(p,second,child_name,second_latest)
                assert graph_view(p,graph)==deleted_view and graph_view(p,second)==second_view
                assert field(p,graph,child_name).locator("textarea").is_disabled()
            finally:a.close()
        # Four non-graph saves, two child edits, two insertions, one
        # compound deletion and one independent second-graph source edit.
        run_revision(10,["first inserted","second latest","second inserted","first=11; second=11; bonus=7; external=30"],False)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p,boot=enter(url,tokens["writerA"]);b,q,boot_b=enter(url,tokens["writerB"])
            try:
                for page in (p,q):
                    open_id(page,graph);open_id(page,second)
                group_save(p,graph,True);confirmed(q,graph,"group","복합 셀 포함")
                restored=wait_graph(q,graph,4)
                assert restored["graph"]==first_view["graph"] and graph_view(q,second)==second_view
                # An exact retry of the older removal is a receipt, not
                # a graph view with the newer structural revision.
                removal=next(body for route,body in posts if route=="submit" and body["id"]==graph and body["field"]=="group")
                before=snapshot(store)
                retry=p.evaluate("""async ([token,body])=>{const response=await fetch('/api/submit',{method:'POST',
                    headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify(body)});return [response.status,await response.json()]}""",[tokens["writerA"],removal])
                assert retry[0]==200 and retry[1]["value"] is False and retry[1]["graph"] is None and retry[1]["graphRevision"] is None
                assert snapshot(store)==before and wait_graph(p,graph,4)==restored
                confirm(q,graph,child_name,first_child);confirm(q,second,child_name,second_latest)
            finally:a.close();b.close()
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p,boot=enter(url,tokens["writerA"])
            try:
                open_id(p,graph);open_id(p,second)
                assert graph_view(p,graph)==restored and graph_view(p,second)==second_view
            finally:a.close()
        run_revision(11,["first child","first inserted","second latest","second inserted","first=11; second=11; bonus=7; external=30"],True)
        print("PASS integrated automatic admission: two editable namespaced graphs, same node/edge IDs, disjoint drafts and structural revisions, grouped removal/Undo isolation, replay and explicit Build/Run of both")
    finally:browser.close()


def blueprint_creation_acceptance(root,pw):
    global approval
    source=root/"created-blueprint-source";store=root/"created-blueprint-store"
    scratch=root/"created-blueprint-builds";scratch.mkdir()
    build_env={**os.environ,"TMPDIR":str(scratch),"TEMP":str(scratch),"TMP":str(scratch)}
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj";original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--integrated"]))["approval"]
    def id(name):return "Integrated.App::"+name
    caller=id("StartBody");node="node:result"
    initial="return enabled ? value * 2 : 0;"
    changed="return enabled ? value + 10 : -1;"
    label_changed='return name + "!";'
    main='Console.WriteLine("compute=" + calls.Compute.Invoke(7,true)); Console.WriteLine("skip=" + calls.Compute.Invoke(7,false)); Console.WriteLine("label=" + calls.Label.Invoke("hello")); Console.WriteLine("flag=" + calls.Toggle.Invoke()); calls.Pulse.Invoke(); return 0;'
    signatures={"Compute":"(int value, bool enabled) -> int","Label":"(string name) -> string","Toggle":"() -> bool","Pulse":"() -> void"}
    initial_text={"Compute":initial,"Label":'return "";',"Toggle":"return false;","Pulse":"return;"}
    edited_text={**initial_text,"Compute":changed,"Label":label_changed}
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
        page.locator("#workspace").wait_for();return context,page
    def open_id(page,target):
        page.locator(f'#objects option[value="{target}"]').wait_for(state="attached")
        page.locator("#objects").select_option(target);page.locator("#open").click()
        page.locator(f'.window[data-id="{target}"]').wait_for()
    def form(page):return field(page,caller,"function:new")
    def draft(page,name,params,returns,text="",mode="blueprint"):
        row=form(page);row.locator('[data-part="function-kind"]').select_option(mode)
        row.locator('[data-part="function-name"]').fill(name);row.locator('[data-part="return-type"]').select_option(returns)
        for index,(param,kind) in enumerate(params):
            row.locator(f'[data-parameter-name="{index}"]').fill(param);row.locator(f'[data-parameter-type="{index}"]').select_option(kind)
        row.locator('[data-part="function-source"]').fill(text);return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def ready(page):page.wait_for_function("""()=>document.querySelector('.field[data-field="function:new"] [data-part="function-name"]').value===''""")
    def confirm(page,target,name,value):confirmed(page,target,name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def propose(page,token,target,field_name,version=0):
        return page.evaluate("""async ([token,id,field,version])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
            body:JSON.stringify({id,field,version})});return [response.status,(await response.json().catch(()=>({}))).code??null]}""",
            [token,target,field_name,version])
    def graph_check(graph,name):
        assert graph["feature"]==id(name) and graph["profile"]=="sync-acyclic-nested-v1"
        assert graph["entry"]=="result" and graph["edges"]==[{"from":"result","to":"exit:return","port":"next"}]
        assert graph["exits"]=={"return":None if name=="Pulse" else {"node":"result"}}
        assert len(graph["nodes"])==1 and graph["nodes"][0]["id"]=="result" and graph["nodes"][0]["kind"]=="code"
        expected_args={"Compute":{"value":{"input":"value"},"enabled":{"input":"enabled"}},"Label":{"name":{"input":"name"}},"Toggle":{},"Pulse":{}}
        assert graph["nodes"][0]["arguments"]==expected_args[name]
        assert graph["nodes"][0]["implementation"]==f"overlay-function-{name}.node.json"
    def opened(page,name,text,writer=True):
        open_id(page,id(name));confirm(page,id(name),"$contract",signatures[name])
        assert field(page,id(name),"$contract").locator("input").is_disabled()
        body=id(name+"_Body");open_id(page,body)
        assert page.locator(f'.window[data-id="{body}"]').get_attribute("data-kind")=="blueprint"
        graph_check(json.loads(field(page,body,"$graph").locator("textarea").input_value()),name)
        assert field(page,body,"$graph").locator("textarea").is_disabled()
        assert field(page,body,"body:common").count()==0
        assert field(page,body,"insert:result:exit:return").locator("textarea").is_disabled()==(not writer)
        assert field(page,body,"$serial-group").count()==1
        confirm(page,body,node,text)
        assert field(page,body,node).locator("textarea").is_disabled()==(not writer)
    def inspect(revision):
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        assert review["sourceApproval"] and {row["id"]:row["signature"] for row in review["functionDeclarations"]}=={id(name):sig for name,sig in signatures.items()}
        assert all(row["sourceKind"]=="blueprint" and row["caller"]==caller for row in review["functionDeclarations"])
        assert any(change["target"]["fieldId"]==node and change["target"]["objectId"]==id("Compute_Body") for change in review["changes"])
        return review["sourceApproval"]
    def command(revision,digest,run=True):
        args=[dotnet,str(dll),"--run-overlay-approved-test" if run else "--build-overlay-approved-test",str(store),str(revision),approval,"portable"]
        if digest:args.append(digest)
        return subprocess.run(args,capture_output=True,text=True,timeout=180,env=build_env)
    def build(revision,texts,lines):
        before=snapshot(store);digest=inspect(revision)
        result=command(revision,digest);assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==lines,receipt["stdout"]
            out=Path(receipt["output"]);manifest=(out/"project.cproj").read_text(encoding="utf-8")
            for name,signature in signatures.items():
                feature=(out/f"overlay-function-{name}.celem").read_text(encoding="utf-8")
                implementation=(out/f"overlay-function-{name}-body.celem").read_text(encoding="utf-8")
                assert f"function {id(name)} {signature}" in feature
                assert f'blueprint common "overlay-function-{name}.graph.json";' in implementation
                assert f'element {name} function "overlay-function-{name}.celem";' in manifest
                assert f'element {name}_Body implementation "overlay-function-{name}-body.celem";' in manifest
                graph_check(json.loads((out/f"overlay-function-{name}.graph.json").read_text(encoding="utf-8")),name)
                record=json.loads((out/f"overlay-function-{name}.node.json").read_text(encoding="utf-8"))
                assert record["node"]=="result" and record["source"]==texts[name] and record["definitionHash"]
                lower=json.loads(subprocess.check_output([dotnet,str(dll),"--lower-overlay-blueprint-test",str(store),str(revision),id(name+"_Body")]))
                assert lower["nodes"]==["result"] and lower["bodyHash"]
            assert snapshot(store)==before and snapshot(offline)==original
            return receipt
        except:
            shutil.rmtree(receipt["output"]);raise
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"]);d,limited=enter(url,tokens["limited"])
            try:
                for page in (p,q,r):open_id(page,caller)
                assert form(r).locator('[data-part="function-kind"]').is_disabled()
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                posts=[];notices=[]
                for page in (p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                before=snapshot(store)
                x=draft(p,"Compute",[("value","int"),("enabled","bool")],"int",initial)
                y=draft(q,"Compute",[("value","int")],"int","return value;",mode="csharp")
                assert not posts;save(x);y.get_by_role("button",name="반박").wait_for()
                assert propose(q,tokens["writerB"],caller,"function:create:Compute")==[409,"active_target_conflict"]
                y.get_by_role("button",name="반박").click();x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert x.locator('[data-part="function-source"]').input_value()==initial and y.locator('[data-part="function-source"]').input_value()=="return value;"
                y.get_by_role("button",name="초안 취소").click();y=draft(q,"Label",[("name","string")],"string")
                save(x);save(y);ready(p);ready(q)
                x=draft(p,"Toggle",[],"bool");y=draft(q,"Pulse",[],"void")
                save(x);save(y);ready(p);ready(q)
                for name in signatures:
                    opened(r,name,initial_text[name],False)
                    assert limited.locator(f'#objects option[value="{id(name+"_Body")}"]').count()==0
                opened(p,"Compute",initial,True);opened(q,"Label",'return "";',True)
                assert propose(p,tokens["writerA"],id("Compute_Body"),"$graph",1)[0]==403
                assert propose(r,tokens["reader"],id("Compute_Body"),node,1)[0]==403
                assert propose(p,tokens["writerA"],caller,"function:create:Compute")==[409,"stale_revision"]
                assert propose(p,tokens["writerA"],caller,"function:create-blueprint:Compute")==[409,"stale_revision"]
                proposal=next(event for event in notices if event.get("kind")=="proposal" and event.get("field")=="function:create-blueprint:Compute")
                assert {(item["id"],item["field"]) for item in proposal["affected"]}=={
                    (caller,"function:create-blueprint:Compute"),(id("Compute"),"$contract"),(id("Compute_Body"),"$graph"),(id("Compute_Body"),node),(caller,"import:Compute"),(id("Compute"),"$declaration")}
                assert all(set(item)=={"id","field","version"} for item in proposal["affected"])
                assert all(set(body)=={"id","field","version"} for route,body in posts if route=="propose")
                assert all("value" not in event for event in notices if event.get("kind")=="proposal")
                row=field(p,caller,"body:common");row.locator("textarea").fill(main);save(row);confirm(r,caller,"body:common",main)
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close();d.close()
        offline=root/"created-blueprint-offline";source.rename(offline)
        receipt=build(5,initial_text,["compute=14","skip=0","label=","flag=False"])
        try:
            with server(source,store,resume=True) as (url,tokens,trace):
                a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
                try:
                    for name in signatures:opened(r,name,initial_text[name],False)
                    opened(p,"Compute",initial);opened(q,"Label",initial_text["Label"])
                    posts=[]
                    for page in(p,q):page.on("request",lambda req:posts.append(req.post_data_json) if req.method=="POST" else None)
                    x=field(p,id("Compute_Body"),node);y=field(q,id("Label_Body"),node)
                    x.locator("textarea").fill(changed);y.locator("textarea").fill(label_changed)
                    assert not posts;save(x);save(y);confirm(r,id("Compute_Body"),node,changed);confirm(r,id("Label_Body"),node,label_changed)
                    assert propose(p,tokens["writerA"],id("Compute_Body"),node,1)==[409,"stale_revision"]
                finally:a.close();b.close();c.close()
            edited=build(7,edited_text,["compute=17","skip=-1","label=hello!","flag=False"])
            try:
                with server(source,store,resume=True) as (url,tokens,trace):
                    a,p=enter(url,tokens["writerA"])
                    try:
                        opened(p,"Compute",changed);opened(p,"Label",label_changed)
                        row=field(p,id("Compute_Body"),node);row.locator("textarea").fill("return DefinitelyMissingSymbol;");save(row)
                        confirm(p,id("Compute_Body"),node,"return DefinitelyMissingSymbol;")
                    finally:a.close()
                bad=command(8,inspect(8),False)
                assert bad.returncode!=0 and "error CS" in bad.stderr,(bad.stderr,bad.stdout)
                old=subprocess.run(edited["report"]["run"],capture_output=True,text=True,timeout=30,check=True)
                assert old.stdout==edited["stdout"] and snapshot(offline)==original
                with server(source,store,resume=True) as (url,tokens,trace):
                    a,p=enter(url,tokens["writerA"])
                    try:
                        opened(p,"Compute","return DefinitelyMissingSymbol;");row=field(p,id("Compute_Body"),node)
                        row.locator("textarea").fill(changed);save(row);confirm(p,id("Compute_Body"),node,changed)
                    finally:a.close()
                final=build(9,edited_text,["compute=17","skip=-1","label=hello!","flag=False"]);shutil.rmtree(final["output"])
            finally:shutil.rmtree(edited["output"])
        finally:shutil.rmtree(receipt["output"])
        import struct
        raw=(store/"confirmed.journal").read_bytes();offset=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while offset<len(raw):
            size,inverse=struct.unpack_from("<ii",raw,offset);assert inverse==~size
            commits.append(json.loads(raw[offset+8:offset+8+size]));offset+=size+40
        assert [commit["Revision"] for commit in commits]==list(range(1,10))
        for commit in commits[:4]:
            changes=commit["Changes"];name=changes[0]["Target"]["FieldId"].split(":")[-1]
            assert [(row["Target"]["ObjectId"],row["Target"]["FieldId"]) for row in changes]==[
                (caller,"function:create-blueprint:"+name),(id(name),"$contract"),(id(name+"_Body"),"$graph"),(id(name+"_Body"),node),(caller,"import:"+name)]
            assert all(row["BaseVersion"]==0 for row in changes)
        print("PASS created native typed Blueprint functions: atomic five-target registration, default entry/return graph, cross-kind conflict, independent node edits, permissions, restart, actual Build/Run and failed compile retention")
    finally:browser.close()


def created_blueprint_structure_acceptance(root,pw):
    global approval
    source=root/"created-structure-source";store=root/"created-structure-store"
    scratch=root/"created-structure-builds";scratch.mkdir()
    env={**os.environ,"TMPDIR":str(scratch),"TEMP":str(scratch),"TMP":str(scratch)}
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj";original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--integrated"]))["approval"]
    def id(name):return "Integrated.App::"+name
    caller=id("StartBody");one=id("Tailone_Body");two=id("Tailtwo_Body");group="$serial-group";first_slot="insert:result:exit:return"
    first='Console.WriteLine("one A"); return;';second='Console.WriteLine("one B"); return;'
    first_edit='Console.WriteLine("one A edited"); return;';second_edit='Console.WriteLine("one B edited"); return;'
    other='Console.WriteLine("two A"); return;';other_edit='Console.WriteLine("two A edited"); return;'
    main='Console.WriteLine("one=" + calls.Tailone.Invoke(10)); Console.WriteLine("two=" + calls.Tailtwo.Invoke(10)); return 0;'
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
        page.locator("#workspace").wait_for();return context,page
    def open_id(page,target):
        page.locator(f'#objects option[value="{target}"]').wait_for(state="attached")
        page.locator("#objects").select_option(target);page.locator("#open").click()
        page.locator(f'.window[data-id="{target}"]').wait_for()
    def create(page,name,text):
        row=field(page,caller,"function:new");row.locator('[data-part="function-kind"]').select_option("blueprint")
        row.locator('[data-part="function-name"]').fill(name);row.locator('[data-parameter-name="0"]').fill("value")
        row.locator('[data-part="function-source"]').fill(text);return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,target,name,value):confirmed(page,target,name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def graph(page,target):
        return page.evaluate("""id=>{const saved=windows.get(id).fields.get('$graph').saved;return {revision:saved.graphRevision,graph:saved.graph}}""",target)
    def wait_graph(page,target,revision):
        page.wait_for_function("""([id,revision])=>windows.get(id)?.fields.get('$graph').saved.graphRevision===revision""",arg=[target,revision])
        return graph(page,target)
    def ids(view):return [node["id"] for node in view["graph"]["nodes"]]
    def check(view,ordered):
        assert ids(view)==["result",*ordered]
        assert view["graph"]["entry"]=="result" and view["graph"]["exits"]=={"return":{"node":"result"}}
        assert view["graph"]["nodes"][0]["arguments"]=={"value":{"input":"value"}}
        assert [(edge["from"],edge["to"],edge["port"]) for edge in view["graph"]["edges"]]==list(zip(["result",*ordered],[*ordered,"exit:return"],["next"]*(1+len(ordered))))
    def input_save(page,target,name,value):
        row=field(page,target,name);row.locator("textarea").fill(value);save(row)
    def toggle(page,target,name,present,button):
        row=field(page,target,name);row.locator("select").select_option("true" if present else "false")
        row.get_by_role("button",name=button,exact=True).click()
    def propose(page,token,target,name,version=0):
        return page.evaluate("""async ([token,id,field,version])=>{const response=await fetch('/api/propose',{method:'POST',
          headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify({id,field,version})});return response.status}""",
          [token,target,name,version])
    def build(revision,lines,expected_one,expected_two):
        before=snapshot(store)
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable",review["sourceApproval"]],
            capture_output=True,text=True,timeout=180,env=env)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==lines,receipt["stdout"]
            out=Path(receipt["output"])
            for name,target,expected in (("Tailone",one,expected_one),("Tailtwo",two,expected_two)):
                rebuilt=json.loads((out/f"overlay-function-{name}.graph.json").read_text(encoding="utf-8"))
                check({"graph":rebuilt},expected)
                lower=json.loads(subprocess.check_output([dotnet,str(dll),"--lower-overlay-blueprint-test",str(store),str(revision),target]))
                assert lower["nodes"]==["result",*expected]
            # Even when hidden by group removal, the latest authored
            # records survive reconstruction and replay.
            for name,text in ((first_node,first_edit),(second_node,second_edit),(other_node,other_edit)):
                record=json.loads((out/f"overlay-cell-{name}.node.json").read_text(encoding="utf-8"))
                assert record["node"]==name and record["source"]==text
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                for page in(p,q,r):open_id(page,caller)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                x=create(p,"Tailone","return value + 1;");y=create(q,"Tailtwo","return value * 2;")
                save(x);save(y)
                for target in (one,two):r.locator(f'#objects option[value="{target}"]').wait_for(state="attached")
                open_id(p,one);open_id(q,two);open_id(r,one);open_id(r,two)
                for page,target in ((p,one),(q,two)):
                    assert "blueprint-structure" in page.locator(f'#objects option[value="{target}"]').get_attribute("title")
                    check(wait_graph(page,target,1),[])
                    assert field(page,target,"$graph").locator("textarea").is_disabled()
                assert field(r,one,first_slot).locator("textarea").is_disabled()
                assert propose(p,tokens["writerA"],one,"cell:presence:result")==403
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                x=field(p,one,first_slot);y=field(q,two,first_slot)
                x.locator("textarea").fill(first);y.locator("textarea").fill(other)
                assert not posts;save(x);save(y)
                confirm(r,one,first_slot,first);confirm(r,two,first_slot,other)
                first_node=ids(wait_graph(r,one,2))[-1];other_node=ids(wait_graph(r,two,2))[-1]
                assert first_node!=other_node
                next_slot=f"insert:{first_node}:exit:return"
                field(p,one,next_slot).locator("textarea").wait_for()
                input_save(p,one,next_slot,second);confirm(r,one,next_slot,second)
                second_node=ids(wait_graph(r,one,3))[-1];assert second_node not in (first_node,other_node)
                check(graph(r,one),[first_node,second_node]);check(graph(r,two),[other_node])
                input_save(p,one,"node:"+first_node,first_edit);confirm(r,one,"node:"+first_node,first_edit)
                input_save(p,one,"node:"+second_node,second_edit);confirm(r,one,"node:"+second_node,second_edit)
                toggle(p,one,"cell:presence:"+first_node,False,"셀 삭제 저장")
                confirmed(r,one,"cell:presence:"+first_node,"셀 제거");check(wait_graph(r,one,4),[second_node])
                assert field(p,one,"node:"+first_node).locator("textarea").is_disabled()
                input_save(p,caller,"body:common",main);confirm(r,caller,"body:common",main)
                open_id(q,one)
                draft=field(q,one,"node:"+second_node);draft.locator("textarea").fill("return;")
                before=snapshot(store);before_posts=len(posts)
                toggle(p,one,group,False,"부수 효과 셀 그룹 삭제 저장")
                field(q,one,group).get_by_role("button",name="반박").wait_for()
                field(q,one,group).get_by_role("button",name="반박").click()
                field(p,one,group).locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and draft.locator("textarea").input_value()=="return;"
                assert not any(route=="submit" for route,body in posts[before_posts:])
                draft.get_by_role("button",name="초안 취소").click()
                other_row=field(q,two,"node:"+other_node);other_row.locator("textarea").fill(other_edit)
                view_two=graph(r,two)
                field(p,one,group).get_by_role("button",name="부수 효과 셀 그룹 삭제 저장",exact=True).click();confirmed(r,one,group,"부수 효과 셀 그룹 제거");check(wait_graph(r,one,5),[])
                assert graph(r,two)==view_two and other_row.locator("textarea").input_value()==other_edit
                save(other_row);confirm(r,two,"node:"+other_node,other_edit)
                assert graph(r,two)==view_two
                assert all(set(body)<= {"id","field","version","basis"} for route,body in posts if route=="propose")
                assert all("value" not in event and all(item["id"]==event["id"] for item in event.get("affected",[]))
                    for event in notices if event.get("kind")=="proposal" and event.get("id") in (one,two))
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"created-structure-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,one);open_id(p,two);check(wait_graph(p,one,5),[]);check(wait_graph(p,two,2),[other_node])
                confirm(p,one,"node:"+first_node,first_edit);confirm(p,one,"node:"+second_node,second_edit)
                assert field(p,one,"node:"+second_node).locator("textarea").is_disabled()
                assert propose(p,tokens["writerA"],one,"node:"+second_node,2)==409
            finally:a.close()
        build(11,["one=11","two A edited","two=20"],[],[other_node])
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"])
            try:
                for page in(p,q):open_id(page,one);open_id(page,two)
                toggle(p,one,group,True,"그룹 Undo 저장");confirmed(q,one,group,"부수 효과 셀 그룹 포함");check(wait_graph(q,one,6),[second_node])
                toggle(p,one,"cell:presence:"+first_node,True,"셀 Undo 저장");confirmed(q,one,"cell:presence:"+first_node,"셀 포함")
                check(wait_graph(q,one,7),[first_node,second_node]);check(graph(q,two),[other_node])
            finally:a.close();b.close()
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,one);open_id(p,two);check(wait_graph(p,one,7),[first_node,second_node]);check(wait_graph(p,two,2),[other_node])
            finally:a.close()
        build(13,["one A edited","one B edited","one=11","two A edited","two=20"],[first_node,second_node],[other_node])
        import struct
        raw=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(raw):
            size,inverse=struct.unpack_from("<ii",raw,pos);assert inverse==~size
            commits.append(json.loads(raw[pos+8:pos+8+size]));pos+=40+size
        assert len(commits)==13
        group_commits=[commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]==group]
        assert len(group_commits)==2 and all(len(commit["Changes"])==1 for commit in group_commits)
        print("PASS created Blueprint serial structural scope: multiple typed side-effect insertion/edit, individual and grouped deletion/Undo, target-only conflict, independent graph, restart and native Build/Run")
    finally:browser.close()


def dynamic_blueprint_edges_acceptance(root,pw):
    global approval
    source=root/"dynamic-edges-source";store=root/"dynamic-edges-store"
    scratch=root/"dynamic-edges-builds";scratch.mkdir()
    env={**os.environ,"TMPDIR":str(scratch),"TEMP":str(scratch),"TMP":str(scratch)}
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj";original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--integrated"]))["approval"]
    def id(name):return "Integrated.App::"+name
    caller=id("StartBody");created=id("Dynamic_Body");imported=id("FirstBody");independent=id("SecondBody")
    first_slot="insert:result:exit:return";texts={}
    text=lambda label:f'Console.WriteLine("{label}"); return;'
    main='Console.WriteLine("dynamic=" + calls.Dynamic.Invoke(10)); Console.WriteLine("first=" + calls.First.Invoke()); Console.WriteLine("second=" + calls.Second.Invoke()); return 0;'
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
        page.locator("#workspace").wait_for();return context,page
    def open_id(page,target):
        page.locator(f'#objects option[value="{target}"]').wait_for(state="attached")
        page.locator("#objects").select_option(target);page.locator("#open").click()
        page.locator(f'.window[data-id="{target}"]').wait_for()
    def graph(page,target):
        return page.evaluate("""([id,key])=>{const saved=windows.get(id).fields.get(key).saved;return {revision:saved.graphRevision,graph:saved.graph}}""",
            [target,"$graph" if target==created else "group"])
    def wait_graph(page,target,revision):
        page.wait_for_function("""([id,key,revision])=>windows.get(id)?.fields.get(key).saved.graphRevision===revision""",
            arg=[target,"$graph" if target==created else "group",revision])
        return graph(page,target)
    def order(view):
        graph=view["graph"];edges={edge["from"]:edge["to"] for edge in graph["edges"]};out=[];node=graph["entry"]
        while node!="exit:return":
            assert node not in out;out.append(node);node=edges[node]
        return out
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,target,field_name,value):confirmed(page,target,field_name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def draft(page,target,slot,label):
        row=field(page,target,slot);row.locator("textarea").fill(text(label));return row
    def insert(page,reader,target,from_,to,label,revision):
        slot=f"insert:{from_}:{to}";row=draft(page,target,slot,label);save(row);confirm(reader,target,slot,text(label))
        view=wait_graph(reader,target,revision)
        node=next(edge["to"] for edge in view["graph"]["edges"] if edge["from"]==from_)
        texts[node]=text(label);return node
    def propose(page,token,target,slot,version=0,basis=None):
        body={"id":target,"field":slot,"version":version}
        if basis is not None:body["basis"]=basis
        return page.evaluate("""async ([token,body])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify(body)});
            return [response.status,(await response.json().catch(()=>({}))).code??null]}""",[token,body])
    def presence(page,target,node,present):
        row=field(page,target,"cell:presence:"+node);row.locator("select").select_option("true" if present else "false")
        row.get_by_role("button",name="셀 Undo 저장" if present else "셀 삭제 저장",exact=True).click()
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                for page in(p,q,r):
                    open_id(page,caller);open_id(page,imported);open_id(page,independent)
                independent_view=graph(r,independent)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                form=field(p,caller,"function:new");form.locator('[data-part="function-kind"]').select_option("blueprint")
                form.locator('[data-part="function-name"]').fill("Dynamic");form.locator('[data-parameter-name="0"]').fill("value")
                form.locator('[data-part="function-source"]').fill("return value + 1;");save(form)
                for page in(p,q,r):open_id(page,created)
                assert order(wait_graph(r,created,1))==["result"]
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                aa=insert(p,r,created,"result","exit:return","A",2)
                assert propose(p,tokens["writerA"],created,first_slot)==[409,"stale_revision"]
                # The actual left and right split edges can be negotiated
                # concurrently in the same graph, not just appended.
                left=f"insert:result:{aa}";right=f"insert:{aa}:exit:return"
                before_posts=len(posts);x=draft(p,created,left,"B");y=draft(q,created,right,"C")
                assert len(posts)==before_posts;save(x);save(y)
                confirm(r,created,left,text("B"));confirm(r,created,right,text("C"))
                view=wait_graph(r,created,4);bb,cc=order(view)[1],order(view)[3]
                assert order(view)==["result",bb,aa,cc]
                texts[bb]=text("B");texts[cc]=text("C")
                # Captured endpoint versions make a draft stale across
                # removal/Undo even when the same edge becomes visible again.
                stale_slot=f"insert:{bb}:{aa}";stale=draft(q,created,stale_slot,"STALE")
                presence(p,created,aa,False)
                field(q,created,"cell:presence:"+aa).get_by_role("button",name="승인").click()
                confirmed(r,created,"cell:presence:"+aa,"셀 제거")
                assert order(wait_graph(r,created,5))==["result",bb,cc]
                assert field(q,created,stale_slot).locator("textarea").is_disabled()
                assert propose(p,tokens["writerA"],created,f"insert:{bb}:{cc}")[0]==403
                presence(p,created,aa,True)
                field(q,created,"cell:presence:"+aa).get_by_role("button",name="승인").click()
                confirmed(r,created,"cell:presence:"+aa,"셀 포함")
                assert order(wait_graph(r,created,6))==["result",bb,aa,cc]
                before=snapshot(store);save(stale);stale.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                assert snapshot(store)==before and stale.locator("textarea").input_value()==text("STALE")
                stale.get_by_role("button",name="초안 취소").click()
                dd=insert(p,r,created,cc,"exit:return","D",7)
                ee=insert(q,r,created,"result",bb,"E",8)
                ff=insert(p,r,created,cc,dd,"F",9)
                expected_created=["result",ee,bb,aa,cc,ff,dd]
                assert order(graph(r,created))==expected_created and len(expected_created)-1==6
                assert graph(r,created)["graph"]["exits"]=={"return":{"node":"result"}}
                assert graph(r,created)["graph"]["nodes"][0]["arguments"]=={"value":{"input":"value"}}
                # Original imported graph uses exactly the same split-edge
                # mechanism after its admitted invariant root edge.
                pp=insert(p,r,imported,"after","exit:return","P",2)
                left=f"insert:after:{pp}";right=f"insert:{pp}:exit:return"
                x=draft(p,imported,left,"Q");y=draft(q,imported,right,"R");save(x);save(y)
                confirm(r,imported,left,text("Q"));confirm(r,imported,right,text("R"))
                view=wait_graph(r,imported,4);ordered=order(view)
                qq,rr=ordered[-3],ordered[-1];texts[qq]=text("Q");texts[rr]=text("R")
                expected_imported=["before","group","after",qq,pp,rr];assert ordered==expected_imported
                # Existing compound delete/Undo still preserves the new
                # root cells and original return source.
                row=field(p,imported,"group");row.locator("select").select_option("false");row.get_by_role("button",name="복합 셀 삭제 저장").click()
                confirmed(r,imported,"group","복합 셀 제거");assert order(wait_graph(r,imported,5))==["before","after",qq,pp,rr]
                row.locator("select").select_option("true");row.get_by_role("button",name="그룹 Undo 저장").click()
                confirmed(r,imported,"group","복합 셀 포함");assert order(wait_graph(r,imported,6))==expected_imported
                assert graph(r,independent)==independent_view
                row=field(p,caller,"body:common");row.locator("textarea").fill(main);save(row);confirm(r,caller,"body:common",main)
                assert all(set(body)<= {"id","field","version","basis"} for route,body in posts if route=="propose")
                assert all("value" not in event and all(item["id"]==event["id"] for item in event.get("affected",[]))
                    for event in notices if event.get("kind")=="proposal" and event.get("id") in (created,imported))
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"dynamic-edges-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                for target in(created,imported,independent):open_id(p,target)
                assert order(wait_graph(p,created,9))==expected_created
                assert order(wait_graph(p,imported,6))==expected_imported
                assert graph(p,independent)==independent_view
                for node in expected_created[1:]:confirm(p,created,"node:"+node,texts[node])
                for node in expected_imported[3:]:confirm(p,imported,"node:"+node,texts[node])
            finally:a.close()
        # One creation, nine insertions, two presence changes, two
        # compound changes, one caller body save.
        revision=15
        before=snapshot(store)
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable",review["sourceApproval"]],
            capture_output=True,text=True,timeout=180,env=env)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==["E","B","A","C","F","D","dynamic=11","Q","P","R","first=11","second=11"],receipt["stdout"]
            out=Path(receipt["output"])
            native_created=json.loads((out/"overlay-function-Dynamic.graph.json").read_text(encoding="utf-8"))
            native_imported=json.loads((out/"alpha/graph.json").read_text(encoding="utf-8"))
            assert order({"graph":native_created})==expected_created and order({"graph":native_imported})==expected_imported
            for directory,order_ids in ((out,expected_created[1:]),(out/"alpha",expected_imported[3:])):
                for node in order_ids:
                    record=json.loads((directory/f"overlay-cell-{node}.node.json").read_text(encoding="utf-8"))
                    assert record["source"]==texts[node] and record["node"]==node
            for target in (created,imported):
                lower=json.loads(subprocess.check_output([dotnet,str(dll),"--lower-overlay-blueprint-test",str(store),str(revision),target]))
                assert all(node in lower["nodes"] for node in (expected_created if target==created else expected_imported[3:]))
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
        print("PASS dynamic Blueprint serial edges: six created cells, imported split edges, concurrent distinct positions, stale edge basis and bypass refusal, replay and native Build/Run")
    finally:browser.close()


def native_compound_creation_acceptance(root,pw):
    global approval
    source=root/"native-compound-source";store=root/"native-compound-store"
    scratch=root/"native-compound-builds";scratch.mkdir()
    env={**os.environ,"TMPDIR":str(scratch),"TEMP":str(scratch),"TMP":str(scratch)}
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj";original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--integrated"]))["approval"]
    def id(name):return "Integrated.App::"+name
    caller=id("StartBody");created=id("Compose_Body");imported=id("FirstBody");independent=id("SecondBody")
    texts={};text=lambda label:f'Console.WriteLine("{label}"); return;'
    main='Console.WriteLine("compose=" + calls.Compose.Invoke(10)); Console.WriteLine("first=" + calls.First.Invoke()); Console.WriteLine("second=" + calls.Second.Invoke()); return 0;'
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
        page.locator("#workspace").wait_for();return context,page
    def open_id(page,target):
        page.locator(f'#objects option[value="{target}"]').wait_for(state="attached")
        page.locator("#objects").select_option(target);page.locator("#open").click()
        page.locator(f'.window[data-id="{target}"]').wait_for()
    def graph(page,target):
        return page.evaluate("""([id,key])=>{const saved=windows.get(id).fields.get(key).saved;return {revision:saved.graphRevision,graph:saved.graph}}""",
            [target,"$graph" if target==created else "group"])
    def wait_graph(page,target,revision):
        page.wait_for_function("""([id,key,revision])=>windows.get(id)?.fields.get(key).saved.graphRevision===revision""",
            arg=[target,"$graph" if target==created else "group",revision])
        return graph(page,target)["graph"]
    def order(graph):
        edges={edge["from"]:edge["to"] for edge in graph["edges"]};result=[];node=graph["entry"]
        while node!="exit:return":
            assert node not in result;result.append(node);node=edges[node]
        return result
    def compound(graph,name=None):
        return next(node for node in graph["nodes"] if node.get("intent")=="Inserted compound cell" and (name is None or node["id"]==name))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,target,name,value):confirmed(page,target,name,"확정값 "+json.dumps(value,ensure_ascii=False,separators=(",",":")))
    def compound_draft(page,target,slot,first,second):
        row=field(page,target,slot);row.locator('[data-part="insert-kind"]').select_option("compound")
        row.locator('[data-part="compound-first"]').fill(first);row.locator('[data-part="compound-second"]').fill(second);return row
    def source_edit(page,target,key,value):
        row=field(page,target,"node:"+key);row.locator("textarea").fill(value);return row
    def group_save(page,target,name,present):
        row=field(page,target,"cell:presence:"+name);row.locator("select").select_option("true" if present else "false")
        row.get_by_role("button",name="그룹 Undo 저장" if present else "복합 셀 삭제 저장",exact=True).click()
    def raw_propose(page,token,target,slot,version=0):
        return page.evaluate("""async ([token,id,field,version])=>{const response=await fetch('/api/propose',{method:'POST',
            headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
            body:JSON.stringify({id,field,version})});return response.status}""",[token,target,slot,version])
    def build(revision,lines,present):
        before=snapshot(store)
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable",review["sourceApproval"]],
            capture_output=True,text=True,timeout=180,env=env)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==lines,receipt["stdout"]
            out=Path(receipt["output"])
            cg=json.loads((out/"overlay-function-Compose.graph.json").read_text(encoding="utf-8"))
            ig=json.loads((out/"alpha/graph.json").read_text(encoding="utf-8"))
            assert order(cg)==(["result",group,outside] if present else ["result",outside])
            assert cg["exits"]=={"return":{"node":"result"}}
            assert cg["nodes"][0]["arguments"]=={"value":{"input":"value"}}
            assert order(ig)==["before","group","after",import_group]
            if present:
                child=compound(cg,group)["graph"]
                assert order(child)==["first",mid,"second",tail]
                assert order(compound(child,mid)["graph"])==["first",leaf,"second"]
            assert order(compound(ig,import_group)["graph"])==["first",import_mid,"second"]
            for directory,records in ((out,created_records),(out/"alpha",imported_records)):
                for key,file in records.items():
                    record=json.loads((directory/file).read_text(encoding="utf-8"))
                    assert record["source"]==texts[key] and record["node"]==key.split("/")[-1] and record["definitionHash"]
            for target in (created,imported):
                lower=json.loads(subprocess.check_output([dotnet,str(dll),"--lower-overlay-blueprint-test",str(store),str(revision),target]))
                if target==created:
                    assert any(node==inner_first for node in lower["nodes"])==present
                    assert any(node==inner_leaf for node in lower["nodes"])==present
                    assert outside in lower["nodes"]
                else:assert import_group+"/first" in lower["nodes"] and import_group+"/"+import_mid in lower["nodes"]
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                for page in(p,q,r):
                    open_id(page,caller);open_id(page,imported);open_id(page,independent)
                independent_view=graph(r,independent)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                form=field(p,caller,"function:new");form.locator('[data-part="function-kind"]').select_option("blueprint")
                form.locator('[data-part="function-name"]').fill("Compose");form.locator('[data-parameter-name="0"]').fill("value")
                form.locator('[data-part="function-source"]').fill("return value + 1;");save(form)
                for page in(p,q,r):open_id(page,created)
                posts=[];notices=[]
                for page in(p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                slot="insert:result:exit:return";x=compound_draft(p,created,slot,text("A"),text("B"))
                y=field(q,created,slot);y.locator("textarea").fill("return;")
                assert not posts;before=snapshot(store);save(x)
                y.get_by_role("button",name="반박").click();x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert x.locator('[data-part="compound-second"]').input_value()==text("B") and y.locator("textarea").input_value()=="return;"
                y.get_by_role("button",name="초안 취소").click();save(x)
                value={"kind":"compound","children":[text("A"),text("B")]}
                confirm(r,created,slot,value)
                cg=wait_graph(r,created,2);group=compound(cg)["id"]
                assert order(cg)==["result",group] and order(compound(cg,group)["graph"])==["first","second"]
                assert compound(cg,group)["signature"]=={"args":[],"return":"void"}
                first=group+"/first";second=group+"/second"
                confirm(r,created,"node:"+first,text("A"));confirm(r,created,"node:"+second,text("B"))
                assert field(r,created,"node:"+first).locator("textarea").is_disabled()
                assert field(p,created,"node:"+group).count()==0
                assert raw_propose(p,tokens["writerA"],created,slot)==409
                # Initial children are independent targets, despite sharing
                # the same compound presence guard.
                x=source_edit(p,created,first,text("A edited"));y=source_edit(q,created,second,text("B edited"));save(x);save(y)
                confirm(r,created,"node:"+first,text("A edited"));confirm(r,created,"node:"+second,text("B edited"))
                texts[first]=text("A edited");texts[second]=text("B edited")
                mid_slot=f"insert:{group}/first:{group}/second";tail_slot=f"insert:{group}/second:{group}/exit:return"
                x=compound_draft(p,created,mid_slot,text("inner A"),text("inner B"));y=field(q,created,tail_slot)
                y.locator("textarea").fill(text("tail"));save(x);save(y)
                confirm(r,created,mid_slot,{"kind":"compound","children":[text("inner A"),text("inner B")]})
                confirm(r,created,tail_slot,text("tail"))
                child=compound(wait_graph(r,created,4),group)["graph"];ordered=order(child);mid,tail=ordered[1],ordered[-1]
                assert ordered==["first",mid,"second",tail]
                nested=group+"/"+mid
                inner_first=nested+"/first";inner_second=nested+"/second"
                x=source_edit(p,created,inner_first,text("inner A edited"))
                y=source_edit(q,created,inner_second,text("inner B edited"))
                save(x);save(y)
                confirm(r,created,"node:"+inner_first,text("inner A edited"));confirm(r,created,"node:"+inner_second,text("inner B edited"))
                texts[inner_first]=text("inner A edited");texts[inner_second]=text("inner B edited")
                texts[group+"/"+tail]=text("tail")
                leaf_slot=f"insert:{inner_first}:{inner_second}"
                row=field(p,created,leaf_slot);row.locator('[data-part="compound-first"]').fill(text("leaf"));save(row)
                confirm(r,created,leaf_slot,text("leaf"))
                child=compound(wait_graph(r,created,5),group)["graph"]
                leaf=order(compound(child,mid)["graph"])[1];inner_leaf=nested+"/"+leaf
                texts[inner_leaf]=text("leaf edited")
                save(source_edit(p,created,inner_leaf,text("leaf edited")));confirm(r,created,"node:"+inner_leaf,text("leaf edited"))
                # Adjacent root sibling stays executable while group hidden.
                root_slot=f"insert:{group}:exit:return";row=field(p,created,root_slot);row.locator('[data-part="compound-first"]').fill(text("outside"));save(row)
                confirm(r,created,root_slot,text("outside"));cg=wait_graph(r,created,6);outside=order(cg)[-1];texts[outside]=text("outside")
                def records(graph,prefix=""):
                    result={}
                    for node in graph["nodes"]:
                        key=prefix+node["id"]
                        if node.get("kind")=="graph":result.update(records(node["graph"],key+"/"))
                        elif key in texts:result[key]=node["implementation"]
                    return result
                created_records=records(cg)
                # Nested group can be removed/restored without touching outer
                # anchors; all deeper descendants are gated during removal.
                group_save(p,created,nested,False)
                confirmed(r,created,"cell:presence:"+nested,"복합 셀 제거")
                assert order(compound(wait_graph(r,created,7),group)["graph"])==["first","second",tail]
                assert field(r,created,"node:"+inner_leaf).locator("textarea").is_disabled()
                assert raw_propose(p,tokens["writerA"],created,"node:"+inner_first,2)==409
                group_save(p,created,nested,True)
                confirmed(r,created,"cell:presence:"+nested,"복합 셀 포함")
                assert order(compound(compound(wait_graph(r,created,8),group)["graph"],mid)["graph"])==["first",leaf,"second"]
                # Same native compound operation on imported invariant root edge.
                row=compound_draft(q,imported,"insert:after:exit:return",text("import A"),text("import B"));save(row)
                confirm(r,imported,"insert:after:exit:return",{"kind":"compound","children":[text("import A"),text("import B")]})
                ig=wait_graph(r,imported,2);import_group=compound(ig)["id"]
                slot=f"insert:{import_group}/first:{import_group}/second";row=field(q,imported,slot);row.locator('[data-part="compound-first"]').fill(text("import mid"));save(row)
                confirm(r,imported,slot,text("import mid"));ig=wait_graph(r,imported,3);import_mid=order(compound(ig,import_group)["graph"])[1]
                imported_records={import_group+"/"+node["id"]:node["implementation"] for node in compound(ig,import_group)["graph"]["nodes"]}
                texts[import_group+"/first"]=text("import A");texts[import_group+"/second"]=text("import B");texts[import_group+"/"+import_mid]=text("import mid")
                row=field(p,caller,"body:common");row.locator("textarea").fill(main);save(row);confirm(r,caller,"body:common",main)
                # Group/child conflict is local: reject, then explicitly
                # approve while preserving the other client's draft.
                dirty=source_edit(q,created,inner_leaf,"return;")
                old_leaf_basis=q.evaluate("""([id,name])=>{const field=windows.get(id).fields.get(name);return {id,field:name,version:field.saved.version,basis:currentBasis(field)}}""",
                    [created,"node:"+inner_leaf])
                before=snapshot(store);before_posts=len(posts)
                group_save(p,created,group,False);decision=field(q,created,"cell:presence:"+group)
                decision.get_by_role("button",name="반박").click()
                field(p,created,"cell:presence:"+group).locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and dirty.locator("textarea").input_value()=="return;"
                assert not any(route=="submit" for route,body in posts[before_posts:])
                field(p,created,"cell:presence:"+group).get_by_role("button",name="복합 셀 삭제 저장",exact=True).click()
                decision.get_by_role("button",name="승인").click()
                confirmed(r,created,"cell:presence:"+group,"복합 셀 제거")
                assert order(wait_graph(r,created,9))==["result",outside]
                assert dirty.locator("textarea").input_value()=="return;" and dirty.locator("textarea").is_disabled()
                assert raw_propose(p,tokens["writerA"],created,"node:"+first,2)==409
                assert raw_propose(p,tokens["writerA"],created,"node:"+inner_first,2)==409
                assert field(p,created,"cell:presence:"+nested).locator("select").is_disabled()
                assert raw_propose(p,tokens["writerA"],created,"cell:presence:"+nested,2)==409
                assert graph(r,imported)["graph"]==ig and graph(r,independent)==independent_view
                assert all(set(body)<= {"id","field","version","basis"} for route,body in posts if route=="propose")
                proposals=[event for event in notices if event.get("kind")=="proposal" and event.get("id")==created]
                assert all("value" not in event for event in proposals)
                group_notice=next(event for event in proposals if event["field"]=="cell:presence:"+group)
                assert {(item["id"],item["field"]) for item in group_notice["affected"]}.issuperset({(created,"node:"+key) for key in (first,second,inner_first,inner_second,inner_leaf,group+"/"+tail)})
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"native-compound-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,created);open_id(p,imported);assert order(wait_graph(p,created,9))==["result",outside]
                for key in (first,second,inner_first,inner_second,inner_leaf,group+"/"+tail):
                    confirm(p,created,"node:"+key,texts[key]);assert field(p,created,"node:"+key).locator("textarea").is_disabled()
                assert order(compound(graph(p,imported)["graph"],import_group)["graph"])==["first",import_mid,"second"]
            finally:a.close()
        build(17,["outside","compose=11","import A","import mid","import B","first=11","second=11"],False)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"])
            try:
                open_id(p,created);open_id(q,created);group_save(p,created,group,True)
                confirmed(q,created,"cell:presence:"+group,"복합 셀 포함")
                restored=wait_graph(q,created,10);assert order(compound(restored,group)["graph"])==["first",mid,"second",tail]
                assert order(compound(compound(restored,group)["graph"],mid)["graph"])==["first",leaf,"second"]
                for key in (first,second,inner_first,inner_second,inner_leaf,group+"/"+tail):confirm(q,created,"node:"+key,texts[key])
                stale=q.evaluate("""async ([token,body])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify(body)});return {status:response.status,code:(await response.json()).code}}""",
                    [tokens["writerB"],old_leaf_basis])
                assert stale=={"status":409,"code":"stale_revision"},stale
            finally:a.close();b.close()
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,created);assert order(compound(wait_graph(p,created,10),group)["graph"])==["first",mid,"second",tail]
            finally:a.close()
        build(18,["A edited","inner A edited","leaf edited","inner B edited","B edited","tail","outside","compose=11","import A","import mid","import B","first=11","second=11"],True)
        import struct
        raw=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(raw):
            size,inverse=struct.unpack_from("<ii",raw,pos);assert inverse==~size
            commits.append(json.loads(raw[pos+8:pos+8+size]));pos+=40+size
        assert len(commits)==18
        groups=[commit for commit in commits if isinstance(commit["Changes"][0]["Value"],dict) and commit["Changes"][0]["Value"].get("kind")=="compound"]
        assert len(groups)==3 and all(len(commit["Changes"])==3 for commit in groups)
        assert {commit["Changes"][0]["Target"]["ObjectId"] for commit in groups}=={created,imported}
        lifecycle=[commit for commit in commits if commit["Changes"][0]["Target"]["FieldId"]=="cell:presence:"+group]
        assert len(lifecycle)==2 and all(len(commit["Changes"])==1 for commit in lifecycle)
        print("PASS recursive native compound creation: two levels, innermost insertion and sibling edits, descendant overlap, subtree Undo across restart and actual Build/Run")
    finally:browser.close()


def native_call_cell_acceptance(root,pw):
    global approval
    source=root/"call-cell-source";store=root/"call-cell-store"
    scratch=root/"call-cell-builds";scratch.mkdir()
    env={**os.environ,"TMPDIR":str(scratch),"TEMP":str(scratch),"TMP":str(scratch)}
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj"
    def write(name,text):(source/name).write_text(text,encoding="utf-8")
    app="Integrated.App::";lib="Integrated.Lib::"
    bonus=app+"Bonus";external=lib+"Externalfn";caller=app+"StartBody";created=app+"Compose_Body";imported=app+"FirstBody"
    write("bonus.celem",f"function {bonus} (int n) -> int {{ provide {bonus} with {app}BonusBody; }}")
    write("bonus-body.celem",f'implementation {app}BonusBody for {bonus} (int n) -> int {{ body common "bonus.csbody"; }}')
    write("bonus.csbody",'Console.WriteLine("bonus=" + n); return n + 2;')
    write("lib/function.celem",f"function {external} (string label, bool ready, int n) -> int {{ provide {external} with {lib}ExternalBody; }}")
    write("lib/body.celem",f'implementation {lib}ExternalBody for {external} (string label, bool ready, int n) -> int {{ body common "external.csbody"; }}')
    write("lib/external.csbody",'Console.WriteLine("external:" + label + ":" + ready + ":" + n); return n;')
    write("start-body.celem",(source/"start-body.celem").read_text().replace("as Bonus ()","as Bonus (int)").replace("as Externalfn ()","as Externalfn (string, bool, int)"))
    write("start.csbody",'return calls.Bonus.Invoke(2) + calls.Externalfn.Invoke("initial", false, 0);')
    original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--integrated"]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
        page.locator("#workspace").wait_for();return context,page
    def open_id(page,target):
        page.locator(f'#objects option[value="{target}"]').wait_for(state="attached")
        page.locator("#objects").select_option(target);page.locator("#open").click()
        page.locator(f'.window[data-id="{target}"]').wait_for()
    def graph(page,target,revision):
        key="$graph" if target==created else "group"
        page.wait_for_function("([id,key,rev])=>windows.get(id)?.fields.get(key).saved.graphRevision===rev",arg=[target,key,revision])
        return page.evaluate("([id,key])=>windows.get(id).fields.get(key).saved.graph",[target,key])
    def confirm(page,target,name,value):
        confirmed(page,target,name,"확정값 "+json.dumps(value,ensure_ascii=False,separators=(",",":")))
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def call(page,target,slot,feature,bindings):
        row=field(page,target,slot);row.locator('[data-part="insert-kind"]').select_option("call")
        row.locator('[data-part="call-feature"]').select_option(feature)
        for name,binding in bindings.items():
            if "input" in binding:row.locator(f'[data-arg-binding="{name}"]').select_option("input:"+binding["input"])
            else:
                control=row.locator(f'[data-arg-value="{name}"]')
                if isinstance(binding["constant"],bool):control.select_option(str(binding["constant"]).lower())
                else:control.fill(str(binding["constant"]))
        assert row.locator('[data-part="call-return"]').inner_text()=="반환: int (읽기 전용 계약)"
        return row,{"kind":"call","feature":feature,"arguments":bindings}
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                for page in (p,q,r):
                    open_id(page,caller);open_id(page,imported)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                # An imported graph can call an admitted same-pack function;
                # no C# source or node record is needed for a native call.
                imported_slot="insert:after:exit:return"
                row,value=call(p,imported,imported_slot,bonus,{"n":{"constant":4}});save(row)
                confirm(r,imported,imported_slot,value);ig=graph(r,imported,2)
                assert any(node.get("kind")=="call" and node["feature"]==bonus for node in ig["nodes"])
                # The original compound removal uses the already-proved
                # original native removal + the exact invariant insertion.
                group=field(p,imported,"group");group.locator("select").select_option("false")
                group.get_by_role("button",name="복합 셀 삭제 저장",exact=True).click()
                confirmed(r,imported,"group","복합 셀 제거")
                assert any(node.get("kind")=="call" for node in graph(r,imported,3)["nodes"])
                group.locator("select").select_option("true")
                group.get_by_role("button",name="그룹 Undo 저장",exact=True).click()
                confirmed(r,imported,"group","복합 셀 포함")
                assert graph(r,imported,4)==ig
                # New function receipts also publish an immutable contract.
                helper=app+"Helper"
                form=field(p,caller,"function:new")
                form.locator('[data-part="function-name"]').fill("Helper")
                form.locator('[data-part="function-source"]').fill('Console.WriteLine("helper=5"); return 5;');save(form)
                r.locator(f'#objects option[value="{helper}"]').wait_for(state="attached")
                # Create a new typed caller and establish two independent
                # insertion positions. All ordinary edits stay in the journal.
                form=field(p,caller,"function:new");form.locator('[data-part="function-kind"]').select_option("blueprint")
                form.locator('[data-part="function-name"]').fill("Compose");form.locator('[data-parameter-name="0"]').fill("value")
                form.locator('[data-part="function-source"]').fill("return value + 1;");save(form)
                for page in (p,q,r):open_id(page,created)
                slot="insert:result:exit:return";row=field(p,created,slot)
                row.locator("textarea").fill('Console.WriteLine("anchor"); return;');save(row)
                cg=graph(r,created,2);anchor=next(node["id"] for node in cg["nodes"] if node["id"]!="result")
                left=f"insert:result:{anchor}";right=f"insert:{anchor}:exit:return"
                assert field(r,created,left).locator('[data-part="insert-kind"]').is_disabled()
                posts=[];notices=[]
                for page in (p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                x,local=call(p,created,left,bonus,{"n":{"input":"value"}})
                y,dep=call(q,created,right,external,{"label":{"constant":"한글"},"ready":{"constant":True},"n":{"constant":7}})
                assert not posts
                before=snapshot(store)
                peer=field(q,created,left);peer.locator("textarea").fill("return;")
                save(x);peer.get_by_role("button",name="반박").click();x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts)
                assert x.locator('[data-arg-binding="n"]').input_value()=="input:value"
                peer.get_by_role("button",name="초안 취소").click()
                # Exact contract derives server-side; malformed binding and
                # forged signature cannot persist a marker or new source.
                for mutation in ("type","input","signature","feature"):
                    def invalid(route):
                        body=route.request.post_data_json
                        if mutation=="type":body["value"]["arguments"]["n"]={"constant":"wrong"}
                        elif mutation=="input":body["value"]["arguments"]["n"]={"input":"missing"}
                        elif mutation=="signature":body["value"]["signature"]={"args":[],"return":"void"}
                        else:body["value"]["feature"]="Unknown.Pack::Missing"
                        route.continue_(post_data=json.dumps(body))
                    p.route("**/api/submit",invalid);save(x)
                    x.locator(".state").get_by_text("거부 403" if mutation=="feature" else "Invalid field value",exact=False).wait_for()
                    p.unroute("**/api/submit",invalid)
                    assert snapshot(store)==before
                    assert x.locator('[data-arg-binding="n"]').input_value()=="input:value"
                # Calls on distinct edges merge; a separate authored cell
                # can continue to change without rewriting a call record.
                save(x);save(y)
                confirm(r,created,left,local);confirm(r,created,right,dep)
                cg=graph(r,created,4)
                calls=[node for node in cg["nodes"] if node["kind"]=="call"]
                assert [(node["feature"],node["signature"]["return"]) for node in calls]==[(bonus,"int"),(external,"int")]
                assert calls[0]["signature"]["args"]==[{"name":"n","type":"int"}]
                assert calls[0]["arguments"]==local["arguments"] and calls[1]["arguments"]==dep["arguments"]
                assert all("implementation" not in node for node in calls)
                assert all(field(r,created,"node:"+node["id"]).count()==0 for node in calls)
                body=field(p,created,"node:"+anchor);body.locator("textarea").fill('Console.WriteLine("anchor edited"); return;');save(body)
                confirm(r,created,"node:"+anchor,'Console.WriteLine("anchor edited"); return;')
                body=field(p,caller,"body:common")
                main='Console.WriteLine("compose=" + calls.Compose.Invoke(10)); Console.WriteLine("first=" + calls.First.Invoke()); return 0;'
                body.locator("textarea").fill(main);save(body);confirm(r,caller,"body:common",main)
                # Presence is an ordinary grouped/lifecycle target; removal
                # reconnects the edge without damaging the typed result.
                presence=field(p,created,"cell:presence:"+calls[0]["id"])
                presence.locator("select").select_option("false")
                presence.get_by_role("button",name="셀 삭제 저장",exact=True).click()
                confirmed(r,created,"cell:presence:"+calls[0]["id"],"셀 제거")
                assert all(node["id"]!=calls[0]["id"] for node in graph(r,created,5)["nodes"])
                presence.locator("select").select_option("true")
                presence.get_by_role("button",name="셀 Undo 저장",exact=True).click()
                confirmed(r,created,"cell:presence:"+calls[0]["id"],"셀 포함")
                assert graph(r,created,6)==cg
                # Native call inside a generated private compound selects a
                # newly confirmed function contract, not an invented body.
                slot=f"insert:{calls[1]['id']}:exit:return"
                row=field(p,created,slot);row.locator('[data-part="insert-kind"]').select_option("compound")
                row.locator('[data-part="compound-first"]').fill("return;")
                row.locator('[data-part="compound-second"]').fill("return;");save(row)
                cg=graph(r,created,7);compound=next(node for node in cg["nodes"] if node["kind"]=="graph")
                key=compound["id"];nested_slot=f"insert:{key}/first:{key}/second"
                row,value=call(q,created,nested_slot,helper,{})
                save(row);confirm(r,created,nested_slot,value);cg=graph(r,created,8)
                nested=next(node for node in cg["nodes"] if node["id"]==key)
                nested_call=next(node for node in nested["graph"]["nodes"] if node["kind"]=="call")
                assert nested_call["feature"]==helper and nested_call["signature"]["return"]=="int"
                # Same private-frame call can bind the prior private return.
                nested_next=f"insert:{key}/{nested_call['id']}:{key}/second"
                row,value=call(q,created,nested_next,bonus,{"n":{"constant":1}})
                save(row);confirm(r,created,nested_next,value);cg=graph(r,created,9)
                nested=next(node for node in cg["nodes"] if node["id"]==key)
                nested_bonus=next(node for node in nested["graph"]["nodes"] if node.get("feature")==bonus)
                # Per-argument virtual targets preserve old insertion
                # receipts. Bind only exact-type earlier native return pins.
                first_id,second_id=[node["id"] for node in calls]
                first_n="arg:"+first_id+":n";second_n="arg:"+second_id+":n"
                label="arg:"+second_id+":label";flag="arg:"+second_id+":ready";ret="$return-binding"
                def draft_binding(page,name,binding):
                    row=field(page,created,name)
                    choice=row.locator('[data-part="binding-choice"]')
                    if "node" in binding:choice.select_option("node:"+binding["node"])
                    elif "input" in binding:choice.select_option("input:"+binding["input"])
                    else:
                        choice.select_option("constant")
                        value=row.locator('[data-part="binding-value"]')
                        if isinstance(binding["constant"],bool):value.select_option(str(binding["constant"]).lower())
                        else:value.fill(str(binding["constant"]))
                    return row
                def binding_save(page,name,value):
                    row=draft_binding(page,name,value);save(row);confirm(r,created,name,value)
                nested_n=f"arg:{key}/{nested_bonus['id']}:n"
                binding_save(q,nested_n,{"node":nested_call["id"]})
                cg=graph(r,created,10)
                assert field(r,created,second_n).locator('[data-part="binding-choice"]').is_disabled()
                choices=field(p,created,second_n).locator('[data-part="binding-choice"] option').evaluate_all("(items)=>items.map(item=>item.value)")
                assert "node:"+first_id in choices and "node:result" in choices and "node:"+second_id not in choices
                assert "node:"+nested_call["id"] not in choices and "node:"+anchor not in choices
                # A forged future/self or qualified cross-frame return cannot
                # create a graph dependency, even with the correct target.
                before=snapshot(store)
                for invalid_node in (second_id,key+"/"+nested_call["id"]):
                    row=draft_binding(p,second_n,{"constant":99})
                    def invalid_binding(route):
                        body=route.request.post_data_json;body["value"]={"node":invalid_node}
                        route.continue_(post_data=json.dumps(body))
                    p.route("**/api/submit",invalid_binding);save(row)
                    row.locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                    p.unroute("**/api/submit",invalid_binding)
                    assert snapshot(store)==before
                    row.get_by_role("button",name="초안 취소").click()
                binding_save(p,first_n,{"node":"result"})
                # Distinct arguments of the same call merge without leaking
                # draft choices or serializing all argument edits.
                x=draft_binding(p,second_n,{"node":first_id})
                y=draft_binding(q,label,{"constant":"변경"})
                save(x);save(y);confirm(r,created,second_n,{"node":first_id});confirm(r,created,label,{"constant":"변경"})
                binding_save(p,flag,{"constant":False})
                # Same target local decision, then old revision is rejected.
                x=draft_binding(p,label,{"constant":"최종"});y=draft_binding(q,label,{"constant":"초안"})
                old=q.evaluate("""([id,name])=>{const field=windows.get(id).fields.get(name);return {id,field:name,version:field.saved.version,basis:currentBasis(field)}}""",[created,label])
                before=snapshot(store);save(x)
                y.get_by_role("button",name="반박").click();x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before
                save(x);y.get_by_role("button",name="승인").click();confirm(r,created,label,{"constant":"최종"})
                assert y.locator('[data-part="binding-value"]').input_value()=="초안"
                save(y);y.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                y.get_by_role("button",name="초안 취소").click()
                binding_save(p,ret,{"node":second_id})
                linked=graph(r,created,16)
                assert linked["exits"]["return"]=={"node":second_id}
                assert next(node for node in linked["nodes"] if node["id"]==second_id)["arguments"]=={
                    "label":{"constant":"최종"},"ready":{"constant":False},"n":{"node":first_id}}
                # Deleting a producer notifies potential dependent drafts
                # without revealing their proposed binding values.
                dependency=draft_binding(q,second_n,{"constant":123})
                producer=field(p,created,"cell:presence:"+first_id)
                producer.locator("select").select_option("false")
                before=snapshot(store);producer.get_by_role("button",name="셀 삭제 저장",exact=True).click()
                field(q,created,"cell:presence:"+first_id).get_by_role("button",name="반박").click()
                producer.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and dependency.locator('[data-part="binding-value"]').input_value()=="123"
                dependency.get_by_role("button",name="초안 취소").click()
                producer.get_by_role("button",name="셀 삭제 저장",exact=True).click()
                producer.locator(".state").get_by_text("graph_dependency",exact=False).wait_for()
                assert snapshot(store)==before and graph(r,created,16)==linked
                producer.get_by_role("button",name="초안 취소").click()
                # The return also protects its producer and whole serial group.
                returning=field(p,created,"cell:presence:"+second_id)
                returning.locator("select").select_option("false")
                returning.get_by_role("button",name="셀 삭제 저장",exact=True).click()
                returning.locator(".state").get_by_text("graph_dependency",exact=False).wait_for()
                returning.get_by_role("button",name="초안 취소").click()
                serial=field(p,created,"$serial-group");serial.locator("select").select_option("false")
                serial.get_by_role("button",name="부수 효과 셀 그룹 삭제 저장",exact=True).click()
                serial.locator(".state").get_by_text("graph_dependency",exact=False).wait_for()
                assert snapshot(store)==before
                serial.get_by_role("button",name="초안 취소").click()
                # Remove the external return dependency, then the complete
                # group can hide/restore its internal chain atomically.
                binding_save(p,ret,{"node":"result"})
                prior=q.evaluate("""([id,name])=>{const field=windows.get(id).fields.get(name);return {id,field:name,version:field.saved.version,basis:currentBasis(field)}}""",[created,second_n])
                serial.locator("select").select_option("false")
                serial.get_by_role("button",name="부수 효과 셀 그룹 삭제 저장",exact=True).click()
                confirmed(r,created,"$serial-group","부수 효과 셀 그룹 제거")
                hidden=graph(r,created,18);assert [node["id"] for node in hidden["nodes"]]==["result"]
                assert field(p,created,second_n).locator('[data-part="binding-choice"]').is_disabled()
                serial.locator("select").select_option("true")
                serial.get_by_role("button",name="그룹 Undo 저장",exact=True).click()
                confirmed(r,created,"$serial-group","부수 효과 셀 그룹 포함")
                graph(r,created,19)
                confirm(r,created,second_n,{"node":first_id});confirm(r,created,label,{"constant":"최종"})
                stale=q.evaluate("""async ([token,body])=>{const response=await fetch('/api/propose',{method:'POST',
                    headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},
                    body:JSON.stringify(body)});return {status:response.status,code:(await response.json()).code}}""",
                    [tokens["writerB"],prior])
                assert stale=={"status":409,"code":"stale_revision"},stale
                binding_save(p,ret,{"node":second_id});cg=graph(r,created,20)
                assert cg==linked
                assert all(set(body)<={"id","field","version","basis"} for route,body in posts if route=="propose")
                assert all("value" not in event and "arguments" not in event for event in notices if event.get("kind")=="proposal")
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"call-cell-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,created);open_id(p,imported)
                assert graph(p,created,20)==cg and graph(p,imported,4)==ig
                confirm(p,created,first_n,{"node":"result"});confirm(p,created,second_n,{"node":first_id})
                confirm(p,created,"$return-binding",{"node":second_id})
                confirm(p,created,left,local);confirm(p,created,right,dep)
            finally:a.close()
        before=snapshot(store)
        revision=26
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),str(revision),approval]))
        assert review["sourceApproval"]
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),str(revision),approval,"portable",review["sourceApproval"]],
            capture_output=True,text=True,timeout=180,env=env)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==["bonus=11","anchor edited","external:최종:False:13","helper=5","bonus=5","compose=13","bonus=4","first=11"],receipt["stdout"]
            output=Path(receipt["output"])
            assert json.loads((output/"overlay-function-Compose.graph.json").read_text(encoding="utf-8"))==cg
            assert json.loads((output/"alpha/graph.json").read_text(encoding="utf-8"))==ig
            implementation=(output/"overlay-function-Compose-body.celem").read_text(encoding="utf-8")
            assert f"import {bonus} as fg_call_" in implementation and f"import {external} as fg_call_" in implementation and f"import {helper} as fg_call_" in implementation
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
        print("PASS native typed call cells and independent argument/return bindings: local/dependency catalog, prior output chain, stale/overlap, dependency-safe group lifecycle, replay and actual Build/Run")
    finally:browser.close()




def nominal_type_acceptance(root,pw):
    global approval
    import hashlib
    source=root/"nominal-type-source";store=root/"nominal-type-store"
    scratch=root/"nominal-type-builds";scratch.mkdir()
    env={**os.environ,"TMPDIR":str(scratch),"TEMP":str(scratch),"TMP":str(scratch)}
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj"
    app="Integrated.App::";lib="Integrated.Lib::"
    local=app+"Mood";foreign=lib+"Mood";schema=app+"Zshape";owner=app+"Zstate";peer=app+"Zpeer"
    info_a=app+"Infoa";info_b=app+"Infob";module=app+"Rules";score=app+"Score";probe=app+"Typeprobe"
    def sym(id):return "E"+hashlib.sha256(json.dumps(id,ensure_ascii=False,separators=(",",":")).encode()).hexdigest()[:24]
    def clr(id,namespace="Information"):return f"Confectory.{namespace}.{sym(id.split('::')[0])}.{sym(id)}"
    kind_a,kind_b=clr(local),clr(foreign);ref_a,ref_b=clr(info_a,"Reference"),clr(info_b,"Reference")
    val_a,mod=clr(info_a),clr(module)
    twin=app+"Twin";kind_twin=clr(twin);relay=app+"RelayBody"
    def write(name,text):(source/name).write_text(text,encoding="utf-8")
    def append(name,statements):
        text=(source/name).read_text(encoding="utf-8");pos=text.rfind("}")
        write(name,text[:pos]+"\n"+statements+"\n"+text[pos:])
    def enum_source(id,rows,numbers=None):
        profile="nominal-members-native-v2" if numbers is not None else "nominal-members-v1"
        values=json.dumps(json.dumps(rows,ensure_ascii=False),ensure_ascii=False)
        mapping="" if numbers is None else " value editorEnumNumbers="+json.dumps(json.dumps(numbers))+";"
        return f'enum {id} {{ value editorEnumProfile="{profile}"; value editorEnumValues={values};{mapping} }}'
    members=[{"id":"ready","name":"준비"},{"id":"done","name":"완료"}]
    write("mood.celem",enum_source(local,members,{"ready":12,"done":23,"old":99}))
    write("twin.celem",enum_source(twin,members,{"ready":12,"done":23,"old":99}))
    write("lib/mood.celem",enum_source(foreign,[*members,{"id":"foreign-only","name":"외부 전용"}],{"ready":7,"done":17,"foreign-only":37}))
    write("old-kind.celem",enum_source(app+"Oldkind",members))
    write("zshape.celem",f"schema {schema} {{ field Mood single enum {local}; field Other single enum {foreign}; field Count single general int; }}")
    write("zstate.celem",f'object {owner} {{ use schema {schema}; data Mood = "ready"; data Other = "ready"; data Count = 1; }}')
    write("zpeer.celem",f'object {peer} {{ use schema {schema}; data Mood = "ready"; data Other = "ready"; data Count = 2; }}')
    write("old-shape.celem",f"schema {app}Oldshape {{ field Mood single enum {app}Oldkind; }}")
    write("old-object.celem",f'object {app}Oldobject {{ use schema {app}Oldshape; data Mood = "ready"; }}')
    write("lib/foreign-shape.celem",f"schema {lib}Foreignshape {{ field Mood single enum {foreign}; }}")
    write("lib/foreign-state.celem",f'object {lib}Foreignstate {{ use schema {lib}Foreignshape; data Mood = "ready"; }}')
    write("infoa.celem",f"schema {info_a} {{ field Count single general int; }}")
    write("infob.celem",f"schema {info_b} {{ field Count single general int; }}")
    score_sig=f"({kind_a} a, {kind_b} b) -> int"
    probe_sig=f"({ref_a} first, {ref_b} second, {val_a} value, {mod} rules) -> bool"
    write("score.celem",f"function {score} {score_sig} {{ provide {score} with {app}ScoreBody; }}")
    write("score-body.celem",f'implementation {app}ScoreBody for {score} {score_sig} {{ body common "score.csbody"; }}')
    write("score.csbody",f"if (!typeof({kind_a}).IsEnum || !typeof({kind_b}).IsEnum || typeof({kind_a})==typeof({kind_b})) throw new InvalidOperationException(); return (int)a+(int)b;")
    write("typeprobe.celem",f"function {probe} {probe_sig} {{ provide {probe} with {app}TypeprobeBody; }}")
    write("typeprobe-body.celem",f'implementation {app}TypeprobeBody for {probe} {probe_sig} {{ body common "typeprobe.csbody"; }}')
    # Module's CLR method name uses the native ModuleInterfaces.Member;
    # verify type identity and method parameter identity by its only method.
    write("typeprobe.csbody",f"var methods=typeof({mod}).GetMethods(); return typeof({ref_a}).IsValueType && typeof({ref_b}).IsValueType && typeof({val_a}).IsValueType && typeof({ref_a})!=typeof({ref_b}) && typeof({ref_a})!=typeof({val_a}) && typeof({mod}).IsInterface && methods.Length==1 && methods[0].GetParameters()[0].ParameterType==typeof({kind_a}) && methods[0].GetParameters()[1].ParameterType==typeof({kind_b});")
    write("rules.celem",f"module {module} {{ require {score} ({kind_a}, {kind_b}) -> int; }}")
    # Byte-exact native typed imported graph generated by the original
    # node definition API, not written by the browser or a shadow compiler.
    graph_files=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-nominal-blueprint-fixture"]))
    for name,text in graph_files.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_text(text,encoding="utf-8")
    for name,signature,body in (
        ("Passref",f"({ref_a} first) -> {ref_a}","return first;"),
        ("Passmodule",f"({mod} rules) -> {mod}","return rules;"),
        ("Choose",f"({kind_a} value, {ref_a} first, {mod} rules, bool flag) -> {kind_a}",
            'Console.WriteLine("nominal="+(int)value+":"+first.IsBound+":"+(rules is null)+":"+flag); return value;')):
        write(name+".celem",f"function {app+name} {signature} {{ provide {app+name} with {app+name+'Body'}; }}")
        write(name+"-body.celem",f'implementation {app+name+"Body"} for {app+name} {signature} {{ body common "{name}.csbody"; }}')
        write(name+".csbody",body)
    declarations=[("Mood","enum","mood.celem"),("Oldkind","enum","old-kind.celem"),("Zshape","schema","zshape.celem"),("Zstate","object","zstate.celem"),("Zpeer","object","zpeer.celem"),("Oldshape","schema","old-shape.celem"),("Oldobject","object","old-object.celem"),("Infoa","schema","infoa.celem"),("Infob","schema","infob.celem"),("Rules","module","rules.celem"),("Score","function","score.celem"),("ScoreBody","implementation","score-body.celem"),("Typeprobe","function","typeprobe.celem"),("TypeprobeBody","implementation","typeprobe-body.celem")]
    declarations += [("Twin","enum","twin.celem"),("Relay","function","relay/pair.celem"),("RelayBody","implementation","relay/pair-body.celem")]
    for name in ("Passref","Passmodule","Choose"):
        declarations.extend([(name,"function",name+".celem"),(name+"Body","implementation",name+"-body.celem")])
    append("project.cproj"," ".join(f'element {name} {kind} "{file}";' for name,kind,file in declarations)+f" always {owner}; always {peer};")
    append("lib/pack.cpack",'element Mood enum "mood.celem"; element Foreignshape schema "foreign-shape.celem"; element Foreignstate object "foreign-state.celem";')
    append("start-body.celem",f"import {score} as Score ({kind_a}, {kind_b}) -> int; import {probe} as Typeprobe ({ref_a}, {ref_b}, {val_a}, {mod}) -> bool; import {app}Relay as Relay ({kind_a}, {kind_twin}, {ref_a}, {ref_b}, {mod}) -> {kind_a};")
    # Consume the actual linked public catalogue packaged by the original
    # Builder (portable sidecar), then invoke its generated typed contracts.
    write("start.csbody",f'''string a="", b="";
var assembly=System.Reflection.Assembly.GetEntryAssembly()!;
using(var stream=assembly.GetManifestResourceStream("public-linkage.json")??System.IO.File.OpenRead(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(assembly.Location)!,"public-linkage.json")))
using(var doc=System.Text.Json.JsonDocument.Parse(stream)) {{
 foreach(var row in doc.RootElement.GetProperty("elements").EnumerateArray()) {{
  if(row.GetProperty("id").GetString()=="{owner}") {{
   var data=row.GetProperty("typedData"); a=data.GetProperty("Mood").GetProperty("scalar").GetString()!; b=data.GetProperty("Other").GetProperty("scalar").GetString()!;
  }}
 }}
}}
Console.WriteLine("kind="+a+","+b+":"+calls.Score.Invoke({kind_a}Ids.FromId(a),{kind_b}Ids.FromId(b)));
Console.WriteLine("types="+calls.Typeprobe.Invoke(default({ref_a}),default({ref_b}),default({val_a}),null!));
Console.WriteLine("relay="+(int)calls.Relay.Invoke({kind_a}Ids.FromId("ready"),{kind_twin}Ids.FromId("ready"),default({ref_a}),default({ref_b}),null!)); return 0;''')
    original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",str(source),str(project),str(store),"--integrated"]))["approval"]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
        page.locator("#workspace").wait_for();return context,page
    def open_id(page,target):
        page.locator(f'#objects option[value="{target}"]').wait_for(state="attached")
        page.locator("#objects").select_option(target);page.locator("#open").click()
        page.locator(f'.window[data-id="{target}"]').wait_for()
    def definition(page,target):
        return json.loads(field(page,target,"$definition").locator("textarea").input_value())
    def select(page,target,name,value):
        row=field(page,target,name);row.locator("select").select_option(value);return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,target,name,value):confirmed(page,target,name,"확정값 "+json.dumps(value,ensure_ascii=False,separators=(",",":")))
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"]);d,l=enter(url,tokens["limited"])
            try:
                for page in (p,q,r):
                    open_id(page,owner);open_id(page,peer);open_id(page,relay)
                for target in (local,foreign,info_a,info_b,module,app+"Oldkind",app+"Oldobject",lib+"Foreignstate"):open_id(p,target)
                first,second=definition(p,local),definition(p,foreign)
                assert first["contract"]["clrType"]==kind_a and second["contract"]["clrType"]==kind_b and kind_a!=kind_b
                assert {row["id"]:row["value"] for row in first["contract"]["members"]}=={"":0,"ready":12,"done":23}
                assert {row["id"]:row["value"] for row in second["contract"]["members"]}=={"":0,"ready":7,"done":17,"foreign-only":37}
                assert definition(p,info_a)["nominal"]["referenceType"]==ref_a and definition(p,info_b)["nominal"]["referenceType"]==ref_b
                assert definition(p,info_a)["nominal"]["valueType"]==val_a and ref_a!=val_a and ref_a!=ref_b
                rules=definition(p,module)
                assert rules["nominal"]["clrType"]==mod and rules["nominal"]["representation"]=="interface" and rules["nominal"]["supported"]
                assert rules["nominal"]["methods"][0]["signature"]["args"]==[{"name":"a","type":kind_a},{"name":"b","type":kind_b}]
                assert not definition(p,app+"Oldkind")["contract"]["mapped"]
                assert field(p,app+"Oldobject","Mood").locator("select").is_disabled()
                assert field(p,lib+"Foreignstate","Mood").locator("select").is_disabled()
                assert field(r,owner,"Mood").locator("select").is_disabled()
                assert l.locator(f'#objects option[value="{local}"]').count()==0
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                posts=[];notices=[]
                for page in (p,q,r):
                    page.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
                    def receive(response):
                        if "/api/events?" in response.url and response.ok:
                            try:notices.extend(response.json()["events"])
                            except Exception as error:
                                if "has been closed" not in str(error):raise
                    page.on("response",receive)
                # Native member identity is the option value, presentation is
                # a label, and the same ID in another enum is not its contract.
                assert field(p,owner,"Mood").locator("select option").evaluate_all("(items)=>items.map(item=>item.value)")==["","ready","done"]
                assert field(p,owner,"Other").locator("select option").evaluate_all("(items)=>items.map(item=>item.value)")==["","ready","done","foreign-only"]
                x=select(p,owner,"Mood","done");y=select(q,owner,"Other","done")
                assert not posts
                save(x);save(y);confirm(r,owner,"Mood","done");confirm(r,owner,"Other","done")
                # Exact disjoint object edits and unselected value use the same
                # scalar journal, without changing any enum definition.
                x=select(p,peer,"Mood","");save(x);confirm(r,peer,"Mood","")
                x=select(p,owner,"Mood","ready");y=select(q,owner,"Mood","")
                before=snapshot(store);before_posts=len(posts);save(x)
                y.get_by_role("button",name="반박").click();x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert snapshot(store)==before and not any(route=="submit" for route,body in posts[before_posts:])
                save(x);y.get_by_role("button",name="승인").click();confirm(r,owner,"Mood","ready")
                assert y.locator("select").input_value()==""
                save(y);y.locator(".state").get_by_text("stale_revision",exact=False).wait_for()
                y.get_by_role("button",name="초안 취소").click()
                # Reject display name, number, retired ID and member belonging
                # to another definition; no silent numeric/name conversion.
                before=snapshot(store)
                for invalid in ("완료",23,"old","foreign-only"):
                    row=select(p,owner,"Mood","done")
                    def invalid_member(route):
                        body=route.request.post_data_json;body["value"]=invalid;route.continue_(post_data=json.dumps(body))
                    p.route("**/api/submit",invalid_member);save(row)
                    row.locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                    p.unroute("**/api/submit",invalid_member)
                    assert snapshot(store)==before and row.locator("select").input_value()=="done"
                save(row);confirm(r,owner,"Mood","done")
                confirm(r,peer,"Other","ready")
                # Native nominal graph: member selection is an explicit
                # generated native code cell, never a fake primitive constant.
                def graph(page,revision):
                    page.wait_for_function("([id,rev])=>windows.get(id)?.fields.get('group').saved.graphRevision===rev",arg=[relay,revision])
                    return page.evaluate("id=>windows.get(id).fields.get('group').saved.graph",relay)
                def kind_draft(page,slot,id,member):
                    row=field(page,relay,slot)
                    row.locator('[data-part="insert-kind"]').select_option("kind-value")
                    row.locator('[data-part="kind-definition"]').select_option(id)
                    row.locator('[data-part="kind-member"]').select_option(member)
                    return row,{"kind":"kind-value","definition":id,"member":member}
                def kind_node(g,id):return next(node["id"] for node in g["nodes"] if node.get("intent")=="Kind member "+id)
                slot="insert:after:exit:return";row,value=kind_draft(p,slot,local,"done")
                before=snapshot(store)
                def invalid_kind(route):
                    body=route.request.post_data_json;body["value"]["member"]="old";route.continue_(post_data=json.dumps(body))
                p.route("**/api/submit",invalid_kind);save(row)
                row.locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                p.unroute("**/api/submit",invalid_kind);assert snapshot(store)==before
                save(row);confirm(r,relay,slot,value);g=graph(r,2);kind_node_a=kind_node(g,local)
                assert field(r,relay,"node:"+kind_node_a).count()==0
                slot=f"insert:{kind_node_a}:exit:return";row,value=kind_draft(q,slot,twin,"ready")
                save(row);confirm(r,relay,slot,value);g=graph(r,3);kind_node_b=kind_node(g,twin)
                def call_draft(page,slot,feature,args):
                    row=field(page,relay,slot)
                    row.locator('[data-part="insert-kind"]').select_option("call")
                    row.locator('[data-part="call-feature"]').select_option(feature)
                    for name,binding in args.items():
                        control=row.locator(f'[data-arg-binding="{name}"]')
                        if "input" in binding:control.select_option("input:"+binding["input"])
                        elif "node" in binding:control.select_option("node:"+binding["node"])
                        else:
                            control.select_option("constant")
                            row.locator(f'[data-arg-value="{name}"]').select_option(str(binding["constant"]).lower())
                    return row,{"kind":"call","feature":feature,"arguments":args}
                def call_node(g,feature):return next(node["id"] for node in g["nodes"] if node.get("feature")==feature)
                slot=f"insert:{kind_node_b}:exit:return";row,value=call_draft(p,slot,app+"Passref",{"first":{"input":"first"}})
                choices=row.locator('[data-arg-binding="first"] option').evaluate_all("(items)=>items.map(item=>item.value)")
                assert choices==["input:first"],choices # equal-shaped RefB is NOT RefA
                save(row);confirm(r,relay,slot,value);g=graph(r,4);ref_node=call_node(g,app+"Passref")
                slot=f"insert:{ref_node}:exit:return";row,value=call_draft(q,slot,app+"Passmodule",{"rules":{"input":"rules"}})
                assert row.locator('[data-arg-binding="rules"] option').evaluate_all("(items)=>items.map(item=>item.value)")==["input:rules"]
                save(row);confirm(r,relay,slot,value);g=graph(r,5);module_node=call_node(g,app+"Passmodule")
                slot=f"insert:{module_node}:exit:return"
                row,value=call_draft(p,slot,app+"Choose",{"value":{"node":kind_node_a},"first":{"input":"first"},"rules":{"input":"rules"},"flag":{"constant":True}})
                choices=row.locator('[data-arg-binding="value"] option').evaluate_all("(items)=>items.map(item=>item.value)")
                assert "node:"+kind_node_a in choices and "node:"+kind_node_b not in choices and "input:twin" not in choices and "constant" not in choices
                # Fake binding to same-shaped wrong nominal definition and
                # invented reference constant are rejected before append.
                for name,invalid in (("value",{"node":kind_node_b}),("first",{"input":"second"}),("rules",{"constant":None})):
                    before=snapshot(store)
                    def bad_call(route):
                        body=route.request.post_data_json;body["value"]["arguments"][name]=invalid;route.continue_(post_data=json.dumps(body))
                    p.route("**/api/submit",bad_call);save(row)
                    row.locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                    p.unroute("**/api/submit",bad_call);assert snapshot(store)==before
                save(row);confirm(r,relay,slot,value);g=graph(r,6);choose=call_node(g,app+"Choose")
                # Previously typed returns remain exact nominal identities;
                # independent arguments can be edited and merged.
                first_target="arg:"+choose+":first";module_target="arg:"+choose+":rules";ret="$return-binding"
                first_row=field(p,relay,first_target);module_row=field(q,relay,module_target)
                first_row.locator('[data-part="binding-choice"]').select_option("node:"+ref_node)
                module_row.locator('[data-part="binding-choice"]').select_option("node:"+module_node)
                save(first_row);save(module_row)
                confirm(r,relay,first_target,{"node":ref_node});confirm(r,relay,module_target,{"node":module_node})
                g=graph(r,8)
                retrow=field(p,relay,ret);options=retrow.locator('[data-part="binding-choice"] option').evaluate_all("(items)=>items.map(item=>item.value)")
                assert "node:"+choose in options and "node:"+kind_node_b not in options and "constant" not in options
                retrow.locator('[data-part="binding-choice"]').select_option("node:"+choose)
                before=snapshot(store)
                def bad_return(route):
                    body=route.request.post_data_json;body["value"]={"node":kind_node_b};route.continue_(post_data=json.dumps(body))
                p.route("**/api/submit",bad_return);save(retrow)
                retrow.locator(".state").get_by_text("Invalid field value",exact=False).wait_for()
                p.unroute("**/api/submit",bad_return);assert snapshot(store)==before
                save(retrow);confirm(r,relay,ret,{"node":choose});g=graph(r,9)
                assert g["exits"]["return"]=={"node":choose}
                producer=field(p,relay,"cell:presence:"+kind_node_a)
                producer.locator("select").select_option("false");before=snapshot(store)
                producer.get_by_role("button",name="셀 삭제 저장",exact=True).click()
                producer.locator(".state").get_by_text("graph_dependency",exact=False).wait_for()
                assert snapshot(store)==before;producer.get_by_role("button",name="초안 취소").click()
                assert all(set(body)<={"id","field","version","basis"} for route,body in posts if route=="propose")
                assert all("value" not in event for event in notices if event.get("kind")=="proposal")
                assert snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close();d.close()
        offline=root/"nominal-type-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,owner);open_id(p,peer);open_id(p,local);open_id(p,relay)
                assert graph(p,9)==g
                confirm(p,relay,ret,{"node":choose});confirm(p,relay,first_target,{"node":ref_node})
                confirm(p,owner,"Mood","done");confirm(p,owner,"Other","done");confirm(p,peer,"Mood","")
                assert definition(p,local)==first
            finally:a.close()
        before=snapshot(store)
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),"13",approval]))
        result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"13",approval,"portable",review["sourceApproval"]],
            capture_output=True,text=True,timeout=180,env=env)
        assert result.returncode==0,result.stderr
        receipt=json.loads(result.stdout)
        try:
            assert receipt["stdout"].splitlines()==["kind=done,done:40","types=True","nominal=23:False:True:True","relay=23"],receipt["stdout"]
            output=Path(receipt["output"])
            assert (output/"zstate.celem").read_text(encoding="utf-8")== (offline/"zstate.celem").read_text(encoding="utf-8").replace('"ready"','"done"')
            assert (output/"zpeer.celem").read_text(encoding="utf-8")== (offline/"zpeer.celem").read_text(encoding="utf-8").replace('Mood = "ready"','Mood = ""')
            assert json.loads((output/"relay/graph.json").read_text(encoding="utf-8"))==g
            assert (output/"mood.celem").read_bytes()==original[Path("mood.celem")]
            assert (output/"lib/mood.celem").read_bytes()==original[Path("lib/mood.celem")]
            assert snapshot(store)==before and snapshot(offline)==original
        finally:shutil.rmtree(receipt["output"])
        print("PASS canonical nominal catalog and Blueprint binding: Kind member cells, exact enum/reference/module identities, typed chains and return, same-shape rejection, independent merge, restart and actual Build/Run")
    finally:browser.close()




def confirmed_history_acceptance(root,pw):
    """Read-only confirmed history with exact replayed prior values."""
    global approval
    source=root/"history-source";store=root/"history-store"
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj";original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",
        str(source),str(project),str(store),"--integrated"]))["approval"]
    ns="Integrated.App::";obj=ns+"Anchorone";graph=ns+"FirstBody";other=ns+"Other"
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url)
        page.locator("#token").fill(token);page.locator("#connect").click();page.locator("#workspace").wait_for()
        return context,page
    def open_id(page,id):
        page.locator("#objects").select_option(id);page.locator("#open").click()
        page.locator(f'.window[data-id="{id}"]').wait_for()
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,id,name,value):confirmed(page,id,name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def entry(page,revision):return page.locator(f'.history-entry[data-revision="{revision}"]')
    def check_change(page,revision,subject,label,before,after):
        row=entry(page,revision)
        change=row.locator(".history-change").filter(has=page.locator("strong",has_text=subject+" · "+label))
        assert change.count()==1,(revision,subject,label,row.inner_text())
        assert change.locator(".history-before").inner_text()=="이전: "+before
        assert change.locator(".history-after").inner_text()=="이후: "+after
        assert "시간 미기록" in row.inner_text()
    def read(page,query=""):
        return page.evaluate("""async query=>{const response=await fetch('/api/history'+query,{
            headers:{Authorization:'Bearer '+token,'X-Target-Session':session}});
            return [response.status,await response.json().catch(()=>null)]}""",query)
    def show(page):
        page.locator("#history-toggle").click()
        page.locator("#history").wait_for()
        page.wait_for_function("()=>!historyBusy")
    def refresh(page):
        page.locator("#history-refresh").click();page.wait_for_function("()=>!historyBusy")
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["reader"]);c,l=enter(url,tokens["limited"])
            try:
                for page in(p,q):
                    for id in(obj,graph,other):open_id(page,id)
                assert l.locator("#history-toggle").is_hidden() and read(l)[0]==403
                assert read(p,"?limit=21")[0]==400
                assert read(p)[1]["entries"]==[]
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                # A local draft is not a history entry or a preflight payload.
                row=field(p,other,"Name");row.locator("input").fill("local-only-draft")
                before=snapshot(store);show(q)
                assert q.locator(".history-entry").count()==0
                assert snapshot(store)==before and "local-only-draft" not in q.locator("#history").inner_text()
                # Hold the actual history response while another panel saves.
                # This is passive reading, not a modal review or a save gate.
                held=[]
                def hold(route):held.append((route,route.fetch()))
                p.route("**/api/history?*",hold)
                p.locator("#history-toggle").click()
                p.wait_for_function("()=>historyBusy")
                count=field(p,obj,"Count")
                count.locator("input").fill("4");save(count);confirm(q,obj,"Count",4)
                assert p.evaluate("historyBusy") and row.locator("input").input_value()=="local-only-draft"
                route,response=held.pop();route.fulfill(response=response);p.unroute("**/api/history?*",hold)
                p.wait_for_function("()=>!historyBusy")
                # Exact progression with one field per confirmed receipt.
                for value in range(5,14):
                    count.locator("input").fill(str(value));save(count);confirm(q,obj,"Count",value)
                    confirm(p,obj,"Count",value)
                group=field(p,graph,"group")
                group.locator("select").select_option("false")
                group.get_by_role("button",name="복합 셀 삭제 저장").click()
                confirmed(q,graph,"group","복합 셀 제거")
                group.locator("select").select_option("true")
                group.get_by_role("button",name="그룹 Undo 저장").click()
                confirmed(q,graph,"group","복합 셀 포함")
                # A new declaration has no prior stored target. Do not
                # fabricate an earlier value or confuse absent with null.
                form=field(p,obj,"object:new")
                form.locator('[data-part="schema-name"]').fill("Historykind")
                form.locator('[data-part="name"]').fill("Historyitem")
                form.locator('[data-field-name="0"]').fill("Score")
                form.locator('[data-field-value="0"]').fill("7")
                save(form)
                q.locator(f'#objects option[value="{ns}Historyitem"]').wait_for(state="attached")
                assert row.locator("input").input_value()=="local-only-draft"
                before=snapshot(store);refresh(q)
                assert q.locator(".history-entry").count()==10
                check_change(q,12,"FirstBody","복합 셀 · group","제거","포함")
                check_change(q,11,"FirstBody","복합 셀 · group","포함","제거")
                check_change(q,10,"Anchorone","Count","12","13")
                assert "writerA" in entry(q,13).inner_text()
                assert "이전 값 미기록" in entry(q,13).inner_text()
                assert "Historykind / Historyitem" in entry(q,13).inner_text()
                assert "local-only-draft" not in q.locator("#history").inner_text()
                q.locator("#history-older").click();q.wait_for_function("()=>!historyBusy")
                assert q.locator(".history-entry").count()==3
                check_change(q,1,"Anchorone","Count","3","4")
                assert q.locator("#history-older").is_disabled()
                assert snapshot(store)==before and snapshot(source)==original
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
                row.get_by_role("button",name="초안 취소").click()
            finally:a.close();b.close();c.close()
        offline=root/"history-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["reader"])
            try:
                show(p);check_change(p,12,"FirstBody","복합 셀 · group","제거","포함")
                p.locator("#history-older").click();p.wait_for_function("()=>!historyBusy")
                check_change(p,1,"Anchorone","Count","3","4")
                assert read(p)[1]["entries"][0]["revision"]==13
                assert snapshot(offline)==original
            finally:a.close()
        print("PASS passive confirmed history: exact scalar before/after, grouped removal/Undo, absent prior value, bounded pages, role denial, independent draft/save and restart replay")
    finally:browser.close()


def panel_lifecycle_acceptance(root,pw):
    """Independent real editor panels, delayed open/close, clean tab layout."""
    global approval
    source=root/"panel-lifecycle-source";store=root/"panel-lifecycle-store"
    fixture=json.loads(subprocess.check_output([dotnet,str(dll),"--emit-overlay-integrated-fixture"]))
    for name,content in fixture.items():
        path=source/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(base64.b64decode(content))
    project=source/"project.cproj";original=snapshot(source)
    approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",
        str(source),str(project),str(store),"--integrated"]))["approval"]
    ns="Integrated.App::";obj=ns+"Anchorone";func=ns+"BonusBody";graph=ns+"FirstBody";other=ns+"Other"
    node="node:group/tail";graph_source='Console.WriteLine("panel cell"); return;'
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    a=browser.new_context();p=a.new_page();b=browser.new_context();q=b.new_page()
    def login(page,url,token,navigate=True):
        if navigate:page.goto(url)
        page.locator("#token").fill(token);page.locator("#connect").click();page.locator("#workspace").wait_for()
    def card(page,id):return page.locator(f'.window[data-id="{id}"]')
    def open_id(page,id,wait=True):
        page.locator("#objects").select_option(id);page.locator("#open").click()
        if wait:card(page,id).wait_for()
    def close_id(page,id,wait=True):
        card(page,id).get_by_role("button",name="닫기",exact=True).click()
        if wait:card(page,id).wait_for(state="detached")
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,id,name,value):confirmed(page,id,name,"확정값 "+json.dumps(value,ensure_ascii=False))
    def layout(page):
        return page.evaluate("()=>[...windows.values()].sort((a,b)=>a.order-b.order).map(row=>row.id)")
    def verify_layout(page,ids):
        page.wait_for_function("ids=>!openingIds.size&&ids.every(id=>windows.has(id))&&windows.size===ids.length",arg=ids)
        assert layout(page)==ids
    def disconnect(page):
        page.locator("#disconnect").click();page.locator("#workspace").wait_for(state="hidden")
    def post(page,path,token,session,body={}):
        return page.evaluate("""async ([path,token,sid,body])=>(await fetch(path,{method:'POST',
            headers:{Authorization:'Bearer '+token,'X-Target-Session':sid,'Content-Type':'application/json'},body:JSON.stringify(body)})).status""",
            [path,token,session,body])
    def held_route(page,path,id):
        held=[]
        def handler(route):
            if route.request.post_data_json.get("id")==id:
                response=route.fetch()
                assert response.ok
                held.append((route,response))
            else:route.continue_()
        page.route("**"+path,handler)
        return held,handler
    def release(page,path,held,handler):
        assert len(held)==1
        route,response=held.pop();route.fulfill(response=response);page.unroute("**"+path,handler)
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            port=int(url.rsplit(":",1)[1])
            login(p,url,tokens["writerA"]);login(q,url,tokens["writerB"])
            for page in(p,q):
                for id in(obj,func,graph):open_id(page,id)
                verify_layout(page,[obj,func,graph])
            reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
            before=snapshot(store)
            posts=[];events=[]
            p.on("request",lambda req:posts.append((req.url.rsplit("/",1)[-1],req.post_data_json)) if req.method=="POST" else None)
            def receive(response):
                if "/api/events?" in response.url and response.ok:
                    try:events.extend(response.json()["events"])
                    except Exception as error:
                        if "has been closed" not in str(error):raise
            p.on("response",receive)
            x=field(p,obj,"Count");y=field(p,func,"body:common");z=field(p,graph,node)
            x.locator("input").fill("101");y.locator("textarea").fill("return 99;");z.locator("textarea").fill(graph_source)
            assert not posts
            # An actual open transaction has succeeded at the host, but its
            # browser response is withheld. Unrelated notice/vote must progress.
            held,handler=held_route(p,"/api/open",other)
            open_id(p,other,False)
            p.wait_for_function("id=>openingIds.has(id)",arg=other)
            qrow=field(q,obj,"Count");qrow.locator("input").fill("202");save(qrow)
            x.get_by_role("button",name="반박").wait_for(timeout=5000)
            proposal=next(event for event in events if event.get("kind")=="proposal" and event.get("id")==obj)
            assert proposal["field"]=="Count" and "value" not in proposal and "dirty" not in proposal
            x.get_by_role("button",name="반박").click()
            qrow.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
            assert snapshot(store)==before
            assert x.locator("input").input_value()=="101" and qrow.locator("input").input_value()=="202"
            assert y.locator("textarea").input_value()=="return 99;" and z.locator("textarea").input_value()==graph_source
            # Still no response from the unrelated window. Another panel can
            # actually confirm its own independent save now.
            save(y);confirm(q,func,"body:common","return 99;")
            assert x.locator("input").input_value()=="101" and z.locator("textarea").input_value()==graph_source
            assert p.evaluate("id=>openingIds.has(id)",other)
            release(p,"/api/open",held,handler);card(p,other).wait_for()
            # Clean close must freeze this panel before waiting on the wire.
            # Its subscription is gone on the server while another draft
            # remains editable and savable in a different panel.
            held,handler=held_route(p,"/api/close",other)
            close_id(p,other,False)
            p.wait_for_function("id=>windows.get(id)?.closing===true",arg=other)
            assert field(p,other,"Name").locator("input").is_disabled()
            assert x.locator("input").is_enabled() and z.locator("textarea").is_enabled()
            open_id(q,other)
            row=field(q,other,"Name");row.locator("input").fill("peer-only");save(row);confirm(q,other,"Name","peer-only")
            save(z);confirm(q,graph,node,graph_source)
            assert not any(event.get("id")==other and event.get("kind") in ("proposal","committed") for event in events)
            assert x.locator("input").input_value()=="101"
            release(p,"/api/close",held,handler);card(p,other).wait_for(state="detached")
            # A lost close response must not leave an editable-but-unsubscribed
            # panel. Retry the exact idempotent close, then fetch current data.
            open_id(p,other);confirm(p,other,"Name","peer-only")
            def lost_close(route):
                if route.request.post_data_json.get("id")==other:
                    assert route.fetch().ok
                    route.abort()
                else:route.continue_()
            p.route("**/api/close",lost_close)
            close_id(p,other,False)
            p.wait_for_function("id=>windows.get(id)?.closeUncertain===true",arg=other)
            assert field(p,other,"Name").locator("input").is_disabled()
            assert x.locator("input").is_enabled() and x.locator("input").input_value()=="101"
            p.unroute("**/api/close",lost_close);close_id(p,other)
            open_id(p,other);confirm(p,other,"Name","peer-only");close_id(p,other)
            # Dirty close and explicit disconnect are refused, preserving
            # every draft and the session. Another clean panel can reopen.
            close_id(p,obj,False);assert card(p,obj).is_visible() and x.locator("input").input_value()=="101"
            p.locator("#disconnect").click();assert p.locator("#workspace").is_visible()
            assert x.locator("input").input_value()=="101"
            close_id(p,func);open_id(p,func);confirm(p,func,"body:common","return 99;")
            qrow.get_by_role("button",name="초안 취소").click()
            save(x);confirm(q,obj,"Count",101)
            verify_layout(p,[obj,graph,func])
            # Deliberate disconnect releases the live server membership; a
            # new authentication restores only the same authorized layout.
            old_session=p.evaluate("session")
            saved_key=p.evaluate("layoutKey")
            stored=p.evaluate("()=>JSON.parse(sessionStorage.getItem(layoutKey))")
            assert stored==[obj,graph,func]
            assert set(stored)==set(layout(p)) and all(isinstance(item,str) for item in stored)
            disconnect(p)
            assert post(p,"/api/close",tokens["writerA"],old_session,{"id":obj})==401
            login(p,url,tokens["reader"],False)
            verify_layout(p,[])
            disconnect(p);login(p,url,tokens["limited"],False)
            verify_layout(p,[])
            allowed=p.locator("#objects option").first.get_attribute("value")
            assert allowed!=graph
            # Browser layout is not authority: even a stale or locally
            # damaged list is filtered against the freshly authorized catalog.
            # Disconnect remembers the current (empty) layout, so simulate
            # a preexisting stale layout only after that clean release.
            limited_key=p.evaluate("layoutKey")
            disconnect(p);p.evaluate("([key,ids])=>sessionStorage.setItem(key,JSON.stringify(ids))",[limited_key,[graph,allowed]])
            login(p,url,tokens["limited"],False);verify_layout(p,[allowed])
            assert card(p,graph).count()==0 and not p.locator(f'#objects option[value="{graph}"]').count()
            disconnect(p);login(p,url,tokens["writerA"],False)
            verify_layout(p,[obj,graph,func])
            confirm(p,obj,"Count",101);confirm(p,func,"body:common","return 99;");confirm(p,graph,node,graph_source)
            assert p.evaluate("layoutKey")==saved_key
            disconnect(p);disconnect(q)
            assert snapshot(source)==original
            if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
        # Same origin and tab, fresh server process, newly issued credentials.
        # The panel set restores from browser metadata; values come from replay.
        with server(source,store,resume=True,port_override=port) as (url,tokens,trace):
            login(p,url,tokens["writerA"])
            verify_layout(p,[obj,graph,func])
            confirm(p,obj,"Count",101);confirm(p,func,"body:common","return 99;");confirm(p,graph,node,graph_source)
            assert p.evaluate("layoutKey")==saved_key
            disconnect(p)
            # Clean page reload also preserves only the layout, not credentials.
            p.reload();assert p.locator("#token").input_value()==""
            login(p,url,tokens["writerA"],False);verify_layout(p,[obj,graph,func])
            disconnect(p)
        # Same project bytes but a different journal store and identical
        # browser origin must not inherit the old store's workspace.
        second=root/"panel-lifecycle-other-store"
        approval=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",
            str(source),str(project),str(second),"--integrated"]))["approval"]
        with server(source,second,project=project,integrated=True,port_override=port) as (url,tokens,trace):
            login(p,url,tokens["writerA"])
            verify_layout(p,[])
            assert p.evaluate("layoutKey")!=saved_key
            disconnect(p)
        assert snapshot(source)==original
        import struct
        raw=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(raw):
            size,inverse=struct.unpack_from("<ii",raw,pos);assert inverse==~size
            commits.append(json.loads(raw[pos+8:pos+8+size]));pos+=size+40
        assert [c["Revision"] for c in commits]==[1,2,3,4]
        changes=[c["Changes"] for c in commits]
        assert all(len(item)==1 for item in changes)
        assert {(c[0]["Target"]["ObjectId"],c[0]["Target"]["FieldId"]) for c in changes}=={
            (obj,"Count"),(func,"body:common"),(graph,node),(other,"Name")}
        print("PASS tab workspace: independent object/function/Blueprint drafts, delayed open and close, target-only rebuttal, unrelated confirmed saves, explicit release, role/store-scoped layout and restart")
    finally:
        a.close();b.close();browser.close()


def initialized_project_acceptance(root,pw):
    """Host-created native blank project, no fixture or dummy object anchor."""
    global approval
    source=root/"new-project-source";store=root/"new-project-store"
    command=[dotnet,str(dll),"--initialize-local-project",str(source),"Fresh"]
    trace=evidence/"initialize-project.strace"
    actual=command if windows else ["strace","-f","-e","trace=execve,openat,openat2,open","-o",str(trace),*command]
    created=json.loads(subprocess.check_output(actual,timeout=60))
    project=source/"project.cproj";ns="Project.Fresh::"
    assert Path(created["project"])==project and created["projectNamespace"]=="Project.Fresh"
    assert created["targets"]==["portable","windows","linux"]
    original=snapshot(source)
    assert set(map(str,original))=={str(Path(p)) for p in ("project.cproj","main.celem","main_body.celem","main.csbody",
        "build/pack.cpack","build/portable.celem","build/linux.celem")}
    if not windows:
        lines=trace.read_text().splitlines()
        assert sum("execve(" in line for line in lines)==1
        assert not any("csc.dll" in line or ".dll" in line and str(source) in line for line in lines)
    # Existing destinations are never replaced, whether empty or populated.
    refused=subprocess.run(command,capture_output=True,timeout=30)
    assert refused.returncode!=0 and snapshot(source)==original
    empty=root/"init-existing-empty";empty.mkdir()
    refused=subprocess.run([dotnet,str(dll),"--initialize-local-project",str(empty),"Fresh"],capture_output=True,timeout=30)
    assert refused.returncode!=0 and not list(empty.iterdir())
    invalid=root/"init-invalid-name"
    refused=subprocess.run([dotnet,str(dll),"--initialize-local-project",str(invalid),"bad/name"],capture_output=True,timeout=30)
    assert refused.returncode!=0 and not invalid.exists()
    if not windows:
        linked=root/"init-linked";linked.symlink_to(empty,target_is_directory=True)
        refused=subprocess.run([dotnet,str(dll),"--initialize-local-project",str(linked/"child"),"Fresh"],capture_output=True,timeout=30)
        assert refused.returncode!=0 and not list(empty.iterdir())
    info=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-reconstruction",
        str(source),str(project),str(store),"--integrated"]))
    approval=info["approval"]
    caller=ns+"MainBody";schema=ns+"Counter";obj=ns+"State";function=ns+"Calculate";impl=ns+"Calculate_Body"
    assert info["derivedAnchor"]==caller and info["targets"]==["linux","portable","windows"] and info["blueprints"]==[]
    browser=pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"),headless=True,args=[] if windows else ["--no-sandbox"])
    def enter(url,token):
        context=browser.new_context();page=context.new_page();page.goto(url);page.locator("#token").fill(token)
        page.locator("#connect").click();page.locator("#workspace").wait_for()
        return context,page
    def open_id(page,id,kind):
        page.locator("#objects option").get_by_text(id,exact=True).wait_for(state="attached")
        page.locator("#objects").select_option(id);page.locator("#open").click()
        row=page.locator(f'.window[data-id="{id}"]');row.wait_for()
        assert row.get_attribute("data-kind")==kind
    def object_draft(page,name):
        row=field(page,caller,"object:new")
        row.locator('[data-part="schema-name"]').fill("Counter")
        row.locator('[data-part="name"]').fill(name)
        row.locator('[data-field-name="0"]').fill("Count")
        row.locator('[data-field-value="0"]').fill("3")
        return row
    def function_draft(page,name):
        row=field(page,caller,"function:new")
        row.locator('[data-part="function-name"]').fill(name)
        row.locator('[data-parameter-name="0"]').fill("n")
        row.locator('[data-part="function-source"]').fill("return n * 2;")
        return row
    def save(row):row.get_by_role("button",name="저장",exact=True).click()
    def confirm(page,id,name,value):confirmed(page,id,name,"확정값 "+json.dumps(value,ensure_ascii=False))
    body="""
        using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(
            System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
        foreach(var element in catalog.RootElement.GetProperty("elements").EnumerateArray())
            if(element.GetProperty("id").GetString()=="Project.Fresh::State")
                Console.WriteLine("result="+calls.Calculate.Invoke(element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32()));
        return 0;
    """.strip()
    try:
        with server(source,store,project=project,integrated=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"]);b,q=enter(url,tokens["writerB"]);c,r=enter(url,tokens["reader"])
            try:
                for page in (p,q,r):open_id(page,caller,"implementation")
                assert field(r,caller,"object:new").locator('[data-part="name"]').is_disabled()
                assert field(r,caller,"function:new").locator('[data-part="function-name"]').is_disabled()
                assert all(p.locator(f'#objects option[value="{id}"]').count()==0 for id in (schema,obj,function))
                before=snapshot(store)
                reads=[] if windows else [line for line in trace.read_text().splitlines() if str(source)+"/" in line]
                # Both creation forms share the same *real* entry implementation
                # and must still negotiate declaration identity across kinds.
                x=object_draft(p,"Calculate");y=function_draft(q,"Calculate")
                posts=[]
                for page in (p,q,r):
                    page.on("request",lambda request:posts.append((request.url.rsplit("/",1)[-1],request.post_data_json)) if request.method=="POST" else None)
                save(x);y.get_by_role("button",name="반박").click()
                x.locator(".state").get_by_text("제안 취소",exact=False).wait_for()
                assert x.locator('[data-part="name"]').input_value()=="Calculate"
                assert y.locator('[data-part="function-name"]').input_value()=="Calculate"
                assert snapshot(store)==before and not any(route=="submit" for route,_ in posts)
                y.get_by_role("button",name="초안 취소").click()
                posts.clear()
                x.locator('[data-part="name"]').fill("State");y=function_draft(q,"Calculate")
                assert not posts
                save(x);save(y)
                for page in (p,q,r):
                    open_id(page,obj,"object");open_id(page,schema,"schema")
                    open_id(page,function,"function");open_id(page,impl,"implementation")
                    confirm(page,obj,"Count",3)
                    confirm(page,function,"$contract","(int n) -> int")
                    confirm(page,impl,"body:common","return n * 2;")
                proposals=[value for route,value in posts if route=="propose"]
                assert proposals and all(set(value)<= {"id","field","version","basis"} for value in proposals)
                x=field(p,obj,"Count");x.locator("input").fill("11");save(x);confirm(r,obj,"Count",11)
                x=field(q,impl,"body:windows");x.locator("textarea").fill("return n * 3;");save(x)
                confirm(r,impl,"body:windows","return n * 3;")
                x=field(p,caller,"body:common");x.locator("textarea").fill(body);save(x);confirm(r,caller,"body:common",body)
                assert snapshot(source)==original and (store/"confirmed.journal").stat().st_size>45
                if not windows:assert [line for line in trace.read_text().splitlines() if str(source)+"/" in line]==reads
            finally:a.close();b.close();c.close()
        offline=root/"new-project-offline";source.rename(offline)
        with server(source,store,resume=True) as (url,tokens,trace):
            a,p=enter(url,tokens["writerA"])
            try:
                open_id(p,caller,"implementation");confirm(p,caller,"body:common",body)
                open_id(p,obj,"object");confirm(p,obj,"Count",11)
                open_id(p,impl,"implementation");confirm(p,impl,"body:windows","return n * 3;")
                open_id(p,schema,"schema")
                assert json.loads(field(p,schema,"$definition").locator("textarea").input_value())["fields"][0]["name"]=="Count"
            finally:a.close()
        import struct
        raw=(store/"confirmed.journal").read_bytes();pos=len(b"CFCT-DELTA-1\n")+32;commits=[]
        while pos<len(raw):
            size,inverse=struct.unpack_from("<ii",raw,pos);assert inverse==~size
            commits.append(json.loads(raw[pos+8:pos+8+size]));pos+=size+40
        assert [c["Revision"] for c in commits]==list(range(1,6)),commits
        assert sorted(len(c["Changes"]) for c in commits[:2])==[4,4],commits[:2]
        assert len(commits[2]["Changes"])==1 and commits[2]["Changes"][0]["Target"]=={"ObjectId":obj,"FieldId":"Count"}
        review=json.loads(subprocess.check_output([dotnet,str(dll),"--inspect-overlay-authored",str(store),"5",approval]))
        before=snapshot(store)
        for target,expected,variant in (("portable","result=22","common"),("windows","result=33","windows"),("linux","result=22","common")):
            if windows and target=="linux":continue
            result=subprocess.run([dotnet,str(dll),"--run-overlay-approved-test",str(store),"5",approval,target,review["sourceApproval"]],
                capture_output=True,text=True,timeout=180)
            assert result.returncode==0,result.stderr
            receipt=json.loads(result.stdout)
            try:
                assert receipt["stdout"].splitlines()==[expected] and receipt["revision"]==5
                catalog=json.loads(Path(receipt["report"]["publicCatalog"]).read_text(encoding="utf-8"))
                elements={row["id"]:row for row in catalog["elements"]}
                assert elements[obj]["typedData"]["Count"]["scalar"]==11
                assert next(row for row in catalog["implementations"] if row["id"]==impl)["bodySelection"]==variant
                assert snapshot(offline)==original and snapshot(store)==before
            finally:shutil.rmtree(receipt["output"])
        print("PASS host-created native empty project: no overwrite, shared entry anchor, schema/object and typed function, target-only collision/independent merge, exact replay and explicit target Build/Run")
    finally:browser.close()


def integrated_performance_acceptance(root, pw):
    """Same real-format admission, same six windows, same field changes; no Build."""
    global approval
    import hashlib
    import math
    import statistics
    import struct

    fixture = json.loads(subprocess.check_output([dotnet, str(dll), "--emit-overlay-integrated-fixture"]))
    cases = {}
    for count in (10, 400):
        source = root / f"perf-{count}-source"
        for name, content in fixture.items():
            path = source / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(base64.b64decode(content))
        project = source / "project.cproj"
        declarations = ['element Perfdata schema "perf/schema.celem";']
        (source / "perf").mkdir()
        (source / "perf/schema.celem").write_text(
            "schema Integrated.App::Perfdata { field Count single general int; field Label single general string; }",
            encoding="utf-8")
        for i in range(count):
            name = f"Perf{i:04d}"
            declarations.append(f'element {name} object "perf/{name}.celem";')
            (source / f"perf/{name}.celem").write_text(
                f'object Integrated.App::{name} {{ use schema Integrated.App::Perfdata; data Count = {i}; data Label = "unchanged"; }}',
                encoding="utf-8")
        manifest = project.read_text(encoding="utf-8")
        end = manifest.rfind("}")
        project.write_text(manifest[:end] + "\n" + "\n".join(declarations) + "\n}", encoding="utf-8")
        cases[count] = (source, project, snapshot(source))

    def distribution(values):
        ordered = sorted(values)
        return {"n": len(values), "median": round(statistics.median(values), 3),
                "p95_nearest_rank": round(ordered[math.ceil(.95 * len(ordered)) - 1], 3),
                "samples": [round(v, 3) for v in values]}

    # The browser clock records actual DOM readiness rather than Playwright's
    # polling/auto-wait latency. Resource Timing records decoded HTTP body bytes
    # and responseEnd, not TCP bytes or the exact fsync instant.
    observe = """({condition, click})=>new Promise((resolve,reject)=>{
        const ready=new Function('return '+condition), action=new Function(click);
        const started=performance.now();
        let observer,timer;
        const check=()=>{if(ready()){observer.disconnect();clearTimeout(timer);
            resolve({ms:performance.now()-started,start:started,epoch:performance.timeOrigin+started})}};
        observer=new MutationObserver(check);
        observer.observe(document.body,{subtree:true,childList:true,attributes:true,characterData:true});
        timer=setTimeout(()=>{observer.disconnect();reject(Error('UI readiness timeout: '+condition))},30000);
        action();check();
    })"""
    browser = pw.chromium.launch(executable_path=os.environ.get("CONFECTORY_BROWSER") or
        (None if windows else "/usr/bin/chromium"), headless=True, args=[] if windows else ["--no-sandbox"])
    ids = [f"Integrated.App::Perf{i:04d}" for i in range(6)]

    def timed(page, condition, click):
        return page.evaluate(observe, {"condition": condition, "click": click})

    def resources(page, start):
        # Resource timing is captured after app readiness, outside the latency
        # sample; wait for the resource entry if the browser hasn't published it.
        return page.evaluate("""start=>performance.getEntriesByType('resource')
            .filter(r=>r.startTime>=start&&new URL(r.name).pathname.startsWith('/api/'))
            .map(r=>({path:new URL(r.name).pathname,bytes:r.decodedBodySize,end:r.responseEnd}))""", start)

    def enter(url, token):
        context = browser.new_context()
        page = context.new_page()
        page.goto(url)
        page.evaluate("performance.setResourceTimingBufferSize(4096)")
        page.locator("#token").fill(token)
        result = timed(page, "!document.querySelector('#workspace').hidden", "document.querySelector('#connect').click()")
        page.wait_for_function("start=>performance.getEntriesByType('resource').some(r=>r.startTime>=start&&r.name.endsWith('/api/connect'))", arg=result["start"])
        entries = [r for r in resources(page, result["start"]) if r["path"] == "/api/connect"]
        assert len(entries) == 1 and entries[0]["bytes"] > 0
        assert all(page.locator("#objects").locator(f'option[value="{id}"]').count() == 1 for id in ids)
        return context, page, result["ms"], entries[0]["bytes"]

    def open_id(page, id, writable=True):
        key = json.dumps(id)
        condition = f"windows.get({key})?.fields.has('Count')" + (f"&&!windows.get({key}).fields.get('Count').input.disabled" if writable else "")
        result = timed(page, condition, f"document.querySelector('#objects').value={key};document.querySelector('#open').click()")
        page.wait_for_function("start=>performance.getEntriesByType('resource').some(r=>r.startTime>=start&&r.name.endsWith('/api/open'))", arg=result["start"])
        entries = [r for r in resources(page, result["start"]) if r["path"] == "/api/open"]
        assert len(entries) == 1 and entries[0]["bytes"] > 0
        return result["ms"], entries[0]["bytes"]

    def close_id(page, id):
        row = page.locator(f'.window[data-id="{id}"]')
        row.get_by_role("button", name="닫기", exact=True).click()
        row.wait_for(state="detached")

    def save(p, q, value):
        id = ids[0]
        key = json.dumps(id)
        # Set up peer observation before clicking Save. It sees only the
        # confirmed value; there are no shared local drafts.
        q.evaluate("""([id,value])=>{
            window.perfPeer=null;
            const observer=new MutationObserver(()=>{
                if(windows.get(id)?.fields.get('Count').saved.value===value){
                    window.perfPeer=performance.timeOrigin+performance.now();observer.disconnect();
                }
            });
            observer.observe(document.body,{subtree:true,childList:true,attributes:true,characterData:true});
        }""", [id, value])
        row = field(p, id, "Count")
        row.locator("input").fill(str(value))
        assert row.locator(".confirmed").inner_text() != f"확정값 {value}"
        assert field(q, id, "Count").locator(".confirmed").inner_text() != f"확정값 {value}"
        result = timed(p,
            f"windows.get({key}).fields.get('Count').saved.value==={value}&&!windows.get({key}).fields.get('Count').input.disabled&&!windows.get({key}).fields.get('Count').dirty",
            f"windows.get({key}).fields.get('Count').save.click()")
        p.wait_for_function("start=>performance.getEntriesByType('resource').some(r=>r.startTime>=start&&r.name.endsWith('/api/submit'))", arg=result["start"])
        q.wait_for_function("window.perfPeer!==null")
        entries = [r for r in resources(p, result["start"]) if r["path"] in ("/api/propose", "/api/submit")]
        assert sorted(r["path"] for r in entries) == ["/api/propose", "/api/submit"], entries
        submit = next(r for r in entries if r["path"] == "/api/submit")
        assert all(r["bytes"] > 0 for r in entries)
        assert row.locator("input").input_value() == str(value)
        assert field(q, id, "Count").locator(".confirmed").inner_text() == f"확정값 {value}"
        assert field(p, ids[1], "Count").locator("input").input_value() == "1"
        assert field(p, id, "Label").locator("input").input_value() == "unchanged"
        return (result["ms"], submit["end"] - result["start"],
                q.evaluate("window.perfPeer") - result["epoch"], sum(r["bytes"] for r in entries))

    def verify_journal(path, saves):
        data = path.read_bytes()
        magic = b"CFCT-DELTA-1\n"
        assert data.startswith(magic)
        offset = len(magic) + 32
        sizes = []
        for i in range(saves):
            size, complement = struct.unpack_from("<ii", data, offset)
            assert complement == ~size and size > 0
            payload = data[offset + 8:offset + 8 + size]
            assert hashlib.sha256(payload).digest() == data[offset + 8 + size:offset + 40 + size]
            commit = json.loads(payload)
            assert commit["Revision"] == i + 1
            assert commit["Changes"] == [{"Target": {"ObjectId": ids[0], "FieldId": "Count"},
                                          "BaseVersion": i + 1, "Value": 100 + i}], commit
            sizes.append(size + 40)
            offset += size + 40
        assert offset == len(data)
        return sizes

    def run(count, iteration, audit=False):
        global approval
        source, project, original = cases[count]
        store = root / f"perf-{count}-{iteration}-store"
        start = time.perf_counter()
        info = json.loads(subprocess.check_output([dotnet, str(dll), "--inspect-overlay-reconstruction",
            str(source), str(project), str(store), "--integrated"], timeout=180))
        approval_ms = (time.perf_counter() - start) * 1000
        approval = info["approval"]
        assert info["integrated"] and not store.exists()
        saves = 2 if audit else 6
        start = time.perf_counter()
        with server(source, store, project=project, integrated=True, trace_enabled=audit, ready_timeout=180) as (url, tokens, trace):
            admission = (time.perf_counter() - start) * 1000
            baseline = store / "baseline.json"
            journal = store / "confirmed.journal"
            baseline_before = baseline.read_bytes()
            trace_offset = trace.stat().st_size if audit else 0
            a, p, connect_ms, connect_bytes = enter(url, tokens["writerA"])
            b, q, _, _ = enter(url, tokens["reader"])
            try:
                # Measure actual first editable input and completion of all
                # six parallel opens starting from a connected client.
                first = timed(p, f"windows.get({json.dumps(ids[0])})?.fields.has('Count')&&!windows.get({json.dumps(ids[0])}).fields.get('Count').input.disabled",
                    "document.querySelector('#objects').value="+json.dumps(ids[0])+";document.querySelector('#open').click()")
                field(p, ids[0], "Count").locator("input").fill("42")
                assert field(p, ids[0], "Count").locator("input").input_value() == "42"
                field(p, ids[0], "Count").locator("input").fill("0")
                close_id(p, ids[0])
                action = "for(const id of "+json.dumps(ids)+"){document.querySelector('#objects').value=id;document.querySelector('#open').click()}"
                six = timed(p, json.dumps(ids)+".every(id=>windows.get(id)?.fields.has('Count')&&!windows.get(id).fields.get('Count').input.disabled)", action)
                open_id(q, ids[0], writable=False)
                reads, read_bytes, ready, ack, peer, save_bytes = [], [], [], [], [], []
                for i in range(saves):
                    # Reopen a representative unrelated window; keep all six
                    # visible when saving. No source reads should be needed.
                    close_id(p, ids[5])
                    ms, size = open_id(p, ids[5])
                    reads.append(ms); read_bytes.append(size)
                    x, y, z, n = save(p, q, 100+i)
                    ready.append(x); ack.append(y); peer.append(z); save_bytes.append(n)
            finally:
                a.close(); b.close()
        # Inspect the files after releasing the server handles on either OS.
        assert baseline.read_bytes() == baseline_before
        sizes = verify_journal(journal, saves)
        assert snapshot(source) == original
        if audit:
            warm = trace.read_bytes()[trace_offset:].decode("utf-8", errors="replace").splitlines()
            source_opens = [line for line in warm if str(source)+"/" in line or str(source)+'"' in line]
            assert not source_opens, source_opens[:5]
            assert not any("execve(" in line or (".dll" in line and str(root) in line) or "csc.dll" in line for line in warm)
            # Open paths for metadata verification are allowed in the private
            # store, but no original source path or compiler is touched.
            trace_result = {"original_source_open_calls": len(source_opens),
                "compiler_execve": sum("execve(" in line for line in warm),
                "project_dll_open_calls": sum(".dll" in line and str(root) in line for line in warm),
                "baseline_open_calls": sum(str(baseline) in line for line in warm),
                "journal_open_calls": sum(str(journal) in line for line in warm)}
            assert trace_result["project_dll_open_calls"] == 0
            # Keep bounded aggregate evidence, not duplicate large traces.
            trace.unlink()
        else:
            trace_result = None
        with server(source, store, resume=True, trace_enabled=audit, ready_timeout=180) as (url, tokens, resume_trace):
            c, page, _, _ = enter(url, tokens["reader"])
            try:
                open_id(page, ids[0], writable=False)
                confirmed(page, ids[0], "Count", f"확정값 {99+saves}")
            finally:
                c.close()
        if audit:
            resumed = resume_trace.read_text().splitlines()
            assert sum("execve(" in line for line in resumed) == 1
            assert not any(str(source)+"/" in line or str(source)+'"' in line or "csc.dll" in line or (".dll" in line and str(root) in line) for line in resumed)
            resume_trace.unlink()
        assert snapshot(source) == original
        return {"local_objects": count+5, "approval_ms": approval_ms, "admission_ms": admission,
            "connect_ms": connect_ms, "connect_response_bytes": connect_bytes, "first_editable_ms": first["ms"],
            "six_parallel_editable_ms": six["ms"], "warm_reopen_ms": reads, "warm_open_response_bytes": read_bytes,
            "save_ui_ms": ready, "save_durable_ack_ms": ack, "peer_visible_ms": peer,
            "save_response_bytes": save_bytes, "journal_frame_bytes": sizes,
            "baseline_bytes": len(baseline_before), "linux_trace": trace_result}

    try:
        runs = [run(count, i) for i, count in enumerate((10, 400, 400, 10))]
        audits = [run(count, "audit", audit=True)["linux_trace"] for count in (10,400)] if not windows else None
    finally:
        browser.close()
    report = {"host": sys.platform, "method": "untraced reverse-order browser runs; separate Linux syscall audit",
              "linux_audits_small_large": audits, "runs": runs, "summary": {}}
    for count in (15,405):
        selected = [r for r in runs if r["local_objects"] == count]
        report["summary"][str(count)] = {
            k: distribution([v for r in selected for v in (r[k] if isinstance(r[k], list) else [r[k]])])
            for k in ("approval_ms","admission_ms","connect_ms","connect_response_bytes","first_editable_ms","six_parallel_editable_ms",
                      "warm_reopen_ms","warm_open_response_bytes","save_ui_ms","save_durable_ack_ms","peer_visible_ms","save_response_bytes","journal_frame_bytes","baseline_bytes")}
    # Exact independent-record size and isolated open/response size should
    # not grow with unrelated objects. No fragile wall-clock threshold.
    assert all(r["journal_frame_bytes"] == runs[0]["journal_frame_bytes"] for r in runs)
    assert len({v for r in runs for v in r["warm_open_response_bytes"]}) == 1
    (evidence / "integrated-performance.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    for count, stats in report["summary"].items():
        print("PERF", count, "local objects:", ", ".join(f"{k} median={v['median']} p95={v['p95_nearest_rank']}" for k,v in stats.items()), flush=True)
    print("PASS integrated performance: real-format admission, six editable windows, single-field durable journal deltas and restart; "+("Linux syscall audit" if not windows else "Windows syscall audit unavailable"), flush=True)


if "--history-only" in sys.argv[2:]:
    assert approved, "--history-only requires --approved"
    with tempfile.TemporaryDirectory(prefix="confectory-confirmed-history-") as folder, sync_playwright() as pw:
        confirmed_history_acceptance(Path(folder),pw)
    sys.exit(0)


if "--panels-only" in sys.argv[2:]:
    assert approved, "--panels-only requires --approved"
    with tempfile.TemporaryDirectory(prefix="confectory-panel-lifecycle-") as folder, sync_playwright() as pw:
        panel_lifecycle_acceptance(Path(folder),pw)
    sys.exit(0)


if "--initialization-only" in sys.argv[2:]:
    assert approved, "--initialization-only requires --approved"
    with tempfile.TemporaryDirectory(prefix="confectory-project-init-") as folder, sync_playwright() as pw:
        initialized_project_acceptance(Path(folder),pw)
    sys.exit(0)


if "--performance-only" in sys.argv[2:]:
    assert approved, "--performance-only requires --approved"
    with tempfile.TemporaryDirectory(prefix="confectory-integrated-perf-") as folder, sync_playwright() as pw:
        integrated_performance_acceptance(Path(folder), pw)
    sys.exit(0)


with tempfile.TemporaryDirectory(prefix="confectory-reconstruction-test-") as folder, sync_playwright() as pw:
    root = Path(folder)
    source, store = root / "source", root / "store"
    fixture = json.loads(subprocess.check_output([dotnet, str(dll), "--emit-overlay-reconstruction-fixture"]))
    for filename, content in fixture.items():
        path = source / filename
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(base64.b64decode(content))
    if approved:
        project = source / "project.cproj"
        text = project.read_text(encoding="utf-8").replace("target/pack.cpack", "compiler/pack.cpack")
        (source / project_name).write_text(text, encoding="utf-8")
        project.unlink()
        (source / "target").rename(source / "compiler")
        (source / "math/double.csbody").write_text("return checked(n * 3);", encoding="utf-8")
        schema = source / "settings-schema.celem"
        schema.write_text(schema.read_text(encoding="utf-8").replace("int;", "int; field Label single general string;"), encoding="utf-8")
        settings = source / "settings.celem"
        settings.write_text(settings.read_text(encoding="utf-8").replace("7;", '9; data Label = "initial";'), encoding="utf-8")
        main = source / "main.csbody"
        main.write_text(main.read_text(encoding="utf-8").replace("int count = -1;", 'int count = -1; string label = "";')
            .replace('count = element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32();',
                '{ count = element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32(); label = element.GetProperty("typedData").GetProperty("Label").GetProperty("scalar").GetString()!; }')
            .replace('calls.Pair.Invoke());','calls.Pair.Invoke() + "; label=" + label);'), encoding="utf-8")
        inspect = [dotnet, str(dll), "--inspect-overlay-reconstruction", str(source), str(source / project_name),
                   str(store), graph_id, "group"]
        info = json.loads(subprocess.check_output(inspect))
        approval = info["approval"]
        assert "compiler/pack.cpack" in info["files"] and project_name in info["files"] and not store.exists()
        assert json.loads(subprocess.check_output(inspect)) == info
    original = snapshot(source)
    changed = source / "main.csbody"
    changed.write_bytes(changed.read_bytes() + b"\n// unapproved edit")
    args = [dotnet, str(dll), "--project-overlay-reconstruction-test", str(source),
            str(source / project_name), str(store), "8765"]
    if approved:
        args = [dotnet, str(dll), "--project-overlay-approved-test", str(source), str(source / project_name),
                str(store), approval, "8765", graph_id, "group"]
    refused = subprocess.run(args, capture_output=True, timeout=30)
    assert refused.returncode != 0 and not store.exists()
    assert (b"approval digest differs" if approved else b"exact approved fixture inputs") in refused.stderr
    changed.write_bytes(original[Path("main.csbody")])
    with server(source, store):
        pass
    build(store, 0, ["compound child", "count=27; pair=11; label=initial"] if approved else ["compound child", "count=14; pair=11"], 9 if approved else 7, execute=not approved)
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
                if approved:
                    field(p, object_id, "Label").locator("input").fill("changed")
                    field(p, object_id, "Label").get_by_role("button", name="저장", exact=True).click()
                    confirmed(q, object_id, "Label", '확정값 "changed"')
                field(p, graph_id, "group").locator("select").select_option("false")
                field(p, graph_id, "group").get_by_role("button", name="복합 셀 삭제 저장").click()
                confirmed(q, graph_id, "group", "복합 셀 제거")
                field(p, object_id, "Count").locator("input").fill("99")  # deliberately unsaved
                assert snapshot(source) == original
            finally:
                a.close()
                b.close()
        source.rename(root / "offline-source")
        revision = 3 if approved else 2
        build(store, revision, ["count=57; pair=11; label=changed"] if approved else ["count=38; pair=11"], 19)
        before = snapshot(store)
        stale_args = [dotnet, str(dll), "--build-overlay-reconstruction-test", str(store), "1"]
        if approved:
            stale_args = [dotnet, str(dll), "--build-overlay-approved-test", str(store), "1", approval]
            wrong = subprocess.run([dotnet, str(dll), "--run-overlay-approved-test", str(store), str(revision), "wrong"],
                capture_output=True, timeout=30)
            assert wrong.returncode != 0 and b"Exact host input approval required" in wrong.stderr
        stale = subprocess.run(stale_args, capture_output=True, timeout=30)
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
        build(store, revision + 1, ["compound child", "count=57; pair=11; label=changed"] if approved else ["compound child", "count=38; pair=11"], 19)
        assert snapshot(root / "offline-source") == original
    finally:
        browser.close()
    if approved:
        # A different real-format project with sibling pack registrations,
        # a transitive dependency, and an abstract cross-pack function contract.
        second = root / "second-source"
        second.mkdir()
        selected = second / "app" / project_name
        for name, content in {
            "app/" + project_name: """project Alt.App version "1" {
                standalone true; entry Alt.App::Main;
                registry Confectory.Build.DotNet "../compiler/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
                registry Alt.Math "../math/pack.cpack"; dependency Alt.Math version "1";
                registry Alt.Contract "../contract/pack.cpack";
                target portable Confectory.Build.DotNet::Portable;
                target windows Confectory.Build.DotNet::Portable;
                target linux Confectory.Build.DotNet::Linux;
                element Main function "entry.celem"; element Body implementation "entry-body.celem";
            }""",
            "app/entry.celem": "function Alt.App::Main () -> int { provide Alt.App::Main with Alt.App::Body; }",
            "app/entry-body.celem": 'implementation Alt.App::Body for Alt.App::Main () -> int { import Alt.Math::Double as Double () -> int; body common "entry.csbody"; }',
            "app/entry.csbody": 'Console.WriteLine("factor=" + calls.Double.Invoke()); return 0;',
            "math/pack.cpack": 'pack Alt.Math version "1" { dependency Alt.Contract version "1"; element Double function "double.celem"; element DoubleBody implementation "double-body.celem"; element FactorBody implementation "factor.celem"; }',
            "math/double.celem": "function Alt.Math::Double () -> int { provide Alt.Math::Double with Alt.Math::DoubleBody; provide Alt.Contract::Factor with Alt.Math::FactorBody; }",
            "math/double-body.celem": 'implementation Alt.Math::DoubleBody for Alt.Math::Double () -> int { import Alt.Contract::Factor as Factor () -> int in Alt.Math::Double; body common "double.csbody"; }',
            "math/double.csbody": "return calls.Factor.Invoke() + 1;",
            "math/factor.celem": 'implementation Alt.Math::FactorBody for Alt.Contract::Factor () -> int { body common "factor-common.csbody"; body windows "factor-windows.csbody"; body linux "factor-linux.csbody"; }',
            "math/factor-common.csbody": "return 3;",
            "math/factor-windows.csbody": "return 4;",
            "math/factor-linux.csbody": "return 5;",
            "contract/pack.cpack": 'pack Alt.Contract version "1" { element Factor function "factor.celem"; }',
            "contract/factor.celem": "function Alt.Contract::Factor () -> int { }"
        }.items():
            path = second / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content, encoding="utf-8")
        shutil.copytree(root / "offline-source" / "compiler", second / "compiler")
        second_store = root / "second-store"
        inspect = [dotnet, str(dll), "--inspect-overlay-reconstruction", str(second), str(selected), str(second_store)]
        info = json.loads(subprocess.check_output(inspect))
        approval = info["approval"]
        assert info["targets"] == ["linux", "portable", "windows"]
        assert "contract/factor.celem" in info["files"] and "math/factor-windows.csbody" in info["files"]
        # Refuse an escaping registry and a mismatched dependency identity.
        manifest_bytes = selected.read_bytes()
        selected.write_bytes(manifest_bytes.replace(b"../contract/pack.cpack", b"../../contract/pack.cpack"))
        invalid = subprocess.run(inspect, capture_output=True, timeout=30)
        assert invalid.returncode != 0 and b"Registry escapes the approved source root" in invalid.stderr
        selected.write_bytes(manifest_bytes.replace(b"target windows Confectory.Build.DotNet::Portable", b"target windows Confectory.Build.DotNet::Linux"))
        invalid = subprocess.run(inspect, capture_output=True, timeout=30)
        assert invalid.returncode != 0 and b"existing .NET target mappings" in invalid.stderr
        selected.write_bytes(manifest_bytes.replace(b'registry Alt.Contract "../contract/pack.cpack";', b""))
        invalid = subprocess.run(inspect, capture_output=True, timeout=30)
        assert invalid.returncode != 0 and b"MISSING_NAMESPACE" in invalid.stderr
        selected.write_bytes(manifest_bytes)
        contract = second / "contract/pack.cpack"
        contract_bytes = contract.read_bytes()
        contract.write_bytes(contract_bytes.replace(b"Alt.Contract", b"Alt.Imposter"))
        invalid = subprocess.run(inspect, capture_output=True, timeout=30)
        assert invalid.returncode != 0 and b"Registered pack identity mismatch" in invalid.stderr
        contract.write_bytes(contract_bytes)
        assert json.loads(subprocess.check_output(inspect)) == info
        with server(second, second_store, selection=[], project=selected):
            pass
        second_original = snapshot(second)
        offline = root / "second-offline"
        second.rename(offline)
        before = snapshot(second_store)
        for target, expected, selected_body in (("portable", "factor=4", "common"),
                                                  ("windows", "factor=5", "windows"),
                                                  ("linux", "factor=6", "linux")):
            command = [dotnet, str(dll), "--run-overlay-approved-test", str(second_store), "0", approval, target]
            if windows and target == "linux":
                refused = subprocess.run(command, capture_output=True, timeout=30)
                assert refused.returncode != 0 and b"Linux host" in refused.stderr
                continue
            result = json.loads(subprocess.check_output(command, timeout=180))
            try:
                assert result["stdout"].splitlines() == [expected]
                assert result["target"] == result["report"]["target"] == target
                assert set(result["report"]["includedPacks"]) == {"Alt.App", "Alt.Math", "Alt.Contract"}
                catalog = json.loads(Path(result["report"]["publicCatalog"]).read_text(encoding="utf-8"))
                bodies = {row["id"]:row["bodySelection"] for row in catalog["implementations"]}
                assert bodies["Alt.Math::FactorBody"] == selected_body
                assert bodies["Alt.Math::DoubleBody"] == bodies["Alt.App::Body"] == "common"
                assert snapshot(offline) == second_original
                print(f"PASS target {target}: {expected}, {selected_body}, transitive abstract contract")
            finally:
                shutil.rmtree(result["output"])
        assert snapshot(second_store) == before

        # A bad specific body must not silently fall back to its valid common
        # body even after an exact separate approval.
        bad = root / "bad-specific"
        shutil.copytree(offline, bad)
        bad_store = root / "bad-store"
        (bad / "math/factor-windows.csbody").write_text("return + ;", encoding="utf-8")
        bad_project = bad / "app" / project_name
        info = json.loads(subprocess.check_output([dotnet, str(dll), "--inspect-overlay-reconstruction",
            str(bad), str(bad_project), str(bad_store)]))
        approval = info["approval"]
        with server(bad, bad_store, selection=[], project=bad_project):
            pass
        before = snapshot(bad_store)
        invalid = subprocess.run([dotnet, str(dll), "--run-overlay-approved-test",
            str(bad_store), "0", approval, "windows"], capture_output=True, timeout=180)
        assert invalid.returncode != 0 and b"error CS" in invalid.stderr and b"factor=4" not in invalid.stdout
        invalid = subprocess.run([dotnet, str(dll), "--build-overlay-approved-test",
            str(bad_store), "0", approval, "android"], capture_output=True, timeout=30)
        assert invalid.returncode != 0 and b"Target is not in the approved project mapping" in invalid.stderr
        assert snapshot(bad_store) == before
        print("PASS wrong registry boundary/ID, invalid target-specific body, undeclared target refuse")
        authored_acceptance(root,pw)
        function_creation_acceptance(root,pw)
        target_body_acceptance(root,pw)
        catalog_integration_acceptance(root,pw)
        auto_integrated_acceptance(root,pw)
        blueprint_creation_acceptance(root,pw)
        created_blueprint_structure_acceptance(root,pw)
        dynamic_blueprint_edges_acceptance(root,pw)
        native_compound_creation_acceptance(root,pw)
        native_call_cell_acceptance(root,pw)
        nominal_type_acceptance(root,pw)
        blueprint_insertion_acceptance(root,pw)
        blueprint_lifecycle_acceptance(root,pw)
        schema_acceptance(root,pw)
        dynamic_schema_acceptance(root,pw)
        object_creation_acceptance(root,pw)
        schema_object_creation_acceptance(root,pw)
        schema_reuse_acceptance(root,pw)
        imported_shared_schema_acceptance(root,pw)
        schema_removal_acceptance(root,pw)
        object_removal_acceptance(root,pw)
        imported_object_removal_acceptance(root,pw)
        initialized_project_acceptance(root,pw)
        panel_lifecycle_acceptance(root,pw)
        confirmed_history_acceptance(root,pw)
        integrated_performance_acceptance(root,pw)
    if not windows:
        for trace in evidence.glob("*.strace"):
            lines = trace.read_text().splitlines()
            assert sum("execve(" in line for line in lines) == 1
            if trace.name.startswith("resume-"):
                assert not any(str(path) + "/" in line for line in lines for path in (source,root/"authored-source",root/"second-source",root/"schema-source",root/"dynamic-source",root/"creation-source",root/"pair-source",root/"reuse-source",root/"removal-source",root/"object-removal-source",root/"imported-shared-source",root/"imported-removal-source",root/"insertion-source",root/"cell-lifecycle-source",root/"function-creation-source",root/"target-body-source",root/"catalog-integration-source",root/"auto-integrated-source",root/"created-blueprint-source",root/"created-structure-source",root/"dynamic-edges-source",root/"native-compound-source",root/"call-cell-source",root/"nominal-type-source",root/"new-project-source",root/"panel-lifecycle-source",root/"history-source"))
            assert not any(".dll" in line and ("csc.dll" in line or str(root) in line) for line in lines)
        print("PASS Save and restart: no compiler process or project DLL open")
print("PASS approved inputs, exact revision, unsaved isolation, source preservation and group Undo")
