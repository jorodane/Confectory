using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task GroupNegotiationArchive()
    {
        string source=Path.Combine(tools.Root,"group-negotiation-archive"),store=source+"-store",config=source+"-home.json",
            one=Id("Anchorone"),two=Id("Anchortwo"),journal=Path.Combine(store,"incidents.journal");
        await tools.Emit(source);
        Append(source,"project.cproj","element TablePayload schema \"table-payload.celem\";");
        Write(source,"table-payload.celem",$"schema {Id("TablePayload")} {{ field Label single general string; field Flag single general bool; }}");
        Append(source,"pair-schema.celem",$"field Payload single compound {Id("TablePayload")};");
        Append(source,"anchorone.celem","data Payload = { Label = \"initial-one\"; Flag = false; };");
        Append(source,"anchortwo.celem","data Payload = { Label = \"initial-two\"; Flag = false; };");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Group archive",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string E(string name)=>"document.querySelector("+J("#"+name)+")";
        string Inside(string exp)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(exp)+")";
        string Case(string id)=>"negotiationObservation.cases.find(c=>c.id==="+J(id)+")";
        string Card(string id)=>"document.querySelector("+J("[data-negotiation-id='"+id+"']")+")";
        string Row(string id)=>"document.querySelector("+J("[data-table-row='"+id+"']")+")";
        string Cell(string id,string field)=>Row(id)+".querySelector("+J("[data-table-field='"+field+"']")+")";
        string Input(string id,string field)=>Cell(id,field)+".querySelector('input,select')";
        string Closed(string id,string field)=>"documents.get("+J(id)+")?.fields.get("+J(field)+")";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var page=await browser.NewPage(host.Url);
            await page.Fill(E("home-token"),host.Token);await page.Click(E("home-connect"));await page.Wait("!"+E("catalog")+".hidden");
            await page.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await page.Wait("editors.get('shared')?.ready===true");return page;
        }
        async Task<(Page Page,string Token,string Id)> Invite(HomeHost host,string label)
        {
            var invite=await host.ParticipantReply("invite shared "+label+" editor",true);
            var page=await browser.NewPage(host.Url+"project/shared/");await page.Fill(E("token"),invite["invitation"].S());await page.Click(E("join"));
            await page.Wait(Page.WorkspaceReady);return(page,(await page.Eval("token")).S(),invite["participant"].S());
        }
        async Task Choose(Page p,string id,string actor,bool owner=false)
        {
            await InspectConflict(p,owner?Inside(Card(id)):Card(id),owner);
            string click=Card(id)+"?.querySelector("+J("[data-candidate='"+actor+"']")+")";
            await p.Click(owner?Inside(click):click);
        }
        string first="",second="",failedId="",aToken="";
        int port;
        await using(var host=await StartHome(config))
        {
            port=host.Port;await using var owner=await Owner(host);
            var admitted=await Invite(host,"A");await using var a=admitted.Page;aToken=admitted.Token;
            var bAdmission=await Invite(host,"B");await using var b=bAdmission.Page;
            foreach(var p in new[]{a,b}){await p.Open(one);await p.Open(two);await p.PointerClick(E("conflict-toggle"));}
            await FlowPointer(owner,Inside(E("conflict-toggle")),"owner group log");
            await owner.Fill(Inside(E("catalog-search")),"Anchor");
            foreach(var id in new[]{one,two})await owner.Click(Inside("document.querySelector("+J("[data-select-id='"+id+"']")+")"));
            await owner.Click(Inside(E("table-open")));await owner.Wait(Inside("tableState.open&&!tableState.loading&&tableState.ids.length===2"));
            async Task<string> Column(string name)
            {
                string key=(await owner.Eval(Inside("tableOptions().find(item=>item.name==="+J(name)+").key"))).S();
                await owner.Fill(Inside(E("table-column")),key);await owner.Click(Inside(E("table-add-column")));return key;
            }
            string count=await Column("Count");
            foreach(var id in new[]{one,two})await owner.Click(Inside(Row(id)+".querySelector('input[type=checkbox]')"));
            await owner.Fill(Inside(E("table-fill-column")),count);
            await owner.Fill(Inside(Input(one,"Count")),"21");await owner.Fill(Inside(Input(two,"Count")),"22");
            await a.Input(two,"Count","32");await a.Close(two);
            await b.Input(one,"Count","41");await b.Close(one);
            await owner.Eval(Inside("window.groupWire=[];const groupFetch=window.fetch;window.fetch=async(path,opt)=>{if(opt?.method==='POST'&&opt.body)groupWire.push({path:String(path),body:JSON.parse(opt.body)});return groupFetch(path,opt)}"));
            await owner.Click(Inside(E("table-save-selected")));
            await a.Wait(Closed(two,"Count")+".incoming?.needsDecision===true");await b.Wait(Closed(one,"Count")+".incoming?.needsDecision===true");
            first=(await a.Eval(Closed(two,"Count")+".incoming.id")).S();
            await a.Click("[...document.querySelectorAll('#closed-drafts button')].find(x=>x.textContent==='반박')");
            await owner.Wait(Inside("tableGroup===null&&"+Case(first)+"?.group===true&&"+Case(first)+".targets.length===2"));
            await b.Wait(Case(first)+"?.invited===true");await InspectConflict(b,Card(first));await b.Click(Card(first)+".querySelector('[data-action=join]')");
            await owner.Wait(Inside(Case(first)+".participants.length===3&&"+Case(first)+".waiting===0"));
            That(Frames(store).Count==0,"Group veto committed data");
            await Choose(owner,first,bAdmission.Id,true);await owner.Wait(Inside("negotiationYield.has("+J(first)+")"));
            await Choose(a,first,bAdmission.Id);await a.Wait("negotiationYield.has("+J(first)+")");
            await Choose(b,first,bAdmission.Id);await b.Wait(Case(first)+".state==='agreed'");
            // A partial local group has no authority to acquire values
            // from the proposer, or silently submit just one target.
            await b.Click(Card(first)+".querySelector('[data-action=handoff]')");
            await b.Wait(E("conflict-status")+".textContent.includes('모든 현재 초안')");
            That(Frames(store).Count==0,"Incomplete handoff partially committed");
            await b.Input(two,"Count","42");
            var targets=await b.Eval(Case(first)+".targets");
            var reordered=targets!.AsArray().Reverse().Select(x=>x!.DeepClone()).ToArray();
            int wrong=await Api(b,"/project/shared/api/propose",new{id=reordered[0]!["id"].S(),field="Count",version=reordered[0]!["version"].I(),saveGroup=reordered,negotiation=first});
            That(wrong==409&&Frames(store).Count==0,"Reordered handoff scope accepted");
            await b.Click(Card(first)+".querySelector('[data-action=handoff]')");
            await b.Confirm(one,"Count",41);await b.Confirm(two,"Count",42);
            await owner.Wait(Inside(Closed(one,"Count")+".dirty&&"+Closed(two,"Count")+".dirty&&"+Closed(two,"Count")+".saved.value===42"));
            That(Frames(store).Count==1&&Frames(store)[0].Commit["Changes"]!.AsArray().Count==2,"Group handoff not one native transaction");
            That((await a.Eval(Closed(two,"Count")+".dirty&&"+Closed(two,"Count")+".input.value==='32'"))!.GetValue<bool>(),"Group handoff erased rebutter's draft");
            await owner.Click(Inside(Cell(one,"Count")+".querySelector('[data-table-action=reset]')"));
            await owner.Click(Inside(Cell(two,"Count")+".querySelector('[data-table-action=reset]')"));
            await a.Open(two);await a.Button(two,"Count","초안 취소");
            // Mixed independent scalar + complete typed root. The actual
            // child leaf is the veto; its exact base remains part of the
            // handoff and must not be dropped from the next proposal.
            await Column("$data:Payload");
            string rootLabel="[..."+Cell(two,"$data:Payload")+".querySelectorAll('[data-typed-path]')].find(e=>e.dataset.typedPath===JSON.stringify(['Label']))";
            await owner.Fill(Inside(Input(one,"Count")),"44");await owner.Fill(Inside(rootLabel),"owner-root");
            await a.Input(two,"$path:Payload/Flag","true");await a.Close(two);
            await owner.Click(Inside(E("table-save-across")));await a.Wait(Closed(two,"$path:Payload/Flag")+".incoming?.needsDecision===true");
            second=(await a.Eval(Closed(two,"$path:Payload/Flag")+".incoming.id")).S();
            await a.Click("[...document.querySelectorAll('#closed-drafts button')].find(el=>el.textContent==='반박')");
            await owner.Wait(Inside("tableGroup===null&&"+Case(second)+"?.basis.length>0&&"+Case(second)+".waiting===0"));
            await InspectConflict(a,Card(second));
            await a.Wait(Card(second)+".textContent.includes('Payload › Flag')&&!"+Card(second)+".textContent.includes('$path:')");
            await a.Capture(Path.Combine(tools.Evidence,"conflict-structure.png"));
            Console.WriteLine("CONFLICT local nested Payload / Flag located in group basis");
            await Choose(a,second,"owner");await a.Wait("negotiationYield.has("+J(second)+")");
            await Choose(owner,second,"owner",true);await owner.Wait(Inside(Case(second)+".state==='agreed'"));
            await owner.Click(Inside(Card(second)+".querySelector('[data-action=handoff]')"));
            await owner.Wait(Inside("tableGroup===null&&"+Closed(one,"Count")+".saved.value===44&&"+Closed(two,"$path:Payload/Label")+".saved.value.text==="+J(J("owner-root"))),45);
            await a.Wait(Closed(two,"$path:Payload/Flag")+".dirty&&"+Closed(two,"$path:Payload/Flag")+".input.value==='true'");
            That(Frames(store).Count==2&&Frames(store)[1].Commit["Changes"]!.AsArray().Count>2,"Mixed handoff lost native dependency plan");
            That((await owner.Eval(Inside("groupWire.filter(r=>r.path.endsWith('/api/propose')).every(r=>Object.keys(r.body).every(k=>['id','field','version','saveGroup','basis','negotiation'].includes(k))&&r.body.saveGroup.every(t=>Object.keys(t).sort().join(',')==='field,id,version'))")))!.GetValue<bool>(),"Group preflight disclosed values");
            // Actual host failure and durable owner disposition.
            var failed=await owner.Eval("(async()=>{const r=await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'shared',revision:9999,target:'portable',execute:false})});return await r.json()})()");
            failedId=failed!["id"].S();string failRow="document.querySelector("+J("[data-issue-job='"+failedId+"']")+")";
            await owner.Click(Inside(E("issue-toggle")));await owner.Wait(Inside(failRow+"?.textContent.includes('긴급')&&issueObservation.jobs?.some(j=>j.id==="+J(failedId)+")"));
            var job=await owner.Eval(Inside("issueObservation.jobs.find(j=>j.id==="+J(failedId)+")"));
            await using var otherOwner=await Owner(host);
            await otherOwner.Wait(Inside("issueObservation.jobs?.some(j=>j.id==="+J(failedId)+"&&j.disposition==='open')"));
            await owner.Click(Inside("[..."+failRow+".querySelectorAll('button')].find(b=>b.textContent==='확인 처리')"));
            await owner.Wait(Inside("issueDisposition.get("+J(failedId)+")==='resolved'"));
            await otherOwner.Wait(Inside("issueDisposition.get("+J(failedId)+")==='resolved'"));
            int stale=(await owner.Eval(Inside("(async()=>{try{await call('/api/issues/disposition',{id:"+J(failedId)+",version:"+job!["version"].I()+",expected:'open',disposition:'ignored'});return 200}catch{return 409}})()"))).I();
            That(stale==409&&await Api(a,"/project/shared/api/issues/disposition",new{id=failedId,version=1,expected="open",disposition="ignored"})==403,"Stale or nonowner disposition accepted");
            That((await a.Eval("(async()=>(await call('/api/issues')).jobs.length)()")).I()==0,"Guest received private job archive");
            That(Frames(store).Count==2&&File.Exists(journal),"Private incident disposition changed project or missing archive");
            var raw=Encoding.UTF8.GetString(ReadObservedBytes(journal));
            That(!raw.Contains("owner-root",StringComparison.Ordinal)&&!raw.Contains(aToken,StringComparison.Ordinal)&&!raw.Contains(source,StringComparison.Ordinal),"Incident archive included draft, credential or source path");
            Same(source,original);
        }
        // Source-independent exact archive replay; no case authority is
        // restored across a new host/session, even for the old owner.
        await using(var host=await StartHome(config,port))
        {
            await using var owner=await Owner(host);
            await owner.Click(Inside(E("conflict-toggle")));await owner.Fill(Inside(E("conflict-filter")),"history");
            await owner.Wait(Inside(Case(first)+"?.state==='committed'&&"+Case(first)+".confirmedRevision===1&&"+Case(second)+"?.confirmedRevision===2"));
            That((await owner.Eval(Inside(Card(first)+".querySelector('[data-action=handoff]')===null&&"+Case(first)+".participants.length===3")) )!.GetValue<bool>(),"Historical case restored a grant or lost actual participants");
            await owner.Click(Inside(E("issue-toggle")));await owner.Fill(Inside(E("issue-filter")),"resolved");
            string failRow="document.querySelector("+J("[data-issue-job='"+failedId+"']")+")";
            await owner.Wait(Inside(failRow+"?.textContent.includes('확인됨')&&"+failRow+".textContent.includes('과거 기록')"));
            That((await owner.Eval(Inside("!"+failRow+".textContent.includes('실제 로그 열기')")) )!.GetValue<bool>(),"Historical job fabricated current logs");
            await owner.Click(Inside("[..."+failRow+".querySelectorAll('button')].find(b=>b.textContent==='처리 취소')"));
            await owner.Fill(Inside(E("issue-filter")),"all");await owner.Wait(Inside(failRow+"!==null"));
            await owner.Click(Inside("[..."+failRow+".querySelectorAll('button')].find(b=>b.textContent==='무시')"));
            await owner.Wait(Inside("issueDisposition.get("+J(failedId)+")==='ignored'"));
            // A restarted Home retires previous room credentials. Check
            // denial explicitly, then check archive privacy as a real guest.
            await using var previous=await browser.NewPage(host.Url+"project/shared/");
            await previous.Fill(E("token"),aToken);await previous.Click(E("connect"));
            await previous.Wait(E("status")+".textContent.includes('room_closed')&&"+E("workspace")+".hidden");
            await using var guest=(await Invite(host,"A")).Page;
            Console.WriteLine("CONFLICT restart retired the old invitation, new participant joined");
            That((await guest.Eval("(async()=>{const i=await call('/api/issues'),c=await call('/api/conflicts');return i.jobs.length===0&&i.rebuttals.length===0&&c.cases.length===0})()"))!.GetValue<bool>(),"Guest rejoin exposed owner archive");
            That(Frames(store).Count==2,"Archive replay/disposition wrote project");Same(source,original);
        }
        byte[] accepted=File.ReadAllBytes(journal);
        using(var corrupt=new FileStream(journal,FileMode.Append,FileAccess.Write,FileShare.None)){corrupt.WriteByte(0x42);corrupt.Flush(true);}
        byte[] uncertain=File.ReadAllBytes(journal);
        That(uncertain.Length==accepted.Length+1,"Incident corruption fixture differs");
        await using(var host=await StartHome(config,port))
        {
            await using var owner=await Owner(host);await owner.Click(Inside(E("issue-toggle")));
            await owner.Wait(Inside("!issueObservation.archiveAvailable&&"+E("issue-status")+".textContent.includes('원장 확인 불가')"));
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await owner.Eval(Inside(Page.OpenAction(one)));await owner.Wait(Inside("windows.has("+J(one)+")"));
            await owner.Fill(Inside(Page.State(one,"Count")+".input"),"55");await owner.Click(Inside(Page.State(one,"Count")+".save"));
            await owner.Wait(Inside(Page.State(one,"Count")+".saved.value===55&&!"+Page.State(one,"Count")+".dirty"));
            That(Frames(store).Count==3&&ReadObservedBytes(journal).AsSpan().SequenceEqual(uncertain),"Archive uncertainty blocked ordinary Save or overwrote evidence");
            if(host.Trace is { } trace){var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains("incidents.journal",StringComparison.Ordinal)&&
                    !warm.Contains(source+"/",StringComparison.Ordinal)&&!warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                    "Ordinary Save accessed archive/original/compiler/DLL");}
            Same(source,original);
        }
        pass("native multi-target scalar and typed-root atomic handoff, exact membership/basis and target-only proposals, incomplete/reordered refusal, local peer drafts retained, durable owner incident and confirmed group receipt replay, disposition CAS and owner tab invalidation, guest denial, corruption fail-closed and independent zero-archive/source/compiler ordinary Save");
    }
}
