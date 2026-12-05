using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task SemanticGroup()
    {
        string source=Path.Combine(tools.Root,"semantic-group"),store=source+"-store";
        await LegacyFixture(source,closed:true);
        string root=W("Assembly"),branch=W("Parts"),leaf=W("Part"),outside=W("Outside");
        const string presence="$semantic-presence",desc="$description";
        Append(source,"project.cproj","""
            element Assembly category "assembly.celem";
            element Parts category "parts.celem";
            element Outside concept "outside.celem";
            """);
        Write(source,"assembly.celem",$"category {root} {{ description \"Root\"; }}");
        Write(source,"parts.celem",$"category {branch} {{ description \"Parts\"; }}");
        Write(source,"outside.celem",$"concept {outside} {{ description \"External independent\"; }}");
        string[] scope=["--integrated-data-only"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        // Exact scope selection is explicit even on first Home admission.
        // Default authored admission may not consume a closed-data receipt.
        string admissionStore=source+"-home-admission",admissionConfig=source+"-admission.json";
        var(admissionApproval,_)=await tools.Inspect(source,admissionStore,scope);
        async Task CheckAdmission(bool closed)
        {
            File.WriteAllText(admissionConfig,J(new{projects=new[]{new{id="admit",label="Closed native data",root=source,store=admissionStore,
                projectFile=Path.Combine(source,"project.cproj"),approval=admissionApproval,closedDataOnly=closed}}}));
            await using var host=await StartHome(admissionConfig);await using var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('[data-open-project=admit]')");
            if(closed)await p.Wait("editors.get('admit')?.ready===true");
            else
            {
                await p.Wait("!opening.has('admit')&&!editors.has('admit')");
                That(!Directory.Exists(admissionStore)&&!(await p.Eval("document.querySelector('#status').textContent")).S().Contains("연결 중"),"Default authored scope incorrectly admitted closed receipt");
            }
        }
        await CheckAdmission(false);await CheckAdmission(true);Same(source,original);
        string Row(string id)=>"windows.get("+J(id)+")";
        string Control(string member)=>Row(root)+".semanticGroup."+member;
        string child=Relation("contain",branch),grandchild=Relation("contain",leaf),use=Relation("use",leaf),external=Relation("use",branch);
        async Task Link(Page p,string owner,string kind,string id,bool present)
        {await PickRelation(p,owner,kind,id);await p.Save(owner,Relation(kind,id),present?"true":"false",present);}
        async Task<JsonNode> Plan(Page p,int expected=200)
        {
            var result=await p.Eval("(async()=>{const r=await fetch('/api/semantic-group?subject='+encodeURIComponent("+J(root)+"),{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}});return [r.status,await r.json().catch(()=>null)]})()");
            That(result![0].I()==expected,"Structural plan status: "+result);return result[1]?.DeepClone()??new JsonObject();
        }
        async Task Preview(Page p,bool undo=false)
        {
            await p.Click(Control("plan"));await p.Wait(Control("receipt")+"?.targets.length===6&&!"+Control("confirm")+".disabled");
            That((await p.Eval(Control("receipt")+".values.every(x=>x==="+(undo?"true":"false")+")"))!.GetValue<bool>(),"Group intent mismatch");
        }
        int removedRevision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{Settings,root,branch,outside})await page.Open(id);
            await DraftSemantic(p,Settings,"concept","Part","Original child");await p.Button(Settings,"semantic:new");
            foreach(var page in new[]{p,q,r})await page.Open(leaf);
            await Link(p,root,"contain",branch,true);await Link(p,branch,"contain",leaf,true);await Link(p,root,"use",leaf,true);
            await p.Save(leaf,desc,"Latest confirmed child","Latest confirmed child");
            // External links and metadata ancestry are not inferred away.
            await Link(p,outside,"use",branch,true);await Plan(p,409);
            await Link(p,outside,"use",branch,false);
            await p.Save(branch,"$editor-folder",root,root);await Plan(p,409);
            await p.Save(branch,"$editor-folder","","");await Plan(r,403);
            await Monitor(p);await Monitor(q);
            // A group preview is a read, never a write, and detects all
            // actual members including the created grandchild.
            var plan=await Plan(p);
            That(plan["targets"]!.AsArray().Count==6,"Incomplete subtree plan");
            int before=Frames(store).Count;
            await p.Input(leaf,desc,"Own draft");await Preview(p);await p.Click(Control("confirm"));
            await p.Wait(Control("status")+".textContent.includes('미저장 초안')");That(Frames(store).Count==before,"Own draft silently saved/retired");
            await p.Button(leaf,desc,"초안 취소");
            // Peer dirty child may be closed. Only target IDs/versions
            // are announced, no values or dirty sets.
            await q.Input(leaf,desc,"Peer local child draft");await q.Close(leaf);
            await Preview(p);await p.Click(Control("confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            That(Frames(store).Count==before,"Group saved before consent");
            That((await p.Eval("recorded.filter(r=>r.path==='/api/propose').every(r=>Object.keys(r.body).every(k=>['id','field','version','saveGroup','basis','undoRevision'].includes(k))&&r.body.saveGroup.every(t=>Object.keys(t).length===3))&&recorded.every(r=>r.path!=='/api/submit')"))!.GetValue<bool>(),"Proposal transmitted values");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Control("status")+".textContent.includes('반박')&&tableGroup===null");
            That(Frames(store).Count==before,"Rebuttal committed partial group");
            await q.Open(leaf);That((await q.Eval(Page.State(leaf,desc)+".input.value")).S()=="Peer local child draft","Peer draft lost");
            await q.Button(leaf,desc,"초안 취소");
            // A local draft of an incoming relationship, owned outside
            // the subtree, also overlaps without transmitting its value.
            await PickRelation(q,outside,"use",branch);await q.Input(outside,external,"true");await q.Close(outside);
            await Preview(p);await p.Click(Control("confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Control("status")+".textContent.includes('반박')&&tableGroup===null");
            await q.Open(outside);
            That((await q.Eval(Page.State(outside,external)+".input.value")).S()=="true"&&Frames(store).Count==before,"Outside incoming draft lost or committed");
            await q.Button(outside,external,"초안 취소");
            // A preview becomes stale when a group-dependent target changes.
            await Preview(p);await q.Save(branch,desc,"Changed dependency","Changed dependency");
            await p.Click(Control("confirm"));await p.Wait("tableGroup===null&&"+Control("status")+".textContent.includes('stale')");
            That(Frames(store).Count==before+1,"Stale group modified history");
            // Reject malformed proposal (omitted member) and partial submit.
            var stale=await Plan(p);var targets=stale["targets"]!.AsArray();var first=targets[0]!;
            var malformed=new{ id=first["id"].S(),field=first["field"].S(),version=first["version"].I(),saveGroup=targets.Take(4).ToArray(),basis=stale["basis"]};
            That((await ApiResult(p,"/api/propose",malformed))[0].I()==409,"Subset structurally admitted");
            // Independent local object changes remain unaffected.
            await p.Save(Settings,"Count","77",77);
            before=Frames(store).Count;
            await p.Eval("""
                (()=>{const fetchOriginal=window.fetch;window.fetch=async(path,options)=>{
                  if(path==='/api/submit'&&options.body){
                    const body=JSON.parse(options.body);
                    if(body.saveGroup){window.fixtureExactGroup=body;window.fetch=fetchOriginal;
                      const partial={...body,saveGroup:body.saveGroup.slice(0,-1)};
                      window.fixturePartialStatus=(await fetchOriginal(path,{...options,body:JSON.stringify(partial)})).status;
                    }
                  }return fetchOriginal(path,options)
                }})()
                """);
            await q.Input(leaf,desc,"Parked draft");await q.Close(leaf);
            await Preview(p);await p.Click(Control("confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('승인')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(Control("status")+".textContent.includes('그룹 삭제 확정 r')&&tableGroup===null");
            foreach(var id in new[]{root,branch,leaf})await r.Confirm(id,presence,false);
            await q.Wait("documents.get("+J(leaf)+").semanticRetired");
            That((await q.Eval("documents.get("+J(leaf)+").fields.get('$description').input.value")).S()=="Parked draft","Consent discarded peer draft");
            removedRevision=Frames(store).Count;
            var frame=Frames(store)[^1].Commit;
            That(removedRevision==before+1&&frame["Changes"]!.AsArray().Count==6,"Removal not one exact frame");
            That((await p.Eval("fixturePartialStatus")).I()==409,"Partial approved submission admitted");
            var beforeReplay=ReadObservedBytes(Path.Combine(store,"confirmed.journal"));
            var exactReplay=await p.Eval("(async()=>{const r=await fetch('/api/submit',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify(fixtureExactGroup)});return [r.status,await r.json()]})()");
            That(exactReplay![0].I()==200&&exactReplay[1]!["revision"].I()==removedRevision&&
                beforeReplay.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(store,"confirmed.journal"))),"Exact group replay was not idempotent");
            await p.Confirm(root,child,false);await p.Confirm(branch,grandchild,false);await p.Confirm(root,use,false);
            // No independent restore of a descendant and no ordinary
            // semantic metadata edit on a tombstoned member.
            await ProposeRefusal(p,leaf,desc,2,403);
            await p.Confirm(leaf,presence,false);
            await ProposeRefusal(p,leaf,presence,(await p.Eval(Page.State(leaf,presence)+".saved.version")).I(),409,"semantic_group_restore");
            That(Frames(store).Count==removedRevision,"Partial child restore committed");
            That((await q.Eval("notices.filter(n=>n.kind==='proposal'&&n.group).length>=2&&notices.filter(n=>n.kind==='proposal'&&n.group).every(n=>Object.keys(n).every(k=>['kind','proposal','id','field','version','participant','vote','group','affected'].includes(k))&&n.affected.every(t=>Object.keys(t).length===3&&Object.keys(t).every(k=>['id','field','version'].includes(k))))"))!.GetValue<bool>(),"Group notice leaked values");
            Same(source,original);
            if(server.Trace is { } trace)
            {
                var log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(")&&!log.Contains("csc.dll")&&!log.Contains(source+"/")&&
                    !log.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/")),"Structural ordinary Save opened original/compiler/DLL");
            }
        }
        Directory.Move(source,source+"-offline");
        var removed=await Build(store,removedRevision,digest,"portable",authored:false);
        try
        {
            string manifest=File.ReadAllText(Path.Combine(removed["output"].S(),"project.cproj"));
            That(!manifest.Contains("element Assembly ")&&!manifest.Contains("element Parts ")&&!manifest.Contains("element Part ")&&manifest.Contains("element Outside "),"Build reconstructed incomplete deletion");
        }finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{root,branch,leaf,Settings})await page.Open(id);
            foreach(var id in new[]{root,branch,leaf})await p.Confirm(id,presence,false);
            await Plan(q,409);await Plan(r,403);
            await q.Save(Settings,"Count","78",78);
            var plan=await Plan(p);That(plan["undoRevision"].I()==removedRevision,"Exact original group receipt missing on restart");
            await Preview(p,true);await p.Click(Control("confirm"));
            await p.Wait(Control("status")+".textContent.includes('그룹 Undo 확정 r')&&tableGroup===null");
            foreach(var id in new[]{root,branch,leaf})await r.Confirm(id,presence,true);
            await r.Confirm(leaf,desc,"Latest confirmed child");await r.Confirm(branch,desc,"Changed dependency");await r.Confirm(Settings,"Count",78);
            await p.Confirm(root,child,true);await p.Confirm(branch,grandchild,true);await p.Confirm(root,use,true);
            That(Frames(store).Count==removedRevision+2&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==6,"Undo not exact single frame");
            // Old inverse is one-use; new delete/Undo cycle has new basis.
            var oldUndo=await p.Eval("(async()=> (await fetch('/api/table-undo?revision="+removedRevision+"',{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}})).status)()");
            That(oldUndo.I()==409,"Consumed group inverse remained available");
            await Preview(p);await p.Click(Control("confirm"));await p.Wait(Control("status")+".textContent.includes('그룹 삭제 확정 r')");
            await Preview(p,true);await p.Click(Control("confirm"));await p.Wait(Control("status")+".textContent.includes('그룹 Undo 확정 r')");
        }
        // The same already-admitted data-only store can reopen in the
        // actual Project Home. Home's author is independent of the old
        // probe role, and its exact checkpoint retains the grouped archive.
        string config=source+"-home.json";
        File.WriteAllText(config,J(new{projects=new[]{new{id="group",label="Native semantic group",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest,closedDataOnly=true}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=group]').contentWindow.eval("+J(expression)+")";
        async Task<Page> HomeOwner(HomeHost host)
        {
            var page=await browser.NewPage(host.Url);
            await page.Fill("document.querySelector('#home-token')",host.Token);await page.Click("document.querySelector('#home-connect')");
            await page.Wait("!document.querySelector('#catalog').hidden");await page.Click("document.querySelector('[data-open-project=group]')");
            await page.Wait("editors.get('group')?.ready===true");
            await page.Eval(Inside(Page.OpenAction(root)));await page.Wait(Inside(Row(root)+"?.semanticGroup!=null"));
            return page;
        }
        int checkpointRevision;
        await using(var host=await StartHome(config))
        {
            await using var p=await HomeOwner(host);
            await p.Click(Inside(Control("plan")));await p.Wait(Inside(Control("receipt")+"?.targets.length===6"));
            await p.Click(Inside(Control("confirm")));await p.Wait(Inside(Control("status")+".textContent.includes('그룹 삭제 확정 r')"));
            checkpointRevision=Frames(store).Count;
            await p.Wait("editors.get('group').info.revision==="+checkpointRevision);
            await host.Checkpoint("checkpoint group "+checkpointRevision,true);
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await HomeOwner(host);
            await p.Wait("editors.get('group').info.checkpointReplay.status==='restored'");
            await p.Click(Inside(Control("plan")));await p.Wait(Inside(Control("receipt")+"?.undoRevision==="+checkpointRevision));
            await p.Click(Inside(Control("confirm")));await p.Wait(Inside(Control("status")+".textContent.includes('그룹 Undo 확정 r')"));
            That(Frames(store).Count==checkpointRevision+1,"Home checkpoint lost exact group inverse");
            await p.Wait("editors.get('group').info.revision==="+(checkpointRevision+1));
            await p.Click("document.querySelector('#run')");await p.Wait("editors.get('group').jobs.some(j=>['awaiting-approval','failed'].includes(j.state))",120);
            var jobState=(await p.Eval("editors.get('group').jobs.at(-1)"))!;
            That(jobState["state"].S()=="awaiting-approval","Home closed snapshot inspection: "+jobState);
            string job=(await p.Eval("editors.get('group').jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);That(review["revision"].I()==checkpointRevision+1&&host.Results==0,"Wrong Home run revision or implicit execution");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait("editors.get('group').jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
        }
        var restored=await Build(store,Frames(store).Count,digest,"portable",authored:false);
        try
        {
            string path=restored["output"].S();
            That(File.ReadAllText(Path.Combine(path,"assembly.celem")).Contains("contain category "+branch)&&
                File.ReadAllText(Path.Combine(path,"parts.celem")).Contains("contain concept "+leaf)&&
                File.ReadAllText(Path.Combine(path,"overlay-declaration-Part.celem")).Contains("Latest confirmed child"),"Restored native relations/source differ");
            Same(source+"-offline",original);
        }finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("atomic native category/concept subtree and internal edge retirement/Undo, closed proof and external dependency refusal, local/closed-peer draft, target-only proposal, stale/subset refusal, authority, independent saves, original bytes and source-offline Build/replay");
    }
}
