using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task DocumentFunctions()=>DocumentFunctions(false);
    public Task DocumentCallInsertion()=>DocumentFunctions(true);
    public Task FirstDocumentCall()=>DocumentFunctions(true,true);
    public Task DocumentRegions()=>DocumentFunctions(false,regions:true);
    public Task DocumentMapping()=>DocumentFunctions(false,mapping:true);
    async Task DocumentFunctions(bool insert,bool joint=false,bool regions=false,bool mapping=false)
    {
        string source=Path.Combine(tools.Root,mapping?"document-mapping":regions?"regions":joint?"first-document-call":insert?"document-call-insertion":"document-functions"),store=source+"-store",config=source+".json";
        if(mapping)await MappingFixture(source);
        else await tools.Emit(source,"--emit-overlay-local-actions-fixture");
        if(insert)
        {
            foreach(var path in new[]{"bonus.celem","bonus-body.celem","start-body.celem"})
                Write(source,path,File.ReadAllText(Path.Combine(source,path)).Replace("Bonus ()","Bonus (int x)").Replace("as Bonus (int x)","as Bonus (int)"));
            Write(source,"bonus.csbody","Console.WriteLine(\"branch=\"+x);return x;");
        }
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=source+"-instances",projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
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
        string Button(string css)=>Part(primary,"["+css+"]");
        string Browse(string id)=>E("[data-browse-id='"+id+"']");
        string group="documentFunctions("+Row(graph)+")[0]";
        string Control(string key)=>In(group+"."+key);
        string Source(string key)=>Page.State(graph,"node:"+key);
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
        async Task Save(Page p,int n)
        {
            await p.Click(Control("save"));
            await p.Wait(In("!"+group+".pending"));
            That((await p.Eval(In("!"+group+".dirty")))!.GetValue<bool>(),"Save rejected r"+n+" "+await p.Eval(Control("state.textContent")));
            await p.Wait(model+".info.revision==="+n);
            That(Frames(store).Count==n,"Expected one transaction for revision "+n);
            Console.WriteLine("Confirmed r"+n+" · "+Frames(store)[^1].Commit["Changes"]!.AsArray().Count+" targets");
        }
        async Task Run(HomeHost host,Page p,int revision,int expected)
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
            string output=receipt["report"]!["output"].S();
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(output,"Confectory.App.dll")],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Contains("plain=8,"+expected+",8")&&proof.Out.Contains("again=8,"+expected+",8"),"Runtime used wrong source "+proof.Out+proof.Err);
            if(insert&&revision==14)That(proof.Out.ReplaceLineEndings("\n").Split('\n').Where(l=>l.StartsWith("branch=")).SequenceEqual(["branch=7","branch=7"]),"Wrong branch data");
            Console.WriteLine("Approved r"+revision+" "+proof.Out.Trim());
            Same(source,original);That(Frames(store).Count==revision,"Build wrote a revision");
        }
        if(mapping){
            await MappingHome(source,store,config,Open,Find);
            Same(source,original);return;
        }
        if(regions){
            await RegionHome(source,store,config,graph,Open,Find,Run);
            await RegionAsync();return;
        }
        async Task Diagnostic(Page p)=>Console.WriteLine("Document state "+await p.Eval(In("JSON.stringify({status:$('status').textContent,current:"+Row(graph)+"?.pages?.current,fields:[..."+Row(graph)+".fields.values()].filter(f=>f.type==='document-functions'||f.name==='node:seed').map(f=>[f.name,f.saved.version,f.state.textContent,f.dirty,f.input.disabled,f.related,f.baseBasis]),text:"+Row(graph)+".pages.panel.innerText.slice(0,350)})")));
        var name=Button("data-local-action-name");var body=Button("data-local-action-body");
        var undo=Button("data-local-action-undo");var add=Button("data-new-local-action");
        if(insert)
        {
            const string slot="insert:follow:assign",result="$return-binding";
            string F(string target)=>Page.State(graph,target);
            string At(string target,string css)=>In(Page.Field(graph,target)+"?.querySelector("+J(css)+")");
            string root="Array.from("+Row(graph)+".fields.values()).find(f=>f.saved.graph?.edges)?.saved.graph";
            string Next(string id)=>In(root+"?.edges.find(e=>e.from==="+J(id)+"&&e.port==='next')?.to");
            string link=At(slot,"[data-call-link]"),arg=At(slot,"[data-arg-binding=x]");
            async Task Commit(Page page,string field,int n)
            {
                await page.Click(In(F(field)+".save"));await page.Wait(In("!"+F(field)+".pending"));
                That((await page.Eval(In("!"+F(field)+".dirty")))!.GetValue<bool>(),"Save rejected r"+n+" "+await page.Eval(In(F(field)+".state.textContent")));
                await page.Wait(model+".info.revision==="+n);
                That(Frames(store).Count==n,"Unexpected multiple journal frames");
                Console.WriteLine("Call r"+n+" · "+Frames(store)[^1].Commit["Changes"]!.AsArray().Count+" targets");
            }
            async Task Details(Page page)=>Console.WriteLine("Insertion "+await page.Eval(In("JSON.stringify({status:$('status').textContent,fields:[..."+Row(graph)+".fields.values()].filter(f=>f.name==="+J(slot)+"||f.name==='$return-binding'||f.name.startsWith('arg:')||f.name.startsWith('cell:presence:')).map(f=>[f.name,f.saved.version,f.state.textContent,f.dirty,f.input.disabled,f.compoundForm?.callee.value]),current:"+Row(graph)+".pages.current})")));
            string key,first,second;
            var place=Button("data-place-function");
            string Mark(string edge)=>Part(primary,"[data-placement-slot='"+edge+"']");
            string Candidate(string target)=>E("#window-popup [data-call-candidate='"+target+"']");
            string Category(string key)=>E("#window-popup [data-function-category='"+key+"']");
            var queryInput=E("#window-popup [data-function-query]");
            async Task PickFirst(Page page,string target,string query)
            {
                await page.Eval(place+".scrollIntoView({block:'center'})");await page.Click(place);
                await page.Click(Category("all"));await page.Fill(queryInput,query);
                bool local=target.StartsWith("$local:",StringComparison.Ordinal);
                if(query=="Bonus"){
                    await page.Wait(Candidate(second)+"?.textContent.includes("+J(second)+")&&"+Candidate(Id("Bonus"))+"?.textContent.includes("+J(Id("Bonus"))+")");
                    await page.Wait(Category("local")+".dataset.count==='1'&&"+Category("public")+".dataset.count==='1'");
                }
                await page.Click(Category(local?"local":"public"));
                if(query=="Bonus")await page.Wait("!"+Candidate(local?Id("Bonus"):second));
                await page.Wait(Candidate(target)+".dataset.ownership==="+J(local?"document":"local"));
                await page.Click(Candidate(target));await page.Wait(place+".dataset.placing==="+J(target));
            }
            string OutputPin(string id)=>Part(primary,"[data-cell-id='"+id+"'] [data-output-pin=return]");
            string InputPin(string id)=>Part(primary,"[data-cell-id='"+id+"'] [data-input-pin=x]");
            string Use(string id)=>"[data-input-consumer='"+id+"'][data-consumer-port=x]";
            async Task InspectInputs(Page page,string producer,params string[] expected)
            {
                var button=OutputPin(producer);
                await page.Eval(button+".scrollIntoView({block:'center'})");
                await page.Click(button);await page.Click(E("#window-popup [data-input-uses]"));
                await page.Wait(E("dialog[data-logic-preview]")+"?.innerText.includes('미저장 초안 제외')");
                var actual=await page.Eval(In("[...document.querySelectorAll('[data-input-consumer]')].map(b=>b.dataset.inputConsumer+'/'+b.dataset.consumerPort).sort().join(',')"));
                That(actual.S()==string.Join(",",expected.Select(x=>x+"/x").Order(StringComparer.Ordinal)),"Consumer mismatch "+producer+" "+actual+" "+await page.Eval(E("dialog[data-logic-preview]")+".innerText"));
            }
            string Origin(string id)=>"[data-cell-id='"+id+"'] [data-source-of=x]";
            string Producer(string id)=>"[data-input-producer='"+id+"'][data-producer-port=return]";
            async Task InspectOrigin(Page page,string target,string producer,bool cancel=false)
            {
                var inspect=Part(primary,Origin(target));
                // The journal can acknowledge r14 before the confirmed graph
                // projection replaces the previous constant with a source.
                await page.Wait(inspect+"?.isConnected");
                await page.Eval(inspect+".scrollIntoView({block:'center'})");
                await page.Click(inspect);
                await page.Wait(E(Producer(producer))+"?.disabled===false&&"+E("dialog[data-logic-preview]")+"?.innerText.includes('미저장 초안 제외')");
                if(cancel)await page.KeyPress("Escape","Escape",27,0);
                else
                {
                    await page.Click(E(Producer(producer)));
                    await page.Wait(OutputPin(producer)+".matches(':focus')&&"+Button("data-output-back")+".textContent==='원래 입력으로'");
                    await page.Click(Button("data-output-back"));
                }
                await page.Wait(InputPin(target)+".matches(':focus')&&"+Part(primary,"[data-cell-id='"+target+"']")+".dataset.selected==='true'");
            }
            async Task<Page> OriginViewer(HomeHost host,string target,string producer)
            {
                var invite=await host.ParticipantReply("invite shared SourceReader viewer",true);
                var page=await browser.NewPage(host.Url+"project/shared/");
                await page.Fill(Q("#token"),invite["invitation"].S());await page.Click(Q("#join"));await page.Wait("connected");
                await page.Open(graph);
                var field=F("arg:"+target+":x");
                await page.Wait(field+"?.bindingForm.choice.disabled&&"+Q(Origin(target)));
                await page.Click(Q(Origin(target)));await page.Click(Q(Producer(producer)));
                await page.Wait(Q("[data-cell-id='"+producer+"'] [data-output-pin=return]")+".matches(':focus')");
                await page.Click(Q("[data-output-back]"));
                await page.Wait(Q("[data-cell-id='"+target+"'] [data-input-pin=x]")+".matches(':focus')&&"+field+".bindingForm.choice.disabled");
                await page.Click(Q(Origin(target)));await page.Wait(Q(Producer(producer)));
                await page.Eval("window.oldSourceButton="+Q(Producer(producer)));
                return page;
            }
            async Task CheckStaleOrigin(Page page)
            {
                await page.Wait("!document.querySelector('dialog[data-logic-preview]')&&!oldSourceButton.isConnected");
                await page.Eval("oldSourceButton.click()");
                await page.Wait("!document.querySelector('[data-output-back]')&&!document.querySelector('dialog[data-logic-preview]')");
            }
            async Task PeerList(Page page,string producer,string target)
            {
                string pin=Q("[data-cell-id='"+producer+"'] [data-output-pin=return]");
                await page.Eval(pin+".scrollIntoView({block:'center'})");
                await page.Click(pin);await page.Click(Q("#window-popup [data-input-uses]"));
                await page.Wait(Q(Use(target))+"?.disabled===false");
            }
            if(joint)
            {
                string pick=At(slot,"[data-pick-call]"),label=At(slot,"[data-first-call-name]"),expression=At(slot,"[data-first-call-body]");
                async Task Create(Page p)
                {
                    await p.Eval(pick+".scrollIntoView({block:'center'})");await p.Click(pick);
                    await p.Click(E("#window-popup [data-new-first-call]"));
                    await p.Fill(label,"First local");await p.Fill(expression,"return x + 3;");
                    await p.Fill(arg,"node:seed");
                }
                await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
                await using(var p=await Open(host))
                {
                    try{
                        await Find(p,graph);await Select(p,primary,"flow");
                        await Create(p);await p.Click(In(F(slot)+".reset"));
                        await p.Wait(In(group+".saved.value.length===0&&!"+F(slot)+".dirty")+"&&"+Next("follow")+"==='assign'");
                        That(Frames(store).Count==0,"Cancel committed");
                        await Create(p);
                        var view=await host.ParticipantReply("invite shared Reader viewer",true);
                        await using var reader=await browser.NewPage(host.Url+"project/shared/");
                        await reader.Fill("document.querySelector('#token')",view["invitation"].S());await reader.Click("document.querySelector('#join')");await reader.Wait("connected");
                        await reader.Open(graph);await reader.Wait(F(slot)+".input.disabled&&"+group+".saved.value.length===0");
                        string signature=(await p.Eval(Control("name"))).S();
                        That((await ApiResult(reader,"/project/shared/api/propose",new{id=graph,field=slot,version=0,basis=new[]{new{id=graph,field=signature,version=0}}}))[0].I()==403,"Reader allowed");
                        foreach(string fault in new[]{"payload.value.arguments.x={node:'out_total'}","payload.document.value[0].body='return Unknown(x);'","payload.value.feature='$local:'+crypto.randomUUID().replaceAll('-','')"})
                        {
                            await p.Eval(In("(()=>{window.rejected=null;const send=window.fetch;window.fetch=async(path,options)=>{if(path===apiBase+'/api/submit'){window.fetch=send;const payload=JSON.parse(options.body);"+fault+";const r=await send(path,{...options,body:JSON.stringify(payload)});window.rejected=(await r.clone().json()).code;return r}return send(path,options)}})()"));
                            await p.Click(In(F(slot)+".save"));
                            await p.Wait(In("window.rejected==='first_call_invalid'&&!"+F(slot)+".pending&&"+F(slot)+".dirty&&"+group+".saved.value.length===0"));
                            await p.Wait(arg+".value==='node:seed'&&"+expression+".value==='return x + 3;'");
                            That(Frames(store).Count==0,"Invalid definition or binding committed");
                        }
                        Console.WriteLine("Cancel, reader 403, late binding, external call and mismatched ID leave zero revisions");
                        var invite=await host.ParticipantReply("invite shared Author editor",true);
                        await using var peer=await browser.NewPage(host.Url+"project/shared/");
                        await peer.Fill("document.querySelector('#token')",invite["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
                        await peer.Open(graph);
                        const string other="insert:seed:follow";
                        var peerPicker=Page.Field(graph,other)+".querySelector('[data-pick-call]')";
                        await peer.Eval(peerPicker+".scrollIntoView({block:'center'})");
                        await peer.Click(peerPicker);await peer.Click("document.querySelector('#window-popup [data-new-first-call]')");
                        await peer.Fill(Page.Field(graph,other)+".querySelector('[data-first-call-name]')","Private peer");await peer.Close(graph);
                        await p.Click(In(F(slot)+".save"));
                        await peer.Wait("$('closed-drafts').textContent.includes('반박')");
                        await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
                        await p.Wait(In("!"+F(slot)+".pending&&"+F(slot)+".dirty")+"&&"+Next("follow")+"==='assign'");
                        await peer.Open(graph);await peer.Wait(Page.Field(graph,other)+".querySelector('[data-first-call-name]').value==='Private peer'");
                        await peer.Click(F(other)+".reset");await peer.Wait("!"+F(other)+".dirty");
                        That(Frames(store).Count==0,"Rebutted call committed");
                        Console.WriteLine("Closed peer definition draft rebutted the edge; both drafts retained");
                        await Commit(p,slot,1);
                        That(Frames(store)[0].Commit["Changes"]!.AsArray().Count==2,"Split first call");
                        await p.Wait(Next("follow")+"!=='assign'&&"+link+"&&"+Control("saved.value.length")+"===1");
                        key=(await p.Eval(Next("follow"))).S();first="$local:"+(await p.Eval(Control("saved.value[0].id"))).S();
                        await peer.Wait(group+".saved.value.length===1&&"+F(slot)+".saved.value.feature==="+J(first));
                        await p.Wait(Next(key)+"==='assign'&&"+link+".value==="+J(first));
                        var pin=Part(primary,"[data-cell-id='"+key+"'] [data-output-pin=return]");
                        await p.Eval(pin+".scrollIntoView({block:'center'})");await p.Click(pin);
                        await p.Click(E("#window-popup [data-binding-field='$return-binding']"));await Commit(p,result,2);
                        That(host.Results==0,"Save compiled");await Run(host,p,2,7);
                    }catch{await Details(p);throw;}
                }
                await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
                await using(var p=await Open(host))
                {
                    try{
                        await Find(p,graph);await Select(p,primary,"flow");
                        var presence="cell:presence:"+key;
                        await p.Wait(Next("follow")+"==="+J(key)+"&&"+link+".value==="+J(first)+"&&"+In(F("arg:"+key+":x")+".saved.value.node==='seed'"));
                        await Select(p,primary,"reusable");await p.Wait(name+".value==='First local'&&"+body+".value==='return x + 3;'");
                        await p.Click(undo);await p.Click(In(F(presence)+".save"));
                        await p.Wait(In("!"+F(presence)+".pending&&"+F(presence)+".dirty&&"+group+".saved.value.length===1"));
                        await p.Wait(In(F(presence)+".state.textContent.includes('first_call_invalid')"));
                        That(Frames(store).Count==2,"Live consumer was detached");
                        await p.Click(In(F(presence)+".reset"));
                        await p.Fill(In(F(result)+".bindingForm.choice"),"node:follow");await Commit(p,result,3);
                        await Select(p,primary,"reusable");await p.Click(undo);
                        await p.Wait(In(F(presence)+".dirty&&"+Row(graph)+".pages.current==='flow'"));
                        await Commit(p,presence,4);
                        That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==2,"Missing paired inverse");
                        await p.Wait(Next("follow")+"==='assign'&&"+Control("saved.value.length")+"===0");
                        Console.WriteLine("Restart retained call ID and body; live consumer guarded; explicit disconnection then grouped Undo");
                    }catch{await Details(p);throw;}
                }
                await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
                await using(var p=await Open(host))
                {
                    await Find(p,graph);await Select(p,primary,"flow");
                    await p.Wait(Next("follow")+"==='assign'&&"+Control("saved.value.length")+"===0");
                    await Select(p,primary,"reusable");await p.Wait(undo+".hidden");
                    await p.Wait(In(F("cell:presence:"+key)+".input.disabled"));
                    Console.WriteLine("No standalone restore action for either half after paired Undo");
                    await Run(host,p,4,5);
                }
                pass("Home first local definition plus invocation in one save and grouped Undo with two restarts, peer, viewer and approved binaries");return;
            }

            await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
            await using(var p=await Open(host))
            {
                try{
                    await Find(p,graph);await Select(p,primary,"reusable");
                    await p.Click(add);await p.Fill(name,"Plus two");await p.Fill(body,"return x + 2;");await Save(p,1);
                    await p.Click(add);
                    await p.Fill(In(group+".section.querySelectorAll('[data-local-action-name]')[1]"),"Bonus");
                    await p.Fill(In(group+".section.querySelectorAll('[data-local-action-body]')[1]"),"return x * 2;");await Save(p,2);
                    first="$local:"+(await p.Eval(Control("saved.value[0].id"))).S();second="$local:"+(await p.Eval(Control("saved.value[1].id"))).S();
                    await p.Fill(Part(primary,"[data-document-panel=reusable] select"),slot);
                    await p.Click(Part(primary,"[data-reusable-add='"+first+"']"));
                    await p.Fill(arg,"node:follow");await p.Click(In(F(slot)+".reset"));
                    await p.Wait(Next("follow")+"==='assign'");That(Frames(store).Count==2,"Cancelled call applied");
                    await PickFirst(p,second,"Bonus");
                    await p.Wait(Mark(slot)+"&&"+In("!"+F(slot)+".dirty&&"+F(slot)+".section.inert"));
                    await p.KeyPress("Escape","Escape",27,0);
                    await p.Wait("!"+Mark(slot)+"&&"+place+".matches(':focus')&&"+In("!"+F(slot)+".section.inert"));
                    await p.Click(place);
                    await p.Wait(queryInput+".value==='Bonus'&&"+Category("local")+".getAttribute('aria-pressed')==='true'&&"+Candidate(second)+".matches(':focus')");
                    await p.Eval("window.previousChoice="+Candidate(second));
                    await p.Eval(Category("local")+".focus()");await p.KeyPress("ArrowRight","ArrowRight",39);
                    await p.Wait(Category("public")+".matches(':focus')");
                    await p.Eval("window.previousChoice.click()");
                    await p.Wait("!"+Mark(slot)+"&&"+Candidate(Id("Bonus"))+"&&!"+Candidate(second));
                    await p.Click(Candidate(Id("Bonus")));await p.Wait(Mark(slot));
                    await p.Click(Button("data-placement-browse"));
                    await p.Wait("!"+Mark(slot)+"&&"+queryInput+".value==='Bonus'&&"+Category("public")+".getAttribute('aria-pressed')==='true'&&"+Candidate(Id("Bonus"))+".matches(':focus')");
                    await p.Click(Candidate(Id("Bonus")));await p.Click(place);
                    That(host.Results==0,"Browsing started build");
                    Console.WriteLine("BROWSE local and shared Bonus scoped by ID, stale result inert, Escape and back restore tab, query and focus");
                    await p.Wait("!"+Mark(slot)+"&&"+In("!"+F(slot)+".dirty"));
                    That(Frames(store).Count==2,"Placement before choosing edge");
                    Console.WriteLine("PLACE same-name Bonus IDs, Escape and toolbar cancel, clean r2");
                    var pick=At(slot,"[data-pick-call]");
                    await p.Eval(pick+".scrollIntoView({block:'center'})");await p.Click(pick);await p.Click(E("[data-call-candidate='"+first+"']"));
                    await p.Fill(arg,"node:follow");
                    await p.Click(In(F(slot)+".reset"));
                    await PickFirst(p,first,"Plus two");await p.Click(Mark(slot));
                    await p.Wait(In(F(slot)+".dirty&&"+F(slot)+".compoundForm.callee.value==="+J(first)));
                    await p.Fill(arg,"node:follow");
                    var self=(await p.Eval(In(F(slot)+".callKey"))).S();
                    await Select(p,primary,"reusable");
                    await p.Wait(Button("data-remove-local-action")+".disabled&&"+Button("data-local-usage")+".textContent.includes("+J(slot)+")");
                    await Select(p,primary,"flow");await p.Wait(arg+".value==='node:follow'");
                    Console.WriteLine("LOCAL private call reservation blocks deletion, exact edge and argument intact");
                    foreach(var invalid in new[]{"{node:'out_total'}","{constant:true}","{node:'outside/follow'}","{node:"+J(self)+"}"})
                    {
                        await p.Eval(In("(()=>{window.rejected=null;const send=window.fetch;window.fetch=async(path,options)=>{if(path===apiBase+'/api/submit'){window.fetch=send;const payload=JSON.parse(options.body);payload.value.arguments.x="+invalid+";const r=await send(path,{...options,body:JSON.stringify(payload)});window.rejected=(await r.clone().json()).code;return r}return send(path,options)}})()"));
                        await p.Click(In(F(slot)+".save"));await p.Wait(In("window.rejected==='local_call_contract'&&!"+F(slot)+".pending&&"+F(slot)+".dirty"));
                        That(Frames(store).Count==2,"Invalid call applied");await p.Wait(arg+".value==='node:follow'");
                    }
                    Console.WriteLine("Late, wrong type, foreign scope and self edges rejected; original selection intact");
                    var view=await host.ParticipantReply("invite shared Reader viewer",true);
                    await using var reader=await browser.NewPage(host.Url+"project/shared/");
                    await reader.Fill("document.querySelector('#token')",view["invitation"].S());await reader.Click("document.querySelector('#join')");await reader.Wait("connected");
                    await reader.Open(graph);await reader.Wait(F(slot)+".input.disabled");
                    That((await ApiResult(reader,"/project/shared/api/propose",new{id=graph,field=slot,version=0}))[0].I()==403,"Read-only insertion");
                    await reader.Wait("!document.querySelector('[data-place-function]:not([hidden]):enabled')");
                    await PickFirst(p,second,"Bonus");
                    await p.Wait("!"+Mark(slot)+"&&"+Mark("insert:seed:follow"));
                    await p.Eval("window.staleSite="+Mark("insert:seed:follow"));
                    await p.Wait(arg+".value==='node:follow'");
                    await Commit(p,slot,3);await p.Wait(Next("follow")+"!=='assign'&&"+link);
                    await p.Wait("!window.staleSite.isConnected");await p.Eval("window.staleSite.click()");
                    await p.Wait(In("!"+F("insert:seed:follow")+".dirty"));
                    Console.WriteLine("PLACE viewer denied, dirty edge excluded, stale marker inert after r3");
                    key=(await p.Eval(Next("follow"))).S();await p.Wait(Next(key)+"==='assign'");
                    string input="arg:"+key+":x";
                    await p.Wait(In(F(input)+".saved.value.node==='follow'"));
                    var pin=Part(primary,"[data-cell-id='"+key+"'] [data-output-pin=return]");
                    await p.Eval(pin+".scrollIntoView({block:'center'})");await p.Click(pin);
                    await p.Click(E("#window-popup [data-binding-field='$return-binding']"));await Commit(p,result,4);
                    await p.Wait(In(F(result)+".saved.value.node==="+J(key)));
                    await reader.Confirm(graph,result,new{node=key});
                    await PeerList(reader,"follow",key);
                    await reader.Click(Q(Use(key)));
                    await reader.Wait(Q("[data-cell-id='"+key+"'] [data-input-pin=x]")+".matches(':focus')&&"+F(input)+".bindingForm.choice.disabled");
                    await reader.Click(Q("[data-output-back]"));
                    await PeerList(reader,"follow",key);
                    await using var viewer=await OriginViewer(host,key,"follow");
                    await p.Click(InputPin(key));await p.Wait(In(F(input)+".bindingForm.choice.matches(':focus')"));
                    await p.Fill(In(F(input)+".bindingForm.choice"),"node:seed");
                    string ToggleCell(string id)=>Part(primary,"[data-cell-collapse='"+id+"']");
                    string IsFolded(string id)=>ToggleCell(id)+".getAttribute('aria-expanded')==='false'";
                    await p.Click(ToggleCell("follow"));
                    await InspectOrigin(p,key,"follow",true);await InspectOrigin(p,key,"follow");
                    await p.Wait(IsFolded("follow")+"&&!"+OutputPin("follow")+".offsetParent");
                    await p.Click(ToggleCell("follow"));
                    await p.Eval(In(F(input)+".bindingForm.choice.focus({preventScroll:true})"));
                    await p.Click(ToggleCell(key));
                    await p.Wait(IsFolded(key)+"&&!"+InputPin(key)+".offsetParent&&"+ToggleCell(key)+".matches(':focus')");
                    await p.Enter();
                    await p.Wait(In(F(input)+".bindingForm.choice.matches(':focus')"));
                    await p.Click(ToggleCell(key));
                    await p.Wait(In(F(input)+".dirty&&"+F(input)+".bindingForm.choice.value==='node:seed'&&"+F(input)+".saved.value.node==='follow'"));
                    Console.WriteLine("SOURCE r4 confirmed follow, draft seed retained, input editor focus, Escape and exact return");
                    await InspectInputs(p,"follow",key);
                    await p.Click(E(Use(key)));
                    await p.Wait(InputPin(key)+".matches(':focus')&&"+In(F(input)+".dirty&&"+F(input)+".bindingForm.choice.value==='node:seed'"));
                    await p.Click(Button("data-output-back"));await p.Wait(OutputPin("follow")+".matches(':focus')");
                    await p.Wait(IsFolded(key)+"&&!"+InputPin(key)+".offsetParent&&"+In(F(input)+".dirty&&"+F(input)+".bindingForm.choice.value==='node:seed'"));
                    await p.Click(ToggleCell(key));
                    Console.WriteLine("CELL local call draft seed retained, origin follow and consumer folds restored, input focus and reverse pin return");
                    await InspectInputs(p,"seed","follow");
                    await p.KeyPress("Escape","Escape",27,0);await p.Wait(OutputPin("seed")+".matches(':focus')");
                    That(Frames(store).Count==4&&host.Results==0,"Inspection saved or built draft");
                    await Commit(p,input,5);
                    await CheckStaleOrigin(viewer);
                    await InspectOrigin(p,key,"seed");
                    Console.WriteLine("SOURCE r5 read-only origin navigation, stale action inert, seed now confirmed");
                    await reader.Wait("!document.querySelector('dialog[data-logic-preview]')");
                    await InspectInputs(p,"follow");await p.Click(E("[data-logic-close]"));
                    await InspectInputs(p,"seed","follow",key);await p.Click(E(Use("follow")));
                    await p.Wait(InputPin("follow")+".matches(':focus')");
                    await p.Click(Button("data-output-back"));
                    Console.WriteLine("USES viewer focused locked target, stale after r5, private binding excluded, exact multiple and empty, Escape and return");
                    await p.Fill(link,second);await p.Click(Button("data-logic-open"));
                    var draftStep=E("[data-logic-step='"+key+"']");
                    await p.Wait(draftStep+"?.textContent.includes("+J(second)+")&&!"+draftStep+".textContent.includes("+J(first)+")");
                    await p.Click(E("[data-logic-cell='"+key+"']"));
                    await p.Wait(link+".value==="+J(second)+"&&"+In(F(slot)+".saved.value.feature==="+J(first)));
                    That(Frames(store).Count==5&&host.Results==0,"Link preview applied");
                    await p.Click(In(F(slot)+".reset"));await p.Wait(link+".value==="+J(first));
                    Console.WriteLine("LOGIC exact inserted call draft target, jump, original link retained, reset");
                    await p.Fill(link,second);await Commit(p,slot,6);
                    await p.Wait(In(F(input)+".saved.value.node==='seed'&&"+F(result)+".saved.value.node==="+J(key)));
                    That(host.Results==0,"Editing compiled");await Run(host,p,6,8);
                    await p.Click(At(slot,"[data-call-undo]"));await Commit(p,slot,7);
                    await p.Click(Button("data-open-local-action="+key));await p.Wait(name+".value==='Plus two'");
                    await p.Wait(Button("data-remove-local-action")+".disabled&&"+Button("data-local-usage")+".textContent.includes("+J(key)+")");
                    await p.Fill(body,"return x + 3;");await Save(p,8);
                    await Run(host,p,8,7);
                }catch{await Details(p);throw;}
            }
            await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
            await using(var p=await Open(host))
            {
                try{
                    await Find(p,graph);await Select(p,primary,"flow");
                    await p.Wait(Next("follow")+"==="+J(key)+"&&"+Next(key)+"==='assign'&&"+link+".value==="+J(first));
                    await p.Wait(In(F(result)+".saved.value.node==="+J(key)+"&&"+F("arg:"+key+":x")+".saved.value.node==='seed'"));
                    await InspectOrigin(p,key,"seed");
                    await InspectInputs(p,"seed","follow",key);await p.Click(E("[data-logic-close]"));
                    var presence="cell:presence:"+key;
                    var invite=await host.ParticipantReply("invite shared Author editor",true);
                    await using var peer=await browser.NewPage(host.Url+"project/shared/");
                    await peer.Fill("document.querySelector('#token')",invite["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
                    await peer.Open(graph);await peer.Fill(F(result)+".bindingForm.choice","node:seed");await peer.Wait(F(result)+".dirty");await peer.Close(graph);
                    await p.Fill(In(F(presence)+".input"),"false");
                    await p.Click(In(F(presence)+".save"));
                    await peer.Wait("$('closed-drafts').textContent.includes('반박')");
                    await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
                    await p.Wait(In("!"+F(presence)+".pending&&"+F(presence)+".dirty"));
                    await peer.Open(graph);await peer.Wait(F(result)+".bindingForm.choice.value==='node:seed'");
                    await peer.Click(F(result)+".reset");await peer.Wait("!"+F(result)+".dirty");
                    Console.WriteLine("Reader 403; closed return draft rebutted removal and retained selection");
                    await PeerList(peer,"seed",key);
                    await using var viewer=await OriginViewer(host,key,"seed");
                    That(Frames(store).Count==8,"Remove implicitly saved");await Commit(p,presence,9);
                    await peer.Wait("!document.querySelector('dialog[data-logic-preview]')");
                    await CheckStaleOrigin(viewer);
                    await viewer.Wait("!"+Q(Origin(key)));
                    await InspectOrigin(p,"follow","seed");
                    Console.WriteLine("SOURCE r8 after restart and call Undo, r9 deleted input rejected, remaining input kept");
                    await InspectInputs(p,"seed","follow");await p.Click(E("[data-logic-close]"));
                    Console.WriteLine("USES r8 restart, stale list dismissed on r9 removal, surviving input only");
                    That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==2,"Missing return inverse");
                    await p.Wait(Next("follow")+"==='assign'&&"+In(F(result)+".saved.value.node==='follow'"));
                    await peer.Confirm(graph,result,new{node="follow"});await Run(host,p,9,5);
                    await Select(p,primary,"reusable");
                    await p.Wait(Button("data-remove-local-action")+".disabled&&"+Button("data-local-usage")+".textContent.includes('복원')&&"+Button("data-local-usage")+".textContent.includes("+J(key)+")");
                    await Select(p,primary,"flow");
                    Console.WriteLine("LOCAL removed call still reserved for restoration by exact cell ID");
                    // A real sibling arm exists. A typed result from that arm
                    // must not be offered at, or accepted by, this consumer.
                    const string outside="insert:seed:follow";
                    await p.Fill(At(outside,"[data-part=insert-kind]"),"branch");
                    await p.Fill(At(outside,"[data-part=compound-first]"),"return true;");
                    await p.Fill(At(outside,"[data-part=compound-second]"),"return;");
                    await p.Fill(At(outside,"[data-part=branch-false]"),"return;");
                    await Commit(p,outside,10);
                    await p.Wait(Next("seed")+"!=='follow'");
                    string scope=(await p.Eval(Next("seed"))).S();
                    string TabOf(string port)=>Part(primary,"[data-branch-scope='"+scope+"'] [data-branch-port='"+port+"']");
                    string Tail(string from)=>"insert:"+scope+"/"+from+":"+scope+"/exit:return";
                    string Arm(string from)=>In(root+".nodes.find(n=>n.id==="+J(scope)+").graph.edges.find(e=>e.from==="+J(from)+").to");
                    async Task Choose(string edge,string target,string value,int n)
                    {
                        await PickFirst(p,target,n==13?"Bonus":"Plus two");
                        if(n==11){
                            await p.Wait(Mark(Tail("yes"))+"?.offsetParent&&"+Mark(Tail("no"))+"&&!"+Mark(Tail("no"))+".offsetParent");
                            var destinations=Part(primary,"[data-placement-options] select");
                            await p.Fill(destinations,edge);
                            await p.Wait(In("!"+F(edge)+".dirty"));
                            await p.Click(Part(primary,"[data-placement-options] button"));
                            await p.Wait(At(edge,"[data-arg-value=x]")+".offsetParent");
                            Console.WriteLine("PLACE inactive arm via exact destination, revealed on explicit placement");
                        }else await p.Click(Mark(edge));
                        await p.Wait(In(F(edge)+".compoundForm.callee.value==="+J(target)));
                        Console.WriteLine("PLACE nested r"+n+" "+edge+" -> "+target);
                        await p.Fill(At(edge,"[data-arg-value=x]"),value);
                        await Commit(p,edge,n);
                    }
                    await p.Click(TabOf("true"));await Choose(Tail("no"),first,"90",11);
                    await p.Wait(Arm("no")+"!=='exit:return'");
                    string no=(await p.Eval(Arm("no"))).S();
                    await p.Click(TabOf("true"));await Choose(Tail("yes"),first,"4",12);
                    await p.Wait(Arm("yes")+"!=='exit:return'");
                    string yes=(await p.Eval(Arm("yes"))).S();
                    await Choose(Tail(yes),Id("Bonus"),"1",13);
                    await p.Wait(Arm(yes)+"!=='exit:return'");
                    string sink=(await p.Eval(Arm(yes))).S(),port="arg:"+scope+"/"+sink+":x";
                    await p.Wait(In(F(port)+".bindingForm.options.some(o=>o.key==="+J("node:"+yes)+")&&!"+F(port)+".bindingForm.options.some(o=>o.key==="+J("node:"+no)+")"));
                    var output=Part(primary,"[data-cell-id='"+scope+"/"+yes+"'] [data-output-pin=return]");
                    await p.Wait(InputPin(scope+"/"+sink)+"&&!"+Part(primary,Origin(scope+"/"+sink)));
                    await p.Eval(output+".scrollIntoView({block:'center'})");await p.Click(output);
                    await p.Click(E("#window-popup [data-binding-field='"+port+"']"));
                    await p.Eval(In("(()=>{const send=window.fetch;window.fetch=async(path,options)=>{if(path===apiBase+'/api/submit'){window.fetch=send;const payload=JSON.parse(options.body);payload.value={node:"+J(no)+"};return send(path,{...options,body:JSON.stringify(payload)})}return send(path,options)}})()"));
                    await p.Click(In(F(port)+".save"));await p.Wait(In("!"+F(port)+".pending&&"+F(port)+".dirty"));
                    That(Frames(store).Count==13,"Sibling arm reference applied");await Commit(p,port,14);
                    await p.Wait(Arm("no")+"==="+J(no)+"&&"+Arm(yes)+"==="+J(sink));
                    await InspectOrigin(p,scope+"/"+sink,scope+"/"+yes);
                    Console.WriteLine("SOURCE constant offered no output, nested confirmed same-arm producer only");
                    var sinkFold=Part(primary,"[data-cell-collapse='"+scope+"/"+sink+"']");
                    await p.Click(sinkFold);await p.Wait("!"+InputPin(scope+"/"+sink)+".offsetParent");
                    await InspectInputs(p,scope+"/"+yes,scope+"/"+sink);
                    await p.Click(E(Use(scope+"/"+sink)));
                    await p.Wait(InputPin(scope+"/"+sink)+".matches(':focus')");
                    await p.Click(Button("data-output-back"));await p.Wait(output+".matches(':focus')");
                    await p.Wait(sinkFold+".getAttribute('aria-expanded')==='false'&&!"+InputPin(scope+"/"+sink)+".offsetParent");
                    Console.WriteLine("CELL nested external call folded before and after consumer jump, original output focused");
                    Console.WriteLine("USES nested same-arm call reached exactly, output focus restored");
                    Console.WriteLine("Sibling branch omitted from picker and rejected at submit. Original same-arm binding confirmed.");
                    await Run(host,p,14,5);

                }catch{await Details(p);throw;}
            }
            pass("Home local invocation, exact edge and typed pin edits, rejection, relink and inverse, confirmed body, restart, grouped call and return removal, approved executables");return;
        }
        string stable,extra;
        string Entry(string id,string selector)=>Part(primary,"[data-local-definition='"+id+"'] "+selector);
        string Remove(string id)=>Entry(id,"[data-remove-local-action]");
        string dialog=E("dialog[data-local-removal][open]"),approve=E("dialog[open] [data-confirm-removal]");
        await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,graph);
                await Select(p,primary,"reusable");
                await p.Click(add);await p.Fill(name,"New action");await p.Fill(body,"return x + 2;");
                await p.Click(Control("reset"));That(Frames(store).Count==0,"Cancel wrote");
                await p.Click(add);await p.Fill(name,"Independent");await p.Fill(body,"return x + 2;");
                await Save(p,1);await p.Click(undo);await Save(p,2);
                await Select(p,primary,"flow");
                var promote=Button("data-promote-action=seed");
                await p.Click(promote);await p.Wait(body+".value==='return x + 1;'");
                await p.Click(Control("reset"));await Select(p,primary,"flow");
                await p.Click(promote);await p.Fill(name,"Increment");
                await Select(p,primary,"flow");await p.Click(Button("data-logic-open"));
                await p.Wait(E("[data-logic-step=seed]")+".textContent.includes('Increment')&&!"+E("[data-logic-step=follow]")+".textContent.includes('Increment')&&"+E("[data-logic-local]")+".textContent.includes('return x + 1;')");
                await p.Click(E("[data-logic-cell=follow]"));await p.Wait(Button("data-cell-select=follow")+".matches(':focus')");
                await Select(p,primary,"reusable");await p.Wait(name+".value==='Increment'");
                That(Frames(store).Count==2,"Promotion preview committed");
                var invite=await host.ParticipantReply("invite shared Author editor",true);
                await using var peer=await browser.NewPage(host.Url+"project/shared/");
                await peer.Fill("document.querySelector('#token')",invite["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
                await peer.Open(graph);await peer.Input(graph,"node:follow","return x + 8;");
                await peer.Wait(Source("follow")+".dirty");await peer.Close(graph);
                await Save(p,3);
                stable=(await p.Eval(Control("saved.value[0].id"))).S();
                await p.Click(Button("data-local-site=follow"));await p.Click(Control("save"));
                await peer.Wait("$('closed-drafts').textContent.includes('반박')");
                await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
                await p.Wait(In("!"+group+".pending&&"+group+".dirty"));
                That(Frames(store).Count==3,"Rebutted group was applied");
                await peer.Open(graph);await peer.Wait(Source("follow")+".input.value==='return x + 8;'");
                await peer.Click(Source("follow")+".reset");await peer.Wait("!"+Source("follow")+".dirty");
                await Save(p,4);
                await peer.Wait(group+".saved.version===4");await peer.Wait(Source("follow")+".input.disabled");
                That((await ApiResult(peer,"/project/shared/api/propose",new{id=graph,field="node:follow",version=1}))[0].I()==403,"Linked source write allowed");
                var view=await host.ParticipantReply("invite shared Reader viewer",true);
                await using var reader=await browser.NewPage(host.Url+"project/shared/");
                await reader.Fill("document.querySelector('#token')",view["invitation"].S());await reader.Click("document.querySelector('#join')");await reader.Wait("connected");
                await reader.Open(graph);await reader.Wait(group+"?.canWrite===false");
                That((await ApiResult(reader,"/project/shared/api/propose",new{id=graph,field=(await p.Eval(Control("name"))).S(),version=4}))[0].I()==403,"Reader write allowed");
                Console.WriteLine("Disjoint sibling passed, closed draft rebutted attachment, retry approved, linked source and viewer writes refused");
                That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==2,"Missing call membership touch");
                await p.Wait(In(Source("seed")+".input.disabled&&"+Source("follow")+".input.disabled"));
                var used=Entry(stable,"[data-local-usage]");
                await p.Wait(Remove(stable)+".disabled&&"+used+".textContent.includes('seed')&&"+used+".textContent.includes('follow')");
                await reader.Wait(group+".section.querySelector('[data-remove-local-action]').disabled");
                await p.Click(Button("data-local-site-visit=follow"));
                await p.Click(Button("data-open-local-action=follow"));await p.Wait(name+".value==='Increment'");
                await p.Fill(body,"return Increment(x);");await p.Click(Control("save"));
                await p.Wait(In("!"+group+".pending&&"+group+".dirty&&"+group+".state.textContent.includes('초안')"));
                That(Frames(store).Count==4,"Recursive body committed");
                await p.Wait(body+".value==='return Increment(x);'");await p.Click(Control("reset"));
                await p.Fill(body,"return x + 3;");
                await Select(p,primary,"flow");await p.Click(Button("data-logic-open"));
                await p.Wait(E("[data-logic-local='"+stable+"']")+".textContent.includes('return x + 3;')&&"+E("[data-logic-step=seed]")+".textContent.includes("+J(stable)+")&&"+E("[data-logic-step=follow]")+".textContent.includes("+J(stable)+")");
                await reader.Click(Page.State(graph,"node:seed")+".row.card.querySelector('[data-logic-open]')");
                await reader.Wait("document.querySelector('[data-logic-local="+J(stable)+"]')?.textContent.includes('return x + 1;')&&!document.querySelector('[data-logic-preview]').textContent.includes('return x + 3;')");
                // Keep the reader snapshot open until the owner saves a new version.
                await p.Click(E("[data-logic-close]"));await Select(p,primary,"reusable");
                await p.Wait(body+".value==='return x + 3;'");
                Console.WriteLine("LOGIC local promotion, same title exact cell jump, two shared uses by ID, reader sees confirmed definition only");
                That(host.Results==0,"Save invoked compiler");
                await Run(host,p,4,5);
                // Omit a touched cell from the target-only notice. The host must
                // recompute the complete set at submit, regardless of client UX.
                await p.Eval(In("(()=>{const send=window.fetch;window.fetch=async(path,options)=>{if(path===apiBase+'/api/propose'){window.fetch=send;const payload=JSON.parse(options.body);payload.basis.pop();return send(path,{...options,body:JSON.stringify(payload)})}return send(path,options)}})()"));
                await p.Click(Control("save"));
                await p.Wait(In("!"+group+".pending&&"+group+".dirty&&"+group+".state.textContent.includes('초안')"));
                That(Frames(store).Count==4,"Partial target list committed");
                await peer.Confirm(graph,"node:follow","return x + 1;");
                Console.WriteLine("Recursive definition and incomplete proposal refused, confirmed r4 retained");
                await Save(p,5);await peer.Confirm(graph,"node:follow","return x + 3;");
                await reader.Wait("!document.querySelector('[data-logic-preview]')&&"+group+".saved.version===5");
                await reader.Click(Page.State(graph,"node:seed")+".row.card.querySelector('[data-logic-open]')");
                await reader.Wait("document.querySelector('[data-logic-local="+J(stable)+"]')?.textContent.includes('return x + 3;')");
                await reader.Click("document.querySelector('[data-logic-close]')");
                Console.WriteLine("LOGIC reader snapshot closed on new commit, same ID reopened at r5");
                That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==3,"Missing atomic materialization");
                await Run(host,p,5,9);
            }catch{await Diagnostic(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,graph);await Select(p,primary,"reusable");
                await p.Wait(Control("saved.value[0].id")+"==="+J(stable)+"&&"+body+".value==='return x + 3;'");
                await p.Wait(Button("data-local-site=seed")+".checked&&"+Button("data-local-site=follow")+".checked");
                await p.Click(undo);await p.Wait(body+".value==='return x + 1;'");
                That(Frames(store).Count==5,"Undo implicitly saved");
                await Save(p,6);
                That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==3,"Missing grouped inverse");
                await Run(host,p,6,5);
                await p.Click(Button("data-local-site=follow"));await Save(p,7);
                await p.Wait(In("!"+Source("follow")+".input.disabled&&"+Source("seed")+".input.disabled"));
                await p.Click(undo);await Save(p,8);
                await p.Wait(In(Source("follow")+".input.disabled&&"+Source("seed")+".input.disabled"));
                await p.Click(add);
                string fresh=In(group+".section.querySelectorAll('[data-local-action-name]')[1]");
                var freshBody=In(group+".section.querySelectorAll('[data-local-action-body]')[1]");
                await p.Fill(freshBody,"return x + 4;");
                await p.Eval(fresh+".focus()");
                foreach(var invalid in new[]{"  "," iNcreMENT "}){
                    await p.Fill(fresh,invalid);
                    await p.Wait(fresh+".getAttribute('aria-invalid')==='true'&&"+Control("save.disabled"));
                }
                await p.Escape();await p.Wait(fresh+".value!==' iNcreMENT '&&"+freshBody+".value==='return x + 4;'");
                await p.Fill(fresh,"Bonus");await Save(p,9);
                extra=(await p.Eval(Control("saved.value[1].id"))).S();
                That(extra!=stable,"Definition ID collision");
                await p.Wait(In(Row(graph)+".callCatalog.some(c=>c.id==="+J(Id("Bonus"))+")&&"+Row(graph)+".callCatalog.some(c=>c.id==="+J("$local:"+extra)+")"));
                Console.WriteLine("LOCAL duplicate trimmed/case and empty blocked, Escape kept body, distinct project Bonus");
                await p.Click(Remove(extra));await p.Wait(dialog+".textContent.includes("+J(extra)+")");
                await p.Escape();await p.Wait("!"+dialog+"&&"+Remove(extra)+".matches(':focus')&&!"+Control("dirty"));
                await p.Click(Remove(extra));await p.Click(approve);await p.Wait(Control("dirty")+"&&!"+Remove(extra));
                That(Frames(store).Count==9&&host.Results==1,"Deletion applied before Save");
                await p.Click(Control("reset"));await p.Wait(Remove(extra)+"&&!"+Control("dirty"));
                var invite=await host.ParticipantReply("invite shared Rename editor",true);
                await using var writer=await browser.NewPage(host.Url+"project/shared/");
                await writer.Fill("document.querySelector('#token')",invite["invitation"].S());await writer.Click("document.querySelector('#join')");await writer.Wait("connected");
                await writer.Open(graph);await writer.Wait(group+"?.saved.value.length===2");
                await p.Click(Remove(extra));await p.Wait(dialog);
                await writer.Fill(group+".section.querySelectorAll('[data-local-action-name]')[1]","Renamed");
                await writer.Click(group+".save");await p.Wait(Control("saved.value[1].name")+"==='Renamed'");
                await p.Click(approve);await p.Wait("!"+dialog+"&&!"+Control("dirty")+"&&"+Remove(extra));
                That(Frames(store).Count==10,"Stale confirmation persisted");
                Console.WriteLine("LOCAL Escape and draft cancellation, remote rename invalidated open confirmation at r10");
                await p.Click(Remove(extra));await p.Wait(dialog+".textContent.includes('Renamed')");
                await p.Click(approve);await Save(p,11);await writer.Wait(group+".saved.value.length===1");
                That(Frames(store)[^1].Commit["Changes"]!.AsArray().Count==1,"Unused removal touched other targets");
                await p.Wait(Control("saved.value[0].id")+"==="+J(stable)+"&&"+Remove(stable)+".disabled");
                await Run(host,p,11,5);
            }catch{await Diagnostic(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,graph);await Select(p,primary,"reusable");
                await p.Wait("!"+Remove(extra)+"&&"+Remove(stable)+".disabled");
                await p.Click(undo);
                await p.Wait(Entry(extra,"[data-local-action-name]")+".value==='Renamed'&&"+Entry(extra,"[data-local-action-body]")+".value==='return x + 4;'");
                That(Frames(store).Count==11&&host.Results==0,"Undo wrote or compiled");
                await Save(p,12);
                await p.Wait(Control("saved.value[1].id")+"==="+J(extra)+"&&"+Control("saved.value[0].id")+"==="+J(stable));
                await Run(host,p,12,5);
                Console.WriteLine("LOCAL exact unused removal r11, restart and explicit r12 restoration kept original ID, body, linked sibling and output");
            }catch{await Diagnostic(p);throw;}
        }
        pass("Home document-owned functions, creation and Undo, promotion and exact same-labelled sites, retained typed output, recursion refused, shared edit, replay, grouped Undo, confirmed builds");
    }
}
