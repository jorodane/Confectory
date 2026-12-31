using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // The same ordered value editor appears in Home and the project frame.
    // Exercise actual list commands and keyboard order, not a JSON fixture.
    static async Task FillOrderedValues(Page p,string root,bool frame,int edge,int middle)
    {
        async Task Press(string selector){
            if(frame)await FlowPointer(p,selector,"array value");
            else await p.PointerClick(selector);
        }
        await p.Wait(root+"?.tagName==='FIELDSET'");
        foreach(int n in new[]{edge,edge,middle,0}){
            await Press(root+".querySelector(':scope > button')");
            await p.Fill(root+".querySelector('div > div:last-child > input')",n.ToString());
        }
        await Press(root+".querySelector('div > div:last-child > button')");
        await Press(root+".querySelector('div > div:last-child > span')");
        await p.PhysicalKey(true,"ArrowUp","ArrowUp",38);await p.PhysicalKey(false,"ArrowUp","ArrowUp",38);
        await p.Wait("Array.from("+root+".querySelectorAll('input'),e=>e.value).join(',')==="+J($"{edge},{middle},{edge}"));
    }

    public async Task SelectedReferences()
    {
        const string n="Integrated.Property::",one=n+"Monster",two=n+"Other",fn=n+"Compare";
        string source=Path.Combine(tools.Root,"reference-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source,"--emit-context-reference-fixture");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Reference",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        await using var host=await StartHome(config);
        await host.ParticipantReply("owner shared "+secret,true);
        await using var p=await browser.NewPage(host.Url);
        const string editor="editors.get('shared')",state=editor+".helperState";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        string E(string selector)=>"document.querySelector("+J(selector)+")";
        async Task Select(string id)
        {
            await p.Fill(Inside(E("#catalog-search")),id);
            await p.Click(Inside(E("[data-select-id='"+id+"']")));
        }
        await p.Fill(E("#home-token"),host.Token);await p.Click(E("#home-connect"));await p.Wait("!"+E("#catalog")+".hidden");
        await p.Click(E("#project-list [data-open-project=shared]"));await p.Wait(editor+"?.ready===true");
        await p.Eval(Inside(Page.OpenAction(one)));await p.Fill(Inside(Page.State(one,"health")+".input"),"90517");
        await Select(two);await Select(one);
        async Task<JsonNode> Run(bool mismatch)
        {
            await p.Click(Inside(E("[data-context-for='"+one+"']")));
            var action=E("[data-action-id='"+fn+"'][data-action-owner='"+one+"']");
            await p.Wait(Inside(action+"!=null"));
            That((await p.Eval(Inside("!"+action+".disabled")))!.GetValue<bool>(),"Disabled: "+(await p.Eval(Inside(action+".title"))).S());
            await p.Click(Inside(action));
            await p.Click(Inside(E("#context-invoke")));
            await p.Wait(Inside(E("#context-arguments [role=status]")+".textContent.includes('제공 함수')"));
            That((await p.Eval(Inside("!"+E("#context-compare-enable"))))!.GetValue<bool>(),"Live reference in A/B");
            foreach(var (arg,supplier) in new[]{("first",mismatch?"Mismatch":"Supply"),("second",mismatch?"Mismatch":"Supply"),("third","Another")})
            {
                string field=E("[data-context-reference="+arg+"]");
                That((await p.Eval(Inside(field+".value"))).S()=="","Implicit binding");
                var option=(await p.Eval(Inside("[..."+field+".options].find(o=>o.textContent.endsWith("+J(n+supplier)+")).value"))).S();
                await p.Fill(Inside(field),option);
            }
            await p.Fill(Inside(E("[data-context-binding=baseline]")),one);
            await p.Click(Inside(E("#context-invoke")));
            var pending=editor+".jobs.find(j=>j.kind==='context'&&j.state==='awaiting-approval')";
            await p.Wait(pending+"!=null",90);
            string job=(await p.Eval(pending+".id")).S();
            var review=await host.Review(job);var context=review["context"]!;
            That((mismatch||host.Results==0)&&context["args"]![0]!["$reference"]!["owner"].S()==one&&
                context["args"]![2]!["$reference"]!["owner"].S()==two&&!context.ToJsonString().Contains("90517"),"Approval must only describe selected bindings");
            await host.Command("approve "+job+" "+review["approval"].S());
            var current=editor+".jobs.find(j=>j.id==="+J(job)+")";
            await p.Wait("['completed','failed'].includes("+current+".state)",120);
            That((await p.Eval(current+".state")).S()==(mismatch?"failed":"completed"),"Reference execution: "+(await p.Eval(current))!.ToJsonString());
            if(!mismatch)await p.Wait("jobLogs.get("+J(job)+")?.includes("+J(one+"|"+two+"|True|False|999")+")");
            else That(host.FailureReason(job).Contains("Provider did not supply the selected live object"),"Unexpected failure: "+host.FailureReason(job));
            return context;
        }
        var context=await Run(false);
        async Task Reject(Action<JsonNode> modify)
        {
            var changed=context.DeepClone();modify(changed);
            var request=new{id="shared",revision=0,target="portable",execute=true,context=changed};
            That((await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(request))+"})).status)()")).I()==409,"Unapproved reference substitution");
        }
        await Reject(c=>c["args"]![0]=new JsonObject{["$object"]=one});
        await Reject(c=>c["selectedObjects"]=new JsonArray(one));
        await Reject(c=>c["args"]![0]!["$reference"]!["provider"]=n+"AnotherBody");
        await Reject(c=>c["args"]![0]!["$reference"]!["returnType"]="object");
        await Run(true);
        async Task CheckArrayMenu()
        {
            const string sample=n+"Sample";
            await Select(sample);
            await p.Click(Inside(E("[data-context-for='"+sample+"']")));
            var item=E("[data-action-id='"+n+"MeasureList'][data-action-owner='"+sample+"']");
            await p.Wait(Inside(item+"&&!"+item+".disabled"));
            await p.Click(Inside(item));
            var invoke=E("#context-invoke");
            await p.Click(Inside(invoke));
            await p.Wait(Inside(E("#context-arguments [role=status]")+".textContent.includes('참조')"));
            var select=E("[data-context-reference=ordered]");
            var append="[...document.querySelectorAll('#context-arguments button')].find(b=>b.textContent==='순서대로 추가')";
            foreach(var provider in new[]{"Supply","Another","Supply","Another"}){
                var option=(await p.Eval(Inside("[..."+select+".options].find(o=>o.textContent.endsWith("+J(n+provider)+")).value"))).S();
                await p.Fill(Inside(select),option);
                await p.Click(Inside(append));
            }
            await p.Click(Inside(E("#context-arguments ol li button")));
            await FillOrderedValues(p,Inside(E("[data-context-input=weights]")),true,8,1);
            await p.Capture(Path.Combine(tools.Evidence,"context-values.png"));
            await p.Click(Inside(invoke));
            string pending=editor+".jobs.find(j=>j.kind==='context'&&j.state==='awaiting-approval')";
            await p.Wait(pending+"!=null",90);
            string job=(await p.Eval(pending+".id")).S();
            var review=await host.Review(job);var args=review["context"]!["args"]!;
            That(args[0]!.AsArray().Select(x=>x!["$reference"]!["owner"].S()).SequenceEqual(new[]{two,one,two})&&
                args[1]!.ToJsonString()=="[8,1,8]"&&!review["context"]!.ToJsonString().Contains("90517"),"Unexpected array review");
            await host.Command("approve "+job+" "+review["approval"].S());
            var current=editor+".jobs.find(j=>j.id==="+J(job)+")";
            await p.Wait("['completed','failed'].includes("+current+".state)",120);
            That((await p.Eval(current+".state")).S()=="completed","Array context: "+host.FailureReason(job));
            await p.Wait("jobLogs.get("+J(job)+")?.includes('818')");
            Console.WriteLine("VECTOR Home context menu explicit append/remove, pending review [Other,Monster,Other] with [8,1,8], confirmed 818");
            await Select(sample);
        }
        await CheckArrayMenu();
        await Select(two);await Select(fn);
        await p.Click(E("#helper-toggle"));await p.Click(E("#helper-start"));
        await p.Wait(state+"?.state==='ready'",240);
        await p.Click("document.querySelector('#helper-operations>summary')");
        await p.Click(E("#helper-entry-use"));
        await p.Wait(E("#helper-entry-list")+".textContent.includes("+J(fn)+")");
        foreach(var (name,value) in new[]{("action","assign"),("task","inspect"),("text","Inspect the selected contracts")})
            await p.Fill(E("#helper-"+name),value);
        That((await p.Eval("!"+state+".runtime.leases.chief&&!"+state+".runtime.tasks.length"))!.GetValue<bool>(),
            "Initial assignment must exercise a team with no existing lease");
        await p.Click(E("#helper-send"));
        await p.Wait(state+".sequence===1&&"+state+".pending===null&&"+state+".runtime.accepted");
        That((await p.Eval(state+".runtime.leases.chief?.controller==='chief'&&"+state+".runtime.leases.chief.epoch===1"))!.GetValue<bool>(),
            "The first assignment did not establish the chief lease");
        var tasks=Parse(File.ReadAllText(Path.Combine(store,"supervision","tasks","tasks.json")))["tasks"]!;
        var spec=tasks["inspect"]!["specification"]!;
        var rows=spec["recommendedEntryPoints"]!["entries"]!.AsArray();
        var member=rows.Single(r=>r!["id"].S()==one)!["functions"]!.AsArray().Single(r=>r!["contract"]!["function"].S()==fn)!;
        That(member["contract"]!["signature"].S()==context["signature"].S()&&
            member["contract"]!.ToJsonString()==rows.Single(r=>r!["id"].S()==fn)!["contract"]!.ToJsonString()&&
            member["compatibleInputs"]!.AsArray().Select(r=>r.S()).SequenceEqual(new[]{"first","second","third","baseline"})&&
            spec["workerTarget"] is null&&!spec.ToJsonString().Contains("90517")&&!spec.ToJsonString().Contains("csbody"),"Worker reference advice changed authority or contract");
        That((await p.Eval(Inside(Page.State(one,"health")+".dirty")))!.GetValue<bool>()&&Frames(store).Count==0,"Invocation changed the draft or journal");
        Same(source,original);
        pass("explicit selected typed references, one CLR handle per owner, mismatched owner rejected, same advisory Worker contract, no draft or Save");
    }
}
