using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task NativeDeclarationGroups()
    {
        string source=Path.Combine(tools.Root,"native-declaration-groups"),store=source+"-store";
        await LegacyFixture(source,closed:true);
        string schema=W("SpareSchema"),one=W("Spareone"),two=W("Sparetwo"),function=W("Sparefunc"),implementation=W("Sparebody"),
            used=W("Usedfunc"),usedBody=W("Usedbody"),refSchema=W("RefSchema"),refOne=W("ZRefone"),refTwo=W("ZReftwo"),holder=W("ZHolder"),view=W("Spareview");
        const string presence="$semantic-presence",field="Count";
        // Settings remains the immutable command anchor (lexically first
        // local leaf after adding the independent unreferenced groups).
        Append(source,"project.cproj","""
            element SpareSchema schema "spare-schema.celem";
            element Spareone object "spare-one.celem";
            element Sparetwo object "spare-two.celem";
            element Sparefunc function "spare-function.celem";
            element Sparebody implementation "spare-body.celem";
            element Usedfunc function "used-function.celem";
            element Usedbody implementation "used-body.celem";
            element RefSchema schema "ref-schema.celem";
            element ZRefone object "ref-one.celem";
            element ZReftwo object "ref-two.celem";
            element ZHolderSchema schema "z-holder-schema.celem";
            element ZHolder object "z-holder.celem";
            """);
        Write(source,"spare-schema.celem",$"schema {schema} {{ field Count single general int; field Label single general string; }}");
        Write(source,"spare-one.celem",$"object {one} {{ use schema {schema}; data Count = 3; data Label = \"one\"; }}");
        Write(source,"spare-two.celem",$"object {two} {{ use schema {schema}; data Count = 7; data Label = \"two\"; }}");
        Write(source,"spare-function.celem",$"function {function} () -> int {{ provide {function} with {implementation}; }}");
        Write(source,"spare-body.celem",$"implementation {implementation} for {function} () -> int {{ body common \"spare.csbody\"; }}");
        Write(source,"spare.csbody","return 19;");
        Write(source,"used-function.celem",$"function {used} () -> int {{ provide {used} with {usedBody}; }}");
        Write(source,"used-body.celem",$"implementation {usedBody} for {used} () -> int {{ body common \"used.csbody\"; }}");
        Write(source,"used.csbody","return 2;");
        // Native import is a contract dependency even when the admitted
        // literal entry body does not invoke it.
        Append(source,"main-body.celem",$"import {used} as Used () -> int;");
        Write(source,"ref-schema.celem",$"schema {refSchema} {{ field Count single general int; }}");
        Write(source,"ref-one.celem",$"object {refOne} {{ use schema {refSchema}; data Count = 2; }}");
        Write(source,"ref-two.celem",$"object {refTwo} {{ use schema {refSchema}; data Count = 4; }}");
        Write(source,"z-holder-schema.celem",$"schema {W("ZHolderSchema")} {{ field Link single reference {refSchema}; }}");
        Write(source,"z-holder.celem",$"object {holder} {{ use schema {W("ZHolderSchema")}; data Link = {refOne}; }}");
        string[] scope=["--integrated-data-only"];
        var original=Snapshot(source);
        var(digest,_)=await tools.Inspect(source,store,scope);
        string Row(string id)=>"windows.get("+J(id)+")";
        string Control(string id,string part)=>Row(id)+".semanticGroup."+part;
        async Task<JsonNode> Plan(Page p,string id,int status=200,string? also=null)
        {
            var result=await p.Eval("(async()=>{const r=await fetch('/api/semantic-group?subject='+encodeURIComponent("+J(id)+")"+(also is null?"":"+'&also='+encodeURIComponent("+J(also)+")")+",{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}});return [r.status,await r.json().catch(()=>null)]})()");
            That(result![0].I()==status,"Native bundle plan status: "+result);return result[1]?.DeepClone()??new JsonObject();
        }
        async Task Preview(Page p,string id,int count,bool restore=false)
        {
            await p.Click(Control(id,"plan"));await p.Wait(Control(id,"receipt")+"?.targets.length==="+count+"&&!"+Control(id,"confirm")+".disabled");
            That((await p.Eval(Control(id,"receipt")+".values.every(x=>x==="+(restore?"true":"false")+")"))!.GetValue<bool>(),"Native group wrong phase");
        }
        async Task Commit(Page p,string id,int count,bool restore=false)
        {
            await Preview(p,id,count,restore);await p.Click(Control(id,"confirm"));
            await p.Wait(Control(id,"status")+".textContent.includes("+J(restore?"그룹 Undo 확정 r":"그룹 삭제 확정 r")+")&&tableGroup===null");
        }
        int removedRevision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{Settings,schema,one,two,function,implementation,used,refSchema})await page.Open(id);
            var usedProof=await Plan(p,used,409);var refProof=await Plan(p,refSchema,409);
            That(usedProof["code"].S()=="native_dependency"&&usedProof["blockers"]!.AsArray().Any(x=>x.S()==W("MainBody")),"Native import was not identified");
            That(refProof["code"].S()=="native_dependency"&&refProof["blockers"]!.AsArray().Any(x=>x.S()==W("ZHolderSchema"))&&
                refProof["blockers"]!.AsArray().Any(x=>x.S()==holder),"Native typed and datum reference blockers were not identified");
            await p.Click(Control(used,"plan"));await p.Wait(Control(used,"status")+".textContent.includes('native_dependency')");
            That((await p.Eval(Control(used,"confirm")+".disabled"))!.GetValue<bool>(),"Referenced function offered destructive group confirmation");
            await Plan(p,W("Main"),409);await Plan(r,schema,403);
            await p.Confirm(schema,presence,true);await p.Confirm(function,presence,true);
            That((await p.Eval(Row(implementation)+".semanticGroup==null&&"+Page.State(implementation,presence)+".input.disabled"))!.GetValue<bool>(),"Implementation is independently removable");
            // Captured imported schema can still evolve before retirement.
            await FormMode(p,Settings,"field","SpareSchema");
            await Define(p,Settings,0,"Extra","int","6");await p.Button(Settings,"object:new");
            await q.Confirm(one,"Extra",6);await q.Confirm(two,"Extra",6);
            await p.Save(one,field,"13",13);await p.Save(two,"Extra","24",24);
            // Existing single-object lifecycle must compose with the
            // group: a missing consumer cannot be silently swept into it.
            await FormMode(p,Settings,"delete-object","SpareSchema","Spareone");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);
            var missing=await Plan(p,schema,409);
            That(missing["code"].S()=="native_member_retired"&&missing["blockers"]!.AsArray().Any(x=>x.S()==one),"Independently retired member was not identified");
            await FormMode(p,Settings,"restore-object","SpareSchema","Spareone");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);
            await p.Open(one);await q.Open(one);await p.Confirm(one,field,13);
            await Plan(p,schema);
            // A genuine dynamic View dependency must block this group
            // until explicitly rebound to an independent object.
            string form=Page.Field(Settings,"view:new");
            That((await p.Eval("!!"+form))!.GetValue<bool>(),"Existing View authoring unavailable in closed project");
            await p.Fill(form+".querySelector('[data-part=view-id]')","Spareview");
            await p.Fill(form+".querySelector('[data-part=view-name]')","Spare View");
            await p.Fill(form+".querySelector('[data-part=view-target]')",one);
            await p.Fill(form+".querySelector('[data-part=view-menu]')","element-view-card");
            await p.Click(Page.State(Settings,"view:new")+".save");await p.Wait(Listed(view));
            await p.Open(view);var bound=await Plan(p,schema,409);
            That(bound["code"].S()=="native_active_view"&&bound["blockers"]!.AsArray().Any(x=>x.S()==view),"Live View dependency was not identified");
            await p.Save(view,"$view-target",Settings,Settings);
            await q.Open(view);await q.Confirm(view,"$view-target",Settings);
            await Monitor(p);await Monitor(q);
            int before=Frames(store).Count;
            // Closed consumer draft must rebut the group's target-only
            // preflight (the conceptual schema root alone isn't enough).
            await q.Input(two,"Extra","99");await q.Close(two);
            await Preview(p,schema,3);await p.Click(Control(schema,"confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            That(Frames(store).Count==before&&(await p.Eval("recorded.every(r=>r.path!=='/api/submit')"))!.GetValue<bool>(),"Group wrote values before consent");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Control(schema,"status")+".textContent.includes('반박')&&tableGroup===null");
            await q.Open(two);That((await q.Eval(Page.State(two,"Extra")+".input.value")).S()=="99","Closed consumer draft lost");
            await q.Button(two,"Extra","초안 취소");
            // An anchor-owned schema-add draft also overlaps its semantic
            // schema group even though the anchor itself is not deleted.
            await FormMode(q,Settings,"field","SpareSchema");await Define(q,Settings,0,"Other","int","7");
            await q.Close(Settings);await Preview(p,schema,3);await p.Click(Control(schema,"confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Control(schema,"status")+".textContent.includes('반박')&&tableGroup===null");
            await q.Open(Settings);await q.Button(Settings,"object:new","초안 취소");
            // An unconfirmed View target from outside also intersects
            // the group's target-only presence notices.
            await q.Input(view,"$view-target",one);await q.Close(view);
            await Preview(p,schema,3);await p.Click(Control(schema,"confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Control(schema,"status")+".textContent.includes('반박')&&tableGroup===null");
            await q.Open(view);
            That((await q.Eval(Page.State(view,"$view-target")+".input.value")).S()==one,"View incoming draft lost");
            await q.Button(view,"$view-target","초안 취소");
            That(Frames(store).Count==before,"Rebuttals changed confirmed state");
            // Stale preview cannot silently encompass a later confirmed edit.
            await Preview(p,schema,3);await q.Save(two,field,"17",17);
            await p.Click(Control(schema,"confirm"));await p.Wait(Control(schema,"status")+".textContent.includes('stale')&&tableGroup===null");
            That(Frames(store).Count==before+1,"Stale group wrote a frame");
            var exact=await Plan(p,schema);var targets=exact["targets"]!.AsArray();var first=targets[0]!;
            var partial=await ApiResult(p,"/api/propose",new{id=first["id"].S(),field=first["field"].S(),version=first["version"].I(),
                saveGroup=targets.Take(2).ToArray(),basis=exact["basis"]});
            That(partial[0].I()==409,"Partial schema group accepted");
            var combined=await Plan(p,schema,also:function);var combinedTargets=combined["targets"]!.AsArray();
            That(combinedTargets.Count==5&&combined["values"]!.AsArray().All(row=>!row!.GetValue<bool>()),"Combined native group preview incomplete");
            var partialCombined=await ApiResult(p,"/api/propose",new{id=first["id"].S(),field=first["field"].S(),version=first["version"].I(),
                saveGroup=combinedTargets.Take(4).ToArray(),basis=combined["basis"]});
            That(partialCombined[0].I()==409,"Partial combined group accepted");
            await q.Input(two,"Extra","99");await q.Close(two);
            await Preview(p,schema,3);await p.Click(Control(schema,"confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('승인')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(Control(schema,"status")+".textContent.includes('그룹 삭제 확정 r')&&tableGroup===null");
            foreach(var id in new[]{schema,one,two})await r.Confirm(id,presence,false);
            await q.Wait("documents.get("+J(two)+").semanticRetired");
            That((await q.Eval("documents.get("+J(two)+").fields.get('Extra').dirty&&documents.get("+J(two)+").fields.get('Extra').input.value==='99'"))!.GetValue<bool>(),"Approved group discarded closed local draft");
            var retired=Frames(store)[^1].Commit;That(retired["Changes"]!.AsArray().Count==3,"Schema group frame not atomic");
            await ProposeRefusal(p,one,field,(await p.Eval(Page.State(one,field)+".saved.version")).I(),409,"semantic_group_restore");
            string marker="schema:field:SpareSchema:Other";
            await ProposeRefusal(p,Settings,marker,1,409,"semantic_group_restore");
            await ProposeRefusal(p,two,presence,1,409,"semantic_group_restore");
            await Commit(p,function,2);
            await r.Confirm(function,presence,false);await r.Confirm(implementation,presence,false);
            That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==2,"Function/provider group frame not atomic");
            await q.Save(Settings,field,"77",77);
            removedRevision=Frames(store).Count;
            That((await p.Eval("recorded.filter(r=>r.path==='/api/propose').every(r=>Object.keys(r.body).every(k=>['id','field','version','saveGroup','basis','undoRevision'].includes(k)))"))!.GetValue<bool>(),"Preflight leaked values");
            Same(source,original);
            if(server.Trace is { } trace)
            {
                var log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(")&&!log.Contains("csc.dll")&&!log.Contains(source+"/")&&
                    !log.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/")),"Ordinary structural Save accessed source/compiler/DLL");
            }
        }
        Directory.Move(source,source+"-offline");
        var removed=await Build(store,removedRevision,digest,"portable",authored:false);
        try
        {
            string path=removed["output"].S();string text=File.ReadAllText(Path.Combine(path,"project.cproj"));
            foreach(string name in new[]{"SpareSchema","Spareone","Sparetwo","Sparefunc","Sparebody"})
                That(!text.Contains("element "+name+" "),"Removed registration retained: "+name);
            That(text.Contains("element Usedfunc ")&&text.Contains("element RefSchema "),"Outside contract disappeared");
            That(File.Exists(Path.Combine(path,"spare.csbody")),"Detached original function source not retained in private tree");
        }finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            foreach(var page in new[]{p,q})foreach(var id in new[]{schema,one,two,function,implementation,Settings})await page.Open(id);
            await Plan(q,schema,409);await Plan(q,function,409);
            await q.Save(Settings,field,"78",78);
            await Commit(p,function,2,true);await Commit(p,schema,3,true);
            await q.Confirm(one,field,13);await q.Confirm(two,field,17);await q.Confirm(two,"Extra",24);await q.Confirm(Settings,field,78);
            await q.Confirm(implementation,presence,true);
            That(Frames(store).Count==removedRevision+3,"Independent followup or group restoration lost");
            // Compound selection still uses the normal closed local draft
            // negotiation. A draft in either bundle may rebut the union.
            await q.Input(two,"Extra","96");await q.Close(two);
            await p.Wait("[..."+Control(schema,"additional")+".options].some(option=>option.value==="+J(function)+")");
            await p.Fill(Control(schema,"additional"),function);
            await Preview(p,schema,5);int before=Frames(store).Count;
            await p.Click(Control(schema,"confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Control(schema,"status")+".textContent.includes('반박')&&tableGroup===null");
            That(Frames(store).Count==before,"Rebutted composite group wrote values");
            await q.Open(two);await q.Button(two,"Extra","초안 취소");
            await p.Fill(Control(schema,"additional"),function);
            await Commit(p,schema,5);await q.Confirm(function,presence,false);await q.Confirm(two,presence,false);
            await Plan(p,function,409);
            await Commit(p,schema,5,true);await q.Confirm(two,"Extra",24);await q.Confirm(function,presence,true);
            That(Frames(store).Count==before+2,"Composite group deletion and inverse did not use two exact frames");
        }
        // Reopen the same already-approved closed data project in its
        // normal Home. Archive both groups, make an independent edit,
        // explicitly checkpoint, cold reopen and restore both exact groups.
        string config=source+"-home.json";
        File.WriteAllText(config,J(new{projects=new[]{new{id="native",label="Native declaration bundles",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest,closedDataOnly=true}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=native]').contentWindow.eval("+J(expression)+")";
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('[data-open-project=native]')");
            await p.Wait("editors.get('native')?.ready===true");
            foreach(var id in new[]{schema,one,two,function,implementation,Settings})
            {await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside(Row(id)+"!=null"));}
            return p;
        }
        async Task HomeCommit(Page p,string id,int count,bool restore)
        {
            await p.Click(Inside(Control(id,"plan")));await p.Wait(Inside(Control(id,"receipt")+"?.targets.length==="+count));
            await p.Click(Inside(Control(id,"confirm")));
            await p.Wait(Inside(Control(id,"status")+".textContent.includes("+J(restore?"그룹 Undo 확정 r":"그룹 삭제 확정 r")+")"));
        }
        int checkpointRevision;
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Fill(Inside(Control(schema,"additional")),function);
            await HomeCommit(p,schema,5,false);
            That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==5,"Compound declaration group split into multiple frames");
            await p.Fill(Inside(Page.State(Settings,field)+".input"),"79");await p.Click(Inside(Page.State(Settings,field)+".save"));
            await p.Wait(Inside(Page.State(Settings,field)+".saved.value===79"));
            checkpointRevision=Frames(store).Count;await p.Wait("editors.get('native').info.revision==="+checkpointRevision);
            await host.Checkpoint("checkpoint native "+checkpointRevision,true);
        }
        var combinedRemoved=await Build(store,checkpointRevision,digest,"portable",authored:false);
        try
        {
            string text=File.ReadAllText(Path.Combine(combinedRemoved["output"].S(),"project.cproj"));
            foreach(string name in new[]{"SpareSchema","Spareone","Sparetwo","Sparefunc","Sparebody"})
                That(!text.Contains("element "+name+" "),"Combined retirement retained "+name);
            That(Element(combinedRemoved,Settings)["typedData"]![field]!["scalar"].I()==79,"Independent value lost on combined Build");
        }
        finally{DeleteBuild(combinedRemoved,tools.BuildTemp);}
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Wait("editors.get('native').info.checkpointReplay.status==='restored'");
            await HomeCommit(p,schema,5,true);
            await p.Wait(Inside(Page.State(two,"Extra")+".saved.value===24&&"+Page.State(Settings,field)+".saved.value===79"));
            That(Frames(store).Count==checkpointRevision+1,"Checkpoint lost combined native group inverse");
            await p.Wait("editors.get('native').info.revision==="+(checkpointRevision+1));
        }
        var restored=await Build(store,Frames(store).Count,digest,"portable",authored:false);
        try
        {
            string path=restored["output"].S();string text=File.ReadAllText(Path.Combine(path,"project.cproj"));
            foreach(string name in new[]{"SpareSchema","Spareone","Sparetwo","Sparefunc","Sparebody"})
                That(text.Contains("element "+name+" "),"Restored registration missing: "+name);
            That(File.ReadAllText(Path.Combine(path,"spare-one.celem")).Contains("13")&&File.ReadAllText(Path.Combine(path,"spare-two.celem")).Contains("24")&&
                File.ReadAllText(Path.Combine(path,"spare.csbody"))=="return 19;","Restored exact native source/data differs");
            Same(source+"-offline",original);
        }finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("closed native schema consumers and function/provider groups, exact composite declaration group in one frame, partial/dependency refusal, checkpoint inverse, independent edits, source-offline native Build/Undo");
    }
}
