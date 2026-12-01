"""Actual loopback Chromium probe; run under tests/run_isolated_browser_test.py."""
import json, os, select, pathlib, socket, statistics, subprocess, sys, time, urllib.request, urllib.error, tempfile, shutil, signal
from playwright.sync_api import sync_playwright

repo=pathlib.Path(sys.argv[1]).resolve()
evidence=pathlib.Path(sys.argv[2]).resolve()
evidence.mkdir(parents=True,exist_ok=False)
dotnet=os.environ["CONFECTORY_DOTNET"]
dll=repo/"headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
def start(label, timing=None):
    with socket.socket() as s:
        s.bind(("127.0.0.1",0));port=s.getsockname()[1]
    fixture=pathlib.Path(tempfile.mkdtemp(prefix="confectory-web-"+label+"-"))
    command=[dotnet,str(dll),str(fixture),str(port)]
    if label=="trusted":
        shutil.copytree(repo/"headless-core/LocalWebProbe/TrustedSample",fixture,dirs_exist_ok=True)
        (fixture/".confectory-web-disposable").touch()
        command.insert(2,"--trusted-sample")
        command=["strace","-f","-e","trace=execve,openat,openat2,open","-o",str(evidence/"trusted.strace"),*command]
    if label=="blueprint":
        subprocess.run([dotnet,str(dll),"--prepare-blueprint",str(fixture)],check=True)
        command.insert(2,"--trusted-blueprint")
        command=["strace","-f","-e","trace=execve,openat,openat2,open","-o",str(evidence/"blueprint.strace"),*command]
    if label=="correctness":command=["strace","-f","-e","trace=execve,openat,openat2,open","-o",str(evidence/"server.strace"),*command]
    env=os.environ.copy()
    if timing is not None:env["CONFECTORY_SAVE_TIMING"]="1" if timing else "0"
    proc=subprocess.Popen(command,env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,start_new_session=True)
    try:
        line=proc.stdout.readline()
        assert line.startswith("READY "), (line,proc.stderr.read() if proc.poll() is not None else "")
        tokens=json.loads(line[6:])["tokens"]
        url=f"http://127.0.0.1:{port}"
        for _ in range(100):
            try:
                with urllib.request.urlopen(url,timeout=.2) as r: assert r.status==200
                break
            except OSError:time.sleep(.05)
        else:raise RuntimeError("server did not start")
        return proc,url,tokens,fixture
    except BaseException:
        stop(proc);shutil.rmtree(fixture);raise
def stop(proc):
    try:os.killpg(proc.pid,signal.SIGTERM)
    except ProcessLookupError:pass
    try:proc.wait(timeout=10)
    except subprocess.TimeoutExpired:
        os.killpg(proc.pid,signal.SIGKILL);proc.wait(timeout=10)
    proc.stdin.close();proc.stdout.close();proc.stderr.close()
def api(url,token,path,body=None,expected=200,session=None):
    headers={"Authorization":"Bearer "+token}
    if session: headers["X-Probe-Session"]=session
    data=None
    if body is not None:
        headers["Content-Type"]="application/json";data=json.dumps(body).encode()
    req=urllib.request.Request(url+path,data=data,headers=headers)
    try:
        with urllib.request.urlopen(req,timeout=15) as r:code=r.status;text=r.read()
    except urllib.error.HTTPError as e:code=e.code;text=e.read()
    assert code==expected,(path,code,text)
    return json.loads(text) if text else None
def page_login(browser,url,token,mode):
    context=browser.new_context();page=context.new_page()
    page.goto(url+"?mode="+mode);page.locator("#token").fill(token);page.locator("#connect").click()
    page.locator("#open").wait_for(state="visible");page.wait_for_function("!document.getElementById('open').disabled")
    return context,page
def card(page,i):return page.locator(f'.window[data-id="Probe.App::Item{i}"]')
def open_six(page,edit=False):
    page.locator("#open").click()
    if edit:page.locator(".window input:not([disabled])").first.press("ArrowUp")
    page.wait_for_function("window.probe.allReady>0")
    assert page.locator('.window[data-ready="1"]').count()==6
    return page.evaluate("probe")
def snapshot(page):return page.evaluate("({...probe,origin:performance.timeOrigin})")
def wait_value(page,i,value):
    page.wait_for_function("([id,value])=>document.querySelector('.window[data-id=\"Probe.App::Item'+id+'\"] input')?.value===String(value)",arg=[i,value])
def save_click(page,i,value):
    c=card(page,i);c.locator("input").fill(str(value));c.get_by_role("button",name="저장").click()
    c.locator("small").get_by_text("확정 저장").wait_for()
