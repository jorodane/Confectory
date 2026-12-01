"""Native Chromium target-only collaboration and durable field proof."""
import argparse
import queue
import contextlib
import hashlib
import struct
import threading
import json
import os
from pathlib import Path
import signal
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

from playwright.sync_api import Error, sync_playwright

repo = Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser()
parser.add_argument("evidence",type=Path)
args=parser.parse_args()
evidence = args.evidence.resolve()
windows=os.name=="nt"
evidence.mkdir(parents=True, exist_ok=False)
dotnet = os.environ["CONFECTORY_DOTNET"]
dll = repo/"headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
item = "Probe.App::Item0"
proposal_keys = {"kind","proposal","id","field","version","participant","vote"}


def api(url, token, endpoint, body=None, expected=200, session=None):
    headers = {"Authorization":"Bearer "+token}
    if session:
        headers["X-Target-Session"]=session
    if body is not None:
        headers["Content-Type"]="application/json"
    req=urllib.request.Request(url+endpoint, headers=headers,
        data=json.dumps(body).encode() if body is not None else None)
    try:
        with urllib.request.urlopen(req,timeout=10) as response:
            code,data=response.status,response.read()
    except urllib.error.HTTPError as error:
        code,data=error.code,error.read()
    assert code==expected,(endpoint,code,expected)
    return json.loads(data) if data else None


def records(root):
    raw=(root/"confirmed.journal").read_bytes()
    magic=b"CFCT-DELTA-1\n"
    assert raw.startswith(magic)
    offset=len(magic)+32
    commits=[]
    while offset<len(raw):
        size,complement=struct.unpack_from("<ii",raw,offset)
        assert size==~complement
        payload=raw[offset+8:offset+8+size]
        assert raw[offset+8+size:offset+40+size]==hashlib.sha256(payload).digest()
        commits.append(json.loads(payload))
        offset+=40+size
    assert [c["Revision"] for c in commits]==list(range(1,len(commits)+1))
    return commits


def files(root):
    # Decode the on-disk delta history to assert exact field effects.
    state={f"item{i}-{field}.json":{"version":1,"value":value}
           for i in range(6) for field,value in (("Count",i),("Name",f"Object {i}"))}
    for commit in records(root):
        for change in commit["Changes"]:
            target=change["Target"]
            name=target["ObjectId"].split("::")[-1].lower()+"-"+target["FieldId"]+".json"
            state[name]={"version":change["BaseVersion"]+1,"value":change["Value"]}
    return {name:json.dumps(value,ensure_ascii=False).encode() for name,value in state.items()}


def field(page, name, object_id=item):
    return page.locator(f'.window[data-id="{object_id}"] .field[data-field="{name}"]')


def confirmed(page, name, value):
    field(page,name).locator(".confirmed").get_by_text(
        "확정값 "+json.dumps(value,ensure_ascii=False),exact=True).wait_for()


def click_save(page,name):
    field(page,name).get_by_role("button",name="저장",exact=True).click()


def enter(browser,url,token,open_item=True):
    context=browser.new_context()
    page=context.new_page()
    requests,events=[],[]
    page.on("request",lambda r:requests.append((r.url.split("/api/")[-1],r.post_data_json))
        if r.method=="POST" and "/api/" in r.url else None)
    def response(r):
        if "/api/events?" in r.url and r.ok:
            try:
                events.extend(r.json()["events"])
            except Error as error:
                if "has been closed" not in str(error):
                    raise
    page.on("response",response)
    page.goto(url);page.locator("#token").fill(token);page.locator("#connect").click()
    page.locator("#workspace").wait_for()
    if open_item:
        page.locator("#open").click()
        field(page,"Count").wait_for()
    return context,page,requests,events


