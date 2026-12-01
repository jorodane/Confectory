"""Native Chromium target-only collaboration and durable field proof."""
import argparse
import queue
import stat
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
parser.add_argument("--failure",choices=("external","readonly","hardlink","same-bytes"),default="external")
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


def files(root):
    return {p.name:p.read_bytes() for p in root.glob("*.json")}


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
        # Simultaneous same-target requests cancel rather than choose a winner.
        click_save(p,"Count")
        field(q,"Count").get_by_role("button",name="반박").wait_for()
        current=json.loads(files(root)["item0-Count.json"])
        api(url,tokens["writerB"],"/api/propose",{"id":item,"field":"Count","version":current["version"]},409,voter)
        field(p,"Count").locator(".state").get_by_text("제안 취소 · 초안 보존",exact=True).wait_for()
        assert files(root)==before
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
        # A detected external field change cannot be overwritten or published.
        field(q,"Count").get_by_role("button",name="초안 취소").click()
        altered=root/"item0-Count.json"
        if args.failure=="readonly":
            altered.chmod(stat.S_IREAD)
        elif args.failure=="hardlink":
            os.link(altered,root/"unexpected-hardlink")
        elif args.failure=="same-bytes":
            substitute=root/"substitute"
            substitute.write_bytes(altered.read_bytes())
            substitute.replace(altered)
        else:
            altered.write_bytes(altered.read_bytes()+b" ")
        external=files(root)
        with p.expect_response(lambda response: response.url.endswith("/api/submit")) as failure_response:
            click_save(p,"Count")
        response=failure_response.value
        assert response.status==409
        failure=response.json()
        assert set(failure)=={"error","code","nativeCode"},failure
        allowed={"field_changed"} if args.failure in ("external","same-bytes") else {
            "write_access_failed","field_observation_failed"
        }
        assert failure["code"].split(".")[0] in allowed,failure
        if windows and args.failure=="hardlink":
            assert failure["code"]=="write_access_failed.link_count",failure
        if windows:
            backups=list(root.glob(".replace-*.previous"))
            assert any(p.read_bytes()==initial["item0-Name.json"] for p in backups)
        suffix=failure["code"]+(f' {failure["nativeCode"]}' if failure["nativeCode"] is not None else "")
        field(p,"Count").locator(".state").get_by_text(
            f"Storage uncertain; input retained [{suffix}]",exact=True).wait_for()
        click_save(p,"Count")
        field(p,"Count").locator(".state").get_by_text(
            f"Target blocked; input retained [{suffix}]",exact=True).wait_for()
        assert files(root)==external
        assert field(p,"Count").locator("input").input_value()=="10"
        confirmed(r,"Count",9)
        if args.failure=="readonly":
            altered.chmod(stat.S_IREAD|stat.S_IWRITE)
        field(p,"Name").locator("input").fill("after isolated failure")
        click_save(p,"Name")
        confirmed(r,"Name","after isolated failure")
        assert files(root)["item0-Count.json"]==external["item0-Count.json"]
        print("PASS storage reason stays visible, target retry blocked, independent field commits:",args.failure)
    finally:
        for context in contexts:context.close()


with tempfile.TemporaryDirectory(prefix="confectory-target-") as parent:
    root=Path(parent)/"store"
    with socket.socket() as sock:
        sock.bind(("127.0.0.1",0));port=sock.getsockname()[1]
    command=[dotnet,str(dll),"--target-collaboration-test",str(root),str(port)]
    if not windows:
        command=["strace","-f","-e","trace=execve,openat,openat2,open","-o",str(evidence/"server.strace"),*command]
    proc=subprocess.Popen(command,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,start_new_session=not windows)
    try:
        ready=queue.Queue()
        threading.Thread(target=lambda:ready.put(proc.stdout.readline()),daemon=True).start()
        first=ready.get(timeout=20)
        assert first.startswith("READY ")
        tokens=json.loads(first[6:])["tokens"]
        if windows:
            before=files(root)
            competing=subprocess.run(command,capture_output=True,timeout=20)
            assert competing.returncode!=0 and b"READY " not in competing.stdout
            assert files(root)==before
        url=f"http://127.0.0.1:{port}"
        for _ in range(100):
            try:
                with urllib.request.urlopen(url,timeout=1):break
            except OSError:time.sleep(.05)
        else:raise AssertionError("Server did not start")
        with sync_playwright() as playwright:
            browser=playwright.chromium.launch(
                executable_path=os.environ.get("CONFECTORY_BROWSER") or (None if windows else "/usr/bin/chromium"),
                headless=True,args=[] if windows else ["--no-sandbox"])
            try:verify(browser,url,tokens,root)
            finally:browser.close()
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
if windows:
    print("PASS Windows browser and file checks (Linux syscall trace unavailable)")
    sys.exit(0)
lines=(evidence/"server.strace").read_text().splitlines()
assert sum("execve(" in line for line in lines)==1
assert not any(".dll" in line and (str(root) in line or "csc.dll" in line or "/targets/dotnet/" in line) for line in lines)
for index in range(6):
    for name in ("Count","Name"):
        if (index,name) in {(0,"Count"),(0,"Name"),(2,"Count")}:
            continue
        path=str(root/f"item{index}-{name}.json")
        # One initialization create and one physical capture; no Save reads.
        assert sum(('"'+path+'"') in line for line in lines)==2, (index,name)
print("PASS no unrelated field rereads after initialization, compiler launches 0, project DLL opens 0")