def bench(browser,mode,trial):
    proc,url,tokens,fixture=start(f"bench-{trial}-{mode}")
    contexts=[]
    try:
        a,p=page_login(browser,url,tokens["writerA"],mode);contexts.append(a)
        initial=open_six(p,True);assert initial["firstInput"]>0
        metrics=api(url,tokens["writerA"],"/api/metrics")
        assert metrics["opens"]==(7 if mode=="baseline" else 1)
        assert metrics["schemaResponses"]==(6 if mode=="baseline" else 1)
        b,q=page_login(browser,url,tokens["reader"],mode);contexts.append(b);open_six(q)
        c=card(p,0);c.get_by_role("button",name="점유",exact=True).click()
        c.get_by_role("button",name="해제").wait_for()
        q.wait_for_function("document.querySelector('.window[data-id=\"Probe.App::Item0\"]').dataset.occupied==='1'")
        saves=[]
        for i in range(2):
            value=100+trial*10+i
            p0,q0=snapshot(p),snapshot(q)
            save_click(p,0,value);wait_value(q,0,value)
            q.wait_for_function("(old)=>probe.events>old",arg=q0["events"])
            p.wait_for_function("(old)=>probe.events>old",arg=p0["events"])
            p1,q1=snapshot(p),snapshot(q)
            saves.append({"remoteMs":q1["origin"]+q1["lastDelta"]-p1["origin"]-p1["saveStart"],
                "saveMs":p1["saveEnd"]-p1["saveStart"],
                "payloadBytes":p1["bytes"]+p1["requestBytes"]+q1["bytes"]+q1["requestBytes"]-p0["bytes"]-p0["requestBytes"]-q0["bytes"]-q0["requestBytes"]})
        result={"mode":mode,"trial":trial,"connectMs":initial["connected"]-initial["connectStart"],
            "connectToFirstInputMs":initial["firstInput"]-initial["connectStart"],
            "openToFirstReadyMs":initial["firstReady"]-initial["openStart"],
            "openToFirstInputMs":initial["firstInput"]-initial["openStart"],
            "openToAllMs":initial["allReady"]-initial["openStart"],
            "initialPayloadBytes":initial["bytes"]+initial["requestBytes"],"initialMetrics":metrics,"saves":saves,
            "finalMetrics":api(url,tokens["writerA"],"/api/metrics")}
        assert result["finalMetrics"]["commits"]==2
        print(json.dumps(result),flush=True);return result
    finally:
        for c in contexts:c.close()
        stop(proc);shutil.rmtree(fixture)

def save_timing_probe(browser):
    for enabled in (False,True):
        proc,url,tokens,fixture=start("save-timing",timing=enabled)
        contexts=[]
        try:
            a,p=page_login(browser,url,tokens["writerA"],"shared");contexts.append(a);open_six(p)
            b,q=page_login(browser,url,tokens["reader"],"shared");contexts.append(b);open_six(q)
            c=card(p,0)
            c.get_by_role("button",name="점유",exact=True).click()
            c.get_by_role("button",name="해제").wait_for()
            save_click(p,0,7);wait_value(q,0,7)
            assert b"data Count = 7;" in (fixture/"item0.celem").read_bytes()
            if enabled:
                assert select.select([proc.stdout],[],[],5)[0]
                line=proc.stdout.readline()
                assert line.startswith("SAVE_TIMING ")
                report=json.loads(line[len("SAVE_TIMING "):])
                assert set(report)=={"status","parsedDocuments","memoReusedDocuments","phases"} and report["status"]==200
                assert set(report["phases"])=={"HttpTotal","StateCall","GateWait","Storage","ViewPublication"}
                assert report["parsedDocuments"]==0 and report["memoReusedDocuments"]==0
                for phase in report["phases"].values():
                    assert set(phase)=={"ms","calls"} and phase["calls"]==1 and phase["ms"]>=0
                assert report["phases"]["HttpTotal"]["ms"]>=report["phases"]["StateCall"]["ms"]>=report["phases"]["Storage"]["ms"]
                assert not select.select([proc.stdout],[],[],.3)[0], "duplicate or unrelated timing report"
                print("PASS opt-in Save timing: numeric phases only, one report, real confirmed file and reader")
            else:
                assert not select.select([proc.stdout],[],[],.3)[0], "timing emitted without opt-in"
                print("PASS ordinary Save emits no timing report")
        finally:
            for context in contexts:context.close()
            stop(proc);shutil.rmtree(fixture)

def default_save_failure(browser):
    proc,url,tokens,fixture=start("save-permission")
    contexts=[]
    try:
        def enter(token):
            context=browser.new_context()
            contexts.append(context)
            page=context.new_page()
            page.goto(url)
            page.locator("#token").fill(token)
            page.locator("#connect").click()
            page.wait_for_function("!document.getElementById('open').disabled")
            open_six(page)
            return page

        p=enter(tokens["writerA"])
        q=enter(tokens["reader"])
        c=card(p,0)
        c.get_by_role("button",name="점유",exact=True).click()
        c.get_by_role("button",name="해제").wait_for()
        value=api(url,tokens["writerA"],"/api/object/Probe.App::Item0")["value"]
        pending={"id":"Probe.App::Item0","field":"Count","value":7,"version":value["version"]}
        api(url,tokens["reader"],"/api/save",pending,403)
        api(url,tokens["writerA"],"/api/save",pending,409)
        save_click(p,0,7)
        api(url,tokens["writerA"],"/api/save",pending,409,session=p.evaluate("tabSession"))
        wait_value(q,0,7)
        reopened=enter(tokens["reader"])
        wait_value(reopened,0,7)
        before={path.name:path.read_bytes() for path in fixture.glob("*.celem")}
        lock=fixture/".confectory/source-transaction.lock"
        old_mode=lock.stat().st_mode
        lock.chmod(0o400)
        try:
            c.locator("input").fill("8")
            with p.expect_response(lambda r:r.url.endswith("/api/save")) as response:
                c.get_by_role("button",name="저장").click()
            assert response.value.status==409
            c.locator("small").get_by_text("Host filesystem denied Save; input retained; restart probe for verification").wait_for()
            assert c.locator("input").input_value()=="8"
            wait_value(q,0,7)
            assert {path.name:path.read_bytes() for path in fixture.glob("*.celem")}==before
            api(url,tokens["writerA"],"/api/bootstrap",expected=409)
        finally:
            lock.chmod(old_mode)
        print("PASS default 6-window claim, save 0→7, reader/reopen, filesystem failure and retained input")
    finally:
        for context in contexts:context.close()
        stop(proc);shutil.rmtree(fixture)

