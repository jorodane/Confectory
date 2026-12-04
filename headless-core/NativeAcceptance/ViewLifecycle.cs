using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ViewLifecycle()
    {
        string source=Path.Combine(tools.Root,"view-lifecycle"),store=source+"-store";
        await LegacyFixture(source,true);
        string other=W("Other"),newView=W("Newview"),baseView=W("Existingview");
        const string template="View.Layout::Tabletemplate";
        string dynamicObject=W("Viewobject"),blockedView=W("Blockedview");
        Directory.CreateDirectory(Path.Combine(source,"views"));
        Write(source,"views/pack.cpack","pack View.Layout version \"1\" { element Tabletemplate view \"template.celem\"; }");
        Write(source,"views/template.celem",$"view {template} {{ value editorName = \"Table template\"; value editorWindow = \"element-view-table\"; }}");
        Append(source,"project.cproj",$"""
            registry View.Layout "views/pack.cpack"; dependency View.Layout version "1";
            element Other object "other.celem"; element OtherSchema schema "other-schema.celem"; element LeafSchema schema "leaf-schema.celem";
            element Existingview view "existing-view.celem"; element Blockedview view "blocked-view.celem";
            always {other}; always {blockedView};
            """);
        Write(source,"leaf-schema.celem",$"schema {W("LeafSchema")} {{ field Label single general string; field Wide single general long; }}");
        Write(source,"other-schema.celem",$"schema {W("OtherSchema")} {{ field Data single compound {W("LeafSchema")}; field Many multiple general int; }}");
        Write(source,"other.celem",$"object {other} {{ use schema {W("OtherSchema")}; data Data = {{ Label = \"original\"; Wide = 9007199254740993; }}; data Many = [1, 2]; }}");
        Write(source,"existing-view.celem",$"view {baseView} {{ use object {Settings}; value editorName = \"Existing view\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"blocked-view.celem",$"view {blockedView} {{ use object {Settings}; value editorName = \"Reachable view\"; value editorWindow = \"element-view-card\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string anchor=W("Other"); // first sorted own object
        string CreateSelector(string part)=>Page.Field(anchor,"view:new")+".querySelector('[data-part="+J(part)+"]')";
        async Task Draft(Page page,string id,string target)
        {
            await page.Fill(CreateSelector("view-id"),id);await page.Fill(CreateSelector("view-name"),"New view 한글");
            await page.Fill(CreateSelector("view-target"),target);await page.Fill(CreateSelector("view-template"),template);
            await page.Fill(CreateSelector("view-menu"),"@inherit");
        }
        int removedRevision,restoredRevision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var reader=await Login(server,"reader");
            await p.Click("document.querySelector('#finder-create')");await p.Click("document.querySelector('[data-create-field=\"view:new\"]')");
            await p.Wait("windows.has("+J(anchor)+")");await q.Open(anchor);await reader.Open(anchor);
            That((await reader.Eval(Page.State(anchor,"view:new")+".input.disabled"))!.GetValue<bool>(),"Reader could create View");
            await Monitor(p);await Monitor(q);
            await p.Open(blockedView);That((await p.Eval("!documents.get("+J(blockedView)+").fields.has('$view-presence')"))!.GetValue<bool>(),"Referenced imported View offered retirement");
            await ProposeRefusal(p,blockedView,"$view-presence",0,403);
            await Draft(p,"Newview",Settings);await Draft(q,"Newview",other);
            await Rebut(p,q,anchor,"view:new",anchor,"view:new",store);
            await q.Button(anchor,"view:new","초안 취소");
            string semanticAnchor=(await q.Eval("[...catalogEntries.values()].find(e=>e.operations.includes('create-semantic-declaration')).id")).S();
            await q.Open(semanticAnchor);await DraftSemantic(q,semanticAnchor,"concept","Newview","same declaration name");
            await Rebut(p,q,anchor,"view:new",semanticAnchor,"semantic:new",store);await q.Button(semanticAnchor,"semantic:new","초안 취소");
            await p.Button(anchor,"view:new");await p.Wait("catalogEntries.has("+J(newView)+")");
            await q.Wait("catalogEntries.has("+J(newView)+")");
            await p.Open(newView);await q.Open(newView);
            await p.Confirm(newView,"$view-target",Settings);
            That((await p.Eval("availableProjectViews().some(v=>v.id==="+J(newView)+"&&v.template==="+J(template)+")"))!.GetValue<bool>(),"Created template View not published");
            await p.Click("document.querySelector('#project-views')");await p.Click("document.querySelector('[data-view-instance="+J(newView)+"]')");
            await p.Wait("viewInstances.size===1");
            string oldInstance=(await p.Eval("[...viewInstances.keys()][0]")).S();
            await p.Fill("viewInstances.get("+J(oldInstance)+").mirrors.get('Count').input","33");
            await q.Save(newView,"$view-target",other,other);
            await p.Wait("viewInstances.get("+J(oldInstance)+").mirrors.size===0");
            That((await p.Eval("documents.get("+J(Settings)+").fields.get('Count').dirty&&documents.get("+J(Settings)+").fields.get('Count').input.value==='33'"))!.GetValue<bool>(),"Rebinding retargeted or lost original draft");
            await p.Open(Settings);await p.Button(Settings,"Count","초안 취소");
            // Two independently projected typed-control trees share the
            // existing canonical typed field and member-specific journal path.
            await p.Eval("Promise.all([openViewInstance("+J(newView)+"),openViewInstance("+J(newView)+")])");
            await p.Wait("viewInstances.size===3");
            var instances=(await p.Eval("[...viewInstances.values()].filter(v=>v.source.id==="+J(other)+").map(v=>v.id)"))!.AsArray().Select(x=>x.S()).ToArray();
            const string label="$path:Data/Label";
            string Mirror(string id)=>"viewInstances.get("+J(id)+").mirrors.get("+J(label)+")";
            await p.Wait("!!"+Mirror(instances[0])+"?.typedMirror?.typedForm.visual.querySelector('[data-typed-path]')");
            await p.Fill(Mirror(instances[0])+".typedMirror.typedForm.visual.querySelector('[data-typed-path]')","changed");
            That((await p.Eval(Mirror(instances[1])+".input.value==="+J(J("changed"))))!.GetValue<bool>(),"Compound mirror did not share canonical draft");
            await q.Open(other);
            await p.Click(Mirror(instances[1])+".actions.get('save')");
            await q.Confirm(other,label,Datum(true,J("changed")));
            await p.Wait("!documents.get("+J(other)+").fields.get("+J(label)+").dirty");
            const string array="$data:Many";
            string ArrayMirror(string instance)=>"viewInstances.get("+J(instance)+").mirrors.get("+J(array)+")";
            await p.Fill(ArrayMirror(instances[0])+".typedMirror.typedForm.visual.querySelector('[data-typed-path]')","3");
            That((await p.Eval(ArrayMirror(instances[1])+".input.value==='[3,2]'"))!.GetValue<bool>(),"Array projection did not share the atomic canonical draft");
            await p.Click(ArrayMirror(instances[1])+".actions.get('save')");await q.Confirm(other,array,Datum(true,"[3,2]"));
            That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==1&&Frames(store)[^1].Commit["Changes"]![0]!["Target"]!["FieldId"].S()==array,"Array positions were not one atomic native target");
            // Existing native View rebind persists in the same journal.
            await p.Open(baseView);await p.Save(baseView,"$view-target",other,other);
            // Both the already-open creation form and rebind picker must
            // see a newly confirmed, locally owned object, not a new scan.
            string objectAnchor=(await p.Eval("[...catalogEntries.values()].find(e=>e.operations.includes('create-schema-object')).id")).S();
            await p.Open(objectAnchor);
            await FormMode(p,objectAnchor,"pair","Viewschema","Viewobject");await Define(p,objectAnchor,0,"Number","int","41");
            await p.Button(objectAnchor,"object:new");await FormReady(p,objectAnchor);
            await q.Wait("catalogEntries.get("+J(dynamicObject)+")?.viewTarget===true");
            await p.Wait("[..."+CreateSelector("view-target")+".options].some(o=>o.value==="+J(dynamicObject)+")");
            await p.Save(baseView,"$view-target",dynamicObject,dynamicObject);
            await p.Wait("availableProjectViews().some(v=>v.id==="+J(baseView)+"&&v.target==="+J(dynamicObject)+")");
            await p.Eval("openViewInstance("+J(baseView)+")");await p.Wait("[...viewInstances.values()].some(v=>v.source.id==="+J(dynamicObject)+"&&v.mirrors.has('Number'))");
            await p.Open(dynamicObject);await p.Save(dynamicObject,"Number","42",42);
            await q.Open(baseView);await p.Open(baseView);
            await p.Fill(Page.Field(baseView,"$view-settings")+".querySelector('[data-part=view-name]')","imported latest");
            await q.Input(baseView,"$view-presence","false");await Rebut(q,p,baseView,"$view-presence",baseView,"$view-presence",store,"선언 삭제 저장");
            await q.Button(baseView,"$view-presence","초안 취소");await p.Button(baseView,"$view-settings");await p.Wait("!"+Page.State(baseView,"$view-settings")+".dirty");
            await q.Input(baseView,"$view-presence","false");await q.Button(baseView,"$view-presence","선언 삭제 저장");
            await p.Wait("catalogEntries.get("+J(baseView)+")?.kind==='retired-view'");
            // The newly created declaration also retains its independent
            // closed-source lifecycle proof.
            await p.Open(newView);await q.Open(newView);
            await p.Fill(Page.Field(newView,"$view-settings")+".querySelector('[data-part=view-name]')","latest title");
            await p.Fill(Page.Field(newView,"$view-settings")+".querySelector('[data-part=view-main]')","element-view-card");
            await q.Input(newView,"$view-presence","false");await Rebut(q,p,newView,"$view-presence",newView,"$view-presence",store,"선언 삭제 저장");
            await q.Button(newView,"$view-presence","초안 취소");await p.Button(newView,"$view-settings");
            await p.Wait("!"+Page.State(newView,"$view-settings")+".dirty");
            await q.Input(newView,"$view-presence","false");await q.Button(newView,"$view-presence","선언 삭제 저장");
            await p.Wait("catalogEntries.get("+J(newView)+")?.kind==='retired-view'&&!availableProjectViews().some(v=>v.id==="+J(newView)+")");
            removedRevision=Frames(store).Count;
            That(removedRevision==12,"Expected create/rebind/compound/array/new object/metadata and retirement commits");Same(source,original);
            if(server.Trace is { } trace)
            {var log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));That(!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal)&&!log.Contains(source+"/",StringComparison.Ordinal),"View lifecycle compiled or reread original source");}
        }
        var deleted=await Build(store,removedRevision,digest,"portable",execute:false);
        try{That(!File.ReadAllText(Path.Combine(deleted["output"].S(),"project.cproj")).Contains("element Newview view",StringComparison.Ordinal)&&!File.ReadAllText(Path.Combine(deleted["output"].S(),"project.cproj")).Contains("element Existingview view",StringComparison.Ordinal)&&!File.Exists(Path.Combine(deleted["output"].S(),"existing-view.celem")),"Retired new View registered in Build");}
        finally{DeleteBuild(deleted,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(newView);
            await p.Confirm(newView,"$view-presence",false);
            await p.Input(newView,"$view-presence","true");await p.Button(newView,"$view-presence","선언 그룹 Undo 저장");
            await p.Wait("availableProjectViews().some(v=>v.id==="+J(newView)+"&&v.target==="+J(other)+"&&v.title==='latest title'&&v.opening==='element-view-card')");
            await p.Confirm(newView,"$view-target",other);
            await p.Open(baseView);await p.Confirm(baseView,"$view-presence",false);
            await p.Input(baseView,"$view-presence","true");await p.Button(baseView,"$view-presence","선언 그룹 Undo 저장");
            await p.Wait("availableProjectViews().some(v=>v.id==="+J(baseView)+"&&v.target==="+J(dynamicObject)+"&&v.title==='imported latest')");
            await p.Confirm(baseView,"$view-target",dynamicObject);await p.Open(dynamicObject);await p.Confirm(dynamicObject,"Number",42);
            restoredRevision=Frames(store).Count;
            That(restoredRevision==removedRevision+2,"Grouped Undo was not a single confirmed receipt");
        }
        var restored=await Build(store,restoredRevision,digest,"portable");
        try
        {
            string output=restored["output"].S();
            That(File.ReadAllText(Path.Combine(output,"project.cproj")).Contains("element Newview view",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"overlay-view-Newview.celem")).Contains("use object "+other,StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"existing-view.celem")).Contains("use object "+dynamicObject,StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"other.celem")).Contains("changed",StringComparison.Ordinal)&&File.ReadAllText(Path.Combine(output,"other.celem")).Contains("9007199254740993",StringComparison.Ordinal),"Rebound/restored native View not materialized");
            Same(source,original);
        }finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("native View creation/namespace rebuttal, rebind preserved old draft, typed compound independent projection, new object binding, safe imported/created closed-source retirement/grouped Undo and exact native Build/restart");
    }
}
