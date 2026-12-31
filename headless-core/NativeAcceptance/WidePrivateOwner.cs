using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task WidePrivateOwner()
    {
        string source=Path.Combine(tools.Root,"wide-private-owner"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",module=ns+"::Rules",form="provider:new";
        string[] names=["One","Two","Three","Four","Five","Six","Seven","Eight"];
        string Feature(int i)=>ns+"::Wideslot"+names[i];
        string Donor(int i)=>ns+"::WideDonor"+names[i];
        string Local(int i)=>"Copy"+names[i].ToLowerInvariant();
        string Copy(int i)=>ns+"::"+Local(i)+"_Body";
        string Slot(int i)=>"$module-override:"+Feature(i);
        var indexes=Enumerable.Range(0,names.Length).ToArray();
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        Append(source,"other-schema.celem","field Count single general int;");
        Append(source,"other.celem","data Count = 3;");
        foreach(int i in indexes)
        {
            string f="wide-slot-"+i,d="wide-donor-"+i;
            Append(source,"lib/pack.cpack",$"element {Feature(i).Split("::")[1]} function \"{f}.celem\"; element {Donor(i).Split("::")[1]} implementation \"{d}.celem\";");
            Write(source,"lib/"+f+".celem",$"function {Feature(i)} (int value) -> int {{ }}");
            Write(source,"lib/"+d+".celem",$"implementation {Donor(i)} for {Feature(i)} (int value) -> int {{ body common \"{d}.csbody\"; }}");
            Write(source,"lib/"+d+".csbody",$"return {i+1};");
            Append(source,"lib/work-rules.celem",$"require {Feature(i)} (int) -> int; default {Feature(i)} with {Donor(i)};");
        }
        string Symbol(string id)=>"B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,id}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var asm=System.Reflection.Assembly.GetEntryAssembly()!;
            int RunSlot(string name) { var t=asm.GetType(name,true)!; return (int)t.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(t,true),new object[]{5})!; }
            System.Console.WriteLine("wide-private="+string.Join(",",new int[]{ {{string.Join(",",indexes.Select(i=>"RunSlot("+J(Symbol(Feature(i)))+")"))}} }));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        async Task Open(Page p)
        {
            await p.Open(owner);await p.Open(module);
            foreach(int i in indexes){await p.Open(Feature(i));await p.Open(Donor(i));}
        }
        async Task Prepare(Page p,int i)
        {
            string control=Page.Field(Feature(i),form),state=Page.State(Feature(i),form);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",Donor(i));
            await p.Fill(control+".querySelector('[data-provider-name]')",Local(i));
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
        }
        int revision;int initial;
        const string ownerField="Count";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Open(p);await q.Open(owner);await r.Open(owner);
            await p.Save(owner,"$module-attachment",module,module);
            initial=(await p.Eval(Page.State(owner,ownerField)+".saved.value")).I();
            foreach(int i in indexes)await Prepare(p,i);
            await p.Input(owner,ownerField,(initial+7).ToString());await q.Input(owner,ownerField,(initial+8).ToString());await q.Close(owner);
            await Monitor(p);
            var selection=indexes.Select(i=>(Feature(i),form)).Append((owner,ownerField)).ToArray();
            int before=Frames(store).Count;await MixedChoose(p,selection);await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get("+J(ownerField)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Wide private group: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(owner);await q.Button(owner,ownerField,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Wide group partially committed");await q.Button(owner,ownerField,"초안 취소");
            await MixedChoose(p,selection);await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,ownerField,initial+7);
            var receipt=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(receipt.Count(c=>c!["Target"]!["FieldId"].S().StartsWith("provider:private:",StringComparison.Ordinal))==8,"Missing exact eight native copy markers");
            foreach(int i in indexes)await r.Confirm(owner,Slot(i),Copy(i));
            revision=Frames(store).Count;
            await q.Open(Copy(7));await q.Save(Copy(7),"node:result","return 99;","return 99;");
            await q.Save(owner,"Name","independent","independent");
            await MixedTargetOnly(p);Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool restored)
        {
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                var data=Element(result,owner)["typedData"]!;
                That(data[ownerField]!["scalar"].I()==(restored?initial:initial+7)&&data["Name"]!["scalar"].S()=="independent","Wide private owner value differs");
                var bindings=result["report"]!["bindings"]!.AsArray();
                foreach(int i in indexes)That(bindings.Any(b=>b!["owner"].S()==owner&&b["implementation"].S()==(restored?Donor(i):Copy(i))),"Missing wide native private slot");
                That(result["stdout"].S().Contains(restored?"wide-private=1,2,3,4,5,6,7,8":"wide-private=1,2,3,4,5,6,7,99",StringComparison.Ordinal),"Wide native execution result differs");
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await Open(p);int before=Frames(store).Count;
            await MixedUndoClick(p,revision);await MixedDone(p,before+1);await p.Confirm(owner,ownerField,initial);
            foreach(int i in indexes)await p.Confirm(owner,Slot(i),"");revision=before+1;
        }
        await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await Open(p);await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            foreach(int i in indexes)await p.Confirm(owner,Slot(i),Copy(i));await p.Confirm(owner,ownerField,initial+7);
            await p.Open(Copy(7));await p.Confirm(Copy(7),"node:result","return 99;");
        }
        await Run(false);Same(source+"-offline",original);
        pass("eight existing native private slot copies plus one scalar in one confirmed group, closed peer rebuttal, latest independent body/value preserved in Undo/redo, restart and actual Build/Run");
    }
}