def control(proc, command, expected="OK"):
    proc.stdin.write(command+"\n")
    proc.stdin.flush()
    assert select.select([proc.stdout], [], [], 30)[0], command
    assert proc.stdout.readline().strip().startswith(expected), command

def live_changes(proc, url, tokens, fixture, p, q, contexts):
    a,b=tokens["writerA"],tokens["writerB"]
    id0="Probe.App::Item0"
    sessions={a:p.evaluate("tabSession"), b:q.evaluate("tabSession")}
    obj=lambda token:api(url,token,"/api/object/"+id0)["value"]
    boot=lambda token:api(url,token,"/api/bootstrap")
    save=lambda token,value,version,expected=200:api(url,token,"/api/save",
        {"id":id0,"field":"Count","value":value,"version":version},expected,session=sessions[token])
    original_schema=boot(b)["schemas"][0]["version"]
    old=obj(b)
    card(q,0).locator("input").fill("888")
    before={path.name:path.read_bytes() for path in fixture.glob("*.celem")}
    control(proc,"schema add")
    for page in (p,q):
        card(page,0).locator(".definition").get_by_text("Enabled (bool)",exact=False).wait_for()
    assert boot(b)["schemas"][0]["version"]!=original_schema
    assert card(q,0).locator("input").input_value()=="888"
    save(b,888,old["version"],409)
    assert all(path.read_bytes()==before[path.name] for path in fixture.glob("*.celem") if path.name!="public.celem")
    assert "field Enabled single general bool;" in (fixture/"public.celem").read_text()

    old=obj(b)
    control(proc,"write off")
    q.wait_for_function("document.querySelector('.window[data-id=\"Probe.App::Item0\"] input').disabled")
    save(b,888,old["version"],403)
    assert card(q,0).locator("input").input_value()=="888"
    control(proc,"write on")
    q.wait_for_function("!document.querySelector('.window[data-id=\"Probe.App::Item0\"] input').disabled")
    api(url,b,"/api/claim",{"id":id0},session=q.evaluate("tabSession"))
    save(b,888,old["version"],409)
    # A schema-only removal clears definitions but preserves readable drafts.
    control(proc,"schema off")
    q.wait_for_function("[...document.querySelectorAll('.definition')].every(x=>x.textContent==='')")
    assert q.evaluate("schemas.size")==0
    assert obj(b)["values"]["Count"]==45
    save(b,888,obj(b)["version"],403)
    assert card(q,0).locator("input").input_value()=="888"
    control(proc,"schema on")
    card(q,0).locator(".definition").get_by_text("Enabled (bool)",exact=False).wait_for()
    assert card(q,0).locator("input").input_value()=="888"

    # Freeze a fresh context after bootstrap, then revoke read before object reads.
    race_context,r=page_login(p.context.browser,url,b,"shared")
    contexts.append(race_context)
    cursor=boot(b)["cursor"]
    control(proc,"read off")
    card(q,0).wait_for(state="detached")
    api(url,b,"/api/object/"+id0,expected=403)
    api(url,b,"/api/object/"+id0+"?baseline=true",expected=403)
    save(b,888,old["version"],403)
    api(url,a,"/api/claim",{"id":id0},session=p.evaluate("tabSession"))
    save(a,46,obj(a)["version"])
    wait_value(p,0,46)
    replay=api(url,b,f"/api/events?after={cursor}")
    assert replay["reset"] and replay["events"]==[]
    r.locator("#open").click()
    card(r,1).locator('[aria-label="Count"]').wait_for()
    r.wait_for_function("probe.allReady>0")
    assert card(r,0).count()==0

    control(proc,"read on")
    for page in (q,r):
        wait_value(page,0,46)
        assert not page.evaluate("windows.get('Probe.App::Item0').dirty")
    # Pause the refresh request across a revoke/regrant pair. Even when the
    # final policy matches the original, the old readable draft must be purged.
    card(q,0).locator("input").fill("999")
    pending=[]
    def delay_refresh(route):
        pending.append(route)
    pattern="**/api/bootstrap?*sync=true"
    q.route(pattern,delay_refresh)
    control(proc,"read off")
    q.wait_for_timeout(150)
    assert pending, "read revocation did not request synchronized bootstrap"
    control(proc,"read on")
    pending[0].continue_()
    q.unroute(pattern,delay_refresh)
    wait_value(q,0,46)
    assert not q.evaluate("windows.get('Probe.App::Item0').dirty")
    api(url,a,"/api/release",{"id":id0},session=p.evaluate("tabSession"))
    card(q,0).get_by_role("button",name="점유",exact=True).click()
    save_click(q,0,47)
    wait_value(p,0,47)
    assert "data Count = 47;" in (fixture/"item0.celem").read_text()
    assert all(path.read_bytes()==before[path.name] for path in fixture.glob("*.celem") if path.name not in ("public.celem","item0.celem"))
    print("PASS schema persistence/version, separate grant changes, stale drafts, replay filtering and reconnect race")
    return {"schemaChanged":True,"finalCount":47}

