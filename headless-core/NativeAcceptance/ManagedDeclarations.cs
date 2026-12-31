using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ManagedDeclarations()
    {
        string source=Path.Combine(tools.Root,"managed-declarations"),store=source+"-store",anchor=Id("Anchorone");
        const string ns="Integrated.Lib",schema=ns+"::Managedschema",obj=ns+"::Managedobject",second=ns+"::Managedsecond",
            info=ns+"::Managedinfo",kind=ns+"::Managedkind",module=ns+"::Managedrules",slot=ns+"::Ruleslot",a=ns+"::Rulebodya",b=ns+"::Rulebodyb";
        await tools.Emit(source);
        Append(source,"lib/pack.cpack","element Ruleslot function \"rule-slot.celem\"; element Rulebodya implementation \"rule-a.celem\"; element Rulebodyb implementation \"rule-b.celem\";");
        Write(source,"lib/rule-slot.celem",$"function {slot} (int input) -> int {{ }}");
        Write(source,"lib/rule-a.celem",$"implementation {a} for {slot} (int input) -> int {{ body common \"rule-a.csbody\"; }}");
        Write(source,"lib/rule-b.celem",$"implementation {b} for {slot} (int input) -> int {{ body common \"rule-b.csbody\"; }}");
        Write(source,"lib/rule-a.csbody","return input + 2;");Write(source,"lib/rule-b.csbody","return input + 3;");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        string initial=J(new[]{new{name="Count",type="int"}}),grown=J(new[]{new{name="Count",type="int"},new{name="Label",type="string"}}),
            members=J(new[]{new{id="ready",name="Ready"}}),expanded=J(new[]{new{id="ready",name="Ready"},new{id="done",name="Done"}}),
            slots=J(new[]{new{function=slot,provider=a}});
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        async Task DraftContract(Page p,string type,string name,string definition)
        {
            string f=Page.Field(anchor,"contract:new");
            await p.Fill(f+".querySelector('[data-part=contract-kind]')",type);
            await p.Fill(f+".querySelector('[data-part=contract-name]')",name);
            await p.Fill(f+".querySelector('[data-part=contract-definition]')",definition);
            await p.Fill(f+".querySelector('[data-part=contract-pack]')",ns);
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(anchor);
            await Monitor(p);await Monitor(q);
            await ProposeRefusal(r,anchor,"pair:create:Integrated.Lib/Managedschema:Integrated.Lib/Managedobject",0,403);
            await FormMode(p,anchor,"pair","Managedschema","Managedobject");await Define(p,anchor,0,"Count","int","5");
            await p.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-part=object-pack]')",ns);
            // Same local name in root is unrelated. Both drafts coexist.
            await FormMode(q,anchor,"pair","Managedschema","Managedobject");await Define(q,anchor,0,"Count","int","19");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await q.Button(anchor,"object:new");await FormReady(q,anchor);
            await p.Open(obj);await q.Open(obj);await r.Open(obj);await r.Confirm(obj,"Count",5);
            await r.Open(Id("Managedobject"));await r.Confirm(Id("Managedobject"),"Count",19);
            That((await p.Eval("catalogEntries.get("+J(obj)+").owner==="+J(ns)+"&&catalogEntries.get("+J(schema)+").ownership==='managed-pack'"))!.GetValue<bool>(),"Managed schema/object provenance");
            await p.Save(obj,"Count","9",9);await q.Confirm(obj,"Count",9);
            await p.Wait("windows.get("+J(anchor)+").schemas.has('Integrated.Lib/Managedschema')");
            await ProposeRefusal(r,anchor,"reuse:create:Integrated.Lib/Managedschema:Integrated.Lib/Managedsecond",0,403);
            await FormMode(q,anchor,"reuse","Integrated.Lib/Managedschema","Managedsecond");await Initial(q,anchor,"Count","7");await q.Button(anchor,"object:new");await FormReady(q,anchor);
            await r.Open(second);await r.Confirm(second,"Count",7);
            // The object's acknowledgement in another browser does not
            // prove this author's schema editor has received consumer
            // revision 1. Wait for the actual authoritative projection
            // before forming the dependent schema-growth proposal.
            string schemaState="windows.get("+J(anchor)+").schemas.get('Integrated.Lib/Managedschema')";
            await p.Wait(schemaState+"?.consumers===2&&"+schemaState+".version===1");
            await FormMode(p,anchor,"field","Integrated.Lib/Managedschema");await Define(p,anchor,0,"Flag","bool","true");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await r.Confirm(obj,"Flag",true);await r.Confirm(second,"Flag",true);
            // A writer cannot reuse the pre-growth definition after Flag was added.
            await ProposeRefusal(p,anchor,"reuse:create:Integrated.Lib/Managedschema:Integrated.Lib/Latethird",1,409,"stale_revision");
            string k=Page.Field(anchor,"kind:new");
            await p.Fill(k+".querySelector('[data-part=kind-name]')","Managedkind");await p.Fill(k+".querySelector('[data-part=kind-members]')",members);
            await p.Fill(k+".querySelector('[data-part=kind-pack]')",ns);await p.Button(anchor,"kind:new");
            await p.Wait(Listed(kind));await p.Open(kind);await q.Open(kind);
            await p.Save(kind,"$kind-members",expanded,expanded);await q.Confirm(kind,"$kind-members",expanded);
            await DraftContract(p,"schema","Managedinfo",initial);await p.Button(anchor,"contract:new");await p.Wait(Listed(info));await p.Open(info);await q.Open(info);
            await p.Save(info,"$information-fields",grown,grown);await q.Confirm(info,"$information-fields",grown);
            await FormMode(q,anchor,"reuse","Integrated.Lib/Managedinfo","Infoobject");await Initial(q,anchor,"Count","3");await Initial(q,anchor,"Label","note");await q.Button(anchor,"object:new");await FormReady(q,anchor);
            await r.Open(ns+"::Infoobject");await r.Confirm(ns+"::Infoobject","Label","note");
            await DraftContract(p,"module","Managedrules",slots);await p.Button(anchor,"contract:new");await p.Wait(Listed(module));await p.Open(module);await q.Open(module);
            await p.Save(module,"$module-default:"+slot,b,b);await q.Confirm(module,"$module-default:"+slot,b);
            await p.Save(anchor,"$module-attachment",module,module);await q.Confirm(anchor,"$module-attachment",module);
            // Native creation receipts establish distinct icon identities
            // even when another approved owner uses the same local name.
            const string icon="$editor-icon";
            string pin="$module-pin-icon:editorModulePinIcon_f"+Convert.ToHexString(Encoding.UTF8.GetBytes(slot)).ToLowerInvariant()+"_a0";
            foreach(string id in new[]{schema,obj,info,kind,module,Id("Managedobject")})await p.Open(id);
            foreach(string id in new[]{schema,obj,info,kind,module})await p.Save(id,icon,"◆","◆");
            await p.Save(Id("Managedobject"),icon,"★","★");await r.Confirm(Id("Managedobject"),icon,"★");await q.Confirm(obj,icon,"◆");
            await p.Save(module,pin,"⚙","⚙");await q.Confirm(module,pin,"⚙");
            await ProposeRefusal(r,obj,icon,1,403);
            await ProposeRefusal(p,anchor,"kind:create:Unmanaged.Pack/Nope",0,403);
            await ProposeRefusal(p,anchor,"pair:create:Integrated.Lib/Crossschema:Rootobject",0,403);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Managed declaration Save accessed source/compiler");
            }
        }
        int revision=Frames(store).Count;
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"reader");
            foreach(string id in new[]{obj,second,info,kind,module})await p.Open(id);
            await p.Confirm(obj,"Count",9);await p.Confirm(second,"Flag",true);await p.Confirm(info,"$information-fields",grown);
            await p.Confirm(kind,"$kind-members",expanded);await p.Confirm(module,"$module-default:"+slot,b);
            await p.Confirm(obj,"$editor-icon","◆");await p.Confirm(kind,"$editor-icon","◆");await p.Confirm(module,"$editor-icon","◆");
            await p.Confirm(module,"$module-pin-icon:editorModulePinIcon_f"+Convert.ToHexString(Encoding.UTF8.GetBytes(slot)).ToLowerInvariant()+"_a0","⚙");
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["output"].S(),manifest=File.ReadAllText(Path.Combine(output,"lib","pack.cpack"));
            foreach(string declaration in new[]{"Managedschema schema","Managedobject object","Managedsecond object","Managedinfo schema","Managedkind enum","Managedrules module","Infoobject object"})
                That(manifest.Contains("element "+declaration,StringComparison.Ordinal),"Native managed registration missing "+declaration);
            That(File.ReadAllText(Path.Combine(output,"lib","overlay-object-Managedobject.celem")).Contains("data Count = 9",StringComparison.Ordinal),"Managed value reconstruction");
            That(File.ReadAllText(Path.Combine(output,"lib","overlay-contract-Managedrules.celem")).Contains(b,StringComparison.Ordinal),"Managed provider reconstruction");
            foreach(string path in new[]{"overlay-object-Managedschema.celem","overlay-object-Managedobject.celem","overlay-contract-Managedinfo.celem","overlay-kind-Managedkind.celem","overlay-contract-Managedrules.celem"})
                That(File.ReadAllText(Path.Combine(output,"lib",path)).Contains("editorIcon",StringComparison.Ordinal),"Managed native icon missing "+path);
            That(File.ReadAllText(Path.Combine(output,"lib","overlay-contract-Managedrules.celem")).Contains("editorModulePinIcon_f",StringComparison.Ordinal),"Managed direct pin missing");
            That(File.ReadAllText(Path.Combine(output,"overlay-object-Managedobject.celem")).Contains("editorIcon",StringComparison.Ordinal),"Root declaration icon missing");
            That(receipt["report"]!["bindings"]!.ToJsonString().Contains(b,StringComparison.Ordinal),"Native managed binding absent");
            var build=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
            That(build.Code==0,"Legacy module harness build: "+build.Err);
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            string workspace=Path.Combine(tools.Root,"managed-module-execution");
            var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(output,"project.cproj"),workspace,anchor,module,"portable"],useTemp:true);
            That(compiled.Code==0,"Native managed module Compile: "+compiled.Err+" "+compiled.Out);
            var closure=Parse(compiled.Out)["Closure"]!;
            That(closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==slot&&row["Implementation"].S()==b),"Native managed provider mismatch");
            var run=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(output,"project.cproj"),workspace,closure["Id"].S(),slot,"[5]"],useTemp:true);
            That(run.Code==0&&Parse(run.Out)["Value"].I()==8,"Actual managed module dispatch differs: "+run.Err+" "+run.Out);
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native managed Schema/Object, reader pair and reuse refusal, stale schema refusal, standalone Information, Kind and Module creation and edit, root default and same-name independent ownership, shared field evolution, distinct native new-declaration and direct Module pin icons, source-offline replay and native Build/Run; target-only, source/compiler isolation");
    }
}