def verify(browser,url,tokens,root):
    contexts=[]
    try:
        a,p,ar,ae=enter(browser,url,tokens["writerA"]);contexts.append(a)
        b,q,br,be=enter(browser,url,tokens["writerB"]);contexts.append(b)
        c,r,rr,re=enter(browser,url,tokens["reader"]);contexts.append(c)
        d,unopened,ur,ue=enter(browser,url,tokens["writerB"],False);contexts.append(d)
        limited=api(url,tokens["limited"],"/api/connect",{})["session"]
        api(url,tokens["limited"],"/api/open",{"id":item},403,limited)
        initial=files(root)
        # Typing has no POST, and no value is sent during target negotiation.
        a0,b0=len(ar),len(br)
        field(p,"Count").locator("input").fill("7")
        field(p,"Count").locator("input").fill("0")
        assert field(p,"Count").get_by_role("button",name="저장",exact=True).is_disabled()
        field(p,"Count").locator("input").fill("7")
        field(q,"Count").locator("input").fill("88")
        p.wait_for_timeout(300)
        assert len(ar)==a0 and len(br)==b0
        click_save(p,"Count")
        field(q,"Count").get_by_role("button",name="반박").wait_for()
        proposal=next(e for e in be if e["kind"]=="proposal")
        assert set(proposal)==proposal_keys
        assert ar[-1]==("propose",{"id":item,"field":"Count","version":1})
        assert not any(path=="submit" for path,_ in ar)
        assert files(root)==initial
        assert not ue and api(url,tokens["limited"],"/api/events?after=0",session=limited)["events"]==[]
        voter=q.evaluate("session");author=p.evaluate("session")
        meta={"proposal":proposal["proposal"],"id":item,"field":"Count","version":1}
        # Early/forged submissions and votes must not create a grant.
        api(url,tokens["writerA"],"/api/submit",{**meta,"value":99},409,author)
        api(url,tokens["writerA"],"/api/vote",{**meta,"approve":True},409,author)
        api(url,tokens["writerB"],"/api/vote",{**meta,"field":"Name","approve":True},409,voter)
        api(url,tokens["reader"],"/api/vote",{**meta,"approve":True},409,r.evaluate("session"))
        api(url,tokens["writerA"],"/api/propose",{"id":item,"field":"Count","version":1,"value":99},400,author)
        spectator,watch,_,_=enter(browser,url,tokens["reader"]);contexts.append(spectator)
        watch.locator(".window").get_by_role("button",name="닫기").click()
        watch.locator(".window").wait_for(state="detached")
        assert field(q,"Count").get_by_role("button",name="반박").is_visible()
        assert files(root)==initial
        field(q,"Count").get_by_role("button",name="반박").click()
        field(p,"Count").locator(".state").get_by_text("제안 취소 · 초안 보존",exact=True).wait_for()
        assert field(p,"Count").locator("input").input_value()=="7"
        assert field(q,"Count").locator("input").input_value()=="88"
        assert files(root)==initial
        assert not any(e["kind"]=="committed" for e in ae+be+re)
        api(url,tokens["writerB"],"/api/vote",{**meta,"approve":True},409,voter)
        api(url,tokens["writerA"],"/api/submit",{**meta,"value":99},409,author)
        # Different dirty field passes automatically without a review.
        field(p,"Name").locator("input").fill("새 이름")
        click_save(p,"Name")
        confirmed(q,"Name","새 이름");confirmed(r,"Name","새 이름")
        assert field(q,"Count").locator("input").input_value()=="88"
        assert field(p,"Count").locator("input").input_value()=="7"
        saved=files(root)
        assert json.loads(saved["item0-Name.json"])=={"version":2,"value":"새 이름"}
        assert {k:v for k,v in saved.items() if k!="item0-Name.json"}=={k:v for k,v in initial.items() if k!="item0-Name.json"}
        assert field(q,"Name").get_by_role("button",name="승인").is_hidden()
        # Same-field overlap requires explicit approval; old local draft stays.
        click_save(p,"Count")
        field(q,"Count").get_by_role("button",name="승인").wait_for()
        assert files(root)==saved
        field(q,"Count").get_by_role("button",name="승인").click()
        confirmed(q,"Count",7);confirmed(r,"Count",7)
        assert field(q,"Count").locator("input").input_value()=="88"
        click_save(q,"Count")
        field(q,"Count").locator(".state").get_by_text("Stale target revision [stale_revision]",exact=True).wait_for()
        assert field(q,"Count").locator("input").input_value()=="88"
        assert json.loads(files(root)["item0-Count.json"])=={"version":2,"value":7}
        # A new browser session reads the confirmed value; other tabs still have drafts.
        e,new_reader,_,_=enter(browser,url,tokens["reader"]);contexts.append(e)
        confirmed(new_reader,"Count",7);confirmed(new_reader,"Name","새 이름")
        # Two genuinely independent field proposals can be in flight together.
        field(q,"Count").get_by_role("button",name="초안 취소").click()
        field(p,"Count").locator("input").fill("9")
        field(q,"Name").locator("input").fill("independent")
        click_save(p,"Count");click_save(q,"Name")
        confirmed(q,"Count",9);confirmed(p,"Name","independent")
        assert json.loads(files(root)["item0-Count.json"])["value"]==9
        assert json.loads(files(root)["item0-Name.json"])["value"]=="independent"
        # Fresh subscription cancels an unresolved proposal, with no data write.
        field(q,"Count").locator("input").fill("99")
        field(p,"Count").locator("input").fill("10")
        before=files(root)
        click_save(p,"Count")
        field(q,"Count").get_by_role("button",name="반박").wait_for()
        unopened.locator("#open").click()
        field(p,"Count").locator(".state").get_by_text("제안 취소 · 초안 보존",exact=True).wait_for()
        assert files(root)==before
        assert field(q,"Count").locator("input").input_value()=="99"
        assert field(p,"Count").locator("input").input_value()=="10"
        # A second proposal surfaces conflict, leaving the first for explicit rebuttal.
        click_save(p,"Count")
        field(q,"Count").get_by_role("button",name="반박").wait_for()
        current=json.loads(files(root)["item0-Count.json"])
        result=api(url,tokens["writerB"],"/api/propose",{"id":item,"field":"Count","version":current["version"]},409,voter)
        assert result["code"]=="active_target_conflict"
        assert field(q,"Count").get_by_role("button",name="반박").is_visible()
        assert files(root)==before
        field(q,"Count").get_by_role("button",name="반박").click()
        field(p,"Count").locator(".state").get_by_text("제안 취소 · 초안 보존",exact=True).wait_for()
        assert field(q,"Count").locator("input").input_value()=="99"
        # A solo field can commit without a manual review. Delay the proposal
        # response so its ready notice may arrive first; no value may be sent
        # until the browser has the exact proposal ID from its own response.
        solo="Probe.App::Item2"
        p.locator("#objects").select_option(solo);p.locator("#open").click()
        solo_field=field(p,"Count",solo)
        solo_field.locator("input").fill("13")
        solo_before=files(root)
        def delay_proposal(route):
            result=route.fetch()
            time.sleep(.6)
            assert files(root)==solo_before
            route.fulfill(response=result)
        p.route("**/api/propose",delay_proposal)
        solo_field.get_by_role("button",name="저장",exact=True).click()
        solo_field.locator(".confirmed").get_by_text("확정값 13",exact=True).wait_for()
        p.unroute("**/api/propose",delay_proposal)
        assert json.loads(files(root)["item2-Count.json"])=={"version":2,"value":13}
        assert {k:v for k,v in files(root).items() if k!="item2-Count.json"}=={k:v for k,v in solo_before.items() if k!="item2-Count.json"}
        # Every pre-commit browser notice has target metadata only.
        for event in ae+be+re+ue:
            if event["kind"]!="committed":
                assert set(event)==proposal_keys
        for path,body in ar+br+rr+ur:
            if path=="propose":
                assert set(body)=={"id","field","version"}
            elif path=="vote":
                assert set(body)=={"proposal","id","field","version","approve"}
        assert not any(p.suffix==".dll" for p in root.rglob("*"))
        print("PASS target-only proposal/vote traffic, overlapping deny/approve, independent fields, stale/forged grants, reader and unopened/limited isolation, exact files")
        # Withhold a dirty participant's response; expiry must never commit.
        field(q,"Count").get_by_role("button",name="반박").wait_for(state="hidden")
        timed_before=files(root)
        click_save(p,"Count")
        field(q,"Count").get_by_role("button",name="반박").wait_for()
        timed=next(e for e in reversed(be) if e["kind"]=="proposal" and e["field"]=="Count")
        field(p,"Count").locator(".state").get_by_text("제안 취소 · 초안 보존",exact=True).wait_for(timeout=35000)
        assert files(root)==timed_before
        api(url,tokens["writerB"],"/api/vote",{"proposal":timed["proposal"],"id":item,"field":"Count",
            "version":timed["version"],"approve":True},409,voter)
        print("PASS unanswered proposal expires without committing")
        assert {p.name for p in root.iterdir()} <= {".writer","confirmed.journal"}
        commits=records(root)
        assert len(commits)==5 and all(len(c["Changes"])==1 for c in commits)
        assert all(c["Author"] in ("writerA","writerB") for c in commits)
        replay=next(body for endpoint,body in ar if endpoint=="submit" and body["field"]=="Name")
        before=(root/"confirmed.journal").read_bytes()
        assert api(url,tokens["writerA"],"/api/submit",replay,session=author)["version"]==2
        assert api(url,tokens["writerA"],"/api/submit",{**replay,"value":"different"},409,author)["code"]=="commit_id_conflict"
        assert (root/"confirmed.journal").read_bytes()==before
        print("PASS duplicate confirmation is idempotent and journal contains only confirmed changes")
        return replay
    finally:
        for context in contexts:context.close()


