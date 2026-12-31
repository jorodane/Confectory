using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateOwnerWideStructure()
    {
        string source=Path.Combine(tools.Root,"private-owner-wide-structure"),store=source+"-store",owner=Id("Other"),parent=Id("Compatibleparent");
        const string ns="Integrated.Lib",module=ns+"::Rules",form="provider:new",structure="$private-owner-form",valueField="$private-owner-value:Added";
        const string exactLong="9223372036854775806";
        string[] features=[ns+"::Wideslotone",ns+"::Wideslottwo"],donors=[ns+"::WideDonorone",ns+"::WideDonortwo"],names=["Copyone","Copytwo"];
        string Copy(int i)=>ns+"::"+names[i]+"_Body";string Slot(int i)=>"$module-override:"+features[i];
        string marker="$private-owner-structure:"+parent+"|"+module+"|Added";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        Append(source,"other-schema.celem","field Count single general int;");
        Append(source,"other.celem","data Count = 3;");
        Append(source,"project.cproj","element Compatibleparent object \"compatibleparent.celem\"; always "+parent+";");
        Write(source,"compatibleparent.celem",$"object {parent} {{ use schema {Id("OtherSchema")}; data Name = \"parent\"; data Count = 41; data Flag = true; }}");
        for(int i=0;i<2;i++)
        {
            string f="wide-structure-slot-"+i,d="wide-structure-donor-"+i;
            Append(source,"lib/pack.cpack",$"element {features[i].Split("::")[1]} function \"{f}.celem\"; element {donors[i].Split("::")[1]} implementation \"{d}.celem\";");
            Write(source,"lib/"+f+".celem",$"function {features[i]} (int value) -> int {{ }}");
            Write(source,"lib/"+d+".celem",$"implementation {donors[i]} for {features[i]} (int value) -> int {{ body common \"{d}.csbody\"; }}");
            Write(source,"lib/"+d+".csbody",$"return {i+1};");
            Append(source,"lib/work-rules.celem",$"require {features[i]} (int) -> int; default {features[i]} with {donors[i]};");
        }
        string Symbol(string id)=>"B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,id}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var asm=System.Reflection.Assembly.GetEntryAssembly()!;
            string RunSlot(string name) { var t=asm.GetType(name,false); return t is null?"none":t.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(t,true),new object[]{5})!.ToString()!; }
            System.Console.WriteLine("wide-structure="+RunSlot({{J(Symbol(features[0]))}})+","+RunSlot({{J(Symbol(features[1]))}})); return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        async Task Open(Page p)
        {
            await p.Open(owner);await p.Open(parent);await p.Open(module);
            for(int i=0;i<2;i++){await p.Open(features[i]);await p.Open(donors[i]);}
        }
        async Task Prepare(Page p,int i)
        {
            string control=Page.Field(features[i],form),state=Page.State(features[i],form);
            await p.Click(control+".querySelector('[data-provider-refresh]')");
            await p.Wait(state+".saved.structuralOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",donors[i]);
            await p.Fill(control+".querySelector('[data-provider-name]')",names[i]);
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
        }
        async Task PrepareStructure(Page p)
        {
            string f=Page.Field(owner,structure);
            await p.Fill(f+".querySelector('[data-private-parent]')",parent);
            await p.Fill(f+".querySelector('[data-private-module]')",module);
            await p.Fill(f+".querySelector('[data-private-key]')","Added");
            await p.Fill(f+".querySelector('[data-private-type]')","long");
            await p.Fill(f+".querySelector('[data-private-value]')",exactLong);
            await p.Wait(Page.State(owner,structure)+".dirty");
        }
        async Task Active(Page p,bool active)
        {
            await p.Wait(Page.State(owner,structure)+".saved.history?.active==="+(active?"true":"false"));
            await p.Confirm(owner,"$module-attachment",active?module:"");
            await p.Wait("catalogEntries.get("+J(owner)+").parent==="+(active?J(parent):"null")+"||"+(!active?"!catalogEntries.get("+J(owner)+").parent":"false"));
            if(active)
            {
                await p.Confirm(owner,valueField,exactLong);
                for(int i=0;i<2;i++)await p.Confirm(owner,Slot(i),Copy(i));
            }
            else await p.Wait("!windows.get("+J(owner)+").fields.has("+J(valueField)+")");
        }
        async Task Run(bool active,string added=exactLong)
        {
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                var element=Element(result,owner);var data=element["typedData"]!;
                That(data["Count"]!["scalar"].I()==3&&data["Name"]!["scalar"].S()=="independent","Existing explicit local overrides lost");
                That(data["Flag"]!["scalar"]!.GetValue<bool>()==false&&Element(result,parent)["typedData"]!["Count"]!["scalar"].I()==55,"Parent inherited value replaced explicit owner data");
                That(data["Added"] is null?!active:active&&data["Added"]!["scalar"]!.ToJsonString()==added,"Exact new native long field differs");
                var bindings=result["report"]!["bindings"]!.AsArray();
                for(int i=0;i<2;i++)That(bindings.Any(b=>b!["owner"].S()==owner&&b["implementation"].S()==Copy(i))==active,"Final scoped provider differs");
                That(result["stdout"].S().Contains(active?"wide-structure=1,99":"wide-structure=none,none",StringComparison.Ordinal),"Actual native execution differs: "+result["stdout"].S());
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        const string ownerField="Name";var choices=new[]{(features[0],form),(features[1],form),(owner,structure)};
        int revision;string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Open(p);await q.Open(owner);await r.Open(owner);
            await r.Wait(Page.State(owner,structure)+".input.disabled");
            await Prepare(p,0);await Prepare(p,1);await PrepareStructure(p);
            await Monitor(p);trace=server.Trace;offset=trace is null?0:new FileInfo(trace).Length;
            await q.Input(owner,ownerField,"closed-draft");await q.Close(owner);
            await MixedChoose(p,choices);await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get("+J(ownerField)+").incoming?.needsDecision");}
            catch(TimeoutException e){throw new TimeoutException("Wide structure preflight: "+(await p.Eval(MixedStatus)).S(),e);}
            await q.Open(owner);await q.Button(owner,ownerField,"반박");
            await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==0,"Rejected wide structure partly committed");await q.Button(owner,ownerField,"초안 취소");
            // An invalid last copy must not apply an attachment, parent,
            // field, or first implementation.
            var last=Parse((await p.Eval(Page.State(features[1],form)+".input.value")).S()).AsObject();
            var bad=last.DeepClone().AsObject();bad["donorVersion"]=last["donorVersion"]!.GetValue<long>()+1;
            await p.Input(features[1],form,bad.ToJsonString());await MixedChoose(p,choices);await MixedClick(p);
            await p.Wait("tableGroup===null&&"+MixedStatus+".includes('보존')");
            That(Frames(store).Count==0,"Invalid final copy partly saved");
            await p.Confirm(owner,"$module-attachment","");await p.Wait("!windows.get("+J(owner)+").fields.has("+J(valueField)+")");
            await p.Input(features[1],form,last.ToJsonString());await MixedChoose(p,choices);await MixedClick(p);await MixedDone(p,1);
            await Active(p,true);await Active(r,true);
            var receipt=Frames(store).Single().Commit["Changes"]!.AsArray();
            That(receipt.Count(c=>c!["Target"]!["FieldId"].S().StartsWith("provider:private:",StringComparison.Ordinal))==2&&
                receipt.Any(c=>c!["Target"]!["FieldId"].S()==marker)&&receipt.Any(c=>c!["Target"]!["FieldId"].S()=="$extends")&&
                receipt.Any(c=>c!["Target"]!["FieldId"].S()=="$module-attachment")&&receipt.Any(c=>c!["Target"]!["FieldId"].S()==valueField),"Not one full structural frame");
            revision=1;await q.Save(owner,ownerField,"independent","independent");
            await q.Open(parent);await q.Save(parent,"Count","55",55);
            await q.Open(Copy(1));await q.Save(Copy(1),"node:result","return 99;","return 99;");
            await MixedTargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Wide structure ordinary Save accessed source/compiler");
        }
        Directory.Move(source,source+"-offline");await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await Open(p);await Active(p,true);await p.Confirm(owner,ownerField,"independent");
            int before=Frames(store).Count;await MixedUndoClick(p,revision);await MixedDone(p,before+1);await Active(p,false);revision=before+1;
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await Open(p);await Active(p,false);await MixedUndoClick(p,revision);await MixedDone(p,revision+1);await Active(p,true);
            revision++;await p.Open(Copy(1));await p.Confirm(Copy(1),"node:result","return 99;");
        }
        await Run(true);
        const string editedLong="9223372036854775805";
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);
            await p.Save(owner,valueField,editedLong,editedLong);
            int before=Frames(store).Count;await MixedUndoClick(p,revision);
            await p.Wait("tableGroup===null&&"+MixedStatus+".includes('undo_stale')");
            That(Frames(store).Count==before,"Exact group inverse discarded subsequent owner-private value");
        }
        await Run(true,editedLong);Same(source+"-offline",original);
        pass("native wide private copies plus new owner-private exact long property, compatible parent and direct Module one final native candidate; closed draft and invalid last copy refusal, actual Build/Run, independent values, restart and grouped Undo/redo");
    }
}
