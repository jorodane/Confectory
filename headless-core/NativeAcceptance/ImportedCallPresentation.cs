using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ImportedCallPresentation()
    {
        string source=Path.Combine(tools.Root,"imported-call-presentation"),store=source+"-store",callee=Id("Bonus"),caller=Id("StartBody");
        const string amount="$argument-label:amount",count="$argument-label:count";
        await tools.Emit(source,"--emit-overlay-imported-call-fixture");
        // Native caller proof requires the already declared exact import
        // and the actual callee contract. Do not silently manufacture one.
        string wrong=source+"-wrong-import";await tools.Emit(wrong,"--emit-overlay-imported-call-fixture");
        string declaration=File.ReadAllText(Path.Combine(wrong,"start-body.celem"));
        Write(wrong,"start-body.celem",declaration.Replace("(int, out int)","(bool, out int)",StringComparison.Ordinal));
        await tools.Refuse("--inspect-overlay-reconstruction",wrong,Path.Combine(wrong,"project.cproj"),wrong+"-store","--integrated");
        Write(source,"base-schema.celem",$"schema {Id("BaseSchema")} {{ field Count single general int; value editorFieldIcon_Count = \"◆\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        int revision;
        string Pin(string side,string name)=>"windows.get("+J(caller)+").card.querySelector("+J("[data-cell-id=invoke] [data-"+side+"-pin='"+name+"']")+")";
        async Task Pins(Page page,string input,string output)
        {
            await page.Wait(Pin("input","provided")+"?.textContent==="+J(input+" : int")+"&&"+Pin("output","reported")+"?.textContent==="+J(output+" : int")+"&&"+Pin("output","return")+"?.textContent==='합계 : int'");
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Monitor(p);await Monitor(q);
            await p.Open(callee);await q.Open(callee);await q.Open(caller);await r.Open(caller);await r.Open(callee);
            await Pins(q,"수량","개수");await Pins(r,"수량","개수");
            await q.Open(Id("Child"));await q.Open(Id("Base"));await q.Open("Integrated.Lib::ExternalSchema");
            await q.Wait(Page.State(Id("Child"),"Count")+".bindingLabel.querySelector('[data-schema-field-icon]')?.textContent==='◆'");
            That((await q.Eval(Page.State("Integrated.Lib::ExternalSchema","$field-icon:Count")+".input.disabled"))!.GetValue<bool>(),"External field icon is writable");
            await q.Open(Id("BaseSchema"));await q.Confirm(Id("BaseSchema"),"$field-icon:Count","◆");
            That((await r.Eval(Page.State(callee,amount)+".input.disabled"))!.GetValue<bool>(),"Reader may edit imported label");
            await q.Fill(Page.State(callee,count)+".input","개별 결과");await p.Save(callee,amount,"공급량","공급량");await Pins(q,"공급량","개수");
            That((await q.Eval(Page.State(callee,count)+".dirty"))!.GetValue<bool>(),"Independent label draft lost");
            await q.Button(callee,count);await r.Confirm(callee,count,"개별 결과");await Pins(r,"공급량","개별 결과");
            That((await q.Eval("!Array.from(windows.get("+J(caller)+").fields.keys()).some(key=>key.startsWith('arg:invoke:'))"))!.GetValue<bool>(),"Unproved imported call binding became writable");
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Imported pin label Save accessed original/compiler");
            }
            revision=Frames(store).Count;Same(source,original);
        }
        That(revision==2,"Two independent native label receipts required");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var r=await Login(server,"reader");await r.Open(caller);await Pins(r,"공급량","개별 결과");
        }
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            That(built["stdout"].S().Trim()=="8/7","Imported caller execution differs");
            string output=built["output"].S();
            That(File.ReadAllBytes(Path.Combine(output,"call.graph.json")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(source+"-offline","call.graph.json"))),"Imported native caller graph rewritten by labels");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native captured call pins use confirmed exact positional input/out/return metadata across differing native names, independent drafts and original graph, restart and Build/Run");
    }
}