@contextlib.contextmanager
def server(root, label, create=True, count=6, crash=False):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1",0));port=sock.getsockname()[1]
    flag="--target-collaboration-test" if create else "--resume-target-collaboration-test"
    command=[dotnet,str(dll),flag,str(root),str(port),str(count)]
    if not windows:
        command=["strace","-f","-e","trace=execve,openat,openat2,open","-o",str(evidence/(label+".strace")),*command]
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
        yield url,tokens
    finally:
        if proc.poll() is None:
            if windows:proc.terminate()
            else:os.killpg(proc.pid,signal.SIGKILL if crash else signal.SIGTERM)
        try:proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            if windows:proc.kill()
            else:os.killpg(proc.pid,signal.SIGKILL)
            proc.wait(timeout=10)
        proc.stdout.close();proc.stderr.close()


def solo_size(browser,root,count):
    with server(root,f"size-{count}",count=count) as (url,tokens):
        context,p,_,_=enter(browser,url,tokens["writerA"])
        try:
            path=root/"confirmed.journal"
            before=path.read_bytes()
            field(p,"Name").locator("input").fill("bounded")
            click_save(p,"Name")
            confirmed(p,"Name","bounded")
            after=path.read_bytes()
            assert after.startswith(before) and len(records(root))==1
            return len(after)-len(before)
        finally:context.close()


