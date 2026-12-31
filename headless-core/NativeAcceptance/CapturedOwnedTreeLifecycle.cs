using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task CapturedOwnedTreeLifecycle()
    {
        string source=Path.Combine(tools.Root,"captured-owned-tree"),store=source+"-store",owner=Id("Other");
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        Directory.CreateDirectory(Path.Combine(source,"elements"));
        string Private(params string[] path)=>owner+"_Properties_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(path))))[..24].ToLowerInvariant();
        string Local(string id)=>id.Split("::")[1];
        string property=Private("$properties","Stats"),nested=Private("Stats"),inner=Private("Stats","Inner"),added=Private("Stats","More");
        void Register(string id,string[] path,string fields)
        {
            string relative="elements/"+Local(id)+".celem";
            Append(source,"project.cproj",$"element {Local(id)} schema {J(relative)};");
            Write(source,relative,$"schema {id} {{\r\n  // 기존 자식 🌿\r\n  value editorOwnedDefinition = {J(J(new object[]{"owned-nested-v1",owner,path}))};\r\n  {fields}\r\n}}\r\n");
        }
        Register(property,["$properties","Stats"],$"field Stats single compound {nested};");
        Register(nested,["Stats"],$"field Level single general int; field Inner single compound {inner}; value editorFieldIcon_Level = \"★\";");
        Register(inner,["Stats","Inner"],"field Label single general string; value editorFieldName_Label = \"Title\"; value editorFieldIcon_Label = \"◆\";");
        Append(source,"other.celem",$"// original owner annotation\r\nuse schema {property}; data Stats = {{ Level = 3; Inner = {{ Label = \"before\"; }}; }};");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        const string form="$owned-tree-form",root="$data:Stats",level="$path:Stats/Level",label="$path:Stats/Inner/Label",newLeaf="$owned-leaf:Stats/More/Count";
        string f=Page.State(owner,form);string ctl(string name)=>f+".ownedForm."+name;
        string node(string path)=>ctl("tree")+".firstElementChild"+path;
        string member(int index)=>".children[3].children["+index+"]";
        string child(int index)=>member(index)+".children[1]";
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(owner);
            await p.Wait(f+"?.canWrite&&"+f+".saved.roots.some(r=>r.key==='Stats'&&r.version===0)");
            await r.Wait(f+"?.ownedForm&&!"+f+".canWrite");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Input(owner,level,"4");await q.Input(owner,label,J("latest"));await p.Button(owner,level);await q.Button(owner,label);
            const string merged="{\"Level\":4,\"Inner\":{\"Label\":\"latest\"}}";
            foreach(var page in new[]{p,q,r})await page.Confirm(owner,root,Datum(true,merged));
            await p.Save(owner,"Name","separate","separate");
            await p.Fill(ctl("select"),"Stats");await p.Click(node("")+".children[4]");
            await p.Fill(node(member(2))+".children[0]","More");await p.Fill(node(child(2))+".children[0]","owned");
            await p.Click(node(child(2))+".children[4]");await p.Fill(node(child(2)+member(0))+".children[0]","Count");
            const string extended="{\"Level\":4,\"Inner\":{\"Label\":\"latest\"},\"More\":{\"Count\":7}}";
            await p.Fill(ctl("value"),extended);
            await q.Input(owner,label,J("closed draft"));await q.Close(owner);
            int before=Frames(store).Count;
            await p.Button(owner,form);
            await q.Wait("documents.get("+J(owner)+").fields.get("+J(label)+").incoming?.needsDecision");
            await q.Open(owner);await q.Button(owner,label,"반박");await p.Wait(f+".dirty&&!"+f+".pending");
            That(Frames(store).Count==before,"Rebutted captured tree committed");
            await p.Button(owner,form);await q.Wait(Page.State(owner,label)+".incoming?.needsDecision");await q.Button(owner,label,"승인");
            foreach(var page in new[]{p,q,r})await page.Confirm(owner,root,Datum(true,extended));
            That((await q.Eval(Page.State(owner,label)+".dirty&&"+Page.State(owner,label)+".input.value==="+J(J("closed draft"))))!.GetValue<bool>(),"Captured child draft was lost");
            await q.Button(owner,label,"초안 취소");
            await r.Confirm(owner,newLeaf,Datum(true,"7"));
            await p.Fill(ctl("select"),"Stats");await p.Fill(node(child(1)+child(0))+".children[2]","int");
            const string converted="{\"Level\":4,\"Inner\":{\"Label\":9},\"More\":{\"Count\":7}}";
            await p.Fill(ctl("value"),converted);before=Frames(store).Count;
            await p.Button(owner,form);await p.Wait(f+".dirty&&!"+f+".pending");
            That(Frames(store).Count==before,"Captured type reset without explicit intent");
            await p.Click(ctl("reset"));await p.Button(owner,form);
            await p.Confirm(owner,root,Datum(true,converted));await p.Wait("!"+Page.State(owner,label));
            // Existing captured target ID is retired, not silently reused.
            await ProposeRefusal(p,owner,label,1,403);
            await p.Fill(ctl("select"),"Stats");await p.Fill(ctl("mode"),"undo");await p.Button(owner,form);
            await p.Confirm(owner,label,Datum(true,J("latest")));await p.Confirm(owner,root,Datum(true,extended));
            await p.Fill(ctl("select"),"Stats");await p.Fill(ctl("mode"),"remove");await p.Click(ctl("reset"));await p.Button(owner,form);
            await r.Wait("!"+Page.State(owner,root));revision=Frames(store).Count;
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Captured tree Save accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        var retired=await Build(store,revision,digest,"portable",execute:true);
        try{That(!Element(retired,owner)["typedData"]!.AsObject().ContainsKey("Stats"),"Detached captured property remained on native owner");}
        finally{DeleteBuild(retired,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);await p.Fill(ctl("select"),"Stats");await p.Fill(ctl("mode"),"undo");await p.Button(owner,form);
            await p.Confirm(owner,label,Datum(true,J("latest")));await p.Confirm(owner,newLeaf,Datum(true,"7"));revision=Frames(store).Count;
        }
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            var native=Element(built,owner)["typedData"]!;
            That(native["Name"]!["scalar"].S()=="separate"&&native["Stats"]!["members"]!["Inner"]!["members"]!["Label"]!["scalar"].S()=="latest"&&
                native["Stats"]!["members"]!["More"]!["members"]!["Count"]!["scalar"].I()==7,"Reopened captured tree differs");
            string output=built["output"].S();
            foreach(string id in new[]{property,nested,inner})
            {
                string text=File.ReadAllText(Path.Combine(output,"elements",Local(id)+".celem"));
                That(text.Contains("// 기존 자식 🌿",StringComparison.Ordinal),"Captured declaration trivia lost");
            }
            That(File.ReadAllText(Path.Combine(output,"elements",Local(inner)+".celem")).Contains("editorFieldIcon_Label",StringComparison.Ordinal)&&
                File.Exists(Path.Combine(output,"elements",Local(added)+".celem"))&&File.ReadAllText(Path.Combine(output,"other.celem")).Contains("// original owner annotation",StringComparison.Ordinal),"Native source identity, icon or annotation lost");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("captured native per-property owned tree extension, exact old and new target IDs, closed-draft rebuttal, explicit type reset and grouped removal/Undo, original comments and metadata, restart and actual native Build/Run");
    }
}