def leases(browser, url, tokens, p, q, contexts, fixture):
    token = tokens["writerB"]
    id0 = "Probe.App::Item0"
    owner = card(q, 0)
    observer = card(p, 0)
    owner.get_by_role("button", name="해제").wait_for()
    owner.locator("input").fill("777")
    # A second page with the same bearer credential is a distinct editor.
    duplicate_context, duplicate = page_login(browser, url, token, "shared")
    contexts.append(duplicate_context)
    open_six(duplicate)
    card(duplicate, 0).get_by_role("button", name="점유 중").wait_for()
    other_session = duplicate.evaluate("tabSession")
    session = q.evaluate("tabSession")
    assert other_session != session
    for operation in ("claim", "release", "save"):
        payload = {"id": id0, "field": "Count", "value": 777, "version": "unused"}
        api(url, token, "/api/"+operation, payload, 409, session=other_session)

    q.context.set_offline(True)
    q.wait_for_timeout(600)
    q.context.set_offline(False)
    q.wait_for_function("document.querySelector('#status').textContent==='전체 창 준비'")
    assert q.evaluate("tabSession")==session and owner.locator("input").input_value()=="777"
    owner.get_by_role("button", name="해제").wait_for()
    save_click(q, 0, 48)
    wait_value(p, 0, 48)

    owner.locator("input").fill("999")
    q.context.set_offline(True)
    before = api(url, tokens["writerA"], "/api/metrics")["commits"]
    observer.get_by_role("button", name="점유", exact=True).wait_for(timeout=22000)
    assert api(url, tokens["writerA"], "/api/metrics")["commits"]==before
    card(duplicate, 0).get_by_role("button", name="점유", exact=True).wait_for()
    observer.get_by_role("button", name="점유", exact=True).click()
    save_click(p, 0, 49)
    observer.get_by_role("button", name="해제").click()

    q.context.set_offline(False)
    owner.get_by_role("button", name="점유", exact=True).wait_for()
    assert owner.locator("input").input_value()=="999"
    owner.get_by_role("button", name="점유", exact=True).click()
    owner.get_by_role("button", name="저장").click()
    owner.locator("small").get_by_text("Stale object version").wait_for()
    assert owner.locator("input").input_value()=="999"
    assert "data Count = 49;" in (fixture/"item0.celem").read_text()
    print("PASS short outage retains lease and draft, duplicate denied, expiry releases lease, old draft rejected")