with tempfile.TemporaryDirectory(prefix="confectory-target-") as parent:
    base=Path(parent)
    root=base/"store"
    with sync_playwright() as playwright:
        browser=playwright.chromium.launch(
            executable_path=os.environ.get("CONFECTORY_BROWSER") or (None if windows else "/usr/bin/chromium"),
            headless=True,args=[] if windows else ["--no-sandbox"])
        try:
            with server(root,"server",crash=True) as (url,tokens):
                # A separate process cannot resume an active journal writer.
                competing=subprocess.run([dotnet,str(dll),"--resume-target-collaboration-test",str(root),"8765"],
                    capture_output=True,timeout=15)
                assert competing.returncode!=0 and b"READY " not in competing.stdout
                replay=verify(browser,url,tokens,root)
            path=root/"confirmed.journal"
            confirmed_bytes=path.read_bytes()
            with path.open("ab") as interrupted:
                interrupted.write(struct.pack("<ii",100,~100)+b"partial")
            with server(root,"resume",create=False) as (url,tokens):
                context,p,_,_=enter(browser,url,tokens["writerA"])
                try:
                    confirmed(p,"Count",9)
                    confirmed(p,"Name","independent")
                    assert api(url,tokens["writerA"],"/api/submit",replay,session=p.evaluate("session"))["version"]==2
                    assert path.read_bytes()==confirmed_bytes
                finally:context.close()
            print("PASS server restart replays both fields, removes only incomplete tail and deduplicates old commit")
            sizes=[solo_size(browser,base/f"size-{count}",count) for count in (6,400)]
            assert sizes[0]==sizes[1]
            print("PASS one field appends",sizes[0],"bytes with either 6 or 400 unrelated-object inventory")
        finally:browser.close()
    with path.open("ab") as corrupt:
        corrupt.write(struct.pack("<ii",1,~1)+b"x"+bytes(32))
    damaged=path.read_bytes()
    result=subprocess.run([dotnet,str(dll),"--resume-target-collaboration-test",str(root),"8765"],
        capture_output=True,timeout=15)
    assert result.returncode!=0 and b"READY " not in result.stdout and path.read_bytes()==damaged
    print("PASS complete checksum failure blocks restart and preserves evidence")
if not windows:
    for trace in evidence.glob("*.strace"):
        lines=trace.read_text().splitlines()
        assert sum("execve(" in line for line in lines)==1
        assert sum('confirmed.journal"' in line for line in lines)==1
        assert not any(".dll" in line and (str(base) in line or "csc.dll" in line or "/targets/dotnet/" in line) for line in lines)
    print("PASS compiler launches 0, project DLL opens 0")
