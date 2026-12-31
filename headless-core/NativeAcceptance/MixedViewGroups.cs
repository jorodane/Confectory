using static Check;
sealed partial class Scenarios
{
    public async Task MixedViewGroups()
    {
        string source=Path.Combine(tools.Root,"mixed-view-groups"),store=source+"-store";
        await LegacyFixture(source,closed:true);
        string schema=W("ZGroupSchema"),one=W("ZGroupone"),two=W("ZGrouptwo"),view=W("ZGroupview"),fn=W("ZGroupfunc"),body=W("ZGroupbody");
        Append(source,"project.cproj","""
            element ZGroupSchema schema "group-schema.celem";
            element ZGroupone object "group-one.celem";
            element ZGrouptwo object "group-two.celem";
            element ZGroupview view "group-view.celem";
            element ZGroupfunc function "group-function.celem";
            element ZGroupbody implementation "group-body.celem";
            """);
        Write(source,"group-schema.celem",$"schema {schema} {{ field Count single general int; }}");
        Write(source,"group-one.celem",$"object {one} {{ use schema {schema}; data Count = 4; }}");
        Write(source,"group-two.celem",$"object {two} {{ use schema {schema}; data Count = 7; }}");
        Write(source,"group-view.celem",$"view {view} {{ use object {two}; value editorName = \"Shared group\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"group-function.celem",$"function {fn} () -> int {{ provide {fn} with {body}; }}");
        Write(source,"group-body.celem",$"implementation {body} for {fn} () -> int {{ body common \"group.csbody\"; }}");
        Write(source,"group.csbody","return 19;");
        string otherSchema=W("ZOtherSchema"),otherOne=W("ZOtherone"),otherTwo=W("ZOthertwo");
        Append(source,"project.cproj","element ZOtherSchema schema \"other-schema.celem\"; element ZOtherone object \"other-one.celem\"; element ZOthertwo object \"other-two.celem\";");
        Write(source,"other-schema.celem",$"schema {otherSchema} {{ field Count single general int; }}");
        Write(source,"other-one.celem",$"object {otherOne} {{ use schema {otherSchema}; data Count = 41; }}");
        Write(source,"other-two.celem",$"object {otherTwo} {{ use schema {otherSchema}; data Count = 42; }}");
        string[] scope=["--integrated-data-only"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        const string presence="$semantic-presence";
        string Control(string part)=>"windows.get("+J(schema)+").semanticGroup."+part;
        async Task Preview(Page p,bool restore=false)
        {
            if(!restore)
            {
                await p.Wait("[..."+Control("additional")+".options].some(o=>o.value==="+J(otherSchema)+")&&[..."+Control("additional")+".options].some(o=>o.value==="+J(fn)+")");
                await p.Eval("(()=>{const select="+Control("additional")+";for(const option of select.options)option.selected=["+J(fn)+","+J(otherSchema)+"].includes(option.value);select.dispatchEvent(new Event('change'));})()");
            }
            await p.Click(Control("plan"));await p.Wait(Control("receipt")+"?.targets.length===9&&!"+Control("confirm")+".disabled");
        }
        async Task Commit(Page p,bool restore=false)
        {
            await Preview(p,restore);await p.Click(Control("confirm"));
            await p.Wait(Control("status")+".textContent.includes("+J(restore?"그룹 Undo 확정 r":"그룹 삭제 확정 r")+")&&tableGroup===null");
        }
        int removed;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{schema,one,two,view,fn,body,otherSchema,otherOne,otherTwo,Settings})await page.Open(id);
            await p.Save(two,"Count","17",17);
            await p.Fill(Page.Field(view,"$view-settings")+".querySelector('[data-part=view-name]')","Latest view");
            await p.Button(view,"$view-settings");await p.Wait("!"+Page.State(view,"$view-settings")+".dirty");
            await p.Wait("availableProjectViews().some(v=>v.id==="+J(view)+"&&v.title==='Latest view')");
            await p.Save(view,"$view-target",Settings,Settings);
            await p.Click(Control("plan"));await p.Wait(Control("status")+".textContent.includes('변경 없음')&&"+Control("confirm")+".disabled");
            await p.Save(view,"$view-target",two,two);
            await Monitor(p);await Monitor(q);
            await q.Fill(Page.Field(view,"$view-settings")+".querySelector('[data-part=view-name]')","Peer local view");await q.Close(view);
            int before=Frames(store).Count;await Preview(p);await p.Click(Control("confirm"));
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Control("status")+".textContent.includes('반박')&&tableGroup===null");
            That(Frames(store).Count==before,"Rebutted mixed group appended");
            await q.Open(view);That((await q.Eval(Page.Field(view,"$view-settings")+".querySelector('[data-part=view-name]').value")).S()=="Peer local view","View draft lost");
            await q.Button(view,"$view-settings","초안 취소");
            await Commit(p);
            foreach(var id in new[]{schema,one,two,view,fn,body,otherSchema,otherOne,otherTwo})await r.Confirm(id,presence,false);
            await r.Wait("!availableProjectViews().some(v=>v.id==="+J(view)+")");
            That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==9,"Mixed group split");
            await q.Save(Settings,"Count","77",77);
            removed=Frames(store).Count;Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        var absent=await Build(store,removed,digest,"portable",authored:false);
        try
        {
            string text=File.ReadAllText(Path.Combine(absent["output"].S(),"project.cproj"));
            foreach(string id in new[]{schema,one,two,view,fn,body,otherSchema,otherOne,otherTwo})That(!text.Contains("element "+id.Split("::")[1]+" ",StringComparison.Ordinal),"Mixed registration retained");
        }finally{DeleteBuild(absent,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            foreach(var page in new[]{p,q})foreach(var id in new[]{schema,one,two,view,fn,body,otherSchema,otherOne,otherTwo,Settings})await page.Open(id);
            await Commit(p,true);await q.Wait("availableProjectViews().some(v=>v.id==="+J(view)+"&&v.title==='Latest view'&&v.target==="+J(two)+")");
            await q.Confirm(otherOne,"Count",41);await q.Confirm(otherTwo,"Count",42);await q.Confirm(two,"Count",17);await q.Confirm(Settings,"Count",77);
            That(Frames(store).Count==removed+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==9,"Mixed inverse split");
        }
        var restored=await Build(store,removed+1,digest,"portable",authored:false);
        try
        {
            string path=restored["output"].S();
            That(File.ReadAllText(Path.Combine(path,"group-view.celem")).Contains("Latest view")&&File.ReadAllText(Path.Combine(path,"group-two.celem")).Contains("17")&&File.ReadAllText(Path.Combine(path,"group.csbody"))=="return 19;","Exact mixed restoration differs");
            Same(source+"-offline",original);
        }finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("mixed two closed schemas/four consumers plus native View and function/provider group, explicit rebind refusal, target-only draft rebuttal, one frame/inverse, offline restart and native Build");
    }
}
