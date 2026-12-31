using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    static async Task ExpandNativeContract(Page p,string graph,string field)
    {
        string details=Page.Field(graph,field)+".closest('details[data-blueprint-advanced]')";
        await p.Wait(details+"!==null");
        if(!(await p.Eval(details+".open"))!.GetValue<bool>())await p.Click(details+".querySelector('summary')");
        await p.Wait(details+".open");
    }
    async Task InnerVisitHome()
    {
        string source=Path.Combine(tools.Root,"inner-visit-home"),store=source+"-store",config=source+".json";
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
            await p.Wait(model+".info.revision==="+revision);await p.Click(Q("#build"));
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
        const string marker="$inner-flow:yes",body="node:yes",child="node:yes/body";
        const string originalBody="Console.WriteLine(\"switch-yes\"); return;",newBody="Console.WriteLine(\"inside-edit\"); return;";
        string State(string k)=>In(Page.State(graph,k));
        string At(string s)=>Part(primary,s);
        string Jump(string k)=>At("[data-inner-open='"+k+"']");
        string Here(string k)=>At("[data-inner-at='"+k+"']");
        string Return(string k)=>At("[data-inner-crumb='"+k+"']");
        string SelectCell(string k)=>At("[data-cell-select='"+k+"']");
        string Fold(string k)=>At("[data-cell-collapse='"+k+"']");
        string Closed(string k)=>Fold(k)+".getAttribute('aria-expanded')==='false'";
        string m=State(marker),parent=State(body),inner=State(child),other=State("node:after"),panel=Body(primary),
            change=At("[data-inner-change=yes]"),dirty=other+".input",input=inner+".input";
        async Task Start(Page p){
            await Find(p,graph);await Select(p,primary,"flow");
            await p.Click(At("[data-branch-port='case:yes']"));await p.Wait(Jump("yes")+"?.offsetParent");
        }
        async Task Change(Page p,string value,int revision){
            await p.Click(change);await p.Fill(m+".input",value);
            That(Frames(store).Count==revision-1,"Transition selection wrote a frame");
            Console.WriteLine("INNER plan "+value+" "+await p.Eval("["+m+".input.value,"+m+".save.disabled,"+m+".availability.textContent]"));
            await p.Click(m+".save");await p.Wait(m+".saved.value==="+J(value)+"&&!"+m+".dirty&&!"+m+".pending&&"+model+".info.revision==="+revision);
            var entries=Frames(store);var changes=entries.Last().Commit["Changes"]!.AsArray();
            That(entries.Count==revision&&changes.Count==3&&changes.All(v=>v!["Target"]!["ObjectId"].S()==graph)&&
                changes.Select(v=>v!["Target"]!["FieldId"].S()).ToHashSet().SetEquals([marker,body,child]),"Inner group mismatch");
            await p.Wait(parent+".input.disabled==="+(value=="flow"?"true":"false")+"&&"+Jump("yes")+"?.offsetParent");
            Console.WriteLine("INNER r"+revision+" "+value+" marker, original and child in one frame");
        }
        async Task Execute(HomeHost host,Page p,int revision,string line){
            var proof=await tools.Command(tools.Dotnet,[await BuildAt(host,p,revision)],30,useTemp:true);
            string output=proof.Out.Trim().ReplaceLineEndings("\n");
            That(proof.Code==0&&output.Contains(line)&&!output.Contains(line=="inside-edit"?"switch-yes":"inside-edit")&&
                output.IndexOf(line,StringComparison.Ordinal)<output.IndexOf("switch-after",StringComparison.Ordinal),output+proof.Err);
            Console.WriteLine("INNER approved r"+revision+" "+output.Replace("\n"," / "));
        }
        async Task<double> Mark(Page p,string field,int y){
            await p.Eval("(()=>{const e="+field+";e.focus();e.setSelectionRange(3,10,'backward');"+panel+".scrollTop="+y+"})()");
            return (await p.Eval(panel+".scrollTop")).D();
        }
        string Returned(string field,double top)=>field+".matches(':focus')&&"+field+".selectionStart===3&&"+field+".selectionEnd===10&&"+
            field+".selectionDirection==='backward'&&Math.abs("+panel+".scrollTop-"+J(top)+")<2";
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Start(p);
            await p.Fill(dirty,"// keep parent draft");await p.Click(SelectCell("after"));await p.Click(Fold("yes"));
            var y=await Mark(p,dirty,123);
            await p.Click(Jump("yes"));await p.Wait(Here("yes")+"?.offsetParent&&"+parent+".input.matches(':focus')");
            await p.Fill(parent+".input","// transient body");await p.Click(Return("$root"));
            await p.Wait(Returned(dirty,y)+"&&"+Closed("yes")+"&&"+SelectCell("after")+".getAttribute('aria-pressed')==='true'&&"+parent+".dirty");
            await p.Click(Jump("yes"));await p.Click(parent+".reset");await p.Click(Return("$root"));
            await p.Click(change);await p.Fill(m+".input","flow");await p.Click(m+".reset");
            await p.Wait("!"+m+".dirty&&"+m+".input.value==='code'&&"+other+".dirty");
            That(Frames(store).Count==0&&host.Results==0,"Navigation or cancel wrote data");
            Console.WriteLine("INNER C# focus, cancel, parent range 3..10 at "+y+", selection and fold restored, zero frames/builds");
            await p.Eval(In("window.oldInner=document.querySelector('[data-inner-open=yes]');true"));
            await Change(p,"flow",1);
            await p.Eval(In("oldInner.click();true"));await p.Wait("!"+Here("yes")+"&&"+inner+".saved.value==="+J(originalBody));
            await p.Click(Jump("yes"));await p.Wait(Here("yes")+"?.offsetParent&&"+Jump("yes/body")+"?.offsetParent");
            Console.WriteLine("INNER captions "+await p.Eval("["+SelectCell("yes")+".textContent,"+SelectCell("yes/body")+".textContent]"));
            // The optional icon is a separate element before the actual caption.
            await p.Wait(SelectCell("yes")+".lastChild.nodeValue==='Yes route'&&"+SelectCell("yes/body")+".lastChild.nodeValue==='Yes route'");
            await p.Click(Return("$root"));await Change(p,"code",2);
            await p.Wait(parent+".saved.value==="+J(originalBody)+"&&"+inner+".input.disabled");
            await Execute(host,p,2,"switch-yes");
            await Change(p,"flow",3);await p.Wait(other+".dirty&&"+dirty+".value==='// keep parent draft'");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Start(p);
            await p.Wait(m+".saved.value==='flow'&&"+inner+".saved.value==="+J(originalBody));
            await p.Fill(dirty,"// separate outer draft");await p.Click(SelectCell("after"));
            if(!(await p.Eval(Closed("yes")))!.GetValue<bool>())await p.Click(Fold("yes"));
            var y=await Mark(p,dirty,101);await p.Click(Jump("yes"));await p.Click(Fold("yes/body"));
            await p.Click(Jump("yes/body"));await p.Wait(Here("yes/body")+"?.offsetParent&&"+input+".matches(':focus')");
            await p.Fill(input,newBody);var top=await Mark(p,input,175);
            await p.Click(Return("yes"));await p.Wait(Here("yes")+"?.offsetParent&&"+Closed("yes/body")+"&&"+inner+".dirty");
            await p.Click(Jump("yes/body"));await p.Wait(Returned(input,top)+"&&"+input+".value==="+J(newBody));
            await p.Click(Return("$root"));await p.Wait(Returned(dirty,y)+"&&"+Closed("yes")+"&&"+inner+".dirty");
            That(Frames(store).Count==3&&host.Results==0,"Nested navigation saved or built");
            Console.WriteLine("INNER restart and same caption yes vs yes/body, two drafts, subrange 3..10 at "+top+", root "+y);
            var view=await host.ParticipantReply("invite shared InnerViewer viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
            await reader.Click(Q("[data-branch-port='case:yes']"));
            await reader.Click(Q("[data-inner-open=yes]"));await reader.Click(Q("[data-inner-open='yes/body']"));
            await reader.Wait(Page.State(graph,child)+".input.disabled&&"+Page.State(graph,child)+".input.value==="+J(originalBody)+"&&"+Page.State(graph,marker)+".save.disabled");
            await reader.Eval("window.oldCrumb="+Q("[data-inner-crumb=yes]")+";true");
            await host.ParticipantReply("participant shared "+(await reader.Eval("chatParticipant")).S()+" revoke",true);
            await reader.Wait("!connected");await reader.Eval("oldCrumb.click()");await reader.Wait("!"+Q("[data-inner-at]"));
            await p.Click(Jump("yes"));await p.Click(SelectCell("yes/body"));
            if(!(await p.Eval(Closed("yes/body")))!.GetValue<bool>())await p.Click(Fold("yes/body"));
            await p.Eval(panel+".scrollTop=88");
            var subTop=(await p.Eval(panel+".scrollTop")).D();
            await p.Click(Return("$root"));await p.Wait(Closed("yes")+"&&"+SelectCell("after")+".getAttribute('aria-pressed')==='true'");
            await Mark(p,dirty,101);await p.Click(Jump("yes"));
            await p.Wait(Closed("yes/body")+"&&"+SelectCell("yes/body")+".getAttribute('aria-pressed')==='true'&&Math.abs("+panel+".scrollTop-"+J(subTop)+")<2");
            Console.WriteLine("INNER logic re-entry keeps nested selection, fold and offset "+subTop);
            await p.Click(Jump("yes/body"));await p.Click(inner+".save");
            await p.Wait(model+".info.revision===4&&!"+inner+".dirty&&"+inner+".saved.value==="+J(newBody));
            await p.Click(Return("$root"));await p.Wait(Returned(dirty,y)+"&&"+other+".dirty");
            await p.Click(change);await p.Fill(m+".input","code");
            await p.Wait(m+".save.disabled&&"+m+".section.textContent.includes('변경')");
            await p.Click(m+".reset");
            That(Frames(store).Count==4&&host.Results==0,"Unsafe inverse or implicit Build");
            Console.WriteLine("INNER read-only original, revoked breadcrumb inert, edited child blocked inverse, separate parent draft preserved");
            await Execute(host,p,4,"inside-edit");
        }
        Same(source,original);
        pass("Home inner logic and code breadcrumbs, independent drafts, cancel, grouped restore, restart, stale and approved execution");
    }
    public async Task NativeInnerFlow()
    {
        await InnerVisitHome();
        string source=Path.Combine(tools.Root,"native-inner-flow"),store=source+"-store",graph=Id("FirstBody");
        const string marker="$inner-flow:yes",body="node:yes",child="node:yes/body";
        const string originalBody="Console.WriteLine(\"switch-yes\"); return;",newBody="Console.WriteLine(\"inside-edit\"); return;";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Run(string expected,string absent)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string stdout=receipt["stdout"].S();
                That(stdout.Contains(expected,StringComparison.Ordinal)&&!stdout.Contains(absent,StringComparison.Ordinal)&&stdout.Contains("switch-after",StringComparison.Ordinal),
                    "Retained native flow execution differs: "+stdout);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        string nodeExpr=Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==='yes')";
        async Task CheckFlow(Page p,bool flow)
        {
            await p.Confirm(graph,marker,flow?"flow":"code");
            await p.Wait(nodeExpr+".kind==="+J(flow?"graph":"code"));
            if(flow)await p.Wait(nodeExpr+".graph.nodes.length===1&&"+nodeExpr+".graph.nodes[0].id==='body'&&"+nodeExpr+".retainedCode.definition.id==='yes'");
            await p.Wait(Page.State(graph,body)+".input.disabled==="+(flow?"true":"false"));
        }
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await ExpandNativeContract(p,graph,marker);await p.Confirm(graph,body,originalBody);await p.Confirm(graph,marker,"code");
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            await p.Input(graph,marker,"flow");await q.Input(graph,body,"Console.WriteLine(\"peer\"); return;");await q.Close(graph);
            int before=Frames(store).Count;await p.Button(graph,marker);
            try{await q.Wait("documents.get("+J(graph)+").fields.get("+J(body)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Inner flow state: "+(await p.Eval("({status:"+Page.State(graph,marker)+".state.textContent,dirty:"+Page.State(graph,marker)+".dirty,pending:Boolean("+Page.State(graph,marker)+".pending),requests:recorded.map(r=>r.path)})")),error);}
            await q.Open(graph);await q.Button(graph,body,"반박");await p.Wait(Pending(graph,marker));
            That(Frames(store).Count==before,"Retained flow partially committed");await q.Button(graph,body,"초안 취소");
            await p.Button(graph,marker);await CheckFlow(p,true);await p.Confirm(graph,child,originalBody);
            await r.Confirm(graph,child,originalBody);await r.Wait(Page.State(graph,child)+".input.disabled");
            var receipt=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(Frames(store).Count==before+1&&receipt.Count==3,"Retained definition and exact source/child were not one frame");
            await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            var lines=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset)).Split('\n');
            That(!lines.Any(line=>line.Contains(source+"/",StringComparison.Ordinal)||line.Contains(source+"\"",StringComparison.Ordinal)||
                line.Contains("execve(",StringComparison.Ordinal)||line.Contains("csc.dll",StringComparison.Ordinal)||
                line.Contains(".dll",StringComparison.Ordinal)&&line.Contains(tools.Root,StringComparison.Ordinal)),"Retained flow Save opened source or invoked compiler/project DLL");
        }
        Directory.Move(source,source+"-offline");await Run("switch-yes","inside-edit");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await CheckFlow(p,true);
            await p.Save(graph,marker,"code","code");await CheckFlow(p,false);await p.Confirm(graph,body,originalBody);
            await p.Wait(Page.State(graph,child)+".input.disabled");
        }
        await Run("switch-yes","inside-edit");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await CheckFlow(p,false);
            await p.Save(graph,marker,"flow","flow");await CheckFlow(p,true);await p.Confirm(graph,child,originalBody);
            await p.Save(graph,child,newBody,newBody);
            await p.Input(graph,marker,"code");await RejectSubmit(p,graph,marker,"code",store,"Invalid field value");
            await p.Confirm(graph,child,newBody);
        }
        await Run("inside-edit","switch-yes");Same(source+"-offline",original);
        pass("native existing C# action to retained internal flow, stable outer ID/edges and qualified child source, target-only closed draft rebuttal, grouped Undo/redo, child editing and stale inverse refused, original bytes and actual Build/Run");
    }
}
