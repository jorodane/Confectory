using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task MixedMultiplePrivateOwner()
    {
        string source=Path.Combine(tools.Root,"mixed-multiple-private-owner"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",
            secondFeature=ns+"::Secondslot",secondDonor=ns+"::SecondDonor",secondCopy=ns+"::Cloned_Body",module=ns+"::Rules",
            form="provider:new",slot="$module-override:"+feature,secondSlot="$module-override:"+secondFeature,
            root="$data:Data",leaf="$path:Data/Nested/Label";
        const string initial="{\"Flag\":false,\"Nested\":{\"Label\":\"original\",\"Wide\":9007199254740993},\"Many\":[1,2]}",
            changed="{\"Flag\":true,\"Many\":[7,8]}",firstBody="return 9;",secondBody="return 35;";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        Append(source,"lib/pack.cpack","element Secondslot function \"second-slot.celem\"; element SecondDonor implementation \"second-donor.celem\";");
        Write(source,"lib/second-slot.celem",$"function {secondFeature} (int value) -> int {{ }}");
        Write(source,"lib/second-donor.celem",$"implementation {secondDonor} for {secondFeature} (int value) -> int {{ body common \"second-donor.csbody\"; }}");
        Write(source,"lib/second-donor.csbody","return value + 17;");
        Append(source,"lib/work-rules.celem",$"require {secondFeature} (int) -> int; default {secondFeature} with {secondDonor};");
        Append(source,"project.cproj","element LeafSchema schema \"leaf-schema.celem\"; element CompoundSchema schema \"compound-schema.celem\";");
        Write(source,"leaf-schema.celem",$"schema {Id("LeafSchema")} {{ field Label single general string; field Wide single general long; }}");
        Write(source,"compound-schema.celem",$"schema {Id("CompoundSchema")} {{ field Flag single general bool; field Nested single compound {Id("LeafSchema")}; field Many multiple general int; }}");
        Append(source,"other-schema.celem",$"field Data single compound {Id("CompoundSchema")};");
        Append(source,"other.celem","data Data = { Flag = false; Nested = { Label = \"original\"; Wide = 9007199254740993; }; Many = [1, 2]; };");
        string Symbol(string id)=>"B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,id}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var asm=System.Reflection.Assembly.GetEntryAssembly()!;
            int RunSlot(string name) { var t=asm.GetType(name,true)!; return (int)t.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(t,true),new object[]{5})!; }
            System.Console.WriteLine("multi-private="+RunSlot("{{Symbol(feature)}}")+","+RunSlot("{{Symbol(secondFeature)}}"));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        async Task Open(Page p){foreach(string id in new[]{owner,feature,secondFeature,donor,secondDonor,module})await p.Open(id);}
        async Task Prepare(Page p,string id,string sourceId,string name)
        {
            string control=Page.Field(id,form),state=Page.State(id,form);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",sourceId);
            await p.Fill(control+".querySelector('[data-provider-name]')",name);
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
        }
        async Task Choose(Page p)=>await MixedChoose(p,(feature,form),(secondFeature,form),(owner,root));
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await Open(page);await p.Save(owner,"$module-attachment",module,module);
            await p.Confirm(owner,root,Datum(true,initial));await Prepare(p,feature,donor,"Copied");await Prepare(p,secondFeature,secondDonor,"Cloned");
            await p.Input(owner,root,changed);await q.Input(owner,leaf,J("peer"));await q.Close(owner);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            int before=Frames(store).Count;await Choose(p);await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get("+J(leaf)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Two private copies: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(owner);await q.Button(owner,leaf,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Multi-copy owner rebut partly committed");await q.Button(owner,leaf,"초안 취소");
            await Choose(p);
            await p.Eval("""
                (()=>{const old=window.fetch;window.multiCopyRejection=null;window.fetch=async function(path,options){if(path==='/api/submit'&&options?.body){const request=JSON.parse(options.body);
                  if(request.saveGroup){const item=request.saveGroup.find(i=>i.id==='Integrated.Lib::Secondslot');if(!item)throw new Error('missing second copy');
                    item.value.donor='Integrated.Lib::NotADonor';options={...options,body:JSON.stringify(request)};window.fetch=old;
                    const response=await old(path,options);window.multiCopyRejection={status:response.status,body:await response.clone().json()};return response;}}
                  return old(path,options)}})()
                """);
            await MixedClick(p);await p.Wait("window.multiCopyRejection!==null&&tableGroup===null");
            That((await p.Eval("multiCopyRejection.status===409&&multiCopyRejection.body.error==='Invalid or unchanged native value; entire group retained'"))!.GetValue<bool>(),
                "Missing exact late-plan HTTP rejection");
            That(Frames(store).Count==before&&
                (await p.Eval(Page.State(feature,form)+".dirty&&"+Page.State(secondFeature,form)+".dirty&&"+Page.State(owner,root)+".dirty"))!.GetValue<bool>()&&
                !(await p.Eval("[...document.querySelector('#objects').options].some(o=>o.value==="+J(copy)+"||o.value==="+J(secondCopy)+")"))!.GetValue<bool>(),"Invalid last copy was partially published");
            await Choose(p);await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,slot,copy);await r.Confirm(owner,secondSlot,secondCopy);await r.Confirm(owner,root,Datum(true,changed));await r.Confirm(owner,leaf,Datum(false,null));
            var receipt=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(receipt.Count(c=>c!["Target"]!["FieldId"].S().StartsWith("provider:private:",StringComparison.Ordinal))==2&&receipt.Any(c=>c!["Target"]!["FieldId"].S()==leaf),"Exact multi-copy/compound leaf receipt absent");
            revision=Frames(store).Count;
            await q.Open(copy);await q.Open(secondCopy);await q.Save(copy,"node:before",firstBody,firstBody);
            await q.Save(secondCopy,"node:result",secondBody,secondBody);await q.Save(owner,"Name","independent","independent");
            await MixedTargetOnly(p);Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Multi-copy Save accessed source/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool restored)
        {
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                var data=Element(result,owner)["typedData"]!;
                var rootData=data["Data"]!["members"]!;
                That(rootData["Flag"]!["scalar"]!.GetValue<bool>()!=restored&&(rootData["Nested"] is not null)==restored&&data["Name"]!["scalar"].S()=="independent","Multi-copy owner root or independent value differs");
                if(restored)That(rootData["Nested"]!["members"]!["Wide"]!["scalar"]!.GetValue<long>()==9007199254740993L,"Exact archived 64-bit owner value lost");
                var bindings=result["report"]!["bindings"]!.AsArray();
                That(bindings.Any(b=>b!["owner"].S()==owner&&b["implementation"].S()==(restored?donor:copy))&&
                    bindings.Any(b=>b!["owner"].S()==owner&&b["implementation"].S()==(restored?secondDonor:secondCopy)),"Native slots did not follow same group");
                string stdout=result["stdout"].S();
                That(stdout.Contains(restored?"multi-private=7,22":"multi-private=9,35",StringComparison.Ordinal),"Actual native slot bodies differ: "+stdout);
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await Open(p);int before=Frames(store).Count;
            await MixedUndoClick(p,revision);await MixedDone(p,before+1);await p.Confirm(owner,slot,"");await p.Confirm(owner,secondSlot,"");await p.Confirm(owner,root,Datum(true,initial));revision=before+1;
        }
        await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await Open(p);await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            await p.Confirm(owner,slot,copy);await p.Confirm(owner,secondSlot,secondCopy);await p.Confirm(owner,root,Datum(true,changed));
            await p.Open(copy);await p.Open(secondCopy);await p.Confirm(copy,"node:before",firstBody);await p.Confirm(secondCopy,"node:result",secondBody);
        }
        await Run(false);
        // Opaque post-copy code may refer to another retired provider.
        // Keep the existing conservative external-source dependency guard:
        // even a mixed inverse cannot silently override that boundary.
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await Open(p);await p.Open(secondCopy);
            int applied=Frames(store).Count;const string opaque="return value + 30;";
            await p.Save(secondCopy,"node:result",opaque,opaque);int before=Frames(store).Count;
            await MixedUndoClick(p,applied);await p.Wait("tableGroup===null&&"+MixedStatus+".includes('undo_stale')");
            That(Frames(store).Count==before,"Unproven cross-copy inverse was not atomic");
            await p.Confirm(secondCopy,"node:result",opaque);await p.Confirm(owner,slot,copy);await p.Confirm(owner,secondSlot,secondCopy);
        }
        Same(source+"-offline",original);
        pass("two native private slots with complete owner compound structure in one exact journal frame, invalid last copy and closed peer rebuttal, exact wide typed value, both latest copied bodies and independent owner field retained across grouped Undo/replay and actual Build/Run");
    }
}
