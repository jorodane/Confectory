using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task PackGroupTransfer()
    {
        string source=Path.Combine(tools.Root,"pack-group-transfer"),store=source+"-store";
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        string anchor=Id("Anchorone"),folder=Id("Folder"),child=Id("Member"),outside=Id("Outside"),targetFolder="Integrated.Lib::Folder",targetChild="Integrated.Lib::Member";
        const string marker="semantic:create:category:Integrated.Lib/Folder:Folder:Member";
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        async Task Make(Page p,string kind,string name,string description)
        {
            await DraftSemantic(p,anchor,kind,name,description);await p.Button(anchor,"semantic:new");
            await p.Wait("catalogEntries.has("+J(Id(name))+")");await p.Open(Id(name));
        }
        async Task Draft(Page p)
        {
            await DraftSemantic(p,anchor,"category","Folder","Folder description");
            string form=Page.Field(anchor,"semantic:new");
            await p.Fill(form+".querySelector('[data-part=semantic-pack]')","Integrated.Lib");
            await p.Fill(form+".querySelector('[data-part=semantic-transfer-source]')","Folder");
            await p.Fill(form+".querySelector('[data-part=semantic-transfer-child]')","Member");
        }
        int moved;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var limited=await Login(server,"limited");
            await p.Open(anchor);await q.Open(anchor);
            await Make(p,"category","Folder","Folder description");await Make(p,"concept","Member","Initial member");await Make(p,"concept","Outside","Outside");
            await p.Save(child,"$description","Last member","Last member");
            await PickRelation(p,folder,"contain",child);await p.Save(folder,Relation("contain",child),"true",true);
            await PickRelation(p,child,"use",folder);await p.Save(child,Relation("use",folder),"true",true);
            await PickRelation(p,outside,"use",child);await p.Save(outside,Relation("use",child),"true",true);
            // Outbound dependency would reverse the approved pack edge.
            await PickRelation(p,child,"use",outside);await p.Save(child,Relation("use",outside),"true",true);
            await ProposeRefusal(p,anchor,marker,0,409);
            await p.Save(child,Relation("use",outside),"false",false);
            await q.Open(child);await q.Confirm(child,"$description","Last member");
            await Monitor(p);await Monitor(q);
            await Draft(p);await q.Input(child,"$description","Uncommitted child");await q.Close(child);
            int before=Frames(store).Count;
            await p.Button(anchor,"semantic:new");await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Pending(anchor,"semantic:new"));That(Frames(store).Count==before,"Partial group published");
            That((await p.Eval("recorded.every(r=>r.path!=='/api/submit')"))!.GetValue<bool>(),"Group transfer value sent before approval");
            await q.Open(child);That((await q.Eval(Page.State(child,"$description")+".input.value")).S()=="Uncommitted child","Closed child draft lost");
            await q.Button(child,"$description","초안 취소");
            await p.Button(anchor,"semantic:new");
            string transferred="catalogEntries.get("+J(folder)+")?.kind==='retired-category'&&catalogEntries.get("+J(child)+")?.kind==='retired-concept'&&catalogEntries.has("+J(targetFolder)+")&&catalogEntries.has("+J(targetChild)+")";
            await p.Wait(transferred);await q.Wait(transferred);
            await p.Open(targetFolder);await p.Open(targetChild);await q.Open(targetChild);
            await p.Confirm(targetChild,"$description","Last member");
            await p.Wait(Nav(targetFolder,"contain",targetChild)+"!==null&&"+Nav(targetChild,"use",targetFolder)+"!==null&&"+Nav(outside,"use",targetChild)+"!==null");
            That(Frames(store).Count==before+1,"Transfer not single atomic frame");
            That(await Api(limited,"/api/read",new{id=targetChild})==403,"Limited participant read moved target");
            await q.Save(anchor,"Count","73",73);await p.Confirm(anchor,"Count",73);
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                var observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Group ordinary Save accessed source/compiler");
            }
            Same(source,original);moved=Frames(store).Count;
        }
        async Task Prove(int revision,bool packed)
        {
            var receipt=await Build(store,revision,digest,"portable");
            try
            {
                string root=receipt["output"].S(),owner=packed?Path.Combine(root,"lib"):root,other=packed?root:Path.Combine(root,"lib");
                string manifest=packed?"pack.cpack":"project.cproj",opposite=packed?"project.cproj":"pack.cpack";
                string category=packed?targetFolder:folder,concept=packed?targetChild:child;
                var text=File.ReadAllText(Path.Combine(owner,manifest));
                That(text.Contains("element Folder category",StringComparison.Ordinal)&&text.Contains("element Member concept",StringComparison.Ordinal)&&!File.ReadAllText(Path.Combine(other,opposite)).Contains("element Member concept",StringComparison.Ordinal),"Native group owner differs");
                That(File.ReadAllText(Path.Combine(owner,"overlay-declaration-Folder.celem")).Contains("contain concept "+concept+";",StringComparison.Ordinal)&&
                    File.ReadAllText(Path.Combine(owner,"overlay-declaration-Member.celem")).Contains("use category "+category+";",StringComparison.Ordinal)&&
                    File.ReadAllText(Path.Combine(owner,"overlay-declaration-Member.celem")).Contains("Last member",StringComparison.Ordinal)&&
                    File.ReadAllText(Path.Combine(root,"overlay-declaration-Outside.celem")).Contains("use concept "+concept+";",StringComparison.Ordinal),"Native group relationship remap differs");
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await Prove(moved,true);Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(targetFolder);await p.Open(targetChild);await q.Open(targetChild);await p.Open(outside);await p.Open(anchor);
            await p.Wait(Nav(targetFolder,"contain",targetChild)+"!==null&&"+Nav(targetChild,"use",targetFolder)+"!==null&&"+Nav(outside,"use",targetChild)+"!==null");
            string group="windows.get("+J(targetFolder)+").semanticGroup";
            That(await Api(q,"/api/semantic-group?subject="+Uri.EscapeDataString(targetFolder))==409,"Non-author group inverse available");
            await p.Click(group+".plan");await p.Wait(group+".receipt?.targets.length===10&&!"+group+".confirm.disabled");
            await q.Input(targetChild,"$description","New draft");await q.Close(targetChild);
            await p.Click(group+".confirm");await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait("tableGroup===null");That(Frames(store).Count==moved,"Blocked inverse partially committed");
            await q.Open(targetChild);That((await q.Eval(Page.State(targetChild,"$description")+".input.value")).S()=="New draft","Inverse lost draft");
            await q.Button(targetChild,"$description","초안 취소");
            await p.Click(group+".plan");await p.Wait(group+".receipt?.targets.length===10&&!"+group+".confirm.disabled");
            await p.Click(group+".confirm");await p.Wait("tableGroup===null&&catalogEntries.get("+J(folder)+").kind==='category'&&catalogEntries.get("+J(child)+").kind==='concept'");
            await p.Open(folder);await p.Open(child);await p.Confirm(child,"$description","Last member");await p.Confirm(anchor,"Count",73);
            await p.Wait(Nav(folder,"contain",child)+"!==null&&"+Nav(child,"use",folder)+"!==null&&"+Nav(outside,"use",child)+"!==null");
        }
        That(Frames(store).Count==moved+1,"Group inverse not one frame");await Prove(moved+1,false);
        Same(source+"-offline",original);
        pass("managed Category/Concept atomic reference closure transfer and exact group Undo, closed child draft rebut, outbound dependency refusal, independent value, offline restart and native Build/Run, original bytes preserved");
    }
}
