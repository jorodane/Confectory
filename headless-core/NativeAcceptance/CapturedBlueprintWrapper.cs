using System.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task CapturedBlueprintWrapper()
    {
        await AfterCodeHome();
        string source=Path.Combine(tools.Root,"captured-wrapper"),store=source+"-store",caller=Id("StartBody"),other=Id("Other");
        const string marker="$captured-after:invoke",frame="node:display";
        const string oldFrame="Console.WriteLine(result + \"/\" + count); return 0;";
        const string newFrame="Console.WriteLine(\"edited:\" + result + \"/\" + count); return 0;";
        await tools.Emit(source,"--emit-overlay-captured-wrapper-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Run(string expected)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");
            try{That(built["stdout"].S().Trim()==expected,"Native captured After result differs: "+built["stdout"].S());}
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        string? trace=null;long offset=0;string before="",after="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await p.Confirm(caller,frame,oldFrame);await r.Wait(Page.State(caller,marker)+".input.disabled");
            await ExpandNativeContract(p,caller,marker);
            before=(await p.Eval(Page.State(caller,marker)+".saved.value")).S();
            var change=Parse(before).AsObject();
            change["helpers"]="private static int Add(int value) { return value + 10; }";
            change["source"]=newFrame;after=change.ToJsonString();
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            await p.Input(caller,marker,after);await q.Input(caller,frame,"Console.WriteLine(result); return 0;");await q.Close(caller);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Draft wrapper/frame text left browser");
            await p.Button(caller,marker);await q.Wait("documents.get("+J(caller)+").fields.get("+J(frame)+").incoming?.needsDecision");
            await q.Open(caller);await q.Button(caller,frame,"반박");await p.Wait(Pending(caller,marker));
            That(Frames(store).Count==0,"Rebutted wrapper partly saved");await q.Button(caller,frame,"초안 취소");
            var invalid=change.DeepClone().AsObject();invalid["contractHash"]="incorrect";
            await RejectSubmit(p,caller,marker,invalid.ToJsonString(),store,"Invalid field value");
            await p.Input(caller,marker,after);await p.Button(caller,marker);
            await p.Confirm(caller,frame,newFrame);await r.Confirm(caller,frame,newFrame);
            await p.Wait("!"+Page.State(caller,marker)+".dirty&&!"+Page.State(caller,marker)+".pending");
            That(Frames(store).Count==1&&Frames(store).Single().Commit["Changes"]!.AsArray().Count==2,"Captured After/frame not one durable group");
            await q.Open(other);await q.Save(other,"Name","independent","independent");await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            var log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Captured After ordinary Save accessed source/compiler");
        }
        Directory.Move(source,source+"-offline");await Run("edited:18/7");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(caller);await ExpandNativeContract(p,caller,marker);await p.Confirm(caller,frame,newFrame);
            await p.Button(caller,marker,"값 그룹 Undo 저장");await p.Confirm(caller,frame,oldFrame);
            await p.Wait("!"+Page.State(caller,marker)+".pending&&!"+Page.State(caller,marker)+".dirty");
            await p.Open(other);await p.Confirm(other,"Name","independent");
        }
        await Run("9/7");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(caller);await ExpandNativeContract(p,caller,marker);
            await p.Button(caller,marker,"값 그룹 Undo 저장");await p.Confirm(caller,frame,newFrame);
            await p.Wait("!"+Page.State(caller,marker)+".pending&&!"+Page.State(caller,marker)+".dirty");
        }
        await Run("edited:18/7");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(caller);
            await p.Save(caller,frame,oldFrame,oldFrame);await p.Wait("!"+Page.State(caller,marker)+".saved.previousValue");
        }
        await Run("18/7");Same(source+"-offline",original);
        pass("captured native After helper plus exact following frame one target-only group, closed peer rebuttal, changed hash refusal, independent value, restart/Undo/redo/stale inverse and actual Build/Run");
    }

    async Task AfterCodeHome()
    {
        string source=Path.Combine(tools.Root,"after-home"),store=source+"-store",config=source+".json";
        await tools.Emit(source,"--emit-overlay-captured-wrapper-fixture");
        Write(source,"bonus.csbody","Console.WriteLine(\"original:\"+amount); count=amount; return amount+1;");
        const string twin="Integrated.Lib::Bonus";
        Write(source,"lib/pack.cpack",File.ReadAllText(Path.Combine(source,"lib/pack.cpack")).Replace("}",
            "element Bonus function \"bonus.celem\"; element BonusBody implementation \"bonus-body.celem\"; }"));
        Write(source,"lib/bonus.celem",$"function {twin} (int amount, out int count) -> int {{ provide {twin} with {twin}Body; }}");
        Write(source,"lib/bonus-body.celem",$"implementation {twin}Body for {twin} (int amount, out int count) -> int {{ body common \"bonus.csbody\"; }}");
        Write(source,"lib/bonus.csbody","count=amount; return 900;");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string graph=Id("StartBody");
        const string model="editors.get('shared')";
        string Row(string id)=>"windows.get("+J(id)+")";
        string Card(string id)=>Row(id)+"?.card";
        string primary=Card(graph);
        string Part(string card,string css)=>In(card+"?.querySelector("+J(css)+")");
        string Tab(string card,string key)=>Part(card,"[data-document-section="+key+"]");
        string Body(string card)=>Part(card,".panel-body");
        string Browse(string id)=>E("[data-browse-id='"+id+"']");
        async Task Enter(HomeHost host,Page p)
        {
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=shared]"));await p.Wait(model+"?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
        }
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2200,1160);await Enter(host,p);return p;
        }
        async Task Find(Page p,string id)
        {
            await p.Fill(E("#catalog-search"),id.Split("::")[1]);await p.Click(Browse(id));
            await p.Wait(Tab(Card(id),"flow"));
        }
        async Task Select(Page p,string row,string key)
        {
            await p.Click(Tab(row,key));await p.Wait(Body(row)+".dataset.functionPage==="+J(key));
        }
        async Task<string> BuildAt(HomeHost host,Page p,int revision)
        {
            int prior=host.Results;
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==revision,"Build received wrong revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            return Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll");
        }
        const string marker="$captured-after:invoke",next="node:display";
        const string body="Console.WriteLine(\"after:\"+@originalResult);\nreturn Add(@originalResult);";
        const string helpers="private static int Add(int value) { return value + 10; }";
        const string frame="Console.WriteLine(\"frame:\"+result+\"/\"+count); return 0;";
        string f=In(Page.State(graph,marker)),n=In(Page.State(graph,next));
        string Area(string key)=>Part(primary,"[data-after-cell=invoke] [data-after-region="+key+"]");
        string a=Area("after"),h=Area("helpers"),c=Area("source");
        async Task Show(Page p)
        {
            await Find(p,graph);await Select(p,primary,"flow");
            await p.Wait(a+"?.offsetParent&&"+c+"?.offsetParent&&"+h+"?.offsetParent");
            Console.WriteLine("AFTER "+(await p.Eval(In(Page.State(graph,marker)+".section.querySelector('[data-after-cell] small').textContent"))).S());
            await p.Wait("!"+a+".disabled&&"+f+".input.hidden");
        }
        async Task CheckRun(HomeHost host,Page p,int rev,string expected)
        {
            var proof=await tools.Command(tools.Dotnet,[await BuildAt(host,p,rev)],30,useTemp:true);
            string stdout=proof.Out.Replace("\r\n","\n").Trim();
            That(proof.Code==0&&stdout==expected,"Order mismatch "+stdout+proof.Err);
            Console.WriteLine("AFTER approved r"+rev+" "+stdout.Replace("\n"," → "));
        }
        async Task Confirm(Page p,int rev,string text)
        {
            await p.Wait(model+".info.revision==="+rev+"&&!"+f+".dirty&&!"+f+".pending&&"+n+".saved.value==="+J(text)+"&&"+c+".value==="+J(text));
            var entries=Frames(store);
            var values=entries.Last().Commit["Changes"]!.AsArray();
            That(entries.Count==rev&&values.Count==2&&values.All(v=>v!["Target"]!["ObjectId"].S()==graph)
                &&values.Select(v=>v!["Target"]!["FieldId"].S()).ToHashSet().SetEquals([marker,next]),"Wrong After group");
            Console.WriteLine("AFTER journal r"+rev+" exact pair");
        }
        string oldBody,oldHelper,oldFrame;
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);
            oldBody=(await p.Eval(a+".value")).S();oldHelper=(await p.Eval(h+".value")).S();oldFrame=(await p.Eval(c+".value")).S();
            That(oldBody=="return Add(@originalResult);"&&oldFrame.Contains("Console.WriteLine")&&oldHelper.Contains("value + 1;"),"Wrong source regions");
            await p.Fill(n+".input",oldFrame+" // independent");await p.Fill(a,body);
            await p.Wait(f+".dirty&&"+f+".save.disabled");
            await p.Click(f+".reset");await p.Wait(n+".dirty&&"+n+".input.value.endsWith('independent')&&"+a+".value==="+J(oldBody));
            await p.Click(n+".reset");
            await p.Fill(a,body);await p.Fill(h,helpers);await p.Fill(c,frame);
            await p.Click(f+".reset");
            await p.Wait("!"+f+".dirty&&"+a+".value==="+J(oldBody)+"&&"+h+".value==="+J(oldHelper)+"&&"+c+".value==="+J(oldFrame));
            Console.WriteLine("AFTER overlapping frame protected, cancel all three");
            await p.Fill(a,body);await p.Fill(h,helpers);await p.Fill(c,frame);
            await p.Click(Part(primary,"[data-after-go=helpers]"));
            await p.Eval(h+".setSelectionRange(4,14,'backward')");
            await p.KeyPress("Tab","Tab",9);
            await p.Wait(h+".value==="+J(helpers[..4]+"    "+helpers[14..]));
            await p.KeyPress("z","KeyZ",90,2);await p.Wait(h+".value==="+J(helpers));
            await p.Wait(In("catalogEntries.has("+J(twin)+")"));
            string orig=In(Page.State(Id("BonusBody"),"body:common"));
            await p.Click(Part(primary,"[data-follow-call='"+Id("Bonus")+"']"));
            await p.Wait(orig+"?.input?.offsetParent&&"+orig+".input.value.includes('original:')");
            await p.Fill(orig+".input","// independent original draft");
            await p.Click(E("[data-call-back='"+Id("Bonus")+"']"));
            await p.Wait(h+".matches(':focus')&&"+h+".selectionStart===4&&"+h+".selectionEnd===14&&"+h+".selectionDirection==='backward'");
            await p.Wait(a+".value==="+J(body)+"&&"+h+".value==="+J(helpers)+"&&"+c+".value==="+J(frame)+"&&"+n+".input.value==="+J(oldFrame));
            That(Frames(store).Count==0&&host.Results==0,"After navigation wrote or built");
            Console.WriteLine("AFTER same name Bonus, exact original, backward helper selection and three private regions, r0");
            var view=await host.ParticipantReply("invite shared AfterView viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
            string area=Page.Field(graph,marker)+".querySelector('[data-after-region=after]')";
            await reader.Wait(area+".disabled&&"+area+".value==="+J(oldBody)+"&&"+Page.State(graph,marker)+".save.disabled");
            await p.Click(f+".save");await Confirm(p,1,frame);
            await reader.Wait(area+".disabled&&"+area+".value==="+J(body));
            await p.Wait(orig+".dirty&&"+orig+".input.value==='// independent original draft'");
            That(host.Results==0,"After Save ran a build");
            await p.Click(Part(primary,"[data-follow-call='"+Id("Bonus")+"']"));await p.Click(orig+".reset");
            await p.Click(E("[data-call-back='"+Id("Bonus")+"']"));
            Console.WriteLine("AFTER read-only peer, independent original draft, no implicit Build");
            await CheckRun(host,p,1,"original:7\nafter:8\nframe:18/7");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);
            await p.Wait(a+".value==="+J(body)+"&&"+h+".value==="+J(helpers)+"&&"+c+".value==="+J(frame));
            await p.Click(f+".dataUndo");await Confirm(p,2,oldFrame);
            await p.Wait(a+".value==="+J(oldBody)+"&&"+h+".value==="+J(oldHelper));
            await CheckRun(host,p,2,"original:7\n9/7");
            await p.Eval(In("window.obsoleteAfter=document.querySelector('[data-after-region=after]');true"));
            var invite=await host.ParticipantReply("invite shared AfterWriter editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            string newer=oldFrame+" // peer";
            await peer.Save(graph,next,newer,newer);
            await p.Wait(n+".saved.value==="+J(newer)+"&&"+c+".value==="+J(newer));
            await p.Eval(In("obsoleteAfter.value='stale';obsoleteAfter.dispatchEvent(new Event('input',{bubbles:true}));true"));
            await p.Wait("!"+f+".dirty&&"+f+".dataUndo.disabled&&"+a+".value==="+J(oldBody)+"&&"+c+".value==="+J(newer));
            That(Frames(store).Count==3,"Stale edit leaked");
            Console.WriteLine("AFTER host restart + group Undo, peer successor update invalidates old controls and inverse");
        }
        Same(source,original);
        pass("Home captured After regions, original round trip, approved serial order, group Undo and stale peer");
    }
}
