using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task SemanticEntryPoints()
    {
        string source=Path.Combine(tools.Root,"entry-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        string child=Id("Child"),parent=Id("Base"),other=Id("Anchorone"),fn=Id("Inspectvalue"),provider=Id("Inspectbody"),quiet=Id("Quietchild");
        string Symbol(string id)=>"E"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(id)))).ToLowerInvariant()[..24];
        string Type(string id)=>"Confectory.Information."+Symbol("Integrated.App")+"."+Symbol(Id(id));
        string signature=$"({Type("BaseSchema")} target, {Type("Options")} options) -> string";
        Append(source,"project.cproj","""
            element Options schema "options.celem"; element Inspectvalue function "inspect.celem";
            element Inspectbody implementation "inspectbody.celem"; element Quietchild object "quiet.celem";
            always Integrated.App::Quietchild;
            """);
        Append(source,"base.celem",$"value editorContextMenu = true; value editorName = \"Inherited inspection\"; provide {fn} with {provider};");
        Write(source,"quiet.celem",$"object {quiet} extends {parent} {{ data Count = 7; value editorContextMenu = false; }}");
        Write(source,"options.celem",$"schema {Id("Options")} {{ field From single compound {Id("PairSchema")}; }}");
        Write(source,"inspect.celem",$"function {fn} {signature} {{ provide {fn} with {provider}; }}");
        Write(source,"inspectbody.celem",$"implementation {provider} for {fn} {signature} {{ body common \"inspect.csbody\"; }}");
        Write(source,"inspect.csbody","return \"confirmed=\" + target.Count + \"-\" + options.From.Count;");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Entry",root=source,store,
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
        async Task<int> Post(string path,object request)=>(await p.Eval("(async()=> (await fetch("+J(path)+",{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(request))+"})).status)()")).I();
        await p.Fill(E("#home-token"),host.Token);await p.Click(E("#home-connect"));await p.Wait("!"+E("#catalog")+".hidden");
        await p.Click(E("#project-list [data-open-project=shared]"));await p.Wait(editor+"?.ready===true");
        var invitation=await host.ParticipantReply("invite shared Peer editor",true);
        await using var peer=await browser.NewPage(host.Url+"project/shared/");
        await peer.Fill(E("#token"),invitation["invitation"].S());await peer.Click(E("#join"));await peer.Wait("connected");
        That((await peer.Eval("(async()=>contextActions.length===0&&contextOwners.size===0&&(await call('/api/context-functions',{id:"+J(child)+"}).then(()=>false,e=>e.message.includes('403'))))()"))!.GetValue<bool>(),"Peer learned host-only menu");
        await p.Eval(Inside(Page.OpenAction(other)));await p.Fill(Inside(Page.State(other,"Count")+".input"),"90371");
        await p.Fill(Inside(E("#catalog-search")),quiet);await p.Click(Inside(E("[data-context-for='"+quiet+"']")));
        // A copyable object still offers duplication even when its inherited
        // function opted out. Wait for the complete menu and inspect action IDs.
        string closeMenu="[...document.querySelectorAll('#context-menu button')].find(b=>b.textContent==='닫기')";
        await p.Wait(Inside("!!"+closeMenu));
        That((await p.Eval(Inside("!document.querySelector('#context-menu [data-action-id]')&&document.querySelector('#context-menu').textContent.includes('객체 복제')")))!.GetValue<bool>(),
            "Opt-out exposed a context function or lost the independent copy action");
        await p.Click(Inside(closeMenu));
        await Select(other);await Select(child);
        await p.Click(Inside(E("[data-context-for='"+child+"']")));
        string action=Inside(E("[data-action-id='"+fn+"'][data-action-owner='"+child+"']"));
        await p.Click(action);
        That((await p.Eval(Inside(E("[data-context-binding=target]")+".value"))).S()==child,"Inherited information owner not auto-bound");
        await p.Fill(Inside(E("[data-context-binding=From]")),other);
        object Bound(string id)=>new Dictionary<string,string>{{"$object",id}};
        object Run(string owner,string nested)=>new{id="shared",revision=0,target="portable",execute=true,context=new{selected=child,selectedObjects=new[]{child,other},owner,function=fn,provider,signature,args=new object[]{Bound(child),new{From=Bound(nested)}}}};
        That(await Post("/home/run",Run(parent,other))==409&&await Post("/home/run",Run(child,child))==409&&
            await Post("/home/run",Run(child,Id("Anchortwo")))==409,"Owner, nominal or selected-set mismatch accepted");
        await p.Click(Inside(E("#context-invoke")));
        await p.Wait(editor+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",90);
        string job=(await p.Eval(editor+".jobs.find(j=>j.kind==='context').id")).S();
        var review=await host.Review(job);var context=review["context"]!;
        That(host.Results==0&&context["owner"].S()==child&&context["args"]![0]!["$object"].S()==child&&
            context["args"]![1]!["From"]!["$object"].S()==other&&!context.ToJsonString().Contains("90371"),"Approval lost exact selected inputs");
        await host.Command("approve "+job+" "+review["approval"].S());
        await p.Wait(editor+".jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",120);
        That((await p.Eval(editor+".jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Typed inherited execution failed");
        await p.Wait("jobLogs.get("+J(job)+")?.includes('confirmed=6-3')");
        await Select(other);await Select(fn);
        await p.Click(E("#helper-toggle"));await p.Click(E("#helper-start"));await p.Eval(E("#helper-diagnostics")+".open=true");
        await p.Wait(state+"?.state==='ready'",240);
        await p.Click(E("#helper-entry-use"));
        await p.Wait(E("#helper-entry-list")+".textContent.includes("+J(fn)+")");
        object Assign(string[] ids,long revision)=>new{id="shared",expectedSequence=0,action="assign",team="chief",actor="chief",task="wrong",text="denied",entryPoints=ids,entryRevision=revision};
        That(await Post("/home/supervision/command",Assign([provider],0))==409&&await Post("/home/supervision/command",Assign([child],1))==409,
            "Raw implementation or stale recommendation accepted");
        async Task Command(string action,string task)
        {
            await p.Wait(state+".pending===null");int sequence=(await p.Eval(state+".sequence")).I()+1;
            foreach(var (name,value) in new[]{("action",action),("team","chief"),("actor","chief"),("epoch","1"),("task",task),("text","Inspect related contracts")})
                await p.Fill(E("#helper-"+name),value);
            await p.Click(E("#helper-send"));
            if(action=="close"){await p.Wait(state+".state==='closed'");return;}
            await p.Wait(state+".sequence==="+sequence+"&&"+state+".pending===null&&"+state+".runtime.accepted");
        }
        await Command("assign","explore");await Command("start","explore");await Command("release","explore");
        await Command("assign","free");
        // Assignment and advisory locations are orthogonal. The exact Worker
        // target is outside both recommendations and has its own authority.
        await p.Click(E("#helper-entry-use"));
        await p.Fill(E("#helper-target"),other);await p.Fill(E("#helper-field"),"Count");
        await Command("assign-proposal","separate");
        That((await p.Eval("(()=>{const t="+state+".runtime.tasks.find(t=>t.task==='separate');return t.specification.recommendedEntryPoints.entries.length===2&&workerTaskTargets(t).length===1&&workerTaskTargets(t)[0].id==="+J(other)+"})()"))!.GetValue<bool>(),"Recommended locations displaced actual Worker authority");
        var tasks=Parse(File.ReadAllText(Path.Combine(store,"supervision","tasks","tasks.json")))["tasks"]!;
        var request=Parse(tasks["explore"]!["executionRequest"].S());
        var spec=request["specification"]!;var rows=spec["recommendedEntryPoints"]!["entries"]!.AsArray();
        var member=rows.Single(row=>row!["id"].S()==child)!;var feature=rows.Single(row=>row!["id"].S()==fn)!;
        var offered=member["functions"]!.AsArray().Single()!;
        That(rows.Count==2&&member["links"]!.AsArray().Any(link=>link!["id"].S()==parent&&link["relationKind"].S()=="extends")&&
            offered["contract"]!["signature"].S()==context["signature"].S()&&feature["contract"]!.ToJsonString()==offered["contract"]!.ToJsonString()&&
            offered["contracts"]![0]!["information"].S()==Id("BaseSchema")&&offered["compatibleInputs"]!.AsArray().Single().S()=="target"&&spec["workerTarget"] is null&&tasks["free"]!["specification"]!["recommendedEntryPoints"] is null&&
            !spec.ToJsonString().Contains("90371")&&!spec.ToJsonString().Contains("confirmed=")&&!spec.ToJsonString().Contains("csbody"),"Recommendation drifted into scope/source/draft or differed from context contract");
        That((await p.Eval("workerTaskTargets("+state+".runtime.tasks.find(t=>t.task==='explore')).length===0&&"+Inside(Page.State(other,"Count")+".dirty")))!.GetValue<bool>()&&Frames(store).Count==0,"Entry recommendation became work, execution or Save");
        await Command("close","");Same(source,original);
        pass("inherited native selection and opt-out, explicit nested confirmed binding, owner-only host approval and CLR result, same source-free Function in two advisory Worker entry points, no write or draft disclosure");
    }
}
