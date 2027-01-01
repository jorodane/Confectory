using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    static async Task InspectConflict(Page page,string card,bool embedded=false)
    {
        await page.Wait("!!("+card+")");
        if(!(await page.Eval(card+".open"))!.GetValue<bool>()){
            string summary=card+".querySelector('summary')";
            if(embedded)await FlowPointer(page,summary,"owner conflict detail");
            else await page.PointerClick(summary);
            await page.Wait(card+".open");
        }
    }

    public async Task Negotiation()
    {
        string source=Path.Combine(tools.Root,"native-negotiation-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        // Two independent declared fields on each object in this fixture.
        Append(source,"pair-schema.celem","field Flag single general bool;");
        Append(source,"anchorone.celem","data Flag = false;");
        Append(source,"anchortwo.celem","data Flag = false;");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Negotiation",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string obj=Id("Anchorone"),other=Id("Anchortwo"),field="Count";
        string Inside(string expr)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expr)+")";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Row(string id)=>"document.querySelector("+J("[data-negotiation-id=\""+id+"\"]")+")";
        string Case(string id)=>"negotiationObservation.cases.find(c=>c.id==="+J(id)+")";
        string Closed(string id,string name)=>"documents.get("+J(id)+")?.fields.get("+J(name)+")";
        await using var host=await StartHome(config);
        await host.ParticipantReply("owner shared "+secret,true);
        await using var owner=await browser.NewPage(host.Url);
        await owner.Fill(E("home-token"),host.Token);await owner.Click(E("home-connect"));await owner.Wait("!"+E("catalog")+".hidden");
        await owner.Click("document.querySelector('#project-list [data-open-project=shared]')");
        await owner.Wait("editors.get('shared')?.ready===true");
        async Task<Page> Invite(string label,string mode,string? target=null)
        {
            var inv=await host.ParticipantReply("invite shared "+label+" "+mode+(target is null?"":" "+target),true);
            var page=await browser.NewPage(host.Url+"project/shared/");await page.Fill(E("token"),inv["invitation"].S());await page.Click(E("join"));
            await page.Wait(Page.WorkspaceReady);return page;
        }
        await using var a=await Invite("A","editor");
        await using var b=await Invite("B","editor");
        await using var limited=await Invite("Limited","scoped-viewer",other);
        string aid=(await a.Eval("chatParticipant")).S(),bid=(await b.Eval("chatParticipant")).S();
        await owner.Eval(Inside(Page.OpenAction(obj)));await owner.Wait(Inside("windows.has("+J(obj)+")"));
        await a.Open(obj);await b.Open(other);
        await owner.Viewport(1400,920);await a.Viewport(840,760);
        foreach(var p in new[]{a,b})await p.PointerClick(E("conflict-toggle"));
        await FlowPointer(owner,Inside(E("conflict-toggle")),"owner conflict log");
        await owner.Eval(Inside("window.caseWire=[];const caseFetch=window.fetch;window.fetch=async(path,opt)=>{if(opt?.method==='POST'&&opt.body)caseWire.push({path:String(path),body:JSON.parse(opt.body)});return caseFetch(path,opt)}"));
        await a.Eval("window.caseWire=[];const caseFetch=window.fetch;window.fetch=async(path,opt)=>{if(opt?.method==='POST'&&opt.body)caseWire.push({path:String(path),body:JSON.parse(opt.body)});return caseFetch(path,opt)}");
        string of=Page.State(obj,field),af=Closed(obj,field),bf=Closed(obj,field);
        async Task<string> Veto(string authorValue,string aValue,string? bValue=null)
        {
            await owner.Fill(Inside(of+".input"),authorValue);await a.Open(obj);await a.Input(obj,field,aValue);
            if(bValue is not null){await b.Open(obj);await b.Input(obj,field,bValue);await b.Close(obj);}
            await a.Close(obj);
            await owner.Click(Inside(of+".save"));await a.Wait(af+".incoming?.needsDecision===true");
            if(bValue is not null)await b.Wait(bf+".incoming?.needsDecision===true");
            string id=(await a.Eval(af+".incoming.id")).S();
            await a.Click("[...document.querySelectorAll('#closed-drafts button')].find(el=>el.textContent==='반박')");
            await owner.Wait(Inside("!"+of+".pending"));await owner.Wait(Inside(Case(id)+"?.state==='open'"));
            await a.Wait(Case(id)+"?.state==='open'");return id;
        }
        async Task Choose(Page page,string id,string candidate,bool home=false)
        {
            await InspectConflict(page,home?Inside(Row(id)):Row(id),home);
            string click=Row(id)+".querySelector("+J("[data-candidate=\""+candidate+"\"]")+")";
            await page.Click(home?Inside(click):click);
        }
        string first=await Veto("41","42");
        await owner.Wait(Inside(Case(first)+".waiting===0&&"+Case(first)+".participants.length===2"));
        That(Frames(store).Count==0,"Rebuttal or case creation wrote project");
        That((await limited.Eval("(async()=>{const r=await call('/api/conflicts');return r.cases.length})()"))!.I()==0,"Unrelated scope saw case");
        That(await Api(limited,"/project/shared/api/conflicts/action",new{@case=first,action="choose",id=obj,field,version=1,candidate="owner"})==404,"Unrelated scope mutated case");
        // The case can show the local draft, never another person's input.
        await InspectConflict(a,Row(first));await InspectConflict(owner,Inside(Row(first)),true);
        string Values(string id)=>Row(id)+".querySelector('output').textContent";
        await a.Wait(Values(first)+".includes('내 초안 42')&&!"+Values(first)+".includes('41')");
        await owner.Wait(Inside(Values(first)+".includes('내 초안 41')&&!"+Values(first)+".includes('42')"));
        await a.Capture(Path.Combine(tools.Evidence,"conflict-peer.png"));
        await a.PointerClick(Row(first)+".querySelector('[data-change-target]')");
        await a.Wait("!"+E("conflict-log")+".open&&document.activeElement==="+af+".input&&"+af+".input.value==='42'");
        await a.Capture(Path.Combine(tools.Evidence,"conflict-document.png"));
        await a.PointerClick("document.querySelector('#desk-find-hit button')");
        await a.Wait(E("conflict-log")+".open&&"+Row(first)+".open");
        await a.Close(obj);
        That(Frames(store).Count==0,"Opening a conflict acted as consent");
        Console.WriteLine("CONFLICT closed draft, own 42 / owner 41 only, document focus and return");
        await Choose(a,first,"owner");await a.Wait(Case(first)+".choices["+J(aid)+"]==='owner'&&negotiationYield.has("+J(first)+")");
        await Choose(owner,first,"owner",true);await owner.Wait(Inside(Case(first)+".state==='agreed'"));
        That(Frames(store).Count==0,"Agreed handoff was incorrectly committed");
        await owner.Click(Inside(Row(first)+".querySelector('[data-action=handoff]')"));
        await owner.Wait(Inside(of+".saved.value===41&&!"+of+".dirty"));
        await a.Wait(af+".saved.value===41&&"+af+".dirty&&"+af+".input.value==='42'");
        await owner.Eval(Inside(E("conflict-filter")+".value='all';renderNegotiations()"));
        await owner.Wait(Inside(Case(first)+".state==='committed'&&"+Case(first)+".confirmedRevision===1"));
        That(Frames(store).Count==1,"Handoff did not use exactly one ordinary atomic commit");
        // Second case: real three independent overlapping browser drafts.
        await a.Open(obj);await a.Button(obj,field,"초안 취소");await a.Confirm(obj,field,41);
        string clash=await Veto("51","52","53");
        await b.Wait(Case(clash)+"?.invited===true&&"+Row(clash)+".querySelector('[data-action=join]')?.disabled===false");
        await InspectConflict(b,Row(clash));await b.Click(Row(clash)+".querySelector('[data-action=join]')");
        await owner.Wait(Inside(Case(clash)+".participants.length===3&&"+Case(clash)+".waiting===0"));
        That((await owner.Eval(Inside(Row(clash)+".textContent.startsWith('격돌')")))!.GetValue<bool>(), "Three-person clash not shown");
        await Choose(a,clash,"owner");await a.Wait("negotiationYield.has("+J(clash)+")");
        await Choose(b,clash,"owner");await b.Wait("negotiationYield.has("+J(clash)+")");
        await Choose(owner,clash,"owner",true);await owner.Wait(Inside(Case(clash)+".state==='agreed'"));
        // A real subsequent change must invalidate A's local consent
        // proof; B's unchanged draft is still preserved.
        await a.Open(obj);await a.Input(obj,field,"54");await a.Close(obj);
        await owner.Click(Inside(Row(clash)+".querySelector('[data-action=handoff]')"));
        await a.Wait(af+".incoming?.needsDecision===true");
        That(Frames(store).Count==1,"Later changed draft silently approved");
        await a.Click("[...document.querySelectorAll('#closed-drafts button')].find(el=>el.textContent==='반박')");
        await owner.Wait(Inside("!"+of+".pending&&"+Case(clash)+".state==='cancelled'"));
        That(Frames(store).Count==1&&(await b.Eval(bf+".dirty&&"+bf+".input.value==='53'"))!.GetValue<bool>(),"Cancelled handoff lost peer draft or wrote project");
        // Third actual overlap: B explicitly declares no interest
        // without sending its draft, and the original proposer yields
        // the work to A. B's subsequent vote is still requested anew.
        string transfer=await Veto("61","62","63");
        await b.Wait(Case(transfer)+"?.invited===true");
        await InspectConflict(b,Row(transfer));await b.Click(Row(transfer)+".querySelector('[data-action=pass]')");
        await owner.Wait(Inside(Case(transfer)+".participants.length===2&&"+Case(transfer)+".waiting===0"));
        That((await b.Eval(bf+".dirty&&"+bf+".input.value==='63'"))!.GetValue<bool>(),"Explicit pass erased B's local draft");
        That(await Api(a,"/project/shared/api/conflicts/action",new{@case=transfer,action="choose",id=obj,field,version=0,candidate=aid})==409,"Wrong version accepted in case");
        await Choose(owner,transfer,aid,true);await owner.Wait(Inside("negotiationYield.has("+J(transfer)+")"));
        await Choose(a,transfer,aid);await a.Wait(Case(transfer)+".state==='agreed'");
        That(await Api(b,"/project/shared/api/propose",new{id=obj,field,version=2,negotiation=transfer})==409,"Non-winner obtained negotiated handoff");
        That(Frames(store).Count==1,"Unconfirmed transfer wrote durable project");
        await a.Click(Row(transfer)+".querySelector('[data-action=handoff]')");
        await b.Wait(bf+".incoming?.needsDecision===true");
        That((await b.Eval(bf+".input.value==='63'"))!.GetValue<bool>(),"Explicit pass was misused as future consent");
        await b.Click("[...document.querySelectorAll('#closed-drafts button')].find(el=>el.textContent==='승인')");
        await a.Wait(af+".saved.value===62&&!"+af+".dirty");await owner.Wait(Inside(of+".saved.value===62&&"+of+".dirty&&"+of+".input.value==='61'"));
        That(Frames(store).Count==2,"Yield to original rebutter did not use normal exact commit");
        await a.Eval(E("conflict-filter")+".value='all';renderNegotiations()");
        await a.Wait(Case(transfer)+".state==='committed'&&"+Case(transfer)+".confirmedRevision===2");
        await owner.Click(Inside(of+".reset"));await b.Open(obj);await b.Button(obj,field,"초안 취소");
        string fenced=await Veto("71","72");
        await owner.Wait(Inside(Case(fenced)+".waiting===0"));
        await b.Open(obj);await b.Save(obj,"Flag","true",true);
        await owner.Wait(Inside(Page.State(obj,"Flag")+".saved.value===true&&"+of+".dirty&&"+of+".input.value==='71'"));
        Console.WriteLine("CONFLICT same object Flag committed while Count remained contested");
        await owner.Wait(Inside(Case(fenced)+".state==='open'"));
        That(Frames(store).Count==3,"Unrelated normal Save was locked by case");
        await Choose(a,fenced,"owner");await a.Wait("negotiationYield.has("+J(fenced)+")");
        await Choose(owner,fenced,"owner",true);await owner.Wait(Inside(Case(fenced)+".state==='agreed'"));
        await host.ParticipantReply("participant shared "+aid+" revoke",true);
        await a.Wait("!connected");await owner.Wait(Inside(Case(fenced)+".state==='stale'"));
        var rejected=await owner.Eval(Inside("(async()=>{try{await call('/api/propose',{id:"+J(obj)+",field:'Count',version:"+Case(fenced)+".version,negotiation:"+J(fenced)+"});return 'accepted'}catch(e){return e.code}})()"));
        That(rejected.S()=="negotiation_stale"&&Frames(store).Count==3,"Revoked participant's agreement still authorized a proposal");
        That((await a.Eval(af+".dirty&&"+af+".input.value==='72'"))!.GetValue<bool>(),"Revoked case discarded local input");
        That((await owner.Eval(Inside("caseWire.filter(r=>r.path.endsWith('/api/propose')).every(r=>Object.keys(r.body).every(k=>['id','field','version','basis','negotiation'].includes(k)))&&caseWire.filter(r=>r.path.endsWith('/api/conflicts/action')).every(r=>Object.keys(r.body).every(k=>['case','action','id','field','version','candidate'].includes(k)))")))!.GetValue<bool>(),"Case/proposal disclosed content");
        Same(source,original);
        pass("native three independent browser conflict/clash membership, explicit pass and proposer-to-rebutter handoff target proof and fresh votes, actual ordinary durable acknowledgement, changed local draft veto, scoped case privacy, unrelated Save and revocation fencing, target-only wire; original unchanged");

        // Pure worker rule boundary, using explicitly supplied test
        // health observations, never synthetic production scoring.
        var two=new VerifiedWorkerContest([new("a",30,100),new("b",20,100)]);
        That(!two.Apply(new("wrong","b",0,"reply",new Dictionary<string,double>()))&&two.TurnsUsed==0,"Wrong actor consumed turn");
        That(!two.Apply(new("bad","a",0,"reply",new Dictionary<string,double>{{"b",-1}}))&&two.TurnsUsed==0,"Invalid HP altered contest");
        That(two.Apply(new("r1","a",0,"reply",new Dictionary<string,double>{{"b",0}}))&&two.Winner=="a"&&two.Reason=="survivor","Single survivor result differs");
        var three=new VerifiedWorkerContest([new("a",30,100),new("b",20,100),new("c",40,100)]);
        for(int turn=0;turn<10;turn++)
            That(three.Apply(new("t"+turn,three.TurnOwner!,turn,"verified response",new Dictionary<string,double>())),"Valid shared turn refused");
        That(three.TurnsUsed==10&&three.Winner=="c"&&three.Reason=="turns"&&!three.Apply(new("extra","c",10,"reply",new Dictionary<string,double>())),"Shared 10-turn result differs");
        var tie=new VerifiedWorkerContest([new("x",15,100),new("y",15,100),new("z",10,100)]);
        for(int turn=0;turn<10;turn++)That(tie.Apply(new("x"+turn,tie.TurnOwner!,turn,"verified",new Dictionary<string,double>())),"Tie turn refused");
        That(tie.AwaitingDecision&&tie.Tied.SequenceEqual(new[]{"x","y"})&&!tie.ResolveTie("z")&&tie.ResolveTie("y")&&tie.Winner=="y","Tie winner not explicitly constrained");
        var exhausted=new VerifiedWorkerContest([new("x",0,100),new("y",0,100)]);
        That(exhausted.AwaitingDecision&&exhausted.Reason=="exhausted"&&exhausted.Winner is null,"All-zero generated automatic winner");
        var duplicate=new VerifiedWorkerContest([new("x",15,100),new("y",15,100)]);
        That(duplicate.Apply(new("same","x",0,"verified",new Dictionary<string,double>()))&&
            !duplicate.Apply(new("same","y",1,"verified",new Dictionary<string,double>()))&&duplicate.TurnsUsed==1,"Duplicate turn response counted");
        pass("pure verified Worker-only v666 shared 10-turn and HP outcome/tie rules, wrong/duplicate/invalid turn refusal; no health generator or live provider binding");
    }
}
