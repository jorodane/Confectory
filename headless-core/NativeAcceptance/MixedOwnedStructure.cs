using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task MixedOwnedStructure()
    {
        string source=Path.Combine(tools.Root,"mixed-owned-structure"),store=source+"-store",owner=Id("Other"),body=Id("BonusBody"),a=Id("Foldera"),b=Id("Folderb"),relation=Relation("contain",b);
        const string form="$owned-tree-form",root="$owned-data:Stats",label="$owned-leaf:Stats/Inner/Label",bodyField="body:common";
        const string first="{\"Level\":1,\"Inner\":{\"Label\":\"first\"}}",expanded="{\"Level\":1,\"Inner\":{\"Label\":\"first\"},\"Extra\":8}";
        await tools.Emit(source);
        // Exact closed body proof, while the changed captured Bonus body
        // remains observable through the actual native execution entry.
        Write(source,"start.csbody","global::System.Console.WriteLine(calls.Bonus.Invoke()); return 0;");
        Append(source,"project.cproj","element Foldera category \"foldera.celem\"; element Folderb category \"folderb.celem\"; always Integrated.App::Foldera;");
        Write(source,"foldera.celem",$"category {a} {{ description \"A\"; contain // preserve structural comment\n category {b}; }}");
        Write(source,"folderb.celem",$"category {b} {{ description \"B\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string f=Page.State(owner,form);string ctl(string name)=>f+".ownedForm."+name;
        string node(string path)=>ctl("tree")+".firstElementChild"+path;
        string member(int index)=>".children[3].children["+index+"]";
        string child(int index)=>member(index)+".children[1]";
        async Task OpenAll(Page page){foreach(string id in new[]{owner,body,a,b})await page.Open(id);}
        async Task Choose(Page p)=>await MixedChoose(p,(owner,form),(body,bodyField),(a,relation));
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await OpenAll(page);
            await p.Wait(f+"?.ownedForm&&"+f+".canWrite");
            await r.Confirm(a,relation,true);await r.Confirm(body,bodyField,"return 2;");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Fill(ctl("key"),"Stats");
            await p.Fill(node(member(0))+".children[0]","Level");
            await p.Click(node("")+".children[4]");
            await p.Fill(node(member(1))+".children[0]","Inner");
            await p.Fill(node(child(1))+".children[0]","owned");
            await p.Click(node(child(1))+".children[4]");
            await p.Fill(node(child(1)+member(0))+".children[0]","Label");
            await p.Fill(node(child(1)+child(0))+".children[2]","string");
            await p.Fill(ctl("value"),first);
            await p.Input(body,bodyField,"return 4;");await p.Input(a,relation,"false");
            await q.Input(a,relation,"false");await q.Close(a);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Mixed owned/declaration/body draft transmitted");
            int before=Frames(store).Count;await Choose(p);await MixedClick(p);
            try{await q.Wait("documents.get("+J(a)+").fields.get("+J(relation)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Owned mixed preflight: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(a);await q.Button(a,relation,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before&&(await p.Eval(f+".dirty&&"+Page.State(body,bodyField)+".dirty&&"+Page.State(a,relation)+".dirty"))!.GetValue<bool>(),"Mixed owned rebut partly committed/lost draft");
            await q.Button(a,relation,"초안 취소");
            await Choose(p);
            await p.Eval("""
                (()=>{const f=window.fetch;window.fetch=async function(path,options){if(path==='/api/submit'&&options?.body){
                  const request=JSON.parse(options.body);if(request.saveGroup){request.saveGroup.find(item=>item.field==='body:common').value='return 2 + 2;';options={...options,body:JSON.stringify(request)};window.fetch=f}
                }return f(path,options)}})()
                """);
            await MixedClick(p);await p.Wait("tableGroup===null&&"+MixedStatus+".includes('보존')");
            That(Frames(store).Count==before&&(await p.Eval(f+".dirty&&"+Page.State(body,bodyField)+".dirty&&"+Page.State(a,relation)+".dirty"))!.GetValue<bool>(),"Unproved authored body partially committed native tree/edge");
            await Choose(p);await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,root,Datum(true,first));await r.Confirm(body,bodyField,"return 4;");await r.Confirm(a,relation,false);
            await r.Wait(Nav(a,"contain",b)+"===null&&"+Nav(b,"contained-by",a)+"===null");
            var receipt=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(receipt.Count>=6&&receipt[0]!["Target"]!["FieldId"].S()=="$owned-tree:Stats"&&receipt.Any(c=>c!["Target"]!["FieldId"].S()==label)&&
                receipt.Any(c=>c!["Target"]!["FieldId"].S()==relation)&&receipt.Any(c=>c!["Target"]!["FieldId"].S()==bodyField),"Exact combined native receipt missing");
            revision=Frames(store).Count;
            var replay=await p.Eval("""
                (async()=>{const request=recorded.filter(r=>r.path==='/api/submit'&&r.body.saveGroup).at(-1).body;const saved=await call('/api/submit',request);
                return saved.changes.length===3&&saved.confirmations.length===3})()
                """);
            That(replay!.GetValue<bool>()&&Frames(store).Count==revision,"Mixed owned confirmation replay was not exact");
            await q.Save(owner,"Name","independent","independent");await p.Confirm(owner,"Name","independent");
            await MixedTargetOnly(p);
            Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Mixed owned Save accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool present,bool contains,int bonus,bool extra=false,string text="first")
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                var data=Element(built,owner)["typedData"]!.AsObject();
                That(data.ContainsKey("Stats")==present&&data["Name"]!["scalar"].S()=="independent"&&built["stdout"].S().Trim()==bonus.ToString(),"Native grouped body or independent value differs");
                if(present)
                {
                    var members=data["Stats"]!["members"]!.AsObject();
                    That(members["Level"]!["scalar"].I()==1&&members["Inner"]!["members"]!["Label"]!["scalar"].S()==text&&members.ContainsKey("Extra")==extra,"Native owned subtree differs");
                }
                string declaration=File.ReadAllText(Path.Combine(built["output"].S(),"foldera.celem"));
                That(declaration.Contains("// preserve structural comment",StringComparison.Ordinal)&&
                    declaration.Contains("contain",StringComparison.Ordinal)==contains,"Exact declaration relation changed unexpectedly");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(true,false,4);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await OpenAll(p);
            int before=Frames(store).Count;await MixedUndoClick(p,revision);await MixedDone(p,before+1);
            await p.Wait("!"+Page.State(owner,root));await p.Confirm(body,bodyField,"return 2;");await p.Confirm(a,relation,true);
            revision=before+1;
        }
        await Run(false,true,2);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await OpenAll(p);await OpenAll(q);
            await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            await p.Confirm(owner,root,Datum(true,first));await q.Confirm(owner,label,Datum(true,J("first")));
            await p.Fill(ctl("select"),"Stats");await p.Click(node("")+".children[4]");await p.Fill(node(member(2))+".children[0]","Extra");
            await p.Fill(ctl("value"),expanded);await p.Input(body,bodyField,"return 6;");await p.Input(a,relation,"true");
            await q.Input(owner,label,J("local-only"));await q.Close(owner);
            await Choose(p);int before=Frames(store).Count;await MixedClick(p);
            await q.Wait("documents.get("+J(owner)+").fields.get("+J(label)+").incoming?.needsDecision");
            await q.Open(owner);await q.Button(owner,label,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Mixed existing tree and relationship partly committed");
            await q.Button(owner,label,"초안 취소");await Choose(p);await MixedClick(p);await MixedDone(p,before+1);
            await q.Confirm(owner,root,Datum(true,expanded));await q.Confirm(body,bodyField,"return 6;");await q.Confirm(a,relation,true);
            revision=before+1;
            await q.Save(owner,label,J("latest"),Datum(true,J("latest")));await p.Confirm(owner,label,Datum(true,J("latest")));
            before=Frames(store).Count;await MixedUndoClick(p,revision);await p.Wait(MixedStatus+".includes('undo_stale')");
            That(Frames(store).Count==before,"Group Undo overwrote a later independently confirmed owned member");
        }
        await Run(true,true,6,true,"latest");Same(source+"-offline",original);
        pass("owned native Information tree lifecycle, closed captured C# body and exact existing declaration containment in one frame; local overlap, invalid opaque tail refusal, source-offline grouped Undo/redo and stale member refusal, actual Build/Run");
    }
}
