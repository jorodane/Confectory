using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    async Task ExecutionEnumHome()
    {
        string source=Path.Combine(tools.Root,"enum-home"),store=source+"-store",config=source+".json";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string graph=Id("FirstBody");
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
        const string marker="$execution-enum:choose",target="node:choose";
        string State(string key)=>In(Page.State(graph,key));
        string f=State(marker),body=State(target),other=State("node:no");
        string Area(string k)=>Part(primary,"[data-exec-enum=choose] [data-member-"+k+"]");
        string name=Area("name"),value=Area("value"),code=Area("body"),pick=Area("pick"),insert=Area("insert"),issue=Area("issue");
        string id="",before="";
        async Task Show(Page p)
        {
            await Find(p,graph);await Select(p,primary,"flow");
            await p.Wait(name+"?.offsetParent&&"+code+".value==="+body+".saved.value");
            Console.WriteLine("ENUM Home "+(await p.Eval(issue+".textContent")).S());
        }
        async Task Confirm(Page p,int revision,string text,int count)
        {
            await p.Wait(model+".info.revision==="+revision+"&&!"+f+".dirty&&!"+f+".pending&&"+body+".saved.value==="+J(text)+
                "&&"+code+".value==="+J(text)+"&&JSON.parse("+f+".saved.value).members.length==="+count);
            var entries=Frames(store);var changes=entries.Last().Commit["Changes"]!.AsArray();
            That(entries.Count==revision&&changes.Count==2&&changes.All(v=>v!["Target"]!["ObjectId"].S()==graph)
                &&changes.Select(v=>v!["Target"]!["FieldId"].S()).ToHashSet().SetEquals([marker,target]),"Wrong enum group");
            var data=Parse((await p.Eval(f+".saved.value")).S());
            var members=data["members"]!.AsArray();
            if(count==4){
                That(members[3]!["name"].S()=="Extra"&&members[3]!["value"].I()==int.MinValue&&members[3]!["id"].S()==id,"Member mismatch");
                members.RemoveAt(3);
            }
            That(data["primary"].S()=="next"&&JsonNode.DeepEquals(members,Parse(before)["members"]),"Existing identity or value changed");
            Console.WriteLine("ENUM exact group r"+revision+" members="+count+" "+text);
        }
        async Task Route(Page p,string from,string to,int revision)
        {
            string r=State("$route:choose:case:"+id);
            await p.Wait(r+"?.saved.value==="+J(from)+"&&"+r+".input.offsetParent");
            await p.Fill(r+".input",to);await p.Click(r+".save");
            await p.Wait(model+".info.revision==="+revision+"&&"+r+".saved.value==="+J(to)+"&&!"+r+".pending");
            Console.WriteLine("ENUM route r"+revision+" case:"+id+" → "+to);
        }
        async Task Execute(HomeHost host,Page p,int revision,string expected,string absent)
        {
            var proof=await tools.Command(tools.Dotnet,[await BuildAt(host,p,revision)],30,useTemp:true);
            That(proof.Code==0&&proof.Out.ReplaceLineEndings("\n").Contains(expected+"\nswitch-after",StringComparison.Ordinal)
                &&!proof.Out.Contains(absent,StringComparison.Ordinal),proof.Out+proof.Err);
            Console.WriteLine("ENUM approved r"+revision+" "+expected+" → switch-after");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);
            before=(await p.Eval(f+".saved.value")).S();
            await p.Fill(pick,"no");await p.Wait("!"+f+".dirty&&"+pick+".value==='no'");
            await p.Click(Part(primary,"[data-branch-port='case:no']"));
            await p.Fill(other+".input","// independent draft");
            await p.Fill(body+".input","// separate source");await p.Fill(name,"Extra");
            await p.Wait(f+".save.disabled&&"+issue+".textContent.includes('겹치')");
            await p.Click(f+".reset");await p.Wait(body+".dirty&&"+body+".input.value==='// separate source'");
            await p.Click(body+".reset");
            await p.Fill(value,"3");
            foreach(string bad in new[]{"Yes","@Yes","@None","Result","value__","@Result","class","7x","Ａ","bad name"})
            {
                await p.Fill(name,bad);await p.Wait(f+".save.disabled&&"+issue+".textContent.includes('이름')");
            }
            await p.Fill(name,"Extra");
            foreach(string bad in new[]{"0","1","2","-2147483649","2147483648","1e2","true","1.5",""})
            {
                await p.Fill(value,bad);await p.Wait(f+".save.disabled&&"+issue+".textContent.includes('정수')");
            }
            await p.Fill(value,"2147483647");await p.Wait("!"+f+".save.disabled");
            string cancelled=(await p.Eval("JSON.parse("+f+".input.value).members[3].id")).S();
            await p.Click(f+".reset");await p.Wait("!"+f+".dirty&&"+name+".value===''&&"+code+".value==='return Result.Yes;'");
            That(Frames(store).Count==0&&host.Results==0,"Implicit action");
            Console.WriteLine("ENUM selection only, duplicate alias/name/value, type and range, overlapping body, cancel r0");
            var view=await host.ParticipantReply("invite shared EnumView viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
            string read=Page.State(graph,marker);
            await reader.Wait(read+"?.input.disabled&&"+read+".save.disabled&&"+read+".section.querySelector('[data-member-name]').disabled");
            await p.Fill(name,"Extra");await p.Fill(value,"-2147483648");
            id=(await p.Eval("JSON.parse("+f+".input.value).members[3].id")).S();
            That(id!=cancelled&&id.Length>0,"Reused canceled ID");
            await p.Fill(pick,id);
            await p.Fill(name,"@Yes");
            await p.Wait(insert+".disabled&&"+pick+".value===''&&"+f+".save.disabled");
            await p.Fill(name,"Extra");await p.Wait(insert+".disabled&&"+pick+".value===''");
            await p.Fill(pick,id);
            await p.Eval("(()=>{const c="+code+";c.focus();c.setSelectionRange(7,17)})()");
            await p.Click(insert);
            await p.Wait(code+".value==='return Result.Extra;'&&!"+f+".save.disabled&&"+body+".input.value==='return Result.Yes;'");
            await p.KeyPress("z","KeyZ",90,2);
            await p.Wait(code+".value==='return Result.Yes;'&&"+code+".selectionStart===7&&"+code+".selectionEnd===17&&"+pick+".value==="+J(id));
            await p.KeyPress("y","KeyY",89,2);
            await p.Wait(code+".value==='return Result.Extra;'&&"+pick+".value==="+J(id));
            Console.WriteLine("ENUM invalidated selection cleared, explicit reselect, body Undo/Redo restores range and port");
            await reader.Wait("JSON.parse("+read+".saved.value).members.length===3");
            That(Frames(store).Count==0,"Private draft leak");
            await p.Click(f+".save");await Confirm(p,1,"return Result.Extra;",4);
            await reader.Wait("JSON.parse("+read+".saved.value).members[3].id==="+J(id));
            await p.Wait(other+".dirty&&"+other+".input.value==='// independent draft'");
            await Route(p,"$unconnected","no",2);
            await p.Wait(f+".dataUndo.disabled&&"+other+".dirty");
            That(host.Results==0,"Automatic Build");
            await Execute(host,p,2,"switch-no","switch-yes");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);await p.Wait(f+".dataUndo.disabled&&"+code+".value==='return Result.Extra;'");
            await Route(p,"no","$unconnected",3);await p.Wait("!"+f+".dataUndo.disabled");
            await p.Click(f+".dataUndo");await Confirm(p,4,"return Result.Yes;",3);
            await p.Wait("!"+State("$route:choose:case:"+id));
            await Execute(host,p,4,"switch-yes","switch-no");
            await p.Eval(In("window.obsolete=document.querySelector('[data-exec-enum=choose] [data-member-name]');true"));
            var invite=await host.ParticipantReply("invite shared EnumWriter editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            const string newer="return Result.No; // peer";
            await peer.Wait(Page.State(graph,target)+".input");await peer.Save(graph,target,newer,newer);
            await p.Wait(code+".value==="+J(newer)+"&&"+f+".dataUndo.disabled");
            await p.Eval(In("obsolete.value='stale';obsolete.dispatchEvent(new Event('input',{bubbles:true}));true"));
            await p.Wait("!"+f+".dirty&&"+name+".value===''&&"+code+".value==="+J(newer));
            That(Frames(store).Count==5,"Stale edit persisted");
            Console.WriteLine("ENUM restart, connected inverse blocked, explicit disconnect, grouped Undo, peer stale input blocked");
        }
        Same(source,original);
        pass("Home execution enum declaration, selection and C# body group, routing, Undo and approved restart");
    }

    public async Task ExecutionEnumLifecycle()
    {
        await ExecutionEnumHome();
        string source=Path.Combine(tools.Root,"enum-definition"),store=source+"-store",graph=Id("FirstBody");
        const string marker="$execution-enum:choose",body="node:choose",route="$route:choose:case:extra";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task<JsonObject> Current(Page p)=>Parse((await p.Eval(Page.State(graph,marker)+".saved.value")).S()).AsObject();
        async Task WaitMember(Page p,bool present)=>await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='extra')==="+(present?"true":"false")+"&&!"+Page.State(graph,marker)+".dirty&&!"+Page.State(graph,marker)+".pending");
        async Task Run(string output)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string stdout=receipt["stdout"].S();
                That(stdout.Contains(output,StringComparison.Ordinal)&&stdout.Contains("switch-after",StringComparison.Ordinal),"Native enum reapplication output: "+stdout);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        string? ordinaryTrace=null;long traceOffset=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await r.Wait(Page.State(graph,marker)+".input.disabled");
            await Monitor(p);await Monitor(q);
            ordinaryTrace=server.Trace;if(ordinaryTrace is not null)traceOffset=new FileInfo(ordinaryTrace).Length;
            var add=await Current(p);
            add["members"]!.AsArray().Add(new JsonObject{["id"]="extra",["name"]="Extra",["value"]=3});
            add["source"]="return Result.Extra;";
            string value=add.ToJsonString();
            await p.Input(graph,marker,value);await q.Input(graph,body,"return Result.No;");
            await Rebut(p,q,graph,marker,graph,marker,store);
            await q.Button(graph,body,"초안 취소");
            var invalid=add.DeepClone().AsObject();invalid["sourceHash"]=new string('0',64);
            await RejectSubmit(p,graph,marker,invalid.ToJsonString(),store,"Invalid field value");
            int before=Frames(store).Count;
            await q.Input(graph,body,"return Result.No;");
            await Consent(p,q,graph,marker,graph,marker);await WaitMember(p,true);await WaitMember(r,true);
            await q.Wait(Page.State(graph,body)+".dirty&&"+Page.State(graph,body)+".input.value==='return Result.No;'&&"+Page.State(graph,body)+".saved.value==='return Result.Extra;'");
            await q.Button(graph,body,"초안 취소");
            await r.Confirm(graph,body,"return Result.Extra;");
            That(Frames(store).Count==before+1,"Enum/body was not one transaction");
            await p.Confirm(graph,route,"$unconnected");
            await p.Input(graph,route,"no");await p.Button(graph,route);await p.Confirm(graph,route,"no");
            var remove=await Current(p);remove["members"]!.AsArray().RemoveAt(3);remove["source"]="return Result.Yes;";
            await p.Input(graph,marker,remove.ToJsonString());await RejectSubmit(p,graph,marker,remove.ToJsonString(),store,"Invalid field value");
            await p.Button(graph,marker,"초안 취소");
            await TargetOnly(p);Same(source,original);
        }
        if(ordinaryTrace is not null)
        {
            var lines=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(ordinaryTrace).AsSpan((int)traceOffset)).Split('\n');
            That(!lines.Any(line=>line.Contains(source+"/",StringComparison.Ordinal)||line.Contains(source+"\"",StringComparison.Ordinal)||
                line.Contains("execve(",StringComparison.Ordinal)||line.Contains("csc.dll",StringComparison.Ordinal)||
                line.Contains(".dll",StringComparison.Ordinal)&&line.Contains(tools.Root,StringComparison.Ordinal)),"Enum ordinary Save opened source or invoked compiler/project DLL");
        }
        await Run("switch-no");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Input(graph,route,"$unconnected");await p.Button(graph,route);await p.Confirm(graph,route,"$unconnected");
            var remove=await Current(p);remove["members"]!.AsArray().RemoveAt(3);remove["source"]="return Result.Yes;";
            await p.Input(graph,marker,remove.ToJsonString());await p.Button(graph,marker);await WaitMember(p,false);
            await p.Confirm(graph,body,"return Result.Yes;");
            await p.Wait("!"+Page.State(graph,route));
        }
        await Run("switch-yes");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            var changed=await Current(p);
            changed["members"]!.AsArray().Add(new JsonObject{["id"]="extra",["name"]="Different",["value"]=3});
            await p.Input(graph,marker,changed.ToJsonString());await RejectSubmit(p,graph,marker,changed.ToJsonString(),store,"Invalid field value");
            await p.Button(graph,marker,"초안 취소");
            await p.Button(graph,marker,"값 그룹 Undo 저장");await WaitMember(p,true);
            await p.Confirm(graph,body,"return Result.Extra;");await p.Confirm(graph,route,"$unconnected");
            await p.Input(graph,route,"no");await p.Button(graph,route);await p.Confirm(graph,route,"no");
            // Later source edits must invalidate the old body-restoring Undo.
            await p.Input(graph,body,"return Result.No;");await p.Button(graph,body);await p.Confirm(graph,body,"return Result.No;");
            await p.Wait(Page.State(graph,marker)+".dataUndo.disabled");
        }
        // Same-body reapplication is an explicit grouped touch, not an
        // inferred rebind. The native compiler is only invoked on Build.
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            var add=await Current(p);
            add["members"]!.AsArray().Add(new JsonObject{["id"]="spare",["name"]="Spare",["value"]=4});
            int before=Frames(store).Count;
            await p.Input(graph,marker,add.ToJsonString());await p.Button(graph,marker);
            await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='spare')&&!"+Page.State(graph,marker)+".pending");
            That(Frames(store).Count==before+1,"Explicit unchanged-body touch not committed");
            await p.Confirm(graph,body,"return Result.No;");
        }
        int goodRevision=Frames(store).Count;
        var good=await Build(store,goodRevision,digest,"portable");
        try
        {
            var goodFiles=Snapshot(good["output"].S());
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(graph);
                var remove=await Current(p);remove["members"]!.AsArray().RemoveAt(4);remove["source"]="return Result.Spare;";
                await p.Input(graph,marker,remove.ToJsonString());await p.Button(graph,marker);
                await p.Wait("!JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='spare')&&!"+Page.State(graph,marker)+".pending");
                await p.Confirm(graph,body,"return Result.Spare;");
            }
            int revision=Frames(store).Count;
            var inspection=await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest);
            That(inspection["executionEnums"]!.AsArray().Count==1,"Exact authored inspection omitted enum");
            var before=Snapshot(store);
            await tools.Refuse("--build-overlay-approved-test",store,revision.ToString(),digest,"portable");
            var failed=await tools.Command(tools.Dotnet,[tools.Dll,"--build-overlay-approved-test",store,revision.ToString(),digest,"portable",inspection["sourceApproval"].S()],timeout:180,useTemp:true);
            That(failed.Code!=0&&failed.Err.Contains("CS0117",StringComparison.Ordinal),"Removed member did not get native compiler diagnostic: "+failed.Err);
            Same(store,before);Same(good["output"].S(),goodFiles);
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(graph);
                await p.Button(graph,marker,"값 그룹 Undo 저장");
                await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='spare')&&!"+Page.State(graph,marker)+".pending");
                await p.Confirm(graph,body,"return Result.No;");
            }
        }
        finally{DeleteBuild(good,tools.BuildTemp);}
        await Run("switch-no");Same(source,original);
        pass("native execution enum stable member add/remove, explicit definition hash and authored body reapplication, connected removal and stale/member identity refusal, target-only draft rebuttal, grouped Undo after restart, actual Build/Run");
    }
}
