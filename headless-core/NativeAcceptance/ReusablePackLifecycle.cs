using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ReusablePackLifecycle()
    {
        const string variants="Reuse.Variants",spare="Reuse.Spare",feature=variants+"::Evaluate",
            implementation=variants+"::EvaluateBody",spareFeature=spare+"::Bonus",spareBody=spare+"::BonusBody";
        string root=Path.Combine(tools.Root,"reusable-lifecycle"),producer=root+"-producer",producerStore=producer+"-store",
            packA=root+"-a",packB=root+"-b",source=root+"-consumer",store=source+"-store";
        void Targets(string path)=>Append(path,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        await tools.Emit(producer);Targets(producer);
        await tools.Emit(Path.Combine(producer,"variant"),"--emit-overlay-reusable-lifecycle-variants");
        Write(producer,"variant/pack.cpack",$"pack {variants} version \"1\" {{ element Evaluate function \"feature.celem\"; element EvaluateBody implementation \"implementation.celem\"; element Config schema \"config.celem\"; element Value object \"value.celem\"; }}");
        Directory.CreateDirectory(Path.Combine(producer,"spare"));
        Write(producer,"spare/pack.cpack",$"pack {spare} version \"1\" {{ element Bonus function \"feature.celem\"; element BonusBody implementation \"body.celem\"; element Config schema \"config.celem\"; element Value object \"value.celem\"; }}");
        Write(producer,"spare/feature.celem",$"function {spareFeature} () -> int {{ provide {spareFeature} with {spareBody}; }}");
        Write(producer,"spare/body.celem",$"implementation {spareBody} for {spareFeature} () -> int {{ body common \"bonus.csbody\"; }}");
        Write(producer,"spare/bonus.csbody","return 7;");
        foreach(var (folder,owner) in new[]{("variant",variants),("spare",spare)})
        {
            Write(producer,folder+"/config.celem",$"schema {owner}::Config {{ field Count single general int; }}");
            Write(producer,folder+"/value.celem",$"object {owner}::Value {{ use schema {owner}::Config; data Count=4; }}");
        }
        Append(producer,"project.cproj",$"registry {variants} \"variant/pack.cpack\"; dependency {variants} version \"1\"; registry {spare} \"spare/pack.cpack\"; dependency {spare} version \"1\";");
        var originalProducer=Snapshot(producer);
        string managed=spare+","+variants;
        var(producerApproval,_)=await tools.Inspect(producer,producerStore,["--integrated","--managed-packs="+managed,"--managed-authoring"]);
        string Config(string original,string storage,string approval,string? a=null,string? b=null)
        {
            string path=storage+"-home.json";var row=new JsonObject{["id"]="project",["label"]="Reusable lifecycle",["root"]=original,["store"]=storage,
                ["projectFile"]=Path.Combine(original,"project.cproj"),["approval"]=approval};
            if(a is null){row["managedPacks"]=managed;row["managedAuthoring"]=true;}
            else row["reusablePacks"]=new JsonArray(new JsonObject{["id"]="a",["root"]=packA,["digest"]=a},new JsonObject{["id"]="b",["root"]=packB,["digest"]=b});
            HostTools.WriteFixtureText(path,new JsonObject{["projects"]=new JsonArray(row)}.ToJsonString());return path;
        }
        const string model="editors.get('project')";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=project]').contentWindow.eval("+J(expression)+")";
        async Task<Page> Open(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=project]')");await p.Wait(model+"?.ready===true");return p;
        }
        async Task OpenDoc(Page p,string id)
        {
            await p.Eval(Inside("openObject("+J(id)+")"));await p.Wait(Inside("windows.get("+J(id)+")?.fields.size>0"));
        }
        async Task Save(Page p,string id,string field,string value,object expected)
        {
            string state=Page.State(id,field);
            await p.Fill(Inside(state+".input"),value);await p.Click(Inside(state+".save"));
            await p.Wait(Inside(state+"?.saved&&JSON.stringify("+state+".saved.value)===JSON.stringify("+J(expected)+")&&!"+state+".pending&&!"+state+".dirty"));
        }
        await using(var host=await StartHome(Config(producer,producerStore,producerApproval)))
        await using(var p=await Open(host)){}
        var producerBytes=Snapshot(producerStore);
        string a=(await tools.Probe("--export-reusable-native-pack",producerStore,"0",producerApproval,"-",variants,packA))["digest"].S();
        string b=(await tools.Probe("--export-reusable-native-pack",producerStore,"0",producerApproval,"-",spare,packB))["digest"].S();
        var aBytes=Snapshot(packA);var bBytes=Snapshot(packB);
        await tools.Emit(source);Targets(source);
        await tools.Emit(source,"--emit-overlay-reusable-lifecycle-caller");
        Append(source,"project.cproj","element Forward function \"forward.celem\"; element ForwardBody implementation \"forward-body.celem\";");
        Append(source,"start-body.celem","import Integrated.App::Forward as Forward () -> int;");
        // Use a positive closed-source admission, like connected-contract
        // migration. After lifecycle operations the root can be freely edited.
        Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string config=Config(source,store,approval,a,b),anchor=Id("Anchorone"),other=Id("Other"),caller=Id("ForwardBody"),start=Id("StartBody"),slot="insert:result:exit:return";
        async Task Register(HomeHost host,string candidate,int revision)
        {
            var inspection=await host.PackReply($"inspect-reusable-pack project {candidate} {revision}","INSPECT");
            var done=await host.PackReply($"approve-reusable-pack project {candidate} {revision} "+inspection["approval"].S(),"COMMITTED");
            That(done["revision"].I()==revision+1&&!done["compiled"]!.GetValue<bool>()&&!done["executed"]!.GetValue<bool>(),"Registration not one durable frame");
        }
        async Task Remove(HomeHost host,string digest,int revision)
        {
            var inspection=await host.PackReply($"inspect-remove-reusable-pack project {digest} {revision}","INSPECT");
            var done=await host.PackReply($"approve-remove-reusable-pack project {digest} {revision} "+inspection["approval"].S(),"COMMITTED");
            That(done["revision"].I()==revision+1&&done["removed"]!.GetValue<bool>()&&!done["compiled"]!.GetValue<bool>()&&!done["executed"]!.GetValue<bool>(),"Removal not one durable frame");
        }
        async Task Variant(Page p,string target)
        {
            string id=target=="common"?implementation:implementation+"#blueprint-"+target;
            await OpenDoc(p,feature);
            await p.Click(Inside("windows.get("+J(feature)+").functionDocument.querySelector('[data-open-implementation="+target+"]')"));
            string state=Page.State(id,"$graph");
            await p.Wait(Inside(state+"?.saved.graph.nodes[0].intent==="+J(target+" result")+"&&"+state+".input.disabled"));
            That((await p.Eval(Inside("catalogEntries.get("+J(id)+").ownership==='registered-pack'&&!catalogEntries.get("+J(id)+").canWrite")))!.GetValue<bool>(),"Imported variant not read-only");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        await using(var q=await Open(host))
        {
            await OpenDoc(p,anchor);await Save(p,anchor,"Count","17",17);
            await OpenDoc(q,other);await q.Fill(Inside(Page.State(other,"Name")+".input"),"private draft retained");
            await Register(host,"a",1);await Register(host,"b",2);
            await p.Wait(Inside("catalogEntries.has("+J(spareFeature)+")&&catalogEntries.has("+J(feature)+")"));
            foreach(string target in new[]{"common","windows","linux"})await Variant(p,target);
            await OpenDoc(q,spareBody);await OpenDoc(q,caller);
            string draftForm=Page.Field(caller,slot),draftState=Page.State(caller,slot);
            await q.Fill(Inside(draftForm+".querySelector('[data-part=insert-kind]')"),"call");
            await q.Fill(Inside(draftForm+".querySelector('[data-part=call-feature]')"),spareFeature);
            await q.Wait(Inside(draftState+".dirty"));
            var stale=await host.PackReply($"inspect-remove-reusable-pack project {b} 3","INSPECT");
            await Save(p,anchor,"Count","18",18);
            await host.PackReply($"approve-remove-reusable-pack project {b} 3 "+stale["approval"].S(),"REFUSED");
            await Remove(host,b,4);
            await q.Wait(Inside("!catalogEntries.has("+J(spareBody)+")&&windows.get("+J(spareBody)+")?.deleted&&catalogEntries.has("+J(feature)+")"));
            await q.Wait(Inside(Page.State(other,"Name")+".dirty&&"+Page.State(other,"Name")+".input.value==='private draft retained'"));
            await q.Wait(Inside(draftState+".dirty&&"+draftState+".callContractChanged&&"+draftState+".compoundForm.callee.value==="+J(spareFeature)));
            That(Frames(store).Count==5,"Unexpected lifecycle revisions");Same(source,original);
        }
        // Actual authoritative removal excludes only that pack from explicit Build.
        var removed=await Build(store,5,approval,"portable");
        try
        {
            var registered=removed["report"]!["registeredPacks"]!.AsArray().Select(row=>row.S()).ToHashSet();
            That(registered.Contains(variants)&&!registered.Contains(spare),"Unregistered pack still linked");
        }
        finally{DeleteBuild(removed,tools.BuildTemp);}
        Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            await p.Wait(Inside("catalogEntries.has("+J(feature)+")&&!catalogEntries.has("+J(spareFeature)+")"));
            await Variant(p,"windows");
            await Register(host,"b",5);
            await p.Wait(Inside("catalogEntries.has("+J(spareFeature)+")"));
            await OpenDoc(p,caller);await OpenDoc(p,start);
            string form=Page.Field(caller,slot);
            await p.Fill(Inside(form+".querySelector('[data-part=insert-kind]')"),"call");
            await p.Wait(Inside(form+".querySelector('[data-part=call-feature]')?.options&&[..."+form+".querySelector('[data-part=call-feature]').options].some(x=>x.value==="+J(feature)+")"));
            await p.Fill(Inside(form+".querySelector('[data-part=call-feature]')"),feature);
            await p.Click(Inside(Page.State(caller,slot)+".save"));
            await p.Wait(Inside(Page.State(caller,slot)+"?.saved.value?.feature==="+J(feature)+"&&!"+Page.State(caller,slot)+".pending"));
            string graph="windows.get("+J(caller)+").fields.get('$graph').saved.graph";
            await p.Wait(Inside(graph+"?.nodes.some(node=>node.kind==='call'&&node.feature==="+J(feature)+")"));
            string node=(await p.Eval(Inside(graph+".nodes.find(node=>node.kind==='call'&&node.feature==="+J(feature)+").id"))).S();
            await host.PackReply($"inspect-remove-reusable-pack project {a} 7","REFUSED");
            await Remove(host,b,7);
            await p.Wait(Inside("!catalogEntries.has("+J(spareFeature)+")&&catalogEntries.has("+J(feature)+")"));
            await Register(host,"b",8);
            await p.Wait(Inside("catalogEntries.has("+J(spareFeature)+")"));
            string binding="$return-binding";
            await p.Fill(Inside(Page.Field(caller,binding)+".querySelector('[data-part=binding-choice]')"),"node:"+node);
            await p.Click(Inside(Page.State(caller,binding)+".save"));
            await p.Wait(Inside(Page.State(caller,binding)+"?.saved.value?.node==="+J(node)+"&&!"+Page.State(caller,binding)+".pending"));
            // Opaque ordinary authored source is permitted, but later
            // unregister must now fail closed even for the other pack.
            string print="Console.WriteLine(\"variant=\"+calls.Forward.Invoke()); return 0;";
            await Save(p,start,"body:common",print,print);
            await host.PackReply($"inspect-remove-reusable-pack project {b} 11","REFUSED");
            That(Frames(store).Count==11,"Refused removal changed history");
        }
        Directory.Move(packA,packA+"-offline");Directory.Move(packB,packB+"-offline");
        foreach(var (target,number) in (OperatingSystem.IsLinux()?new[]{("portable",11),("windows",22),("linux",33)}:new[]{("portable",11),("windows",22)}))
        {
            var built=await Build(store,11,approval,target);
            try
            {
                That(built["stdout"].S().Contains("variant="+number,StringComparison.Ordinal),"Actual wrong reusable target variant "+target+": "+built["stdout"].S());
                That(built["report"]!["registeredPacks"]!.AsArray().Select(row=>row.S()).ToHashSet().IsSupersetOf([variants,spare]),"Readded pack not linked");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            await Variant(p,"linux");await p.Wait(Inside("catalogEntries.has("+J(spareFeature)+")"));
        }
        Same(source+"-offline",original);Same(producer,originalProducer);Same(producerStore,producerBytes);
        Same(packA+"-offline",aBytes);Same(packB+"-offline",bBytes);
        pass("multiple independent reusable registrations, exact removal/re-registration and stale/reference/opaque refusal, native read-only target scopes, local draft survival, source-offline restart and actual target-specific Build/Run");
    }
}
