using static Check;

sealed partial class Scenarios
{
    public async Task RigWorkspaceSearch()
    {
        const string rig="Example.RigAsset::Rig",menu="dialog.find-placement[open]",bar="#desk-find-hit";
        string source=Path.Combine(tools.Root,"joint"),store=source+"-store",config=source+"-home.json";
        // This section also runs alone, before the general workspace-3d scenario.
        var prepared=await tools.Probe("--prepare-workspace3d");
        That(prepared["prepared"]!.GetValue<bool>()&&prepared["resources"].I()==16,"Rig search renderer not prepared");
        WriteRigFixture(source);
        string path=Path.Combine(source,"Rig.celem"),raw=File.ReadAllText(path);
        var model=Parse(Parse(raw.Split("document = ")[1].Split(';')[0]).S());
        foreach(var j in model["joints"]!.AsArray())
            if(j!["id"].S() is "boom" or "clamp")j["name"]="Twin 관절";
        File.WriteAllText(path,raw.Split("document = ")[0]+"document = "+J(model.ToJsonString())+"; }");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Rig search",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string Control(string name)=>C("[data-part=rig-"+name+"]");
        string f=Page.State(rig,"document"),selection=f+".rigEditor.selection";
        async Task<string> Data(Page p,string js)=>(await p.Eval(E("JSON.stringify("+js+")"))).S();
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
        await p.Click(Q("[data-open-project=rig]"));await p.Wait("editors.get('rig')?.ready");
        if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
        await p.Click(C("#finder-areas [data-area=visual]"));await p.Fill(C("#visual-kind"),"Motion");
        await p.Click(C("[data-visual-source='"+rig+"']"));
        await p.Wait(E(f+"?.rigEditor?.navigator"));
        await p.Fill(Control("action"),"Open");await p.Fill(Control("joint"),"base");
        await p.Fill(Control("joint-name"),"개인 기준");await p.Wait(E(f+".dirty"));
        string record="[officeState.observation,"+f+".input.value,"+f+".saved.value,"+selection+".action,"+selection+".pose,[...windows.keys()],[...documents.keys()],helperAssignments.size]";
        string draft=await Data(p,record);
        async Task Search(string term)
        {
            await p.Click(C("#find-placement"));
            await p.Fill(C(menu+" select"),"text");await p.Fill(C(menu+" input"),term);
        }
        string Hit(string id)=>C(menu+" [data-find-joint="+id+"]");
        async Task Selected(string id)
        {
            await p.Wait(C(bar)+"&&"+E(selection+".joint==="+J(id)+"&&document.activeElement.dataset.treeJoint==="+J(id)));
            That((await p.Eval(C("[data-tree-joint="+id+"]")+".getAttribute('aria-selected')==='true'"))!.GetValue<bool>(),"Wrong tree selection");
        }
        await Search("twin");
        await p.Wait(Hit("clamp")+"&&"+Hit("boom"));
        await p.Click(Hit("boom"));await Selected("boom");
        await p.KeyPress("F3","F3",114);await Selected("clamp");
        await p.Click(C(bar+" button:last-child"));
        await Search("개인 기준");await p.Wait(Hit("base")+"!==null");
        await p.KeyPress("Escape","Escape",27);await p.Wait("!"+C(menu));
        That(await Data(p,record)==draft&&Frames(store).Count==0,"Text search wrote a change");
        Console.WriteLine("Home Motion draft, stable duplicate labels, next/escape, no write");
        await Search("Twin");
        await p.Wait(Hit("boom")+"!==null");
        // Change the actual active action between indexing and activating a result.
        await p.Fill(Control("action"),"Idle");
        await p.Click(Hit("boom"));
        await p.Wait(C(bar)+"?.textContent.includes('다시 검색')");
        await p.Wait(E(selection+".action==='Idle'&&"+selection+".joint==='clamp'"));
        await p.Click(C(bar+" button:last-child"));await p.Fill(Control("action"),"Open");
        That(draft==await Data(p,record),"Stale search changed pose, session or draft");
        Console.WriteLine("Different active action rejected; unchanged draft");
        await p.Click(C("#office-open"));await p.Wait(C("#office-host")+".dataset.officeStatus==='ready'",45);
        await p.Click(C("#find-placement"));await p.Click(C("[data-find-zone=__concept]"));
        await p.Wait(C("#office-room")+".textContent.length>0");
        string view="[officeState.view.camera(),$('office-room').textContent,$('office-work-target').value]";
        var camera=await Data(p,view);
        await p.Click(C("#find-placement"));await p.Fill(C(menu+" select"),"name");
        await p.Fill(C(menu+" input"),"Twin");
        That((await p.Eval("!"+Hit("clamp")))!.GetValue<bool>(),"Joint became a station");
        await p.Fill(C(menu+" select"),"text");await p.Wait(Hit("clamp")+"!==null");
        That(camera==await Data(p,view)&&draft==await Data(p,record),"Query moved the room or changed the draft");
        await p.Click(Hit("boom"));await Selected("boom");
        await p.Wait(C("#office-host")+".hidden");
        await p.Click(C(bar+" button:nth-last-child(2)"));
        await p.Wait("!"+C("#office-host")+".hidden&&"+E("JSON.stringify("+view+")==="+J(camera)));
        That(draft==await Data(p,record),"Motion selection lost its source or pose");
        Console.WriteLine("Room/camera unchanged "+camera);
        await p.Click(C("#office-panels"));await p.Fill(Control("mode"),"bind");
        await p.Click(C("#office-open"));await Search("Twin");
        await p.Click(Hit("clamp"));await Selected("clamp");
        await p.Wait(Control("mode")+".value==='bind'");
        await p.Click(C(bar+" button:nth-last-child(2)"));
        await p.Wait("!"+C("#office-host")+".hidden");
        // Inject a withdrawn catalog entry at the client boundary while the result is visible.
        await Search("Twin");await p.Wait(Hit("boom")+"!==null");
        await p.Eval(E("window.priorEntry=catalogEntries.get("+J(rig)+");catalogEntries.delete("+J(rig)+")"));
        await p.Click(Hit("boom"));await p.Wait(C(bar)+"?.textContent.includes('다시 검색')");
        await p.Wait("!"+C("#office-host")+".hidden&&"+E(selection+".joint==='clamp'"));
        await p.Click(C(bar+" button:nth-last-child(2)"));
        await p.Wait("!"+C("#office-host")+".hidden&&"+E("JSON.stringify("+view+")==="+J(camera)));
        await Search("Twin");
        That((await p.Eval("!"+Hit("boom")+"&&!"+Hit("clamp")))!.GetValue<bool>(),"Withdrawn joint surfaced");
        await p.Eval(E("catalogEntries.set("+J(rig)+",window.priorEntry);delete window.priorEntry"));
        That(draft==await Data(p,record)&&Frames(store).Count==0,"Return wrote or modified state");
        Same(source,original);
        pass("Home joint text search in Motion and bind, exact office return, withdrawal guard and private isolation");
    }
}