def correctness(browser):
    proc,url,tokens,fixture=start("correctness");contexts=[]
    A=tokens["writerA"];B=tokens["writerB"];R=tokens["reader"];L=tokens["limited"]
    id0="Probe.App::Item0";id1="Probe.App::Item1";hidden="Probe.App::Item399"
    try:
        api(url,"forged","/api/bootstrap",expected=401)
        allowed=api(url,L,"/api/bootstrap")
        assert [s["id"] for s in api(url,A,"/api/bootstrap")["schemas"]]==["Probe.App::Public"]
        assert allowed["schemas"]==[] and [o["id"] for o in allowed["objects"]]==[id1]
        for token in (A,B,R,L):
            api(url,token,"/api/object/"+hidden,expected=403)
        assert "PRIVATE_VALUE" not in json.dumps(api(url,L,"/api/object/"+id1))
        api(url,R,"/api/claim",{"id":id0},403)
        api(url,R,"/api/save",{"id":id0,"field":"Count","value":9,"version":"fake","role":"writerA"},403)
        files={p.name:p.read_bytes() for p in fixture.glob("*.celem")}
        a,p=page_login(browser,url,A,"shared");contexts.append(a);open_six(p)
        b,q=page_login(browser,url,B,"shared");contexts.append(b)
        held=[]
        def delay(route):
            if not held:held.append(route)
            else:route.continue_()
        q.route("**/api/events?*",delay)
        open_six(q)
        q.wait_for_timeout(50)
        assert held and card(q,0).locator("input").input_value()=="0"
        c=card(p,0);c.get_by_role("button",name="점유",exact=True).click();c.get_by_role("button",name="해제").wait_for()
        before=api(url,A,"/api/object/"+id0)["value"]
        assert files=={x.name:x.read_bytes() for x in fixture.glob("*.celem")}
        api(url,B,"/api/claim",{"id":id0},409,session=q.evaluate("tabSession"))
        api(url,A,"/api/save",{"id":id0,"field":"Count","value":"invalid","version":before["version"]},409,session=p.evaluate("tabSession"))
        assert api(url,A,"/api/metrics")["commits"]==0 and (fixture/"item0.celem").read_bytes()==files["item0.celem"]
        save_click(p,0,44)
        assert card(q,0).locator("input").input_value()=="0"
        held[0].continue_();q.unroute("**/api/events?*",delay)
        wait_value(q,0,44)
        assert api(url,A,"/api/object/"+id0)["value"]["version"]!=before["version"]
        print("PASS commit between initial object fetch and subscription converges without refresh")
        card(q,0).locator("input").fill("777")
        save_click(p,0,45)
        q.wait_for_function("document.querySelector('.window[data-id=\"Probe.App::Item0\"] small').textContent.includes('입력 보존')")
        assert card(q,0).locator("input").input_value()=="777"
        c.get_by_role("button",name="해제").click()
        card(q,0).get_by_role("button",name="점유",exact=True).wait_for()
        card(q,0).get_by_role("button",name="점유",exact=True).click();card(q,0).get_by_role("button",name="저장").click()
        card(q,0).locator("small").get_by_text("Stale object version").wait_for()
        assert card(q,0).locator("input").input_value()=="777"
        # Allowed subscriber has no schema permission and receives only its object.
        lcursor=allowed["cursor"]
        api(url,A,"/api/claim",{"id":id1},session=p.evaluate("tabSession"))
        v=api(url,A,"/api/object/"+id1)["value"]
        api(url,A,"/api/save",{"id":id1,"field":"Count","value":123,"version":v["version"]},session=p.evaluate("tabSession"))
        ev=api(url,L,f"/api/events?after={lcursor}")
        assert ev["events"] and all(e["id"]==id1 for e in ev["events"])
        assert any(e["kind"]=="data" and e["values"]=={"Count":123} for e in ev["events"])
        assert all(x.read_bytes()==data for name,data in files.items() if name not in ("item0.celem","item1.celem") for x in [fixture/name])
        assert "data Count = 45;" in (fixture/"item0.celem").read_text()
        assert "data Count = 123;" in (fixture/"item1.celem").read_text()
        assert api(url,A,"/api/metrics")["opens"]==1
        # Reconnect with a fresh browser context; fetch current snapshot.
        rctx,rpage=page_login(browser,url,R,"shared");contexts.append(rctx);open_six(rpage)
        wait_value(rpage,0,45);wait_value(rpage,1,123)
        # Explicit independent disk reopen using the comparison read route.
        assert api(url,A,"/api/object/"+id0+"?baseline=true")["value"]["values"]["Count"]==45
        print("PASS independent permissions, occupancy, stale input retention, unrelated bytes, reconnect and independent reopen")
        changes=live_changes(proc,url,tokens,fixture,p,q,contexts)
        leases(browser,url,tokens,p,q,contexts,fixture)
        return {"metrics":api(url,A,"/api/metrics"),"changes":changes}
    finally:
        for c in contexts:c.close()
        stop(proc);shutil.rmtree(fixture)
