using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task MixedOwnedTargetBodies()
    {
        string source=Path.Combine(tools.Root,"mixed-owned-target-bodies"),store=source+"-store",owner=Id("Other"),body=Id("BonusBody"),a=Id("Foldera"),b=Id("Folderb"),rel=Relation("contain",b);
        const string form="$owned-tree-form",root="$owned-data:Stats",common="body:common",windows="body:windows",linux="body:linux",
            winPresence="$body-presence:windows",linuxPresence="$body-presence:linux",value="{\"Count\":8}";
        await tools.Emit(source);Write(source,"start.csbody","global::System.Console.WriteLine(calls.Bonus.Invoke()); return 0;");
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux; element Foldera category \"foldera.celem\"; element Folderb category \"folderb.celem\"; always Integrated.App::Foldera;");
        Append(source,"bonus-body.celem","body windows \"bonus-win.csbody\"; body linux \"bonus-linux.csbody\";");
        Write(source,"bonus-win.csbody","return 3;");Write(source,"bonus-linux.csbody","return 4;");
        Write(source,"foldera.celem",$"category {a} {{ description \"A\"; contain category {b}; }}");
        Write(source,"folderb.celem",$"category {b} {{ description \"B\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string f=Page.State(owner,form),c=f+".ownedForm.";
        async Task Open(Page p){foreach(var id in new[]{owner,body,a,b})await p.Open(id);}
        async Task Select(Page p)=>await MixedChoose(p,(owner,form),(body,common),(body,windows),(body,linux),(a,rel));
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await Open(page);
            await p.Confirm(body,common,"return 2;");await p.Confirm(body,windows,"return 3;");await p.Confirm(body,linux,"return 4;");
            await p.Confirm(body,winPresence,true);await p.Confirm(body,linuxPresence,true);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Fill(c+"key","Stats");await p.Fill(c+"tree.firstElementChild.children[3].children[0].children[0]","Count");await p.Fill(c+"value",value);
            await p.Input(body,common,"return 12;");await p.Input(body,windows,"return 13;");await p.Input(body,linux,"return 14;");await p.Input(a,rel,"false");
            await q.Input(body,windows,"return 99;");await q.Close(body);
            await Select(p);int before=Frames(store).Count;await MixedClick(p);
            try{await q.Wait("documents.get("+J(body)+").fields.get("+J(windows)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Mixed target bodies: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(body);await q.Button(body,windows,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Peer specialized body draft partly committed group");
            await q.Button(body,windows,"초안 취소");await Select(p);await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,root,Datum(true,value));await r.Confirm(body,common,"return 12;");await r.Confirm(body,windows,"return 13;");await r.Confirm(body,linux,"return 14;");await r.Confirm(a,rel,false);
            var receipt=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(receipt.Count==7&&new[]{common,windows,linux}.All(key=>receipt.Any(row=>row!["Target"]!["ObjectId"].S()==body&&row["Target"]!["FieldId"].S()==key)),"Common and both specialized bodies missing from the one receipt");
            That((await q.Eval("notices.some(n=>n.kind==='proposal'&&n.group&&n.affected.some(t=>t.field==="+J(winPresence)+")&&n.affected.some(t=>t.field==="+J(linuxPresence)+"))"))!.GetValue<bool>(),"Missing target presence guards in value-free preflight");
            revision=Frames(store).Count;await q.Save(owner,"Name","separate","separate");await MixedTargetOnly(p);Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Mixed specialized bodies accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Actual(bool changed)
        {
            foreach(var (target,expected) in new[]{("portable",changed?12:2),("windows",changed?13:3),("linux",changed?14:4)})
            {
                var built=await Build(store,Frames(store).Count,digest,target);
                try
                {
                    That(built["stdout"].S().Trim()==expected.ToString(),"Native selected "+target+" body differs");
                    var data=Element(built,owner)["typedData"]!.AsObject();
                    That(data.ContainsKey("Stats")==changed&&data["Name"]!["scalar"].S()=="separate","Owned data or independent field differs");
                    That(File.ReadAllText(Path.Combine(built["output"].S(),"foldera.celem")).Contains("contain",StringComparison.Ordinal)==!changed,"Declaration relation independent of grouped body state");
                }
                finally{DeleteBuild(built,tools.BuildTemp);}
            }
        }
        await Actual(true);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);int before=Frames(store).Count;
            await MixedUndoClick(p,revision);await MixedDone(p,before+1);
            await p.Wait("!"+Page.State(owner,root));await p.Confirm(body,common,"return 2;");await p.Confirm(body,windows,"return 3;");await p.Confirm(body,linux,"return 4;");await p.Confirm(a,rel,true);
        }
        await Actual(false);Same(source+"-offline",original);
        pass("owned tree and existing declaration relation with the same native implementation common/Windows/Linux bodies in one confirmed group; exact presence guards, target-only specialized rebuttal, source-offline Undo and actual configured target Build/Run");
    }
}
