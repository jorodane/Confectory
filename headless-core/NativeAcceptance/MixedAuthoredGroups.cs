using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static async Task MixedTargetOnly(Page page)
    {
        await page.Wait("recorded.some(r=>r.path==='/api/propose'&&r.body.saveGroup)");
        That((await page.Eval("""
            recorded.filter(r=>r.path==='/api/propose'||r.path==='/api/mixed-save-basis').every(r=>
              r.path==='/api/mixed-save-basis'?Object.keys(r.body).length===1&&Array.isArray(r.body.targets)&&r.body.targets.every(t=>Object.keys(t).sort().join(',')==='field,id,version'):
              Object.keys(r.body).every(k=>['id','field','version','basis','saveGroup','undoRevision'].includes(k))&&
              (r.body.saveGroup||[]).concat(r.body.basis||[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))
            """))!.GetValue<bool>(),"Mixed group preflight transmitted values");
        That((await page.Eval("""
            notices.filter(n=>n.kind==='proposal'&&n.group).every(n=>
              Object.keys(n).every(k=>['kind','proposal','id','field','version','participant','vote','affected','group'].includes(k))&&
              n.affected.every(t=>Object.keys(t).sort().join(',')==='field,id,version'))
            """))!.GetValue<bool>(),"Mixed group notice disclosed a draft");
    }
    static async Task MixedChoose(Page page,params (string Id,string Field)[] expected)
    {
        if((await page.Eval("document.getElementById('mixed-save-panel').hidden"))!.GetValue<bool>())await page.Click("document.getElementById('mixed-save-open')");
        await page.Click("document.getElementById('mixed-save-refresh')");
        foreach(var target in expected)
        {
            string expression="[...document.querySelectorAll('#mixed-save-choices input')].find(x=>x.dataset.mixedSaveObject==="+J(target.Id)+"&&x.dataset.mixedSaveField==="+J(target.Field)+")";
            await page.Wait(expression+"?.checked===true");
        }
        That((await page.Eval("document.querySelectorAll('#mixed-save-choices input:checked').length"))!.GetValue<int>()==expected.Length,"Mixed group selected a wrong draft");
    }
    const string MixedStatus="document.getElementById('mixed-save-status').textContent";
    static async Task MixedClick(Page p)=>await p.Click("document.getElementById('mixed-save-confirm')");
    static async Task MixedDone(Page p,int revision)
    {
        try{await p.Wait("tableGroup===null&&"+MixedStatus+".includes("+J("확정 저장 r"+revision)+")");}
        catch(TimeoutException error){throw new TimeoutException("Mixed group: "+(await p.Eval(MixedStatus)).S(),error);}
    }
    static async Task MixedUndoClick(Page p,int revision)
    {
        if((await p.Eval("document.getElementById('mixed-save-panel').hidden"))!.GetValue<bool>())await p.Click("document.getElementById('mixed-save-open')");
        await p.Fill("document.getElementById('mixed-save-revision')",revision.ToString());
        await p.Click("document.getElementById('mixed-save-undo')");
    }
    public async Task MixedGraphBody()
    {
        string source=Path.Combine(tools.Root,"mixed-graph-body"),store=source+"-store",graph=Id("FirstBody"),body=Id("StartBody"),owner=Id("Other"),schema=Id("OtherSchema");
        const string oldBody="Console.WriteLine(\"mixed-old\");\r\nConsole.WriteLine(\"first=\"+calls.First.Invoke());\r\nreturn 0;\r\n";
        const string nextBody="Console.WriteLine(\"mixed-new\");\nConsole.WriteLine(\"first=\"+calls.First.Invoke());\nreturn 0;";
        await tools.Emit(source);Write(source,"start.csbody",oldBody);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string presence="group",leaf="node:group/inner",bodyField="body:common";
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{graph,body,owner,schema})await page.Open(id);
            await r.Confirm(body,bodyField,oldBody);
            await p.Save(graph,leaf,LogBody("mixed group child"),LogBody("mixed group child"));await q.Confirm(graph,leaf,LogBody("mixed group child"));
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            That((await p.Eval("!"+Page.State(schema,"$definition")+".canWrite"))!.GetValue<bool>(),"Proprietary declaration directly editable");
            await ProposeRefusal(p,schema,"$definition",1,403);await p.Eval("recorded.length=0");
            await p.Input(graph,presence,"false");await p.Input(body,bodyField,nextBody);await q.Input(graph,leaf,LogBody("peer dirty"));
            await q.Close(graph);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Typing transmitted mixed drafts");
            await MixedChoose(p,(graph,presence),(body,bodyField));
            int before=Frames(store).Count;await MixedClick(p);
            try{await q.Wait("documents.get("+J(graph)+").fields.get("+J(leaf)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Mixed preflight: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(graph);await q.Button(graph,leaf,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before&&(await p.Eval(Page.State(graph,presence)+".dirty&&"+Page.State(body,bodyField)+".dirty"))!.GetValue<bool>(),"Mixed rebut lost or partially applied draft");
            await q.Button(graph,leaf,"초안 취소");await MixedChoose(p,(graph,presence),(body,bodyField));
            // Ordinary typed validation: a non-string body cannot partially
            // commit the valid compound change in the same exact receipt.
            await p.Eval("""
                (()=>{const f=window.fetch;window.fetch=async function(path,options){if(path==='/api/submit'&&options?.body){
                  const request=JSON.parse(options.body);if(request.saveGroup){const item=request.saveGroup.find(x=>x.field==='body:common');item.value=42;
                    if(request.field==='body:common')request.value=42;options={...options,body:JSON.stringify(request)};window.fetch=f}
                }return f(path,options)}})()
                """);
            await MixedClick(p);await p.Wait("tableGroup===null&&"+MixedStatus+".includes('보존')");
            That(Frames(store).Count==before&&(await p.Eval(Page.State(graph,presence)+".dirty&&"+Page.State(body,bodyField)+".dirty"))!.GetValue<bool>(),"Invalid final body allowed a partial compound Save");
            await MixedChoose(p,(graph,presence),(body,bodyField));await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(graph,presence,false);await r.Confirm(body,bodyField,nextBody);
            That(Frames(store).Count==before+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Mixed Save not an exact direct two-target frame");
            revision=Frames(store).Count;
            await q.Save(owner,"Name","independent","independent");
            That(await Api(p,"/api/mixed-save-basis",new{targets=new[]{new{id=graph,field=presence,version=1},new{id=body,field=bodyField,version=1}}})==409,"Stale compound/body basis accepted");
            await MixedTargetOnly(p);
            That((await q.Eval("notices.some(n=>n.kind==='proposal'&&n.group&&n.affected.some(t=>t.field==="+J(leaf)+"))"))!.GetValue<bool>(),"Affected child missing from group notice");
            Same(source,original);
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Mixed Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool restored)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                string output=built["stdout"].S();That(output.Contains(restored?"mixed-old":"mixed-new",StringComparison.Ordinal)&&
                    output.Contains("first=11",StringComparison.Ordinal)&&output.Contains("mixed group child",StringComparison.Ordinal)==restored,"Native mixed graph/body output differs: "+output);
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{graph,body,owner})await page.Open(id);
            await p.Confirm(graph,presence,false);await p.Confirm(body,bodyField,nextBody);
            await q.Input(body,bodyField,"return 0;");await q.Close(body);
            await MixedUndoClick(p,revision);await q.Wait("documents.get("+J(body)+").fields.get("+J(bodyField)+").incoming?.needsDecision");
            await q.Open(body);await q.Button(body,bodyField,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            await q.Button(body,bodyField,"초안 취소");
            // A rejected inverse retains both staged local drafts. Reset
            // before requesting the exact retained history again.
            await p.Button(graph,presence,"초안 취소");await p.Button(body,bodyField,"초안 취소");
            int before=Frames(store).Count;await MixedUndoClick(p,revision);await MixedDone(p,before+1);
            await r.Confirm(graph,presence,true);await r.Confirm(body,bodyField,oldBody);await r.Confirm(owner,"Name","independent");
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Mixed exact inverse not one atomic frame");
        }
        await Run(true);Same(source+"-offline",original);
        pass("direct native compound structure and existing common C# body grouped Save/Undo, closed peer drafts, invalid final value atomic refusal, exact CRLF source restoration and source-offline Build/Run");
    }
    public async Task MixedDataBody()
    {
        string source=Path.Combine(tools.Root,"mixed-data-body"),store=source+"-store",owner=Id("Other"),body=Id("StartBody");
        await tools.Emit(source);
        Append(source,"project.cproj","element LeafSchema schema \"leaf-schema.celem\"; element CompoundSchema schema \"compound-schema.celem\";");
        Write(source,"leaf-schema.celem",$"schema {Id("LeafSchema")} {{ field Label single general string; field Wide single general long; }}");
        Write(source,"compound-schema.celem",$"schema {Id("CompoundSchema")} {{ field Flag single general bool; field Nested single compound {Id("LeafSchema")}; field Many multiple general int; }}");
        Append(source,"other-schema.celem",$"field Data single compound {Id("CompoundSchema")};");
        Append(source,"other.celem","data Data = { Flag = false; Nested = { Label = \"original\"; Wide = 9007199254740993; }; Many = [1, 2]; };");
        const string initial="{\"Flag\":false,\"Nested\":{\"Label\":\"original\",\"Wide\":9007199254740993},\"Many\":[1,2]}",
            changed="{\"Flag\":true,\"Many\":[7,8]}",root="$data:Data",leaf="$path:Data/Nested/Label",bodyField="body:common";
        const string oldBody="Console.WriteLine(\"mixed-data-old\"); return 0;",nextBody="Console.WriteLine(\"mixed-data-new\"); return 0;";
        Write(source,"start.csbody",oldBody);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,body})await page.Open(id);
            await Monitor(p);await Monitor(q);
            await p.Confirm(owner,root,Datum(true,initial));
            await p.Input(owner,root,changed);await p.Input(body,bodyField,nextBody);await q.Input(owner,leaf,J("peer"));
            await q.Close(owner);await MixedChoose(p,(owner,root),(body,bodyField));
            int before=Frames(store).Count;await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get("+J(leaf)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Mixed data preflight: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(owner);await q.Button(owner,leaf,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Mixed typed root partially committed on rebuttal");
            await q.Button(owner,leaf,"초안 취소");await MixedChoose(p,(owner,root),(body,bodyField));await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,root,Datum(true,changed));await r.Confirm(body,bodyField,nextBody);await r.Confirm(owner,leaf,Datum(false,null));
            var frame=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(frame.Count>2&&frame.Any(change=>change!["Target"]!["FieldId"].S()==bodyField)&&frame.Any(change=>change!["Target"]!["FieldId"].S()==leaf),"Mixed typed root did not include exact derived leaf receipts");
            await MixedTargetOnly(p);revision=Frames(store).Count;Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool restored)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                var data=Element(built,owner)["typedData"]!["Data"]!["members"]!;
                That(data["Flag"]!["scalar"]!.GetValue<bool>()!=restored&&(data["Nested"] is not null)==restored&&
                    built["stdout"].S().Contains(restored?"mixed-data-old":"mixed-data-new",StringComparison.Ordinal),"Mixed native data/body reconstruction differs");
                if(restored)That(data["Nested"]!["members"]!["Wide"]!["scalar"]!.GetValue<long>()==9007199254740993L,"Exact native numeric value lost on inverse");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);await p.Open(body);await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            await p.Confirm(owner,root,Datum(true,initial));await p.Confirm(body,bodyField,oldBody);
        }
        await Run(true);Same(source+"-offline",original);
        pass("typed native compound root plus captured C# body atomic group, closed named-leaf conflict, exact grouped data inverse and detached Build/Run");
    }
}