def trusted_flow(browser):
    proc,url,tokens,fixture=start("trusted")
    contexts=[]
    trace=evidence/"trusted.strace"
    entry="Probe.App::Item0"
    try:
        writer,p=page_login(browser,url,tokens["writerA"],"shared")
        host,q=page_login(browser,url,tokens["host"],"shared")
        contexts += [writer,host]
        for page in (p,q):
            page.locator("#open").click()
            wait_value(page,0,7)
        assert p.locator("#run").is_hidden()
        api(url,tokens["writerA"],"/api/run",{"version":"unused","function":"anything"},403)
        api(url,tokens["reader"],"/api/run",{"version":"unused"},403)
        old_version=api(url,tokens["host"],"/api/object/"+entry)["value"]["version"]
        def open_body(page):
            with page.expect_response(lambda response: response.url.endswith("/api/body")) as response:
                page.locator("#body-open").click()
            assert response.value.ok
            state=response.value.json()
            page.locator("#body-status").get_by_text(state["body"]["revision"],exact=False).wait_for()
            return state
        def run(text):
            open_body(q)
            q.locator("#run").click()
            q.locator("#run").wait_for(state="visible")
            q.wait_for_function("!document.querySelector('#run').disabled",timeout=60000)
            output=q.locator("#run-result").text_content()
            assert text in output, output
            return output
        first=run("출력 14 · 저장 값 7")
        card(p,0).get_by_role("button",name="점유",exact=True).click()
        card(p,0).locator("input").fill("9")
        assert run("출력 14 · 저장 값 7")==first
        assert card(p,0).locator("input").input_value()=="9"
        start_save=trace.stat().st_size
        save_click(p,0,9)
        wait_value(q,0,9)
        assert api(url,tokens["host"],"/api/object/"+entry+"?baseline=true")["value"]["values"]["Count"]==9
        with trace.open("rb") as reader:
            reader.seek(start_save)
            phase=reader.read()
        assert b"execve(" not in phase and b".dll" not in phase, "ordinary Save invoked a compiler or opened a DLL"
        assert "data Count = 9;" in (fixture/"item0.celem").read_text()
        assert api(url,tokens["host"],"/api/run",{"version":old_version},409)["revision"]
        assert run("출력 18 · 저장 값 9")!=first
        api(url,tokens["writerA"],"/api/save",{"id":entry,"field":"Count","value":111,"version":old_version},
            409,session=p.evaluate("tabSession"))
        save_click(p,0,-1)
        wait_value(q,0,-1)
        failure=run("Count must be nonnegative")
        assert "Run failed" in failure and "출력 18" not in failure
        source=fixture/"evaluate.csbody"
        approved=source.read_bytes()
        source.write_bytes(approved+b"\n// changed after open")
        drift=run("Exact saved body and operator approval required")
        assert "출력" not in drift
        source.write_bytes(approved)
        assert "Run failed" in run("Count must be nonnegative")
        save_click(p,0,9)
        wait_value(q,0,9)
        first_body=open_body(p)
        old_body=first_body["body"]["revision"]
        content={path: path.read_bytes() for path in fixture.rglob("*") if path.is_file() and ".confectory" not in path.parts}
        p.locator("#body-text").fill("return count * 3;\n")
        p.locator("#body-open").click()
        assert p.locator("#body-text").input_value()=="return count * 3;\n"
        assert "출력 18" in run("출력 18")
        before_body_save=trace.stat().st_size
        def save_body(page):
            with page.expect_response(lambda response: response.url.endswith("/api/body") and
                                      response.request.method=="POST") as response:
                page.locator("#body-save").click()
            assert response.value.ok, response.value.text()
            return response.value.json()
        saved=save_body(p)
        assert source.read_bytes()==b"return count * 3;\n"
        assert all(path.read_bytes()==data for path,data in content.items() if path!=source)
        with trace.open("rb") as reader:
            reader.seek(before_body_save)
            phase=reader.read()
        assert b"execve(" not in phase and b".dll" not in phase
        for token in (tokens["host"],tokens["reader"],tokens["writerB"]):
            api(url,token,"/api/body",{"revision":saved["body"]["revision"],"text":"return 0;"},403)
        api(url,tokens["writerA"],"/api/body",{"revision":old_body,"text":"return 0;"},409)
        assert "approval" in run("Exact saved body and operator approval required")
        def approve(result):
            body=result["body"]
            control(proc,"approve "+result["projectRevision"]+" "+body["revision"]+" "+body["bodyHash"])
        approve(saved)
        assert "출력 27" in run("출력 27")
        p.locator("#body-text").fill("return ;\n")
        bad=save_body(p)
        assert source.read_bytes()==b"return ;\n"
        assert open_body(q)["body"]["text"]=="return ;\n"
        approve(bad)
        diagnostic=run("Compile failed")
        assert "error CS" in diagnostic and "출력 27" not in diagnostic
        assert bad["body"]["revision"] in diagnostic
        p.locator("#body-text").fill("return count + 100;\n")
        unapproved=save_body(p)
        body=unapproved["body"]
        control(proc,"approve "+unapproved["projectRevision"]+" "+body["revision"]+" "+body["bodyHash"],"ERROR")
        run("Exact saved body and operator approval required")
        print("PASS source-only browser save, exact console approval, changed output and compiler diagnostic")
        print("PASS trusted project open, two-browser save/reopen, committed-only Run, denied roles, stale versions and failures")
    finally:
        for context in contexts:context.close()
        stop(proc)
        shutil.rmtree(fixture)
    trace_lines=trace.read_text().splitlines()
    assert any("csc.dll" in line for line in trace_lines), "Run did not exercise Roslyn"
    return {"counts":[7,9,-1],"successfulOutputs":[14,18]}
