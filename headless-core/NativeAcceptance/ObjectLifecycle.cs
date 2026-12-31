using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static string Pending(string id,string field)=>"!"+Page.State(id,field)+".pending";
    static async Task Rebut(Page author,Page peer,string anchor,string form,string peerId,string peerField,string store,string authorText="저장")
    {
        var before=Snapshot(store);var submissions=(await author.Eval("window.recorded?.filter(r=>r.path==='/api/submit').length??0")).I();await author.Button(anchor,form,authorText);
        await peer.Wait(Page.State(peerId,peerField)+".incoming?.needsDecision===true");await peer.Button(peerId,peerField,"반박");
        await author.Wait(Pending(anchor,form));await peer.Wait("!"+Page.State(peerId,peerField)+".incoming");Same(store,before);
        That((await author.Eval("window.recorded?.filter(r=>r.path==='/api/submit').length??0")).I()==submissions,"Actual values submitted before consent");
    }
    static async Task Consent(Page author,Page peer,string anchor,string form,string peerId,string peerField,string authorText="저장")
    {
        await author.Button(anchor,form,authorText);await peer.Wait(Page.State(peerId,peerField)+".incoming?.needsDecision===true");await peer.Button(peerId,peerField,"승인");
    }
    public async Task ObjectScopes()
    {
        string root=Path.Combine(tools.Root,"sole-object-source"),source=Path.Combine(root,"nested","project"),store=root+"-store";
        await LegacyFixture(source);
        Append(source,"settings-schema.celem","field Enabled single general bool;");
        Append(source,"project.cproj","element Reserved schema \"overlay-object-Collision.celem\";");
        Write(source,"overlay-object-Collision.celem","schema Sample.Warehouse::Reserved { field Dummy single general int; }");
        string project=Path.Combine(source,"project.cproj"),schema=W("SettingsSchema");
        string[] scope=[Pair,"group","--object-create="+schema];
        var original=Snapshot(root);
        var refusal=await tools.Command(tools.Dotnet,[tools.Dll,"--inspect-overlay-reconstruction",root,project,store,Pair,"group","--schema-fields","--object-create="+schema],timeout:30,useTemp:true);
        That(refusal.Code!=0&&refusal.Err.Contains("separate approval scopes",StringComparison.Ordinal)&&!Directory.Exists(store),"Mixed scope refusal");
        var(digest,_)=await tools.Inspect(root,store,scope,project);
        async Task Draft(Page p,string name,string count,string label,string enabled)
        {
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-part=\"name\"]')",name);
            await Initial(p,Settings,"Count",count);await Initial(p,Settings,"Label",label);await Initial(p,Settings,"Enabled",enabled);
        }
        await using(var server=await tools.Server(root,store,digest,scope:scope,project:project,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r})await page.Open(Settings);
            await Monitor(p);await Monitor(q);
            await Draft(p,"Created","3","한글","true");await Draft(q,"Second","8","other","false");
            await p.Button(Settings,"object:new");await q.Button(Settings,"object:new");
            await r.Wait(Listed(W("Created"))+"&&"+Listed(W("Second")));await FormReady(p,Settings);await FormReady(q,Settings);
            That(await Api(limited,"/api/read",new{id=W("Created")})==403,"Limited object access");
            await Draft(p,"Third","10","left","true");await Draft(q,"Third","20","right","false");
            await Rebut(p,q,Settings,"object:new",Settings,"object:new",store);
            await Consent(p,q,Settings,"object:new",Settings,"object:new");await r.Wait(Listed(W("Third")));
            await q.Button(Settings,"object:new");await q.Wait(Page.State(Settings,"object:new")+".state.textContent.includes('stale_revision')");
            await q.Button(Settings,"object:new","초안 취소");await FormReady(p,Settings);
            var submitted=(await p.Eval("recorded.find(x=>x.path==='/api/submit').body"))!;
            var before=Snapshot(store);
            That(await Api(p,"/api/submit",submitted)==200,"Exact replay refused");
            var altered=submitted.DeepClone();altered["value"]!["Count"]=999;
            That(await Api(p,"/api/submit",altered)==409,"Changed duplicate accepted");
            Same(store,before);
            await Draft(p,"Invalid","2","bad","false");
            await p.Eval("(()=>{const original=window.fetch;window.fetch=async(path,options)=>{if(path==='/api/submit'){const body=JSON.parse(options.body);body.value.Count='not an integer';options={...options,body:JSON.stringify(body)};window.fetch=original}return original(path,options)}})()");
            await p.Button(Settings,"object:new");await p.Wait(Page.State(Settings,"object:new")+".state.textContent.includes('Invalid field value')");
            Same(store,before);That(!(await p.Eval(Listed(W("Invalid"))))!.GetValue<bool>(),"Partial object exposed");await p.Button(Settings,"object:new","초안 취소");
            foreach(string name in new[]{"Settings","Collision"})
            {
                await Draft(p,name,"99","dup","false");await p.Button(Settings,"object:new");
                await p.Wait(Page.State(Settings,"object:new")+".state.textContent.includes('403')");await p.Button(Settings,"object:new","초안 취소");
            }
            foreach(var page in new[]{p,q,r})await page.Open(W("Created"));
            await p.Save(W("Created"),"Count","9",9);await r.Confirm(W("Created"),"Count",9);
            await TargetOnly(p);Same(root,original);
        }
        Directory.Move(root,root+"-offline");
        await using(var server=await tools.Server(root,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(W("Created"));await p.Confirm(W("Created"),"Count",9);
            await p.Save(W("Created"),"Count","11",11);
        }
        var frames=Frames(store);That(frames.Count==5&&frames.Take(3).All(x=>x.Commit["Changes"]!.AsArray().Count==4),"Object creation atomic receipts");
        var receipt=await Build(store,5,digest,"portable",authored:false);
        try
        {
            That(Element(receipt,W("Created"))["typedData"]!["Count"]!["scalar"].I()==11&&Element(receipt,W("Created"))["typedData"]!["Label"]!["scalar"].S()=="한글","Object build values");Same(root+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("sole-schema object creation: nested registration, duplicate/path/type refusal, idempotent retry, disjoint and overlapping creation, typed edits and offline Build");
    }
    public async Task ClosedLifecycle()
    {
        string source=Path.Combine(tools.Root,"closed-lifecycle"),store=source+"-store";
        await LegacyFixture(source,closed:true);
        var original=Snapshot(source);string[] scope=["--schema-object-create="+Settings];var(digest,_)=await tools.Inspect(source,store,scope);
        string first=W("Firstobject"),second=W("Secondobject"),third=W("Thirdobject"),schema="Newschema";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(Settings);
            await Monitor(p);await Monitor(q);
            await FormMode(p,Settings,"pair",schema,"Firstobject");await Define(p,Settings,0,"Count","int","1");await Define(p,Settings,1,"Label","string","one");await Define(p,Settings,2,"Transient","int","3");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);
            JsonNode originalCreate=(await p.Eval("recorded.find(x=>x.path==='/api/submit').body"))!;
            await FormMode(p,Settings,"reuse",schema,"Secondobject");await Initial(p,Settings,"Count","2");await Initial(p,Settings,"Label","two");await Initial(p,Settings,"Transient","4");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);
            foreach(var page in new[]{p,q,r}){await page.Open(first);await page.Open(second);}
            await p.Save(first,"Count","11",11);await r.Confirm(first,"Count",11);
            await q.Save(second,"Count","22",22);await r.Confirm(second,"Count",22);
            await q.Close(Settings);
            await q.Input(second,"Count","99");await q.Input(second,"Label","independent");
            await FormMode(p,Settings,"remove",schema);await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Count");
            await Rebut(p,q,Settings,"object:new",second,"Count",store);await Consent(p,q,Settings,"object:new",second,"Count");
            await r.Wait("!"+Page.State(first,"Count")+"&&!"+Page.State(second,"Count"));
            await q.Wait(Page.State(second,"Count")+".removed===true");
            That((await q.Eval(Page.State(second,"Count")+".input.value")).S()=="99"&&(await q.Eval(Page.State(second,"Label")+".input.value")).S()=="independent","Field deletion discarded drafts");
            await FormReady(p,Settings);
            await ProposeRefusal(q,second,"Count",2,403);
            await ProposeRefusal(p,Settings,"reuse:create:Newschema:Thirdobject",2,409,"pending_field_undo");
            await q.Button(second,"Label");await r.Confirm(second,"Label","independent");
            Same(source,original);
            // Restore field as a single confirmed operation, preserving the
            // independent field edit and last confirmed values (not parked draft).
            await FormMode(p,Settings,"restore",schema);await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Count");
            await Consent(p,q,Settings,"object:new",second,"Count");
            await r.Confirm(first,"Count",11);await r.Confirm(second,"Count",22);await FormReady(p,Settings);
            That((await q.Eval(Page.State(second,"Count")+".input.value")).S()=="99","Parked field draft lost after Undo");
            await q.Button(second,"Count");await q.Wait(Page.State(second,"Count")+".state.textContent.includes('stale_revision')");await q.Button(second,"Count","초안 취소");
            // A new consumer and field addition after complete restoration.
            await FormMode(p,Settings,"reuse",schema,"Thirdobject");await Initial(p,Settings,"Count","3");await Initial(p,Settings,"Label","three");await Initial(p,Settings,"Transient","4");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);await p.Open(third);
            await FormMode(p,Settings,"field",schema);await Define(p,Settings,0,"Bonus","bool","true");await p.Button(Settings,"object:new");
            await p.Confirm(first,"Bonus",true);await p.Confirm(second,"Bonus",true);await p.Confirm(third,"Bonus",true);await FormReady(p,Settings);
            await q.Input(first,"Count","77");await FormMode(p,Settings,"delete-object",schema,"Firstobject");
            await Rebut(p,q,Settings,"object:new",first,"Count",store);await Consent(p,q,Settings,"object:new",first,"Count");
            await r.Wait("!"+Listed(first));await q.Wait(Page.State(first,"Count")+".removed===true");await FormReady(p,Settings);
            That((await q.Eval(Page.State(first,"Count")+".input.value")).S()=="77","Object deletion discarded parked input");
            var retry=await ApiResult(p,"/api/submit",originalCreate);
            That(retry[0].I()==200&&retry[1]?["createdId"] is null,"Old creation receipt re-advertised deleted object");
            await ProposeRefusal(p,Settings,"schema:field:Newschema:Extra",4,409,"pending_object_undo");
            await ProposeRefusal(p,Settings,"object:presence:SettingsSchema:Settings",0,403);
            await TargetOnly(p);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var deleted=await Build(store,revision,digest,"portable",authored:false);
        try
        {
            var elements=Parse(File.ReadAllText(deleted["report"]!["publicCatalog"].S()))["elements"]!.AsArray();
            That(!elements.Any(x=>x?["id"].S()==first)&&Element(deleted,second)["typedData"]!["Count"]!["scalar"].I()==22,"Object deletion reconstruction");
        }
        finally{DeleteBuild(deleted,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await p.Open(Settings);
            await FormMode(p,Settings,"restore-object",schema,"Firstobject");await p.Button(Settings,"object:new");await FormReady(p,Settings);
            await p.Open(first);await q.Open(first);await p.Confirm(first,"Count",11);await p.Confirm(first,"Bonus",true);
            await p.Save(first,"Count","33",33);await q.Confirm(first,"Count",33);
            await q.Input(first,"Count","88");
            await FormMode(p,Settings,"delete-object",schema,"Firstobject");await Consent(p,q,Settings,"object:new",first,"Count");await FormReady(p,Settings);
            await FormMode(p,Settings,"restore-object",schema,"Firstobject");await Consent(p,q,Settings,"object:new",first,"Count");
            await q.Confirm(first,"Count",33);await FormReady(p,Settings);
            That((await q.Eval(Page.State(first,"Count")+".input.value")).S()=="88","Repeated object Undo lost parked draft");
            await q.Button(first,"Count");await q.Wait(Page.State(first,"Count")+".state.textContent.includes('stale_revision')");
        }
        var restored=await Build(store,Frames(store).Count,digest,"portable",authored:false);
        try{That(Element(restored,first)["typedData"]!["Count"]!["scalar"].I()==33&&Element(restored,second)["typedData"]!["Label"]!["scalar"].S()=="independent","Restored values incorrect");Same(source+"-offline",original);}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        // Build the actually removed field, then restart and restore it.
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(Settings);
            await FormMode(p,Settings,"remove",schema);await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Transient");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);
        }
        int removedRevision=Frames(store).Count;
        var fieldRemoved=await Build(store,removedRevision,digest,"portable",authored:false);
        try
        {
            That(Element(fieldRemoved,first)["typedData"]!["Transient"] is null&&Element(fieldRemoved,second)["typedData"]!["Transient"] is null,"Removed field survived explicit Build");
        }
        finally{DeleteBuild(fieldRemoved,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(Settings);
            await FormMode(p,Settings,"restore",schema);await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Transient");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);
            await p.Open(first);await p.Confirm(first,"Transient",3);
        }
        var fieldRestored=await Build(store,removedRevision+1,digest,"portable",authored:false);
        try{That(Element(fieldRestored,first)["typedData"]!["Transient"]!["scalar"].I()==3&&Element(fieldRestored,second)["typedData"]!["Transient"]!["scalar"].I()==4,"Restored field archive values");}
        finally{DeleteBuild(fieldRestored,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(Settings);await p.Open(second);
            await FormMode(p,Settings,"rename",schema);
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Label");
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"1\"]')","Title");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);await p.Confirm(second,"Title","independent");
            await p.Save(second,"Title","latest","latest");
            await FormMode(p,Settings,"rename",schema);
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Title");
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"1\"]')","Label");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);await p.Confirm(second,"Label","latest");
        }
        var renamedBack=await Build(store,Frames(store).Count,digest,"portable",authored:false);
        try{That(Element(renamedBack,second)["typedData"]!["Label"]!["scalar"].S()=="latest"&&Element(renamedBack,second)["typedData"]!["Title"] is null,"Created schema field rename inverse lost latest value");}
        finally{DeleteBuild(renamedBack,tools.BuildTemp);}
        var lifecycle=Frames(store).Where(frame=>frame.Commit["Changes"]![0]!["Target"]!["FieldId"].S()=="object:presence:Newschema:Firstobject").ToArray();
        That(lifecycle.Length==4&&lifecycle.Select(x=>x.Commit["Changes"]![0]!["BaseVersion"].I()).SequenceEqual([0,1,2,3]),"Repeated object lifecycle versions");
        pass("closed project pair/reuse and shared field evolution, field deletion/Undo, consumer-only conflict and parked stale drafts, repeated object deletion/Undo, old receipt refusal and offline Build");
    }
}
