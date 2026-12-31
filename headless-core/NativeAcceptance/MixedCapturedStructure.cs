using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task MixedCapturedStructure()
    {
        string source=Path.Combine(tools.Root,"mixed-captured-structure"),store=source+"-store",owner=Id("Other"),a=Id("Foldera"),b=Id("Folderb"),rel=Relation("contain",b),body=Id("BonusBody");
        const string form="$owned-tree-form",root="$data:Stats",leaf="$path:Stats/Inner/Label",bodyField="body:common";
        const string originalValue="{\"Level\":3,\"Inner\":{\"Label\":\"last\"}}",converted="{\"Level\":3,\"Inner\":{\"Label\":9}}";
        await tools.Emit(source);Write(source,"start.csbody","global::System.Console.WriteLine(calls.Bonus.Invoke()); return 0;");
        Directory.CreateDirectory(Path.Combine(source,"elements"));
        string Private(params string[] path)=>owner+"_Properties_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(path))))[..24].ToLowerInvariant();
        string Local(string id)=>id.Split("::")[1];
        string property=Private("$properties","Stats"),nested=Private("Stats"),inner=Private("Stats","Inner");
        void Register(string id,string[] path,string fields)
        {
            string relative="elements/"+Local(id)+".celem";
            Append(source,"project.cproj",$"element {Local(id)} schema {J(relative)};");
            Write(source,relative,$"schema {id} {{\r\n  // captured owned member 🌿\r\n  value editorOwnedDefinition = {J(J(new object[]{"owned-nested-v1",owner,path}))};\r\n  {fields}\r\n}}\r\n");
        }
        Register(property,["$properties","Stats"],$"field Stats single compound {nested};");
        Register(nested,["Stats"],$"field Level single general int; field Inner single compound {inner}; value editorFieldIcon_Level = \"★\";");
        Register(inner,["Stats","Inner"],"field Label single general string; value editorFieldName_Label = \"Title\"; value editorFieldIcon_Label = \"◆\";");
        Append(source,"other.celem",$"// original owner annotation\r\nuse schema {property}; data Stats = {{ Level = 3; Inner = {{ Label = \"before\"; }}; }};");
        Append(source,"project.cproj","element Foldera category \"foldera.celem\"; element Folderb category \"folderb.celem\"; always Integrated.App::Foldera;");
        Write(source,"foldera.celem",$"category {a} {{ description \"A\"; contain category {b}; }}");
        Write(source,"folderb.celem",$"category {b} {{ description \"B\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string f=Page.State(owner,form);string ctl(string part)=>f+".ownedForm."+part;
        string node=ctl("tree")+".firstElementChild.children[3].children[1].children[1].children[3].children[0].children[1]";
        async Task Open(Page p){foreach(var id in new[]{owner,a,b,body})await p.Open(id);}
        async Task Choose(Page p)=>await MixedChoose(p,(owner,form),(a,rel),(body,bodyField));
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await Open(page);
            await p.Wait(f+"?.canWrite&&"+f+".saved.roots.some(r=>r.key==='Stats'&&r.version===0)");
            await r.Wait(f+"?.ownedForm&&!"+f+".canWrite");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await q.Save(owner,leaf,J("last"),Datum(true,J("last")));await p.Confirm(owner,root,Datum(true,originalValue));
            await p.Confirm(owner,leaf,Datum(true,J("last")));await p.Confirm(a,rel,true);await p.Confirm(body,bodyField,"return 2;");
            // The editor must display the confirmed baseline, including an
            // already loaded captured root at creation-version zero.
            await p.Wait(f+".canWrite&&"+f+".saved.roots.some(r=>r.key==='Stats'&&r.version===0)&&!"+f+".row.reloading");
            var staleTargets=new[]{new{id=owner,field="$owned-tree:Stats",version=0},new{id=a,field=rel,version=0},new{id=body,field=bodyField,version=1}};
            var stale=await p.Eval("(async()=>{try{await call('/api/mixed-save-basis',{targets:"+J(staleTargets)+"});return false}catch(e){return e.code==='stale_revision'&&e.message.includes('Confirmed target version changed')}})()");
            That(stale!.GetValue<bool>()&&Frames(store).Count==1,"Stale selected source/relationship basis was not precisely refused");
            await p.Fill(ctl("select"),"Stats");await p.Fill(node+".children[2]","int");await p.Fill(ctl("value"),converted);
            await p.Input(a,rel,"false");await p.Input(body,bodyField,"return 11;");
            // Reproduce the real event/HTTP ordering: hold the failed
            // reset submit response until its cancellation was handled.
            // The author must remain locked until the exact HTTP result.
            await p.Eval("""
                (()=>{window.resetReceipt=null;window.resetCancel=null;const prior=handle;handle=function(event){
                  prior(event);if(event.kind==='cancelled'&&event.proposal===window.resetProposal)
                    window.resetCancel={locked:!!tableGroup?.sent&&tableGroup.id===event.proposal&&tableGroup.fields.every(f=>f.workerGroupLock)};
                };const original=window.fetch;window.fetch=async function(path,options){
                  const request=options?.body?JSON.parse(options.body):null;
                  if(path!=='/api/submit'||!request?.saveGroup||request.saveGroup[0].value.reset!==false)return original(path,options);
                  window.resetProposal=request.proposal;const response=await original(path,options);
                  window.resetReceipt={status:response.status,error:(await response.clone().json()).error};
                  const until=performance.now()+10000;while(!window.resetCancel&&performance.now()<until)await new Promise(r=>setTimeout(r,10));
                  window.fetch=original;handle=prior;return response;
                }})()
                """);
            await Choose(p);int before=Frames(store).Count;await MixedClick(p);await p.Wait("tableGroup===null&&"+MixedStatus+".includes('보존')");
            That((await p.Eval("resetReceipt?.status===409&&resetReceipt.error==='Invalid or unchanged native value; entire group retained'&&resetCancel?.locked===true"))!.GetValue<bool>(),"Group was unlocked before authoritative rejected submit receipt");
            That(Frames(store).Count==before&&(await p.Eval(f+".dirty&&"+Page.State(a,rel)+".dirty&&"+Page.State(body,bodyField)+".dirty"))!.GetValue<bool>(),"Implicit captured type conversion partly saved");
            // A stale or malformed preflight is NOT an acceptable substitute
            // for refusal of the final native conversion without reset consent.
            That((await p.Eval(MixedStatus+".includes('Invalid or unchanged native value')&&recorded.filter(r=>r.path==='/api/submit'&&r.body.saveGroup).length===1&&recorded.find(r=>r.path==='/api/submit'&&r.body.saveGroup).body.saveGroup[0].value.reset===false"))!.GetValue<bool>(),"Explicit reset guard was not reached: "+(await p.Eval(MixedStatus)).S());
            await p.Click(ctl("reset"));
            await q.Input(owner,leaf,J("peer draft"));await q.Wait(Page.State(owner,leaf)+".dirty&&!"+Page.State(owner,leaf)+".pending");await q.Close(owner);
            await Choose(p);await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get("+J(leaf)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Captured reset group: "+(await p.Eval(MixedStatus)).S()+"; target-only requests="+(await p.Eval("recorded.filter(r=>r.path==='/api/mixed-save-basis').map(r=>r.body.targets)"))+"; peer="+
                (await q.Eval("notices.filter(n=>n.kind==='proposal').map(n=>({id:n.id,field:n.field,affected:n.affected}))")),error);}
            await q.Open(owner);await q.Button(owner,leaf,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Captured mixed reset overwrote a peer draft");
            await q.Button(owner,leaf,"초안 취소");await Choose(p);await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,root,Datum(true,converted));await r.Wait("!"+Page.State(owner,leaf));
            await r.Confirm(a,rel,false);await r.Confirm(body,bodyField,"return 11;");
            revision=Frames(store).Count;
            await q.Save(owner,"Name","independent","independent");
            await MixedTargetOnly(p);Same(source,original);
            if(server.Trace is {} trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal),"Captured mixed structure Save accessed source/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool reset)
        {
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                var data=Element(result,owner)["typedData"]!;
                That(data["Name"]!["scalar"].S()=="independent"&&result["stdout"].S().Trim()==(reset?"11":"2"),"Captured mixed runtime/independent value differs");
                var value=data["Stats"]!["members"]!["Inner"]!["members"]!["Label"]!["scalar"]!;
                That(reset?value.I()==9:value.S()=="last","Captured type reset/Undo did not preserve exact prior latest value");
                string declaration=File.ReadAllText(Path.Combine(result["output"].S(),"elements",Local(inner)+".celem"));
                That(declaration.Contains("// captured owned member 🌿",StringComparison.Ordinal)&&declaration.Contains("editorFieldIcon_Label",StringComparison.Ordinal)&&
                    declaration.Contains(reset?"field Label single general int":"field Label single general string",StringComparison.Ordinal),"Native captured schema identity/trivia/metadata lost");
                That(File.ReadAllText(Path.Combine(result["output"].S(),"foldera.celem")).Contains("contain",StringComparison.Ordinal)==!reset,"Native relationship did not follow grouped revision");
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);int before=Frames(store).Count;
            await MixedUndoClick(p,revision);await MixedDone(p,before+1);await p.Confirm(owner,root,Datum(true,originalValue));await p.Confirm(owner,leaf,Datum(true,J("last")));
            await p.Confirm(a,rel,true);await p.Confirm(body,bodyField,"return 2;");revision=before+1;
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);
            int before=Frames(store).Count;await MixedUndoClick(p,revision);await MixedDone(p,before+1);await p.Confirm(owner,root,Datum(true,converted));
        }
        await Run(true);Same(source+"-offline",original);
        pass("captured owned Information type reset and declaration/body in one exact group, explicit reset and closed-draft refusal, former stable typed path restoration with latest value, source-offline Undo/redo and native CLR Build/Run");
    }
}
