using System.Text.Json.Nodes;
using System.Text;
using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task NativeNodeContract()
    {
        await NodeInputsHome();
        string source=Path.Combine(tools.Root,"native-node-contract"),store=source+"-store",graph=Id("FirstBody");
        const string marker="$node-contract:yes",body="node:yes";
        const string beforeBody="Console.WriteLine(\"switch-yes\"); return;",nextBody="Console.WriteLine(\"typed-input=\"+amount); return;";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task<JsonObject> Current(Page p)=>Parse((await p.Eval(Page.State(graph,marker)+".saved.value")).S()).AsObject();
        async Task WaitCount(Page p,int count)=>await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).signature.args.length==="+count+"&&!"+Page.State(graph,marker)+".pending&&!"+Page.State(graph,marker)+".dirty");
        async Task VerifyRun(string required,string absent)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string output=receipt["stdout"].S();
                That(output.Contains(required,StringComparison.Ordinal)&&!output.Contains(absent,StringComparison.Ordinal)&&
                    output.Contains("switch-after",StringComparison.Ordinal),"Native node contract result differs: "+output);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await ExpandNativeContract(p,graph,marker);await p.Confirm(graph,body,beforeBody);await WaitCount(p,0);await r.Wait(Page.State(graph,marker)+".input.disabled");
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            var change=await Current(p);
            change["signature"]!["args"]!.AsArray().Add(new JsonObject{["name"]="amount",["type"]="int"});
            change["arguments"]!["amount"]=new JsonObject{["constant"]=7};change["source"]=nextBody;
            string next=change.ToJsonString();
            await p.Input(graph,marker,next);await q.Input(graph,body,"Console.WriteLine(\"peer-draft\"); return;");
            await Rebut(p,q,graph,marker,graph,marker,store);
            await q.Button(graph,body,"초안 취소");
            var invalid=change.DeepClone().AsObject();invalid["arguments"]!["amount"]!["constant"]=true;
            await RejectSubmit(p,graph,marker,invalid.ToJsonString(),store,"Invalid field value");
            int prior=Frames(store).Count;
            await p.Input(graph,marker,next);await p.Button(graph,marker);await WaitCount(p,1);await WaitCount(r,1);await p.Confirm(graph,body,nextBody);
            That(Frames(store).Count==prior+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Contract and explicit body were not one frame");
            await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            var lines=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset)).Split('\n');
            That(!lines.Any(line=>line.Contains(source+"/",StringComparison.Ordinal)||line.Contains(source+"\"",StringComparison.Ordinal)||
                line.Contains("execve(",StringComparison.Ordinal)||line.Contains("csc.dll",StringComparison.Ordinal)||
                line.Contains(".dll",StringComparison.Ordinal)&&line.Contains(tools.Root,StringComparison.Ordinal)),"Node contract ordinary Save opened source or invoked compiler/project DLL");
        }
        Directory.Move(source,source+"-offline");await VerifyRun("typed-input=7","switch-yes");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await WaitCount(p,1);
            await p.Button(graph,marker,"값 그룹 Undo 저장");await WaitCount(p,0);await p.Confirm(graph,body,beforeBody);
        }
        await VerifyRun("switch-yes","typed-input=7");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await WaitCount(p,0);
            await p.Button(graph,marker,"값 그룹 Undo 저장");await WaitCount(p,1);await p.Confirm(graph,body,nextBody);
            const string later="Console.WriteLine(\"later=\"+amount); return;";
            await p.Save(graph,body,later,later);await p.Wait(Page.State(graph,marker)+".dataUndo.disabled");
        }
        await VerifyRun("later=7","typed-input=7");Same(source+"-offline",original);
        pass("native explicit code-node typed input with constant binding, exact definition/body reapplication, target-only peer draft rebuttal, grouped Undo/redo, stale inverse refusal, restart and actual Build/Run");
    }

    async Task NodeInputsHome()
    {
        string source=Path.Combine(tools.Root,"node-inputs-home"),store=source+"-store",config=source+".json";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        string path=Directory.GetFiles(source,"no.node.json",SearchOption.AllDirectories).Single();
        var record=JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        record["helpers"]="private static void Other(){}";
        File.WriteAllText(path,record.ToJsonString());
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
        async Task<string> BuildAt(HomeHost host,Page p,int revision,bool fail=false)
        {
            int prior=host.Results;
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==revision,"Build received wrong revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            if(fail)
            {
                await p.Wait(job+".state==='failed'&&"+job+".message.includes('CS0103')");
                That(host.Results==prior,"Failed build replaced the last artifact");
                Console.WriteLine("INPUTS approved r"+revision+" CS0103, no new result");return "";
            }
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            return Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll");
        }
        const string marker="$node-contract:yes",target="node:yes";
        string State(string key)=>In(Page.State(graph,key));
        string f=State(marker),body=State(target),no=State("node:no"),other=State("node-helper:no");
        string Param(string k,string id="yes")=>Part(primary,"[data-node-inputs="+id+"] [data-parameter-"+k+"]");
        string value=Param("value"),name=Param("name"),kind=Param("type"),code=Param("body"),issue=Param("issue");
        async Task Expand(Page p,string id)
        {
            string details=Part(primary,"details[data-blueprint-advanced="+id+"]");
            await p.Wait(details+"?.offsetParent");
            if(!(await p.Eval(details+".open"))!.GetValue<bool>())await p.Click(details+".querySelector('summary')");
            await p.Wait(Param("name",id)+"?.offsetParent");
        }
        async Task Show(Page p)
        {
            await Find(p,graph);await Select(p,primary,"flow");
            await p.Click(Part(primary,"[data-branch-port='case:yes']"));
            await Expand(p,"yes");
            Console.WriteLine("INPUTS "+(await p.Eval(issue+".textContent")).S());
            await p.Wait(f+".input.hidden&&"+code+".value==="+body+".saved.value");
        }
        async Task Confirm(Page p,int revision,string sourceText,int count)
        {
            await p.Wait(model+".info.revision==="+revision+"&&!"+f+".dirty&&!"+f+".pending&&"+body+".saved.value==="+J(sourceText)+
                "&&"+code+".value==="+J(sourceText)+"&&JSON.parse("+f+".saved.value).signature.args.length==="+count);
            var entries=Frames(store);var changes=entries.Last().Commit["Changes"]!.AsArray();
            That(entries.Count==revision&&changes.Count==2&&changes.All(v=>v!["Target"]!["ObjectId"].S()==graph)
                &&changes.Select(v=>v!["Target"]!["FieldId"].S()).ToHashSet().SetEquals([marker,target]),"Wrong node group");
            Console.WriteLine("INPUTS exact pair r"+revision+" count="+count);
        }
        async Task Add(Page p,string id,string type,string literal,string text,int revision)
        {
            await p.Fill(name,id);await p.Fill(kind,type);await p.Fill(value,literal);await p.Fill(code,text);
            await p.Wait(f+".dirty&&!"+f+".save.disabled&&"+body+".input.value==="+body+".saved.value");
            That(Frames(store).Count==revision-1,"Input draft leaked");
            await p.Click(f+".save");await Confirm(p,revision,text,revision);
            var data=Parse((await p.Eval(f+".saved.value")).S());
            var arg=data["signature"]!["args"]![revision-1]!;
            That(arg["name"].S()==id&&arg["type"].S()==type&&
                data["arguments"]![id]!["constant"]!.ToJsonString()==(type=="string"?JsonValue.Create(literal)!.ToJsonString():literal),"Typed literal mismatch");
        }
        async Task Execute(string dll)
        {
            var proof=await tools.Command(tools.Dotnet,[dll],30,useTemp:true);
            That(proof.Code==0&&proof.Out.ReplaceLineEndings("\n").Contains("입력:-2147483648/False\nswitch-after",StringComparison.Ordinal),proof.Out+proof.Err);
            Console.WriteLine("INPUTS executed 입력:-2147483648/False → switch-after");
        }
        const string text1="Console.WriteLine(amount); return;";
        const string text2="Console.WriteLine(amount+\"/\"+flag); return;";
        const string text3="Console.WriteLine(title+amount+\"/\"+flag); return;";
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);
            await p.Click(Part(primary,"[data-branch-port='case:no']"));
            await p.Wait(other+".input.offsetParent&&!"+Part(primary,"[data-node-inputs=no]"));
            await p.Fill(no+".input","// another body");await p.Fill(other+".input","// another helper");
            await p.Click(Part(primary,"[data-branch-port='case:yes']"));
            await p.Fill(body+".input","// same cell draft");await p.Fill(name,"amount");await p.Fill(value,"7");await p.Fill(code,text1);
            await p.Wait(f+".save.disabled&&"+issue+".textContent.includes('겹치')");
            await p.Click(f+".reset");await p.Wait(body+".dirty&&"+body+".input.value==='// same cell draft'&&!"+f+".dirty");
            await p.Click(body+".reset");
            await p.Fill(name,"temporary");await p.Fill(value,"7");
            await p.Eval("(()=>{const c="+code+";c.focus();c.setSelectionRange(0,7,'backward')})()");
            await p.KeyPress("Tab","Tab",9);await p.Wait(code+".value.startsWith('    .Write')");
            await p.KeyPress("z","KeyZ",90,2);
            await p.Wait(code+".value==="+body+".saved.value&&"+code+".selectionDirection==='backward'&&"+value+".value==='7'");
            await p.Click(f+".reset");
            Console.WriteLine("INPUTS body undo preserves literal and selection");
            foreach(string bad in new[]{"한글","1x","calls","class","__fg_bad","fg_call_x",new string('a',33)})
            {
                await p.Fill(name,bad);await p.Fill(value,"1");await p.Wait(f+".save.disabled");
            }
            await p.Fill(name,"amount");
            foreach(string bad in new[]{"","true","-2147483649","2147483648","1.5","1e2"})
            {
                await p.Fill(value,bad);await p.Wait(f+".save.disabled&&"+issue+".textContent.includes('2147483647')");
            }
            await p.Fill(value,"2147483647");await p.Wait("!"+f+".save.disabled");
            await p.Fill(kind,"bool");await p.Wait(f+".save.disabled&&"+value+".value===''");
            await p.Fill(kind,"string");await p.Fill(value,new string('가',22000));await p.Wait(f+".save.disabled&&"+issue+".textContent.includes('64 KiB')");
            await p.Fill(value,"");await p.Wait("!"+f+".save.disabled");
            await p.Click(f+".reset");await p.Wait("!"+f+".dirty&&"+name+".value===''&&"+code+".value==="+body+".saved.value");
            That(Frames(store).Count==0&&host.Results==0,"Invalid or canceled input persisted");
            Console.WriteLine("INPUTS blocked same cell draft, invalid names, integer bounds/type, empty bool, UTF-8 limit; cancel r0");
            var view=await host.ParticipantReply("invite shared InputsView viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
            string readField=Page.Field(graph,marker);
            await reader.Wait(readField+".querySelector('[data-parameter-name]').disabled&&"+readField+".querySelector('[data-parameter-body]').disabled&&"+Page.State(graph,marker)+".save.disabled");
            await Add(p,"amount","int","-2147483648",text1,1);
            await reader.Wait(readField+".querySelector('[data-parameter-signature]').textContent.includes('amount')&&"+readField+".querySelector('[data-parameter-name]').disabled");
            await p.Fill(name,"amount");await p.Fill(value,"4");await p.Wait(f+".save.disabled&&"+issue+".textContent.includes('같은 이름')");
            await p.Click(f+".reset");
            await Expand(p,"after");
            await p.Fill(Param("name","after"),"amount");await p.Fill(Param("value","after"),"8");
            await p.Wait("!"+State("$node-contract:after")+".save.disabled&&!"+f+".dirty");
            await p.Click(State("$node-contract:after")+".reset");
            Console.WriteLine("INPUTS reader locked, duplicate blocked, same name in other cell independent");
            await Add(p,"flag","bool","false",text2,2);await Add(p,"title","string","입력:",text3,3);
            await p.Wait(no+".dirty&&"+other+".dirty&&"+no+".input.value==='// another body'&&"+other+".input.value==='// another helper'");
            That(host.Results==0,"Implicit Build");
            var dll=await BuildAt(host,p,3);await Execute(dll);
            string output=Path.GetDirectoryName(dll)!;
            var retained=Snapshot(output);
            string digest=retained[Path.GetFileName(dll)];
            await Add(p,"extra","int","0","MissingFromCell(); return;",4);
            await p.Wait(name+".disabled&&"+issue+".textContent.includes('네 개')");
            await BuildAt(host,p,4,true);
            Same(output,retained);
            Console.WriteLine("INPUTS unchanged output files "+retained.Count);
            await Execute(dll);Console.WriteLine("INPUTS unrelated body/helper preserved, four-input cap, retained DLL SHA256 "+digest);
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);await p.Wait(code+".value.includes('MissingFromCell')&&"+name+".disabled");
            await p.Click(f+".dataUndo");await Confirm(p,5,text3,3);
            await Execute(await BuildAt(host,p,5));
            await p.Eval(In("window.oldParam=document.querySelector('[data-node-inputs=yes] [data-parameter-name]');true"));
            var invite=await host.ParticipantReply("invite shared InputsWriter editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            string newer=text3+" // peer";
            await peer.Wait(Page.State(graph,target)+".input");
            await peer.Save(graph,target,newer,newer);
            await p.Wait(code+".value==="+J(newer)+"&&"+f+".dataUndo.disabled");
            await p.Eval(In("oldParam.value='stale';oldParam.dispatchEvent(new Event('input',{bubbles:true}));true"));
            await p.Wait("!"+f+".dirty&&"+name+".value===''&&"+code+".value==="+J(newer));
            That(Frames(store).Count==6,"Detached edit persisted");
            Console.WriteLine("INPUTS restart, group Undo, peer body changed, stale input and inverse blocked");
        }
        Same(source,original);
        pass("Home native code input names and typed constants, body group, sibling drafts, approval failure recovery and restart");
    }
}
