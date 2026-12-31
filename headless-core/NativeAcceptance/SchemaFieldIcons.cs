using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task SchemaFieldIcons()
    {
        const string schema="Integrated.Property::Vitals",owner="Integrated.Property::Monster",other="Integrated.Property::Other",
            target="$field-icon:health",newIcon="$field-icon:bonus";
        string source=Path.Combine(tools.Root,"schema-field-icons"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-fixture");
        Write(source,"main.csbody","return 0;");
        Write(source,"vitals.celem",$"schema {schema} {{ field health single general int; value editorFieldIcon_health = \"★\"; }}");
        Append(source,"project.cproj",$"always {owner}; always {other};");
        var consume=Parse(File.ReadAllText(Path.Combine(source,"consume.node.json")));consume["source"]="return snapshot;";Write(source,"consume.node.json",consume.ToJsonString());
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        int revision,removed;
        string CatalogIcon(string name)=>"catalogEntries.get("+J(schema)+")?.fieldIcons?.["+J(name)+"]";
        string PropertyIcon(string id,string name)=>Page.State(id,name)+"?.bindingLabel?.querySelector('[data-schema-field-icon]')?.textContent";
        async Task Life(Page p,string mode,string field,string? next=null)
        {
            await FormMode(p,owner,mode,"Vitals");await p.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"0\"]')",field);
            if(next is not null)await p.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"1\"]')",next);
            await p.Button(owner,"object:new");await FormReady(p,owner);
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Monitor(p);await Monitor(q);
            foreach(var page in new[]{p,q,r}){await page.Open(schema);await page.Open(owner);await page.Open(other);}
            await p.Confirm(schema,target,"★");await p.Wait(PropertyIcon(owner,"health")+"==='★'&&"+PropertyIcon(other,"health")+"==='★'");
            That((await r.Eval(Page.State(schema,target)+".input.disabled"))!.GetValue<bool>(),"Read-only field icon is writable");
            await p.Fill(Page.State(schema,target)+".input","🌿");await p.Wait(PropertyIcon(other,"health")+"==='🌿'");await r.Wait(PropertyIcon(other,"health")+"==='★'");await q.Fill(Page.State(schema,target)+".input","◆");
            await Rebut(p,q,schema,target,schema,target,store);
            await q.Button(schema,target,"초안 취소");await p.Button(schema,target);await r.Confirm(schema,target,"🌿");
            await r.Wait(PropertyIcon(owner,"health")+"==='🌿'&&"+PropertyIcon(other,"health")+"==='🌿'");
            await q.Save(other,"health","778",778);
            await FormMode(p,owner,"field","Vitals");await Define(p,owner,0,"bonus","int","44");
            await p.Button(owner,"object:new");try{await FormReady(p,owner);}catch(TimeoutException error){throw new InvalidOperationException("Growth: "+(await p.Eval(Page.State(owner,"object:new")+".state.textContent")).S(),error);}
            await p.Wait(Page.State(schema,newIcon)+"!==undefined");
            await p.Save(schema,newIcon,"◆","◆");await r.Confirm(schema,newIcon,"◆");
            await q.Close(owner); // route the decision to its actual dirty schema editor
            await q.Fill(Page.State(schema,target)+".input","⚙");
            await FormMode(p,owner,"rename","Vitals");await p.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"0\"]')","health");
            await p.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"1\"]')","vitality");
            try{await Rebut(p,q,owner,"object:new",schema,target,store);}catch(TimeoutException error){throw new InvalidOperationException("Rename: "+(await p.Eval(Page.State(owner,"object:new")+".state.textContent")).S()+"; peer "+(await q.Eval(Page.State(schema,target)+".state.textContent")).S(),error);}
            await q.Button(schema,target,"초안 취소");await p.Button(owner,"object:new");await FormReady(p,owner);
            // Confirmed rename and asynchronous catalog projection have
            // separate arrival boundaries. Missing projection must continue
            // waiting, not throw or count as the target/icon assertion.
            await p.Wait(CatalogIcon("vitality")+"?.target==="+J(target)+"&&"+CatalogIcon("vitality")+"?.icon==='🌿'&&!"+CatalogIcon("health"));
            await q.Wait(PropertyIcon(other,"vitality")+"==='🌿'");
            await Life(p,"remove","bonus");await p.Wait("!"+CatalogIcon("bonus"));
            await p.Wait(Page.State(schema,newIcon)+".input.disabled");
            removed=Frames(store).Count;
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Schema icon Save accessed original/compiler");
            }
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        var deleted=await Build(store,removed,digest,"portable",execute:true);
        try
        {
            string text=File.ReadAllText(Path.Combine(deleted["output"].S(),"vitals.celem"));
            That(text.Contains("editorFieldIcon_vitality")&&!text.Contains("editorFieldIcon_health")&&!text.Contains("editorFieldIcon_bonus"),"Materialized native metadata did not follow field lifecycle");
            That(Element(deleted,other)["typedData"]!["vitality"]!["scalar"].I()==778,"Independent value lost");
        }
        finally{DeleteBuild(deleted,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"reader");
            foreach(var page in new[]{p,q}){await page.Open(schema);await page.Open(owner);await page.Open(other);}
            await p.Confirm(schema,target,"🌿");await q.Wait(PropertyIcon(other,"vitality")+"==='🌿'");
            await Life(p,"restore","bonus");await q.Confirm(schema,newIcon,"◆");await q.Wait(PropertyIcon(owner,"bonus")+"==='◆'");
            await Life(p,"rename","vitality","health");await q.Wait(PropertyIcon(other,"health")+"==='🌿'");await q.Wait(CatalogIcon("health")+"?.target==="+J(target));
            revision=Frames(store).Count;
        }
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            string text=File.ReadAllText(Path.Combine(built["output"].S(),"vitals.celem"));
            That(text.Contains("editorFieldIcon_health")&&text.Contains("editorFieldIcon_bonus")&&!text.Contains("editorFieldIcon_vitality"),"Native field icon Undo not restored");
            That(Element(built,owner)["typedData"]!["bonus"]!["scalar"].I()==44,"Field Undo values lost");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native schema-owned property icons shared by actual consumers; reader, target-only overlap, exact field rename and removal/Undo, ordinary Save isolation, restart and Build/Run");
    }
}
