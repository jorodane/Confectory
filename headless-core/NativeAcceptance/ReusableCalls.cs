using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task ReusableCalls()=>ReusableCalls(false);
    public Task InheritedCalls()=>ReusableCalls(true);
    public Task CreatePublicCall()=>ReusableCalls(false,true);
    async Task ReusableCalls(bool inherited,bool create=false)
    {
        string source=Path.Combine(tools.Root,create?"create-public-call":inherited?"inherited-calls":"reusable-calls"),store=source+"-store",config=source+".json";
        await tools.Emit(source);
        string graph=Id("FirstBody"),app=Id("Bonus"),library="Integrated.Lib::Bonus",wrong="Integrated.Lib::Wrong";
        void Replace(string path,string a,string b)=>Write(source,path,File.ReadAllText(Path.Combine(source,path)).Replace(a,b));
        Replace("lib/pack.cpack","}", "element Bonus function \"bonus.celem\"; element BonusBody implementation \"bonus-body.celem\"; "+
            "element Wrong function \"wrong.celem\"; element WrongBody implementation \"wrong-body.celem\"; }");
        foreach(var (id,file,type,body) in new[]{(app,"bonus","int","Console.WriteLine(\"app=\"+n); return n+2;"),
            (library,"lib/bonus","int","Console.WriteLine(\"lib=\"+n); return n+10;"),(wrong,"lib/wrong","bool","return n>0;")})
        {
            Write(source,file+".celem",$"function {id} (int n) -> {type} {{ provide {id} with {id}Body; }}");
            Write(source,file+"-body.celem",$"implementation {id}Body for {id} (int n) -> {type} {{ body common \"{Path.GetFileName(file)}.csbody\"; }}");
            Write(source,file+".csbody",body);
        }
        Append(source,"project.cproj","""
            element Tools category "tools.celem";
            element Bonuses category "bonuses.celem";
            always Integrated.App::Tools; always Integrated.App::Bonuses;
            """);
        Write(source,"tools.celem","category Integrated.App::Tools { value editorBrowserGroup = \"feature\"; }");
        Write(source,"bonuses.celem","category Integrated.App::Bonuses { value editorBrowserGroup = \"feature\"; value editorFolder = \"Integrated.App::Tools\"; }");
        Replace("bonus.celem","}", "value editorFolder = \"Integrated.App::Bonuses\"; }");
        Replace("start-body.celem","as Bonus ()","as Bonus (int)");
        Write(source,"start.csbody","Console.WriteLine(\"first=\"+calls.First.Invoke()); return 0;");
        string leaf=Id("BonusLeaf"),parent=app+"Body";
        if(inherited)
        {
            Append(source,"project.cproj","""
                target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;
                element BonusLeaf implementation "leaf.celem";
                """);
            Write(source,"bonus.celem",$"function {app} (int n) -> int {{ provide {app} with {leaf}; }}");
            Write(source,"leaf.celem",$"implementation {leaf} for {app} (int n) -> int extends {parent} {{ }}");
            Append(source,"bonus-body.celem","body windows \"bonus-win.csbody\";");
            Write(source,"bonus-win.csbody","Console.WriteLine(\"app=\"+(n+20)); return n+20;");
        }
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Calls",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        const string model="editors.get('shared')",slot="insert:after:exit:return";
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string F(string key)=>Page.State(graph,key);
        string Part(string key,string css)=>In(Page.Field(graph,key)+"?.querySelector("+J(css)+")");
        string card="windows.get("+J(graph)+")?.card",root=F("group")+".saved.graph";
        string InCard(string css)=>In(card+".querySelector("+J(css)+")");
        string Next(string id)=>In(root+".edges.find(e=>e.from==="+J(id)+"&&e.port==='next')?.to");
        string key="",consumer="",arg="",link=Part(slot,"[data-call-link]");
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2200,1160);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=shared]"));await p.Wait(model+"?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
            await p.Fill(E("#catalog-search"),"FirstBody");await p.Click(E("[data-browse-id='"+graph+"']"));
            await p.Wait(InCard("[data-document-section=reusable]"));
            return p;
        }
        async Task Save(Page p,string name,int revision)
        {
            await p.Click(In(F(name)+".save"));
            await p.Wait(In("!"+F(name)+".pending"));
            That((await p.Eval(In("!"+F(name)+".dirty")))!.GetValue<bool>(),"Save r"+revision+" rejected "+await p.Eval(In(F(name)+".state.textContent")));
            await p.Wait(model+".info.revision==="+revision);
            That(Frames(store).Count==revision,"Each edit needs one confirmed frame");
            Console.WriteLine("Confirmed r"+revision);
        }
        async Task CheckLink(Page p,string feature)
        {
            await p.Wait(In(root+".nodes.find(n=>n.id==="+J(key)+")?.feature==="+J(feature)));
            await p.Wait(Next("after")+"==="+J(key)+"&&"+Next(key)+"==="+J(consumer));
            await p.Wait(In(F(arg)+".saved.value.node==="+J(key))+"&&"+link+".value==="+J(feature));
        }
        async Task<string> BuildAndRun(HomeHost host,Page p,int revision,string first,string? second,string target="portable",bool execute=false,string[]? extra=null)
        {
            await p.Fill(Q("#run-target"),target);
            await p.Wait(Q("#run-target")+".value==="+J(target));
            await p.Click(Q(execute?"#run":"#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==revision,"Build revision mismatch");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            if(execute){
                await p.Wait("jobLogs.get("+J(jobId)+")?.includes("+J(first)+")");
                Console.WriteLine("BODY Home Run r"+revision+" "+target+" "+first);
            }
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll")],30,useTemp:true);
            var calls=proof.Out.ReplaceLineEndings("\n").Split('\n').Where(line=>line.StartsWith("app=")||line.StartsWith("lib=")).ToArray();
            That(proof.Code==0&&calls.SequenceEqual((second==null?new[]{first}:new[]{first,second}).Concat(extra??[])),"Wrong call chain "+proof.Out+proof.Err);
            Console.WriteLine("Approved r"+revision+" "+target+" "+string.Join(" → ",calls));
            return Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll");
        }
        async Task Diagnostic(Page p)
        {
            Console.WriteLine("Call state "+await p.Eval(In("JSON.stringify({status:$('status').textContent,rejected:window.rejected,active:activePanel,editors:[...windows.values()].map(r=>[r.id,r.pages?.current,r.entry?.document?.provider]),slot:"+F(slot)+"?.state.textContent,link:"+F(slot)+"?.canRelink})")));
        }
        if(create)
        {
            string caller=Id("StartBody"),made=Id("Wrong"),decl=Page.State(caller,"function:new"),other=Page.State(caller,"body:common");
            string Form(string sub)=>In(decl+"?.section.querySelector("+J(sub)+")");
            string name=Form("[data-part=function-name]"),code=Form("[data-part=function-source]"),place=Form("[data-place-created='"+made+"']");
            string add=E("#window-popup [data-new-public-call]"),pick=Part(slot,"[data-pick-call]");
            const string body="Console.WriteLine(\"app=\"+(n+31)); return n+31;";
            async Task Start(Page p){
                await p.Eval(pick+".scrollIntoView({block:'center'})");await p.Click(pick);
                await p.Click(E("#window-popup [data-function-category=public]"));await p.Wait(add);
                await p.Click(add);await p.Wait(In(decl+"?.functionForm?.name.matches(':focus')"));
                await p.Wait(Form("[data-part=function-kind]")+".value==='unbound'&&"+Form("[data-part=function-pack]")+".disabled");
            }
            async Task ToggleCall(Page p,bool enabled,int revision){
                string presence="cell:presence:"+key;
                await p.Wait(In(F(presence)+"?.input"));
                await p.Fill(In(F(presence)+".input"),enabled?"true":"false");await Save(p,presence,revision);
                await p.Wait(Next("after")+"==="+J(enabled?key:"exit:return"));
            }
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var p=await Open(host))
            {
                try{
                    var view=await host.ParticipantReply("invite shared Reader viewer",true);
                    await using var reader=await browser.NewPage(host.Url+"project/shared/");
                    await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");
                    foreach(var item in new[]{(graph,slot),(caller,"function:create-unbound:Wrong")})
                        That((await ApiResult(reader,"/project/shared/api/propose",new{id=item.Item1,field=item.Item2,version=0}))[0].I()==403,"Viewer could propose "+item.Item2);
                    await Start(p);
                    await p.Fill(name,"Bonus");await p.Fill(code,body);
                    await p.Wait(In(decl+".save.disabled")+"&&"+Form("[data-call-creation]")+".textContent.includes('이미')");
                    await p.Click(In(decl+".reset"));await p.Wait(In("activePanel==="+J(graph)+"&&!"+F(slot)+".dirty&&!"+decl+".dirty"));
                    await p.Fill(In(other+".input"),"return 900;");
                    await Start(p);await p.Fill(name,"Wrong");
                    await p.Fill(Form("[data-parameter-name='0']"),"n");
                    await p.Fill(Form("[data-parameter-name='1']"),"n");await p.Fill(code,body);
                    await p.Wait(In(decl+".save.disabled"));await p.Fill(Form("[data-parameter-name='1']"),"");
                    That(Frames(store).Count==0&&host.Results==0,"Navigation or cancel saved");
                    Console.WriteLine("CREATE viewer 403, duplicate project name / parameter blocked, cancel no write");
                    await p.Click(In(decl+".save"));await p.Wait(model+".info.revision===1&&"+place);
                    await p.Wait(In("windows.get("+J(graph)+").callCatalog.some(c=>c.id==="+J(made)+")&&catalogEntries.has("+J(made)+")"));
                    await p.Wait(In("!"+decl+".dirty&&!"+F(slot)+".dirty&&!windows.get("+J(caller)+").fields.has('import:Wrong')"));
                    That(Frames(store).Count==1&&host.Results==0,"Declaration and call must be separate");
                    Console.WriteLine("CREATE r1 exact ProjectPack function saved, no entry import or call");
                    // A later edit on the same edge must win over the pending return action.
                    await p.Fill(In(F(slot)+".input"),"return 77;");
                    await p.Click(place);
                    await p.Wait(Form("[data-call-creation]")+".textContent.includes('바뀌었습니다')&&"+In(F(slot)+".dirty&&"+F(slot)+".input.value==='return 77;'"));
                    await p.Click(In(F(slot)+".reset"));
                    That(Frames(store).Count==1,"Stale placement persisted a change");
                    Console.WriteLine("CREATE stale placement refused with current edge text intact");
                    await p.Click(place);
                    await p.Wait(In(F(slot)+".dirty&&"+F(slot)+".compoundForm.callee.value==="+J(made)));
                    await p.Fill(Part(slot,"[data-arg-value=n]"),"8");
                    await p.Wait(In(other+".dirty&&"+other+".input.value==='return 900;'"));
                    That(Frames(store).Count==1,"Call draft saved itself");
                    await Save(p,slot,2);
                    await p.Wait(Next("after")+"!=='exit:return'&&"+link+".value==="+J(made));
                    key=(await p.Eval(Next("after"))).S();
                    await p.Wait(Part(slot,"[data-call-link] option[value='"+wrong+"']")+".disabled");
                    await p.Wait(In(other+".dirty&&"+other+".input.value==='return 900;'"));
                    That(host.Results==0,"Unapproved compilation");
                    await BuildAndRun(host,p,2,"app=39",null,execute:true);Same(source,original);
                }catch{
                    Console.WriteLine("CREATE diagnostic "+await p.Eval(In("JSON.stringify({anchor:projectFunctionAnchor(),note:document.querySelector('[data-call-creation]')?.textContent,state:"+decl+"?.state.textContent,slot:"+F(slot)+".state.textContent})")));
                    await Diagnostic(p);throw;
                }
            }
            string instances=source+"-instances";
            var homeConfig=Parse(File.ReadAllText(config));homeConfig["mcpInstances"]=instances;
            File.WriteAllText(config,homeConfig.ToJsonString());
            var adapterBuild=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers"]);
            That(adapterBuild.Code==0,"Adapter build failed "+adapterBuild.Err);
            string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
            await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
            await using(var p=await Open(host))
            {
                try{
                    await p.Wait(Next("after")+"==="+J(key)+"&&"+link+".value==="+J(made));
                    await p.Wait(In(F("arg:"+key+":n")+".saved.value.constant===8"));
                    await ToggleCall(p,false,3);await ToggleCall(p,true,4);
                    await p.Wait(link+".value==="+J(made));
                    await BuildAndRun(host,p,4,"app=39",null);
                    Console.WriteLine("CREATE restart, remove and Undo exact call with original argument");
                    string edge="insert:"+key+":exit:return",measure=Id("Measure");
                    string toolbar=InCard("[data-place-function]"),target=Form("[data-place-created='"+measure+"']");
                    await p.Click(toolbar);await p.Click(E("#window-popup [data-function-category=public]"));await p.Click(add);
                    await p.Wait(name+"?.matches(':focus')");
                    await p.Fill(name,"Measure");await p.Fill(Form("[data-parameter-name='0']"),"n");
                    await p.Fill(code,"Console.WriteLine(\"lib=\"+(n+4)); return n+4;");
                    await p.Click(In(decl+".save"));await p.Wait(model+".info.revision===5&&"+target);
                    await p.Wait(In("windows.get("+J(graph)+").callCatalog.some(c=>c.id==="+J(measure)+")&&catalogEntries.has("+J(measure)+")"));
                    await p.Click(target);
                    string destinations=InCard("[data-placement-options] select");
                    await p.Wait(destinations+"?.options.length>1&&"+toolbar+".dataset.placing==="+J(measure));
                    await p.Fill(destinations,edge);
                    await p.Wait(destinations+".value==="+J(edge)+"&&!"+In(F(edge)+".dirty"));
                    That(Frames(store).Count==5,"Selecting the destination must not insert or save");
                    await p.Click(InCard("[data-placement-options] button"));
                    string binding=Part(edge,"[data-arg-binding=n]");
                    await p.Wait(In(F(edge)+".compoundForm.callee.value==="+J(measure)));
                    // Primitive returns of inserted cells become available only on confirmed calls.
                    await p.Wait("![..."+binding+".options].some(o=>o.value==="+J("node:"+key)+")");
                    await p.Fill(Part(edge,"[data-arg-value=n]"),"1");
                    await Save(p,edge,6);
                    await p.Wait(Next(key)+"!=='exit:return'");
                    string invoked=(await p.Eval(Next(key))).S();
                    string pin=InCard("[data-cell-id='"+key+"'] [data-output-pin=return]");
                    string argument="arg:"+invoked+":n";
                    await p.Wait(In(F(argument)+"?.saved.value.constant===1"));
                    await p.Eval(pin+".scrollIntoView({block:'center'})");
                    await FlowPointer(p,pin,"public function return");
                    var filter=E("#window-popup input[type=search]");
                    var destination=E("#window-popup [data-binding-field='"+argument+"']");
                    await p.Fill(filter,"missing");
                    await p.Wait(destination+".hidden");
                    await p.Fill(filter,"measure");
                    await p.Wait("!"+destination+".hidden&&"+destination+".textContent.includes('Measure')");
                    await p.Capture(Path.Combine(tools.Evidence,"ports-cell.png"));
                    await FlowPointer(p,destination,"Measure input");
                    That(Frames(store).Count==6,"Choosing the return pin must not publish");
                    await Save(p,argument,7);
                    await p.Wait(In(F(argument)+".saved.value.node==="+J(key)));
                    await BuildAndRun(host,p,7,"app=39","lib=43",execute:true);
                    Console.WriteLine("CREATE toolbar selected exact compatible edge, supplied first call output to second function");
                    await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:McpEnvironment()));
                    await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
                    await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
                    await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!==null");
                    await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
                    const string projectId="shared";
                    async Task<string> Scope()=>(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
                    string scopeId=await Scope();
                    var results=await client.Tool("workspace_list",new{scopeId,projectId,wiring="mEaSuRe"});
                    Console.WriteLine("WIRING matched "+results["matches"]!.AsArray().Count+" script inputs by function name");
                    var found=results["matches"]!.AsArray().Single(x=>x!["function"].S()==measure&&x["name"].S()=="n")!;
                    string id=found["id"].S(),pinField=found["field"].S();
                    That(id==graph&&pinField==argument&&found["kind"].S()=="argument","Wrong script occurrence");
                    await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField,bindingRevision=7,pinValue=new{constant=11}},true);
                    await p.Click(Q("#mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                    await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
                    scopeId=await Scope();
                    await p.Click(Q("#mcp-toggle"));
                    var spec=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField,bindingRevision=7});
                    That(spec["pin"]!["value"]!["node"].S()==key&&spec["canPropose"]!.GetValue<bool>(),"Input origin missing");
                    await p.Fill(E("#catalog-search"),"Measure");
                    var hit=E("[data-finder-call='"+graph+"'][data-script-pin='"+argument+"']");
                    await p.Wait(hit);await FlowPointer(p,hit,"script input");
                    await p.Wait(In(F(argument)+".bindingForm.choice===document.activeElement"));
                    await p.Capture(Path.Combine(tools.Evidence,"script-wiring.png"));
                    await p.Fill(In(F(argument)+".bindingForm.choice"),"constant");
                    await p.Fill(In(F(argument)+".input"),"11");await Save(p,argument,8);
                    await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField,bindingRevision=7},true);
                    foreach(object wrongSource in new object[]{new{node=invoked},new{node="missing"},new{constant=true},new{input="missing"},new{local="missing"},new{node=key,constant=1}})
                        await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField,bindingRevision=8,pinValue=wrongSource},true);
                    var options=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField,bindingRevision=8});
                    var reconnect=options["options"]!.AsArray().Single(o=>o!["sourceCell"]?.GetValue<string>()==key)!["pinValue"]!;
                    var preview=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField,bindingRevision=8,pinValue=reconnect});
                    var proposal=preview["proposal"]!;
                    That(preview["pin"]!["value"]!["constant"].I()==11&&preview["options"]!.AsArray().Any(o=>o!["key"].S()=="node:"+key)
                        &&Frames(store).Count==8,"Typed pin preview changed the project");
                    await client.Tool("workspace_stage",new{scopeId,projectId,revision=8,changes=new[]{new{id,field=pinField,version=0,value=new{node=key}}}},true);
                    var task=(await client.Tool("workspace_stage",new{scopeId,projectId,revision=8,changes=proposal["changes"]}))["task"].S();
                    await p.Click(Q("#mcp-toggle"));await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                    await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
                    await p.Fill(Q("#mcp-proposals"),task);
                    await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.native");
                    await p.Wait(Q("#worker-group-review")+".textContent.includes('Measure')");
                    That(Frames(store).Count==8,"Proposal saved before review");
                    await p.Capture(Path.Combine(tools.Evidence,"script-review.png"));
                    await p.PointerClick(Q("#worker-approve"));await p.Wait(model+".info.revision===9");
                    await p.Wait(In(F(argument)+".saved.value.node==="+J(key)));
                    var current=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField,bindingRevision=9});
                    That(current["pin"]!["value"]!["node"].S()==key&&Frames(store).Count==9&&
                        Frames(store).Last().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp","Missing reviewed link");
                    await BuildAndRun(host,p,9,"app=39","lib=43",execute:true);
                    string upstream="arg:"+key+":n";
                    async Task Draft(string field,string number){
                        await p.Fill(In(F(field)+".bindingForm.choice"),"constant");
                        await p.Fill(In(F(field)+".input"),number);
                        await p.Wait(In(F(field)+".dirty"));
                    }
                    async Task Undo(int revision){
                        await p.Click(In("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                        string undo=E("[data-pin-undo='"+revision+"']");
                        await p.Wait(undo);await p.Click(undo);
                        await p.Wait(model+".info.revision==="+(revision+1));
                        await p.Wait(In(F(upstream)+".saved.value.constant===8&&"+F(argument)+".saved.value.node==="+J(key)));
                        That(Frames(store).Count==revision+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Partial inverse");
                        await p.Click(E("#history-toggle"));
                    }
                    await Draft(upstream,"14");await Draft(argument,"19");
                    await p.Click(E("[data-pin-save='"+argument+"']"));
                    await p.Wait(E("[data-pin-confirm]")+"?.disabled===false");
                    await p.Capture(Path.Combine(tools.Evidence,"pin-batch.png"));
                    await FlowPointer(p,E("[data-pin-confirm]"),"pin batch");
                    await p.Wait(model+".info.revision===10");
                    await p.Wait(In("!"+F(upstream)+".dirty&&!"+F(argument)+".dirty&&"+F(argument)+".saved.value.constant===19"));
                    That(Frames(store).Count==10&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Owner did not save together");
                    await Undo(10);
                    Console.WriteLine("WIRING two direct pin edits, one journal frame and whole Undo");
                    var changes=new List<object>();
                    foreach(string targetPin in new[]{upstream,argument}){
                        var item=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=targetPin,bindingRevision=11,pinValue=new{constant=20}});
                        changes.Add(item["proposal"]!["changes"]![0]!);
                    }
                    await client.Tool("workspace_stage",new{scopeId,projectId,revision=11,changes=new[]{changes[0],changes[0]}},true);
                    await client.Tool("workspace_stage",new{scopeId,projectId,revision=11,changes=new object[]{changes[0],new{id,field=argument,version=0,value=new{constant=2}}}},true);
                    That(Frames(store).Count==11,"Rejected bundle committed");
                    string batch=(await client.Tool("workspace_stage",new{scopeId,projectId,revision=11,changes}))["task"].S();
                    await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                    await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(batch)+")");
                    await p.Fill(Q("#mcp-proposals"),batch);
                    await OpenFreshReview(p,"mcp-review-open",batch,model+".workerReview.native");
                    await Draft(argument,"22");await p.Click(Q("#worker-approve"));
                    await p.Wait(In(F(argument)+".dirty&&"+F(argument)+".input.value==='22'"));
                    That(Frames(store).Count==11,"Review overwrote local pin");
                    await p.Click(In(F(argument)+".reset"));
                    await p.Click(Q("#worker-approve"));await p.Wait(model+".info.revision===12");
                    await p.Wait(In(F(upstream)+".saved.value.constant===20&&"+F(argument)+".saved.value.constant===20"));
                    That(Frames(store).Count==12&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Partial MCP commit");
                    await BuildAndRun(host,p,12,"app=51","lib=24",execute:true);
                    await Undo(12);
                    string outer="insert:"+invoked+":exit:return";
                    await p.Fill(Part(outer,"[data-part=insert-kind]"),"compound");
                    await p.Fill(Part(outer,"[data-part=compound-first]"),"return;");
                    await p.Fill(Part(outer,"[data-part=compound-second]"),"return;");
                    await Save(p,outer,14);
                    await p.Wait(Next(invoked)+"!=='exit:return'");
                    string compoundId=(await p.Eval(Next(invoked))).S();
                    async Task<string> Child(string from,string fn,int revision){
                        string link="insert:"+compoundId+"/"+from+":"+compoundId+"/second";
                        await p.Wait(Part(link,"[data-part=insert-kind]"));
                        await p.Fill(Part(link,"[data-part=insert-kind]"),"call");
                        await p.Fill(Part(link,"[data-part=call-feature]"),fn);
                        await p.Fill(Part(link,"[data-arg-value=n]"),"1");
                        await Save(p,link,revision);
                        string next=In(root+".nodes.find(n=>n.id==="+J(compoundId)+").graph.edges.find(e=>e.from==="+J(from)+").to");
                        await p.Wait(next+"!=='second'");
                        return (await p.Eval(next)).S();
                    }
                    string a=await Child("first",made,15),b=await Child(a,measure,16);
                    string childPin="arg:"+compoundId+"/"+b+":n",firstPin="arg:"+compoundId+"/"+a+":n";
                    var child=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=childPin,bindingRevision=16});
                    var nestedSource=child["options"]!.AsArray().Single(o=>o!["sourceCell"]?.ToString()==compoundId+"/"+a)!["pinValue"]!;
                    That(child["frame"].S()==compoundId&&nestedSource["node"].S()==a,"Nested output lost frame");
                    await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=childPin,bindingRevision=16,pinValue=new{node=key}},true);
                    var priorPin=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=firstPin,bindingRevision=16,pinValue=new{constant=7}});
                    var nextPin=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=childPin,bindingRevision=16,pinValue=nestedSource});
                    var nested=(await client.Tool("workspace_stage",new{scopeId,projectId,revision=16,changes=new[]{
                        priorPin["proposal"]!["changes"]![0],nextPin["proposal"]!["changes"]![0]}}))["task"].S();
                    await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                    await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(nested)+")");
                    await p.Fill(Q("#mcp-proposals"),nested);
                    await OpenFreshReview(p,"mcp-review-open",nested,model+".workerReview.native");
                    await p.PointerClick(Q("#worker-approve"));await p.Wait(model+".info.revision===17");
                    await p.Wait(In(F(childPin)+".saved.value.node==="+J(a)));
                    await BuildAndRun(host,p,17,"app=39","lib=43",execute:true,extra:["app=38","lib=42"]);
                    await Undo(17);
                    await p.Wait(In(F(childPin)+".saved.value.constant===1&&"+F(firstPin)+".saved.value.constant===1"));
                    var groupPresence="cell:presence:"+compoundId;
                    await p.Fill(In(F(groupPresence)+".input"),"false");await Save(p,groupPresence,19);
                    await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=childPin,bindingRevision=19},true);
                    await ReviewPanel(p,false);
                    await FlowPointer(p,pin,"name the return");
                    await FlowPointer(p,E("#window-popup [data-output-create-local]"),"output declaration");
                    const string declaration="$local-new";
                    var title=Part(declaration,"[data-local-name]");
                    await p.Wait(title+".matches(':focus')&&"+Part(declaration,"[data-local-type]")+".disabled");
                    await p.Fill(title,"DraftTotal");
                    string local=(await p.Eval(In("JSON.parse("+F(declaration)+".input.value).id"))).S();
                    string sourcePin="$local-binding:"+local,rename="$local-title:"+local,exists="$local-presence:"+local;
                    async Task<System.Text.Json.Nodes.JsonArray> FindLocal(string text)=>(await client.Tool("workspace_list",new{scopeId,projectId,wiring=text}))["matches"]!.AsArray();
                    That((await FindLocal("DraftTotal")).Count==0&&Frames(store).Count==19,"Private output exposed");
                    await p.Capture(Path.Combine(tools.Evidence,"output-declaration.png"));
                    await Save(p,declaration,20);
                    await p.Wait(In(F(sourcePin)+"?.saved.value.node==="+J(key)));
                    await p.Fill(In(F(rename)+".input"),"SavedTotal");await Save(p,rename,21);
                    await p.Wait(pin+".textContent.includes('SavedTotal')");
                    That((await FindLocal("SavedTotal")).Any(hit=>hit!["field"].S()==sourcePin),"Missing named local in MCP");
                    await p.Fill(In(F(exists)+".input"),"false");await Save(p,exists,22);
                    await p.Wait("!"+pin+".textContent.includes('SavedTotal')");
                    await p.Fill(In(F(exists)+".input"),"true");await Save(p,exists,23);
                    var choices=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=argument,bindingRevision=23});
                    var localOption=choices["options"]!.AsArray().Single(o=>o!["pinValue"]?["local"]?.ToString()==local);
                    That(localOption!["label"].S().Contains("SavedTotal"),"Local name lost on Undo");
                    await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField="arg:"+key+":n",bindingRevision=23,pinValue=new{local}},true);
                    await p.Fill(In(F(argument)+".bindingForm.choice"),"local:"+local);await Save(p,argument,24);
                    await p.Wait(In(F(argument)+".saved.value.local==="+J(local)));
                    Console.WriteLine("LOCAL return storage created r20, rename r21, remove and Undo r23, earlier read refused, Measure connected r24");
                    await FlowPointer(p,pin,"saved output");
                    await p.Capture(Path.Combine(tools.Evidence,"output-detach.png"));
                    await FlowPointer(p,E("#window-popup [data-output-store=none]"),"detach named storage");
                    await p.Wait(In(F(sourcePin)+".dirty&&"+F(argument)+".saved.value.local==="+J(local)));
                    That(Frames(store).Count==24,"Detach published a draft");
                    await Save(p,sourcePin,25);
                    await p.Wait(In(root+".locals.some(v=>v.id==="+J(local)+"&&v.initial?.constant===0&&!v.source)"));
                    await BuildAndRun(host,p,25,"app=39","lib=4",execute:true);
                    var rebind=await client.Tool("workspace_inspect",new{scopeId,projectId,id,pinField=sourcePin,bindingRevision=25,pinValue=new{node=key}});
                    var reconnectTask=(await client.Tool("workspace_stage",new{scopeId,projectId,revision=25,changes=rebind["proposal"]!["changes"]}))["task"].S();
                    await ReviewPanel(p,true);
                    await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                    await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(reconnectTask)+")");
                    await p.Fill(Q("#mcp-proposals"),reconnectTask);
                    await OpenFreshReview(p,"mcp-review-open",reconnectTask,model+".workerReview.native");
                    That(Frames(store).Count==25,"Rebind before approval");
                    await p.PointerClick(Q("#worker-approve"));await p.Wait(model+".info.revision===26");
                    await p.Wait(In(F(sourcePin)+".saved.value.node==="+J(key)+"&&"+F(argument)+".saved.value.local==="+J(local)));
                    Console.WriteLine("WIRING detached direct r25, retained local and call, MCP reconnect after review r26");
                    Console.WriteLine("WIRING nested output to sibling, rejected outer producer, executed pair, whole Undo and inactive subtree refused");
                    Console.WriteLine("WIRING two reviewed MCP inputs, stale and duplicate rejected, local conflict retained, Undo as one");
                    Console.WriteLine("WIRING Finder to typed input, owner Save 11, stale and invalid sources rejected, reviewed previous return, saved one pin");
                    Same(source,original);
                }catch{await Diagnostic(p);throw;}
            }
            await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
            await using(var p=await Open(host)){
                await p.Wait(model+".info.revision===26");
                await p.Wait(In(root+".locals.some(v=>v.name==='SavedTotal'&&v.source&&!v.initial)"));
                await BuildAndRun(host,p,26,"app=39","lib=43",execute:true);
            }
            pass("Home public creation from execution edge, separate declaration and call, explicit Run, restart and call Undo");
            return;
        }
        if(inherited)
        {
            const string win="body:windows",presence="$body-presence:windows";
            string Panel(string selector)=>InCard("[data-document-panel=reusable] "+selector);
            string Pick(string id)=>Panel("[data-reusable-add='"+id+"']");
            string Provider()=>Panel("[data-call-provider='"+app+"']");
            string Jump(string field)=>In("windows.get("+J(leaf)+")?.card.querySelector("+J("[data-document-target='"+field+"']")+")");
            string Body(string field)=>Page.State(leaf,field);
            string WinOwner(string id)=>In("catalogEntries.get("+J(app)+")?.document.variants.some(v=>v.target==='windows'&&v.owner==="+J(id)+")");
            async Task Browse(Page p){
                await p.Click(InCard("[data-document-section=reusable]"));await p.Fill(Panel("input[type=search]"),"Bonus");
                await p.Wait(Pick(app)+"&&"+Pick(library)+"&&"+Provider());
            }
            async Task Submit(Page p,string field,string value,int revision){
                await p.Fill(In(Body(field)+".input"),value);await p.Click(In(Body(field)+".save"));
                await p.Wait(model+".info.revision==="+revision+"&&!"+In(Body(field)+".pending"));
                That(Frames(store).Count==revision,"Target change was not one explicit save");
            }
            string Setting(string selector)=>In("windows.get("+J(leaf)+")?.card.querySelector("+J(selector)+")");
            string Region(string kind)=>Setting("[data-build-region='"+kind+"']");
            async Task Select(Page p,string target,string owner)
            {
                await p.Fill(Q("#run-target"),target);
                await p.Click(Setting("[data-document-section=settings]"));
                await p.Wait(Setting("[data-build-body='"+target+"']")+"&&"+Region("selected")+"?.dataset.bodyOwner==="+J(owner));
                await p.Wait(Setting("[data-build-body]")+".textContent.includes("+J(app)+")");
            }
            async Task Commit(Page p,string owner,string name,int revision)
            {
                string field=Page.State(owner,name);
                await p.Click(In(field+".save"));
                await p.Wait(model+".info.revision==="+revision+"&&"+In("!"+field+".pending&&!"+field+".dirty"));
                That(Frames(store).Count==revision,"Body and unrelated changes saved together");
            }
            const string lin="body:linux",shared="body:common";
            const string linuxText="Console.WriteLine(\"app=\"+(n+40)); return n+40;";
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var p=await Open(host))
            {
                try{
                    var view=await host.ParticipantReply("invite shared Reader viewer",true);
                    await using var reader=await browser.NewPage(host.Url+"project/shared/");
                    await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");
                    foreach(var item in new[]{(graph,slot),(leaf,win)})
                        That((await ApiResult(reader,"/project/shared/api/propose",new{id=item.Item1,field=item.Item2,version=0}))[0].I()==403,"Viewer could propose "+item.Item2);
                    string Read(string url)=>"fetch(apiBase+"+J(url)+",{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}}).then(r=>r.status)";
                    string endpoint="/api/function-target?declaration="+leaf+"&target=";
                    That((await reader.Eval(Read(endpoint+"android"))).I()==409,"Unregistered target was admitted");
                    That((await reader.Eval(Read("/api/function-previous-body?implementation="+parent+"&region="+win))).I()==403,"Reader got private restore control");
                    That((await reader.Eval("fetch(apiBase+"+J(endpoint+"linux")+",{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}}).then(r=>r.json()).then(d=>d.selected.owner==="+J(parent)+"&&!d.selected.editable&&!d.create)"))!.GetValue<bool>(),"Viewer specialized a body");
                    Console.WriteLine("PROVIDER viewer refused for insertion and specialization, target absent 409, previous body 403");
                    await Browse(p);await p.Fill(Panel("select"),slot);
                    await p.Wait(Provider()+".textContent.includes("+J(leaf)+")&&"+WinOwner(parent));
                    await p.Click(Provider());await p.Wait(Jump(win));
                    await p.Click(Jump(win));await p.Wait(In(Body(win)+".input.matches(':focus')"));
                    await p.Fill(In(Body(win)+".input"),"return n+99;");await p.Click(In(Body(win)+".reset"));
                    await p.Fill(In(Body("body:linux")+".input"),"return n+501;");
                    await p.Click(E("[data-call-back='"+app+"']"));
                    await p.Wait(Panel("select")+".value==="+J(slot)+"&&"+Panel("input[type=search]")+".value==='Bonus'");
                    await p.Click(Pick(app));await p.Fill(Part(slot,"[data-arg-value=n]"),"4");
                    await p.Click(In(F(slot)+".reset"));
                    That(Frames(store).Count==0&&host.Results==0,"Opening, cancel or draft published");
                    await Browse(p);await p.Fill(Panel("select"),slot);await p.Click(Pick(app));
                    await p.Fill(Part(slot,"[data-arg-value=n]"),"4");await Save(p,slot,1);
                    await p.Wait(Next("after")+"!=='exit:return'&&"+link+".value==="+J(app));
                    key=(await p.Eval(Next("after"))).S();
                    await p.Wait(Part(slot,"[data-call-link] option[value='"+wrong+"']")+".disabled");
                    await Browse(p);
                    string nextEdge="insert:"+key+":exit:return";
                    await p.Fill(Panel("select"),nextEdge);await p.Wait("!"+Pick(app)+".disabled");
                    await p.Eval("window.oldInsertion="+Pick(app));
                    await p.Click(Provider());await p.Click(Jump(win));
                    await Submit(p,win,"Console.WriteLine(\"app=\"+(n+30)); return n+30;",2);
                    await p.Wait(WinOwner(leaf)+"&&"+In(Body("body:linux")+".dirty&&"+Body("body:linux")+".input.value==='return n+501;'"));
                    await p.Wait(In(Body(presence)+"?.saved.value===true"));
                    await p.Eval("window.oldInsertion.click()");
                    await p.Wait(In("!"+F(nextEdge)+".dirty&&activePanel==="+J(leaf)));
                    await p.Click(E("[data-call-back='"+app+"']"));
                    await p.Wait(Panel("select")+".value==="+J(nextEdge)+"&&"+Provider()+".parentElement.textContent.includes('windows · 직접')");
                    That(Frames(store).Count==2&&host.Results==0,"Stale selection wrote or built");
                    Console.WriteLine("PROVIDER changed ownership rejected old selection, exact location and Linux draft preserved");
                    await BuildAndRun(host,p,2,"app=34",null,"windows");
                    await BuildAndRun(host,p,2,"app=4",null);
                    Same(source,original);
                }catch{await Diagnostic(p);throw;}
            }
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var p=await Open(host))
            {
                try{
                    await p.Wait(Next("after")+"==="+J(key)+"&&"+link+".value==="+J(app));
                    await Browse(p);await p.Click(Provider());await p.Click(Jump(presence));
                    await Submit(p,presence,"false",3);await p.Wait(WinOwner(parent));
                    await BuildAndRun(host,p,3,"app=24",null,"windows");
                    await p.Click(E("[data-call-back='"+app+"']"));
                    await p.Wait(Provider()+".parentElement.textContent.includes("+J("windows · 상속 "+parent)+")");
                    await p.Click(Provider());await p.Click(Jump(presence));
                    await Submit(p,presence,"true",4);await p.Wait(WinOwner(leaf));
                    await BuildAndRun(host,p,4,"app=34",null,"windows");
                    That(Frames(store).Count==4,"Unexpected saves");Same(source,original);
                    await Select(p,"windows",leaf);
                    await p.Wait(Region("common")+".dataset.bodyOwner==="+J(parent));
                    await p.Eval("window.oldRegion="+Region("selected"));
                    await p.Fill(Q("#run-target"),"linux");
                    await p.Wait(Setting("[data-build-body=linux]")+"&&"+Region("create")+"&&"+Region("selected")+"?.dataset.bodyOwner==="+J(parent));
                    await p.Eval("window.oldRegion.click()");
                    await p.Wait(Setting("[data-build-body=linux]")+".textContent.includes('Confectory.Build.DotNet::Linux')");
                    await p.Click(Region("create"));await p.Wait(In(Body(lin)+".input.matches(':focus')"));
                    await p.Fill(In(Body(lin)+".input"),"return n+404;");
                    await p.Click(In(Body(lin)+".reset"));
                    That(Frames(store).Count==4,"Cancel created body");
                    await p.Fill(In(Body(lin)+".input"),linuxText);
                    await Select(p,"portable",parent);
                    await p.Wait("!"+Region("create"));
                    await p.Click(Region("selected"));
                    string common=Page.State(parent,shared);
                    await p.Wait(In(common+"?.input.matches(':focus')"));
                    await p.Fill(In(common+".input"),"return n+999;");
                    await Select(p,"linux",parent);
                    await p.Click(Region("create"));
                    await p.Wait(In(Body(lin)+".input.matches(':focus')&&"+Body(lin)+".input.value==="+J(linuxText)));
                    await Commit(p,leaf,lin,5);
                    await p.Wait(In(common+".dirty&&"+common+".input.value==='return n+999;'"));
                    await Select(p,"linux",leaf);
                    await p.Wait("!"+Region("create")+"&&"+Region("common")+"?.dataset.bodyOwner==="+J(parent));
                    Console.WriteLine("BODY selected target changed, old link ignored, common draft and child preserved");
                    string last=await BuildAndRun(host,p,5,"app=44",null,"linux");
                    await p.Click(Region("selected"));
                    await p.Wait(In(Body(lin)+".input.matches(':focus')"));
                    // Keep a separate declaration window at r5, then change the
                    // same selected source in the implementation window.
                    await p.Fill(E("#catalog-search"),"Bonus");
                    await p.Click(E("[data-browse-id='"+app+"']"));
                    string Feature(string selector)=>In("windows.get("+J(app)+")?.card.querySelector("+J(selector)+")");
                    await p.Click(Feature("[data-document-section=settings]"));
                    string originalLink=Feature("[data-build-region=selected]");
                    await p.Wait(originalLink+"?.dataset.bodyOwner==="+J(leaf));
                    await p.Eval("window.r5Link="+originalLink);
                    await Submit(p,lin,"return n+;",6);
                    await p.Eval("window.r5Link.click()");
                    await p.Wait("!window.r5Link.isConnected");
                    That((await p.Eval(In(Body(lin)+".saved.value==='return n+;'&&windows.get("+J(app)+").pages.current==='settings'")))!.GetValue<bool>(),"Stale source navigation escaped the selector");
                    Console.WriteLine("BODY stale declaration link discarded after new source version");
                    await p.Click(Q("#build"));
                    string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
                    await p.Wait(pending,120);string job=(await p.Eval(pending+".id")).S();var review=await host.Review(job);
                    That(review["revision"].I()==6,"Not building invalid current body");
                    await host.Command("approve "+job+" "+review["approval"].S());
                    await p.Wait(model+".jobs.find(j=>j.id==="+J(job)+")?.state==='failed'",180);
                    var retained=await tools.Command(tools.Dotnet,[last],30,useTemp:true);
                    That(retained.Code==0&&retained.Out.Contains("app=44"),"Last working artifact lost");
                    Console.WriteLine("BODY r6 invalid Linux target failed without fallback, previous r5 still runs app=44");
                    await Select(p,"linux",leaf);await p.Click(Region("selected"));
                    await p.Wait(In(Body(lin)+".input.matches(':focus')"));
                    await p.Click(In(Body(lin)+".bodyUndo"));
                    await p.Wait(In(Body(lin)+".dirty&&"+Body(lin)+".input.value==="+J(linuxText)));
                    That(Frames(store).Count==6,"Undo auto-saved");
                    await Commit(p,leaf,lin,7);
                    await p.Click(In(common+".reset"));
                    await p.Fill(In(common+".input"),"Console.WriteLine(\"app=\"+(n+50)); return n+50;");
                    await Commit(p,parent,shared,8);
                    await BuildAndRun(host,p,8,"app=54",null);
                    Same(source,original);
                }catch{await Diagnostic(p);throw;}
            }
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var p=await Open(host))
            {
                try{
                    await Browse(p);await p.Click(Provider());await Select(p,"linux",leaf);
                    await p.Click(Region("selected"));await p.Wait(In(Body(lin)+".input.matches(':focus')&&"+Body(lin)+".saved.value==="+J(linuxText)));
                    await p.Wait(Next("after")+"==="+J(key)+"&&"+link+".value==="+J(app));
                    await BuildAndRun(host,p,8,"app=44",null,"linux",execute:true);
                    await BuildAndRun(host,p,8,"app=34",null,"windows");
                    await Select(p,"windows",leaf);await p.Click(Region("common"));
                    string common=Page.State(parent,shared);
                    await p.Wait(In(common+"?.input.matches(':focus')"));
                    await p.Click(In(common+".bodyUndo"));await p.Wait(In(common+".dirty"));
                    await Commit(p,parent,shared,9);await BuildAndRun(host,p,9,"app=4",null);
                    Console.WriteLine("BODY common and specialized Undo, source and caller retained after restart");
                    Same(source,original);
                }catch{await Diagnostic(p);throw;}
            }
            pass("Inherited function ID, exact target override, independent draft, placement and restart, fallback and presence Undo with approved target builds");
            return;
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await p.Click(InCard("[data-document-section=reusable]"));
                string page="[data-document-panel=reusable] ",add=InCard(page+"[data-reusable-add='"+app+"']");
                await p.Fill(InCard(page+"input"),"Bonus");
                await p.Wait(InCard(page+"[data-reusable-add='"+library+"']")+"&&"+add);
                await p.Fill(InCard(page+"select"),slot);
                await p.Click(add);await p.Fill(Part(slot,"[data-arg-value=n]"),"4");
                await p.Click(In(F(slot)+".reset"));
                That(Frames(store).Count==0,"Cancel persisted insertion");
                await p.Eval(Part(slot,"[data-pick-call]")+".scrollIntoView({block:'center'})");await p.Click(Part(slot,"[data-pick-call]"));
                string Candidate(string id)=>E("#window-popup [data-call-candidate='"+id+"']");
                var query=E("#window-popup [data-function-query]");
                await p.Click(E("#window-popup [data-function-category=public]"));
                await p.Fill(query,"Bonus");
                await p.Wait(Candidate(app)+"?.dataset.ownership==='local'&&"+Candidate(library)+"?.dataset.ownership==='registered-pack'");
                var toolsFolder=E("#window-popup [data-function-group='Integrated.App::Tools']");
                await p.Wait(toolsFolder+"?.open&&"+toolsFolder+".contains("+Candidate(app)+")&&!"+toolsFolder+".contains("+Candidate(library)+")");
                await p.Fill(query,"Tools");await p.Wait(Candidate(app)+"&&!"+Candidate(library));
                await p.Fill(query,"Integrated.Lib");await p.Wait("!"+Candidate(app)+"&&"+Candidate(library));
                await p.Fill(query,"");await p.Click(E("#window-popup [data-function-group='Integrated.App::Tools'] > summary"));
                await p.Wait("!"+toolsFolder+".open");
                await p.Fill(query,"Tools");await p.Wait(toolsFolder+".open");
                await p.Fill(query,"");await p.Wait("!"+toolsFolder+".open");
                await p.Fill(query,"Bonus");await p.Eval(query+".focus()");
                await p.KeyPress("ArrowDown","ArrowDown",40);
                var owner=E("#window-popup details > summary:focus");
                await p.Wait(owner);
                await p.Enter();await p.Wait(owner+".parentElement.open===false");
                await p.KeyPress("ArrowDown","ArrowDown",40);
                await p.Wait(owner+"&&"+owner+".parentElement.open&&!"+owner+".parentElement.parentElement.closest('details')");
                await p.KeyPress("ArrowUp","ArrowUp",38);
                await p.Wait(owner+".parentElement.open===false");
                await p.Enter();
                await p.Wait(owner+".parentElement.open");
                // The project lives inside Home's iframe. Verify both hit tests
                // before dispatching the pointer in the outer page coordinates.
                var point=await p.Eval("(el=>{el.scrollIntoView({block:'nearest',inline:'nearest'});const doc=el.ownerDocument,f=doc.defaultView.frameElement,"+
                    "r=el.getBoundingClientRect(),o=f.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2,X=x+o.left+f.clientLeft,Y=y+o.top+f.clientTop;"+
                    "return {x:X,y:Y,hit:el.contains(doc.elementFromPoint(x,y))&&document.elementFromPoint(X,Y)===f}})("+Candidate(app)+")");
                That(point!["hit"]!.GetValue<bool>(),"Candidate obscured "+point);
                await p.PointerClickAt(point["x"].D(),point["y"].D());
                Console.WriteLine("BROWSE keyboard skipped closed descendants and pointer chose exact project ID");
                Console.WriteLine("BROWSE project and registered pack Bonus, nested category, ancestor search and collapse restored");
                await p.Fill(Part(slot,"[data-arg-value=n]"),"4");await Save(p,slot,1);
                await p.Wait(Next("after")+"!=='exit:return'&&"+link);
                key=(await p.Eval(Next("after"))).S();
                string follow=InCard("[data-follow-call='"+app+"']");
                await p.Click(follow);
                string body=Page.State(app+"Body","body:common");
                await p.Wait(In(body+"?.input")+"?.offsetParent");
                await p.Fill(In(body+".input"),"return 1000;");
                await p.Click(E("[data-call-back='"+app+"']"));
                await p.Wait(InCard("[data-cell-id='"+key+"']")+".dataset.selected==='true'&&"+In("activePanel==="+J(graph)));
                string after="insert:"+key+":exit:return";
                await p.Eval(Part(after,"[data-pick-call]")+".scrollIntoView({block:'center'})");
                await p.Click(Part(after,"[data-pick-call]"));
                await p.Wait(E("#window-popup [data-function-query]")+".value===''");
                await p.Click(E("#window-popup [data-function-category=public]"));
                await p.Fill(query,"Integrated.App");await p.Click(Candidate(app));
                await p.Wait(In(body+".dirty&&"+body+".input.value==='return 1000;'"));
                Console.WriteLine("BROWSE independent edge and unchanged separate C# draft");
                await p.Fill(Part(after,"[data-arg-value=n]"),"2");
                await Save(p,after,2);
                await p.Wait(Next(key)+"!=='exit:return'");consumer=(await p.Eval(Next(key))).S();arg="arg:"+consumer+":n";
                string pin=InCard("[data-cell-id='"+key+"'] [data-output-pin=return]");
                await p.Eval(pin+".scrollIntoView({block:'center'})");
                await p.Click(pin);await p.Click(E("#window-popup [data-binding-field='"+arg+"']"));
                await Save(p,arg,3);
                await CheckLink(p,app);
                string originalArg="arg:"+key+":n";
                await p.Fill(In(F(originalArg)+".input"),"7");await Save(p,originalArg,4);
                await p.Wait(Part(slot,"[data-call-link] option[value='"+wrong+"']")+".disabled");
                await p.Fill(link,library);
                await p.Wait(In(F(slot)+".dirty&&"+body+".dirty"));
                await p.Click(In(F(slot)+".reset"));await CheckLink(p,app);
                await p.Fill(link,library);
                // Stale/incompatible submit against the same authorized card, after the normal target-only proposal.
                await p.Eval(In("(()=>{const send=window.fetch;window.fetch=async(path,options)=>{if(path===apiBase+'/api/submit'){window.fetch=send;const payload=JSON.parse(options.body);payload.value.feature="+J(wrong)+";const res=await send(path,{...options,body:JSON.stringify(payload)});window.rejected=(await res.clone().json()).code;return res}return send(path,options)}})()"));
                await p.Click(In(F(slot)+".save"));
                await p.Wait(In("window.rejected==='call_contract'&&!"+F(slot)+".pending&&"+F(slot)+".dirty")+"&&"+link+".value==="+J(library));
                That(Frames(store).Count==4,"Incompatible change leaked");
                await Save(p,slot,5);await CheckLink(p,library);
                await p.Click(InCard("[data-document-section=reusable]"));
                await p.Click(InCard("[data-call-use='"+library+"'][data-call-cell='"+key+"']"));
                await p.Wait(InCard("[data-cell-id='"+key+"']")+".dataset.selected==='true'");
                await p.Click(InCard("[data-follow-call='"+library+"']"));
                await p.Wait(In("activePanel==="+J(library+"Body")));
                var readOnly=In("(()=>{const r=windows.get("+J(library+"Body")+"),b=r.fields.get('body:common');return {pack:r.entry.ownership,source:b?(b.canWrite?'writable':b.input.disabled?'disabled':'enabled'):'absent'}})()");
                var ownership=(await p.Eval(readOnly))!;
                Console.WriteLine("Registered pack "+ownership.ToJsonString());
                That(ownership["pack"].S()=="registered-pack" && (ownership["source"].S() is "absent" or "disabled"),"Unexpected registered pack authority "+ownership);
                await p.Click(E("[data-call-back='"+library+"']"));
                That(host.Results==0,"Ordinary save compiled");
                await BuildAndRun(host,p,5,"lib=7","app=17");
                Same(source,original);
            }catch{await Diagnostic(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await CheckLink(p,library);
                await p.Click(Part(slot,"[data-call-undo]"));await p.Wait(link+".value==="+J(app));
                That(Frames(store).Count==5&&host.Results==0,"Undo required explicit save");
                await Save(p,slot,6);await CheckLink(p,app);
                await BuildAndRun(host,p,6,"app=7","app=9");Same(source,original);
            }catch{await Diagnostic(p);throw;}
        }
        pass("Home reusable calls, same names in separate packs, exact definition and return, confirmed arguments and output chain, incompatible rejection, draft isolation, replay and relink Undo with two approved builds");
    }
}
