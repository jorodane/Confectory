using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task OwnedTreeLifecycle()
    {
        string source=Path.Combine(tools.Root,"owned-tree-lifecycle"),store=source+"-store",owner=Id("Other");
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        const string form="$owned-tree-form",root="$owned-data:Stats",level="$owned-leaf:Stats/Level",label="$owned-leaf:Stats/Inner/Label";
        string f=Page.State(owner,form);string ctl(string name)=>f+".ownedForm."+name;
        string node(string path)=>ctl("tree")+".firstElementChild"+path;
        string member(int index)=>".children[3].children["+index+"]";
        string child(int index)=>member(index)+".children[1]";
        async Task Choose(Page p,string key)=>await p.Fill(ctl("select"),key);
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(owner);
            await p.Wait(f+"?.ownedForm&&"+f+".canWrite");await r.Wait(f+"?.ownedForm&&!"+f+".canWrite");
            await Monitor(p);await Monitor(q);
            var sent=(await p.Eval("recorded.length")).I();
            await p.Fill(ctl("key"),"Stats");
            await p.Fill(node(member(0))+".children[0]","Level");
            await p.Click(node("")+".children[4]");
            await p.Fill(node(member(1))+".children[0]","Inner");
            await p.Fill(node(child(1))+".children[0]","owned");
            await p.Click(node(child(1))+".children[4]");
            await p.Fill(node(child(1)+member(0))+".children[0]","Label");
            await p.Fill(node(child(1)+child(0))+".children[2]","string");
            await p.Fill(ctl("value"),"{\"Level\":1,\"Inner\":{\"Label\":\"first\"}}");
            That((await p.Eval("recorded.length")).I()==sent,"Owned tree draft transmitted");
            await p.Button(owner,form);
            await p.Confirm(owner,root,Datum(true,"{\"Level\":1,\"Inner\":{\"Label\":\"first\"}}"));
            await q.Confirm(owner,root,Datum(true,"{\"Level\":1,\"Inner\":{\"Label\":\"first\"}}"));
            await p.Input(owner,level,"2");await q.Input(owner,label,J("second"));
            await p.Button(owner,level);await q.Button(owner,label);
            const string merged="{\"Level\":2,\"Inner\":{\"Label\":\"second\"}}";
            await r.Confirm(owner,root,Datum(true,merged));
            await p.Confirm(owner,root,Datum(true,merged));await q.Confirm(owner,root,Datum(true,merged));
            await p.Save(owner,"Name","independent","independent");await q.Confirm(owner,"Name","independent");
            // Add a sibling; locally dirty descendant must rebut and survive.
            await Choose(p,"Stats");await p.Click(node("")+".children[4]");
            await p.Fill(node(member(2))+".children[0]","Extra");
            const string added="{\"Level\":2,\"Inner\":{\"Label\":\"second\"},\"Extra\":8}";
            await p.Fill(ctl("value"),added);await q.Input(owner,label,J("draft"));
            int before=Frames(store).Count;
            await p.Button(owner,form);await q.Wait(Page.State(owner,label)+".incoming?.needsDecision");
            await q.Button(owner,label,"반박");await p.Wait(f+".dirty&&!"+f+".pending");
            That(Frames(store).Count==before,"Rejected owned structure committed");
            await p.Button(owner,form);await q.Wait(Page.State(owner,label)+".incoming?.needsDecision");
            await q.Button(owner,label,"승인");
            await p.Confirm(owner,root,Datum(true,added));await q.Confirm(owner,root,Datum(true,added));
            That((await q.Eval(Page.State(owner,label)+".dirty&&"+Page.State(owner,label)+".input.value==="+J(J("draft"))))!.GetValue<bool>(),"Peer owned draft lost");
            await q.Button(owner,label,"초안 취소");
            // Replacing a scalar contract requires explicit reset, and
            // does not destructively alter unaffected native siblings.
            await Choose(p,"Stats");await p.Fill(node(child(1)+child(0))+".children[2]","int");
            const string converted="{\"Level\":2,\"Inner\":{\"Label\":9},\"Extra\":8}";
            await p.Fill(ctl("value"),converted);
            before=Frames(store).Count;
            await p.Button(owner,form);await p.Wait(f+".dirty&&!"+f+".pending");
            That(Frames(store).Count==before,"Type conversion without reset committed");
            await p.Click(ctl("reset"));await p.Button(owner,form);
            await p.Confirm(owner,root,Datum(true,converted));
            await Choose(p,"Stats");await p.Fill(ctl("mode"),"undo");await p.Button(owner,form);
            await p.Confirm(owner,root,Datum(true,added));await p.Confirm(owner,label,Datum(true,J("second")));
            await Choose(p,"Stats");await p.Fill(ctl("mode"),"remove");await p.Click(ctl("reset"));await p.Button(owner,form);
            await p.Wait("!"+Page.State(owner,root));revision=Frames(store).Count;
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Owned structure Save accessed original/compiler");
            }
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        var retired=await Build(store,revision,digest,"portable",execute:true);
        try{That(!Element(retired,owner)["typedData"]!.AsObject().ContainsKey("Stats"),"Detached tree remained on native object");}
        finally{DeleteBuild(retired,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);await Choose(p,"Stats");await p.Fill(ctl("mode"),"undo");await p.Button(owner,form);
            await p.Confirm(owner,label,Datum(true,J("second")));revision=Frames(store).Count;
        }
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            var data=Element(built,owner)["typedData"]!["Stats"]!["members"]!;
            That(Element(built,owner)["typedData"]!["Name"]!["scalar"].S()=="independent"&&data["Level"]!["scalar"].I()==2&&data["Inner"]!["members"]!["Label"]!["scalar"].S()=="second"&&data["Extra"]!["scalar"].I()==8,"Native restored tree data differs");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native owned tree create/add/type reset/remove and grouped Undo, independent leaf merge, target-only peer rebuttal and draft retention, restart and explicit Build/Run");
    }
}
