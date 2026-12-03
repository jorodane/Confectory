using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string Warehouse="Sample.Warehouse::",Settings=Warehouse+"Settings",Pair=Warehouse+"PairBody";
    static string W(string name)=>Warehouse+name;
    static void Write(string root,string file,string text)=>HostTools.WriteFixtureText(Path.Combine(root,file),text);
    static void Append(string root,string file,string text)
    {
        string old=File.ReadAllText(Path.Combine(root,file));int end=old.LastIndexOf('}');
        Write(root,file,old[..end]+"\n"+text+"\n"+old[end..]);
    }
    async Task LegacyFixture(string source,bool closed=false)
    {
        await tools.Emit(source,"--emit-overlay-reconstruction-fixture");
        string manifest=File.ReadAllText(Path.Combine(source,"project.cproj"));
        Write(source,"project.cproj",manifest.Replace("target/pack.cpack","compiler/pack.cpack"));
        Directory.Move(Path.Combine(source,"target"),Path.Combine(source,"compiler"));
        Write(source,"math/double.csbody","return checked(n * 3);");
        Write(source,"settings-schema.celem",File.ReadAllText(Path.Combine(source,"settings-schema.celem")).Replace("int;","int; field Label single general string;"));
        Write(source,"settings.celem",File.ReadAllText(Path.Combine(source,"settings.celem")).Replace("7;", "9; data Label = \"initial\";"));
        if(closed)
        {
            Write(source,"project.cproj","""
                project Sample.Warehouse version "1" {
                  standalone true; entry Sample.Warehouse::Main;
                  registry Confectory.Build.DotNet "compiler/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
                  target portable Confectory.Build.DotNet::Portable;
                  element SettingsSchema schema "settings-schema.celem"; element Settings object "settings.celem";
                  always Sample.Warehouse::Settings;
                  element Main function "main.celem"; element MainBody implementation "main-body.celem";
                }
                """);
            Write(source,"main-body.celem","implementation Sample.Warehouse::MainBody for Sample.Warehouse::Main () -> int { body common \"main.csbody\"; }");
            Write(source,"main.csbody","return 0;");
        }
        else
        {
            string main=File.ReadAllText(Path.Combine(source,"main.csbody"));
            Write(source,"main.csbody",main.Replace("int count = -1;", "int count = -1; string label = \"\";")
                .Replace("count = element.GetProperty(\"typedData\").GetProperty(\"Count\").GetProperty(\"scalar\").GetInt32();",
                    "{ count = element.GetProperty(\"typedData\").GetProperty(\"Count\").GetProperty(\"scalar\").GetInt32(); label = element.GetProperty(\"typedData\").GetProperty(\"Label\").GetProperty(\"scalar\").GetString()!; }")
                .Replace("calls.Pair.Invoke());","calls.Pair.Invoke() + \"; label=\" + label);"));
        }
    }
    static JsonNode Element(JsonNode receipt,string id)=>Parse(File.ReadAllText(receipt["report"]!["publicCatalog"].S()))["elements"]!.AsArray().Single(x=>x?["id"].S()==id)!;
    static async Task<JsonNode> ApiResult(Page page,string path,object body)=>(await page.Eval("(async()=>{const response=await fetch("+J(path)+",{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify("+J(body)+")});return [response.status,await response.json().catch(()=>null)]})()"))!;
    static async Task ProposeRefusal(Page page,string id,string field,int version,int status,string? code=null)
    {
        var result=await ApiResult(page,"/api/propose",new{id,field,version});
        That(result[0].I()==status&&(code is null||result[1]?["code"].S()==code),$"Proposal refusal for {field}: {result}");
    }
    static async Task SchemaDraft(Page page,string owner,string slot,string name,string type,string value)
    {
        string form=Page.Field(owner,slot);
        await page.Fill(form+"?.querySelector('[data-part=\"name\"]')",name);
        await page.Fill(form+"?.querySelector('[data-part=\"type\"]')",type);
        await page.Fill(form+"?.querySelector('[data-part=\"value\"]')",value);
    }
    static async Task FormMode(Page page,string anchor,string mode,string schema,string? name=null)
    {
        string form=Page.Field(anchor,"object:new");
        await page.Fill(form+"?.querySelector('[data-part=\"mode\"]')",mode);
        await page.Fill(form+"?.querySelector('[data-part=\"schema-name\"]')",schema);
        if(name is not null)await page.Fill(form+"?.querySelector('[data-part=\"name\"]')",name);
    }
    static async Task Define(Page page,string anchor,int index,string name,string kind,string value)
    {
        string form=Page.Field(anchor,"object:new");
        await page.Fill(form+$"?.querySelector('[data-field-name=\"{index}\"]')",name);
        await page.Fill(form+$"?.querySelector('[data-field-type=\"{index}\"]')",kind);
        await page.Fill(form+$"?.querySelector('[data-field-value=\"{index}\"]')",value);
    }
    static async Task Initial(Page page,string anchor,string name,string value)=>await page.Fill(Page.Field(anchor,"object:new")+".querySelector("+J("[data-initial-field=\""+name+"\"]")+")",value);
    static async Task FormReady(Page page,string anchor)=>await page.Wait("!"+Page.State(anchor,"object:new")+".pending&&!"+Page.State(anchor,"object:new")+".dirty");
    static string Listed(string id)=>"[...document.querySelector('#objects').options].some(o=>o.value==="+J(id)+")";

    async Task LegacyPackReceipt(JsonNode receipt,string expected)
    {
        var report=receipt["report"]!;
        That(report["includedPacks"]!.AsArray().Select(x=>x.S()).ToHashSet().SetEquals(["Sample.Math","Sample.Warehouse"])&&report["statistics"]!["targetInvocations"]!["compile-pack"].I()==2,"Legacy pack build composition/count");
        var command=report["run"]!.AsArray().Select(x=>x.S()).ToArray();
        var result=await tools.Command(command[0],command.Skip(1),timeout:30,useTemp:true);
        That(result.Code==0&&result.Out.Trim().Replace("\r","")==expected,"Packaged launcher output");
    }
    public async Task ApprovedBase()
    {
        string source=Path.Combine(tools.Root,"approved-base"),store=source+"-store";
        await LegacyFixture(source);string[] scope=[Pair,"group"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string main=File.ReadAllText(Path.Combine(source,"main.csbody"));
        Write(source,"main.csbody",main+"\n// drift");
        var refused=await tools.Command(tools.Dotnet,[tools.Dll,"--project-overlay-approved-test",source,Path.Combine(source,"project.cproj"),store,digest,"8765",..scope],timeout:30,useTemp:true);
        That(refused.Code!=0&&refused.Err.Contains("approval digest differs",StringComparison.Ordinal)&&!Directory.Exists(store),"Approval drift refusal");
        Write(source,"main.csbody",main);Same(source,original);
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true)){}
        var initial=await Build(store,0,digest,"portable",authored:false,execute:false);
        try
        {
            That(initial["stdout"] is null&&initial["report"]!["artifactLayout"].S()=="pack-assemblies-v2","Build-only unexpectedly executed");
            await LegacyPackReceipt(initial,"compound child\ncount=27; pair=11; label=initial");
        }
        finally{DeleteBuild(initial,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r}){await page.Open(Settings);await page.Open(Pair);}
            await p.Save(Settings,"Count","19",19);await r.Confirm(Settings,"Count",19);
            await p.Save(Settings,"Label","changed","changed");await r.Confirm(Settings,"Label","changed");
            await p.Input(Pair,"group","false");await p.Button(Pair,"group","복합 셀 삭제 저장");await r.Confirm(Pair,"group",false);
            await p.Input(Settings,"Count","99");Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        var removed=await Build(store,3,digest,"portable",authored:false);
        try{That(removed["stdout"].S().Trim()=="count=57; pair=11; label=changed","Removed compound output");await LegacyPackReceipt(removed,"count=57; pair=11; label=changed");}
        finally{DeleteBuild(removed,tools.BuildTemp);}
        var state=Snapshot(store);
        var stale=await tools.Command(tools.Dotnet,[tools.Dll,"--build-overlay-approved-test",store,"1",digest],useTemp:true);
        var wrong=await tools.Command(tools.Dotnet,[tools.Dll,"--run-overlay-approved-test",store,"3","wrong"],useTemp:true);
        That(stale.Code!=0&&stale.Err.Contains("Exact current confirmed overlay revision required",StringComparison.Ordinal)&&wrong.Code!=0&&wrong.Err.Contains("Exact host input approval required",StringComparison.Ordinal),"Wrong/stale Build approval");
        Same(store,state);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(Settings);await p.Open(Pair);await p.Confirm(Settings,"Count",19);
            await p.Input(Pair,"group","true");await p.Button(Pair,"group","그룹 Undo 저장");await p.Confirm(Pair,"group",true);
        }
        var restored=await Build(store,4,digest,"portable",authored:false);
        try{That(restored["stdout"].S().Contains("compound child",StringComparison.Ordinal)&&restored["stdout"].S().Contains("count=57",StringComparison.Ordinal),"Restored group output");await LegacyPackReceipt(restored,"compound child\ncount=57; pair=11; label=changed");Same(source+"-offline",original);}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("approved non-integrated reconstruction, changed-input refusal, unexecuted Build, real packaged Run, scalar/group commits and source-offline Undo");
    }
    public async Task SchemaScopes()
    {
        foreach(bool dynamic in new[]{false,true})
        {
            string source=Path.Combine(tools.Root,dynamic?"dynamic-scope":"fixed-scope"),store=source+"-store";
            await LegacyFixture(source);
            if(!dynamic)
            {
                Append(source,"project.cproj","element AuxSchema schema \"aux-schema.celem\"; element Aux object \"aux-object.celem\"; always Sample.Warehouse::Aux; element FlagSchema schema \"flag-schema.celem\"; element Flag object \"flag.celem\"; always Sample.Warehouse::Flag;");
                Write(source,"aux-schema.celem","schema Sample.Warehouse::AuxSchema { field Existing single general string; }");
                Write(source,"aux-object.celem","object Sample.Warehouse::Aux { use schema Sample.Warehouse::AuxSchema; data Existing = \"old\"; }");
                Write(source,"flag-schema.celem","schema Sample.Warehouse::FlagSchema { field Existing single general bool; }");
                Write(source,"flag.celem","object Sample.Warehouse::Flag { use schema Sample.Warehouse::FlagSchema; data Existing = true; }");
                foreach(var (name,kind,body) in new (string,string,string)[]{
                    ("SharedSchema","schema","field Existing single general int;"),
                    ("SharedA","object","use schema Sample.Warehouse::SharedSchema; data Existing = 1;"),
                    ("SharedB","object","use schema Sample.Warehouse::SharedSchema; data Existing = 2;"),
                    ("ParentSchema","schema","field Existing single general int;"),
                    ("ParentObject","object","use schema Sample.Warehouse::ParentSchema; data Existing = 3;"),
                    ("ForeignSetting","object","use schema Sample.Math::ForeignSchema; data Existing = 4;")})
                {
                    Write(source,"element-"+name+".celem",$"{kind} {W(name)} {{ {body} }}");
                    Append(source,"project.cproj",$"element {name} {kind} \"element-{name}.celem\";"+(kind=="object"?$" always {W(name)};":""));
                }
                Write(source,"ChildObject.celem","object Sample.Warehouse::ChildObject extends Sample.Warehouse::ParentObject { }");
                Append(source,"project.cproj","element ChildObject object \"ChildObject.celem\";");
                Append(source,"math/pack.cpack","element ForeignSchema schema \"foreign-schema.celem\";");
                Write(source,"math/foreign-schema.celem","schema Sample.Math::ForeignSchema { field Existing single general int; }");
            }
            string[] scope=dynamic?[Pair,"group","--schema-fields","--dynamic-fields"]:[Pair,"group","--schema-fields"];
            var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
            const string slot="schema:add:Sample.Warehouse::SettingsSchema";
            await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
            {
                await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
                foreach(var page in new[]{p,q,r})await page.Open(Settings);
                await Monitor(p);await Monitor(q);
                var before=Snapshot(store);
                if(!dynamic)
                {
                    foreach(var id in new[]{"SharedA","SharedB","ParentObject","ChildObject","ForeignSetting"}.Select(W))
                    {
                        await p.Open(id);
                        That((await p.Eval("!windows.get("+J(id)+").card.querySelector('.field[data-field^=\"schema:add:\"]')"))!.GetValue<bool>(),"Unsupported schema edit exposed: "+id);
                    }
                    await SchemaDraft(p,Settings,slot,"Count","int","99");await p.Button(Settings,slot);
                    await p.Wait(Page.State(Settings,slot)+".state.textContent.includes('Invalid field value')");
                    Same(store,before);await p.Button(Settings,slot,"초안 취소");
                }
                await SchemaDraft(p,Settings,slot,"Bonus","int","42");await SchemaDraft(q,Settings,slot,dynamic?"Bonus":"Other","int","99");
                await p.Button(Settings,slot);await q.Wait(Page.State(Settings,slot)+".incoming?.needsDecision===true");await q.Button(Settings,slot,"반박");
                await p.Wait("!"+Page.State(Settings,slot)+".pending");Same(store,before);
                await q.Wait("!"+Page.State(Settings,slot)+".incoming");
                await Consent(p,q,Settings,slot,Settings,slot);
                if(dynamic)
                {
                    await r.Confirm(Settings,"Bonus",42);await p.Confirm(Settings,"Bonus",42);
                    await q.Button(Settings,slot,"초안 취소");
                    await SchemaDraft(p,Settings,slot,"Memo","string","한글");await SchemaDraft(q,Settings,slot,"Enabled","bool","false");
                    await p.Button(Settings,slot);await q.Button(Settings,slot);
                    await r.Confirm(Settings,"Memo","한글");await r.Confirm(Settings,"Enabled",false);
                    await p.Save(Settings,"Bonus","43",43);await r.Confirm(Settings,"Bonus",43);
                    await ProposeRefusal(q,Settings,"Bonus",1,409,"stale_revision");
                    await q.Save(Settings,"Enabled","true",true);await r.Confirm(Settings,"Enabled",true);
                }
                else
                {
                    await r.Confirm(Settings,slot,new{name="Bonus",type="int",value=42});
                    await ProposeRefusal(p,Settings,slot,1,409,"stale_revision");await ProposeRefusal(p,Settings,slot,2,409,"schema_slot_used");
                    foreach(var page in new[]{p,q,r}){await page.Open(W("Aux"));await page.Open(W("Flag"));}
                    await SchemaDraft(p,W("Aux"),"schema:add:"+W("AuxSchema"),"Memo","string","한글");await p.Button(W("Aux"),"schema:add:"+W("AuxSchema"));
                    await SchemaDraft(q,W("Flag"),"schema:add:"+W("FlagSchema"),"Enabled","bool","false");await q.Button(W("Flag"),"schema:add:"+W("FlagSchema"));
                    await r.Confirm(W("Aux"),"schema:add:"+W("AuxSchema"),new{name="Memo",type="string",value="한글"});
                    await r.Confirm(W("Flag"),"schema:add:"+W("FlagSchema"),new{name="Enabled",type="bool",value=false});
                    await p.Save(Settings,"Count","17",17);await r.Confirm(Settings,"Count",17);
                }
                await TargetOnly(p);Same(source,original);
            }
            int revision=Frames(store).Count;That(revision==(dynamic?5:4),"Schema scope frame count");
            Directory.Move(source,source+"-offline");
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var r=await Login(server,"reader");await r.Open(Settings);
                if(dynamic){await r.Confirm(Settings,"Bonus",43);await r.Confirm(Settings,"Memo","한글");await r.Confirm(Settings,"Enabled",true);}
                else await r.Confirm(Settings,slot,new{name="Bonus",type="int",value=42});
            }
            var receipt=await Build(store,revision,digest,"portable",authored:false);
            try{That(Element(receipt,Settings)["typedData"]!["Bonus"]!["scalar"].I()==(dynamic?43:42),"Schema Build value");Same(source+"-offline",original);}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
            pass(dynamic?"dynamic field addition: same-name conflict, disjoint additions, typed scalar edit, stale version and replay/build":"fixed schema slots: duplicate refusal, conflict and consent, typed int/string/bool additions, one-shot stale protection and replay/build");
        }
    }
}