def compound_draft(p,q,url,tokens,fixture,trace):
    before={path:path.read_bytes() for path in fixture.rglob("*") if path.is_file()}
    trace_start=trace.stat().st_size
    for page in (p,q):
        page.locator("#compound-open").click()
        page.locator("#compound-structure [data-cell=other]").wait_for()
    writer=p.locator("#compound-structure")
    observer=q.locator("#compound-structure")
    original=writer.inner_html()
    assert observer.inner_html()==original
    assert writer.locator("[data-cell]").evaluate_all("(rows)=>rows.map(row=>row.dataset.cell)")==[
        "before","other","inner","tail","after"]
    assert q.locator("#compound-remove").is_hidden()
    state=api(url,tokens["writerA"],"/api/compound-draft")
    revision={"revision":state["revision"]}
    for role in ("host","writerB","reader"):
        api(url,tokens[role],"/api/compound-draft",revision,403)
    api(url,tokens["writerA"],"/api/compound-draft",{**revision,"graph":{}},400)
    requests=[]
    def record(request):
        if request.method=="POST": requests.append(request.url)
    p.on("request",record)
    p.locator("#compound-remove").click()
    dialog=p.locator("#compound-confirm")
    dialog.get_by_role("button",name="취소").click()
    assert writer.inner_html()==original and not requests
    p.locator("#compound-remove").click()
    with p.expect_response(lambda r: r.url.endswith("/api/compound-draft") and r.request.method=="POST") as response:
        dialog.get_by_role("button",name="초안에서 제거").click()
    assert response.value.ok,response.value.text()
    preview=response.value.json()
    assert preview["removed"]==["other/inner","other/tail"]
    assert preview["graph"]["nodes"]==[state["graph"]["nodes"][0],state["graph"]["nodes"][2]]
    assert preview["graph"]["exits"]==state["graph"]["exits"]
    writer.locator("[data-cell=other]").wait_for(state="detached")
    assert writer.locator("[data-cell]").evaluate_all("(rows)=>rows.map(row=>row.dataset.cell)")==["before","after"]
    writer.get_by_text("next → after",exact=True).wait_for()
    assert observer.inner_html()==original
    assert api(url,tokens["host"],"/api/compound-draft")["graph"]==state["graph"]
    p.locator("#compound-undo").click()
    assert writer.inner_html()==original
    assert observer.inner_html()==original
    assert p.locator("#compound-undo").is_hidden()
    assert len(requests)==1 and requests[0].endswith("/api/compound-draft")
    dependency=fixture/"step.csbody"
    original_bytes=dependency.read_bytes()
    try:
        dependency.write_bytes(original_bytes+b" ")
        p.locator("#compound-remove").click()
        dialog.get_by_role("button",name="초안에서 제거").click()
        p.locator("#compound-status").get_by_text("Compound preview rejected",exact=False).wait_for()
        assert writer.inner_html()==original and observer.inner_html()==original
        assert p.locator("#compound-undo").is_hidden()
    finally:
        dependency.write_bytes(original_bytes)
    p.remove_listener("request",record)
    assert {path:path.read_bytes() for path in fixture.rglob("*") if path.is_file()}==before
    with trace.open("rb") as file:
        file.seek(trace_start)
        phase=file.read()
    framework = os.fsencode(pathlib.Path(dotnet).resolve().parent / "shared") + b"/"
    dll_opens = [line for line in phase.splitlines() if b".dll" in line and framework not in line]
    assert b"execve(" not in phase and not dll_opens, dll_opens
    return original

def blueprint_flow(browser):
    proc,url,tokens,fixture=start("blueprint")
    contexts=[]
    trace=evidence/"blueprint.strace"
    item="Probe.App::Item0"
    try:
        writer,p=page_login(browser,url,tokens["writerA"],"shared")
        host,q=page_login(browser,url,tokens["host"],"shared")
        contexts += [writer,host]
        for page in (p,q):
            page.locator("#open").click()
            wait_value(page,0,7)
        assert q.locator("#blueprint-structure").text_content()==""
        assert q.locator("#run").is_disabled()
        assert p.locator("#run").is_hidden()
        before_read=trace.stat().st_size
        for page in (p,q):
            page.locator("#blueprint-open").click()
            structure=page.locator("#blueprint-structure")
            for cell in ("true → box","false → exit:skip","first · Probe.App::Step","second · C# 셀"):
                structure.get_by_text(cell,exact=True).wait_for()
        with trace.open("rb") as file:
            file.seek(before_read)
            segment=file.read()
        assert b"execve(" not in segment and b".dll" not in segment
        def open_node(page):
            with page.expect_response(lambda r: r.url.endswith("/api/body")) as response:
                page.get_by_role("button",name="second 셀 본문 열기").click()
            assert response.value.ok, response.value.text()
            state=response.value.json()
            page.locator("#body-status").get_by_text(state["body"]["revision"],exact=False).wait_for()
            return state
        compound_original=compound_draft(p,q,url,tokens,fixture,trace)
        original=open_node(q)
        graph=api(url,tokens["host"],"/api/blueprint")
        selection={"version":api(url,tokens["host"],"/api/object/"+item)["value"]["version"],
                   "bodyRevision":original["body"]["revision"],"graphRevision":graph["revision"]}
        for token in (tokens["writerA"],tokens["reader"]):
            api(url,token,"/api/run",selection,403)
        api(url,tokens["host"],"/api/run",{**selection,"graphRevision":"stale"},409)
        def run(expected):
            q.locator("#run").click()
            q.wait_for_function("!document.querySelector('#run').disabled",timeout=90000)
            output=q.locator("#run-result").text_content()
            assert expected in output, output
            return output
        first=run("출력 9 · 저장 값 7")
        assert "분기 true" in first
        card(p,0).get_by_role("button",name="점유",exact=True).click()
        card(p,0).locator("input").fill("-2147483648")
        assert run("출력 9 · 저장 값 7")==first
        before_save=trace.stat().st_size
        save_click(p,0,-2147483648)
        wait_value(q,0,-2147483648)
        with trace.open("rb") as file:
            file.seek(before_save)
            segment=file.read()
        assert b"execve(" not in segment and b".dll" not in segment
        api(url,tokens["host"],"/api/run",selection,409)
        p.locator("#compound-remove").click()
        p.locator("#compound-confirm").get_by_role("button",name="초안에서 제거").click()
        p.locator("#compound-status").get_by_text("복합 초안 기준이 오래됐습니다",exact=False).wait_for()
        assert p.locator("#compound-structure").inner_html()==compound_original
        assert p.locator("#compound-undo").is_hidden()
        print("PASS local compound proposal/cancel/single Undo, exact children/order/routes, stale and role rejection, no writes or build")
        open_node(q)
        false_result=run("출력 -1 · 저장 값 -2147483648")
        assert "분기 false" in false_result
        # Step throws on negative input, proving it was skipped on this branch.
        save_click(p,0,2147483647)
        wait_value(q,0,2147483647)
        overflow_body=open_node(q)
        failure=run("Run failed")
        assert "overflow" in failure.lower() and overflow_body["body"]["revision"] in failure
        for path in ("graph.json","step.csbody","step.celem","target/portable.celem"):
            dependency=fixture/path
            original=dependency.read_bytes()
            dependency.write_bytes(original+b" ")
            failure=run("Saved sample verification failed")
            assert path in failure and "출력" not in failure
            dependency.write_bytes(original)
        save_click(p,0,7)
        wait_value(q,0,7)
        old=open_node(p)
        open_node(q)
        node_path=fixture/"box-second.node.json"
        unchanged={path:path.read_bytes() for path in fixture.rglob("*") if path.is_file() and ".confectory" not in path.parts and path!=node_path}
        original_record=node_path.read_bytes()
        p.locator("#body-text").fill("return checked(value * 3);")
        p.get_by_role("button",name="second 셀 본문 열기").click()
        assert p.locator("#body-text").input_value()=="return checked(value * 3);"
        run("출력 9 · 저장 값 7")
        def save_node():
            position=trace.stat().st_size
            with p.expect_response(lambda r: r.url.endswith("/api/body") and r.request.method=="POST") as response:
                p.locator("#body-save").click()
            assert response.value.ok, response.value.text()
            state=response.value.json()
            with trace.open("rb") as stream:
                stream.seek(position)
                segment=stream.read()
            assert b"execve(" not in segment and b".dll" not in segment
            assert all(path.read_bytes()==data for path,data in unchanged.items())
            return state
        changed=save_node()
        assert node_path.read_bytes()==original_record.replace(rb"return checked(value \u002B 1);",b"return checked(value * 3);")
        api(url,tokens["writerA"],"/api/body",{"revision":old["body"]["revision"],"text":"return 0;"},409)
        for role in ("host","writerB","reader"):
            api(url,tokens[role],"/api/body",{"revision":changed["body"]["revision"],"text":"return 0;"},403)
        run("Exact saved cell and operator approval required")
        assert open_node(q)["body"]["text"]=="return checked(value * 3);"
        run("Exact saved cell and operator approval required")
        def approve(state):
            body=state["body"]
            control(proc,"approve "+state["projectRevision"]+" "+body["revision"]+" "+body["bodyHash"])
        approve(changed)
        run("출력 24 · 저장 값 7")
        save_click(p,0,-2)
        wait_value(q,0,-2)
        run("Exact saved cell and operator approval required")
        approve(open_node(q))
        run("출력 -1 · 저장 값 -2")
        unchanged[fixture/"item0.celem"]=(fixture/"item0.celem").read_bytes()
        open_node(p)
        p.locator("#body-text").fill("return + ;")
        bad=save_node()
        assert open_node(q)["body"]["text"]=="return + ;"
        approve(bad)
        diagnostic=run("Compile failed")
        assert bad["body"]["revision"] in diagnostic and "출력" not in diagnostic
        print("PASS Blueprint cell draft, source-only save/reopen, exact approvals, both branches and compiler failure")
        print("PASS Blueprint read-only cells, both saved branches, skipped calls, stale/role/drift rejection, trace-clean read and Save")
    finally:
        for context in contexts:context.close()
        stop(proc)
        shutil.rmtree(fixture)
    lines=trace.read_text()
    assert "Confectory.Build.DotNet.dll" in lines and "csc.dll" in lines
    return {"branches":[True,False],"outputs":[9,-1]}

with sync_playwright() as pw:
    browser=pw.chromium.launch(executable_path="/usr/bin/chromium",headless=True,args=["--no-sandbox"])
    try:
        save_timing_probe(browser)
        default_save_failure(browser)
        blueprint=blueprint_flow(browser)
        trusted=trusted_flow(browser)
        rows=[]
        for trial in range(3):
            for mode in (("baseline","shared") if trial%2==0 else ("shared","baseline")):
                rows.append(bench(browser,mode,trial))
        checks=correctness(browser)
    finally:browser.close()
lines=(evidence/"server.strace").read_text().splitlines()
launches=[l for l in lines if "execve(" in l]
project_dlls=[l for l in lines if ("openat(" in l or "openat2(" in l or "open(" in l) and ".dll" in l and ("confectory-web-correctness-" in l or "csc.dll" in l or "/targets/dotnet/" in l)]
assert len(launches)==1 and not project_dlls, (launches,project_dlls)
print("PASS server runtime compiler launches 0, project DLL opens 0")
(evidence/"results.json").write_text(json.dumps({"runs":rows,"checks":checks,"trusted":trusted,"blueprint":blueprint},indent=2))
for mode in ("baseline","shared"):
    rr=[r for r in rows if r["mode"]==mode]
    print(mode,{k:round(statistics.median(r[k] for r in rr),2) for k in ("connectMs","connectToFirstInputMs","openToFirstReadyMs","openToFirstInputMs","openToAllMs","initialPayloadBytes")}, "remote ms",round(statistics.median(x["remoteMs"] for r in rr for x in r["saves"]),2),"repeat payload bytes",statistics.median(x["payloadBytes"] for r in rr for x in r["saves"]))
