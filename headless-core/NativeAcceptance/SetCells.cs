using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task SetCells()
    {
        await SetCellHome();
        string source=Path.Combine(tools.Root,"set-cells"),store=source+"-store",graph=Id("FirstBody"),
            local="$local-binding:fresh",presence="$local-presence:fresh",ret="$return-binding";
        await tools.Emit(source,"--emit-overlay-plain-io-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string first="",second="";
        async Task SetDraft(Page p,string slot,string id,object value)
        {
            string form=Page.Field(graph,slot);
            await p.Fill(form+".querySelector('[data-part=\"insert-kind\"]')","set");
            await p.Fill(form+".querySelector('[data-part=\"set-local\"]')",id);
            var binding=Parse(J(value));
            await p.Fill(form+".querySelector('[data-set-binding]')",binding["local"] is {} sourceId?"local:"+sourceId.S():"constant");
            if(binding["constant"] is {} constant)await p.Fill(form+".querySelector('[data-set-value]')",constant.ToJsonString());
        }
        async Task Run(string value)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Contains("plain="+value,StringComparison.Ordinal)&&receipt["stdout"].S().Contains("again="+value,StringComparison.Ordinal),"Native set execution: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await Monitor(p);await Monitor(q);
            await p.Input(graph,"$local-new",J(new{id="fresh",name="Fresh",type="int",initial=new{constant=3}}));await p.Button(graph,"$local-new");
            await r.Confirm(graph,local,new{constant=3});await p.Wait("!"+Page.State(graph,"$local-new")+".dirty");
            await BindingSave(p,graph,ret,new{local="fresh"});await r.Confirm(graph,ret,new{local="fresh"});
            const string slot="insert:assign:out_total";
            await SetDraft(p,slot,"fresh",new{constant=12});
            await RejectSubmit(p,graph,slot,new{kind="set",local="fresh",value=new{constant=true}},store,"Invalid field value");
            await RejectSubmit(p,graph,slot,new{kind="set",local="missing",value=new{constant=12}},store,"Invalid field value");
            int before=Frames(store).Count;await p.Button(graph,slot);await r.Confirm(graph,slot,new{kind="set",local="fresh",value=new{constant=12}});
            That(Frames(store).Count==before+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==1,"Native set did not commit as one structural record");
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.kind==='set'&&n.local==='fresh')");
            first=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.kind==='set'&&n.local==='fresh').id")).S();
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==="+J(first)+").implementation===undefined");
            string arg="arg:"+first+":value";
            await q.Confirm(graph,arg,new{constant=12});
            await BindingSave(q,graph,arg,new{constant=20});await r.Confirm(graph,arg,new{constant=20});
            string next="insert:"+first+":out_total";
            await SetDraft(p,next,"borrowed",new{local="fresh"});
            await p.Button(graph,next);await r.Confirm(graph,next,new{kind="set",local="borrowed",value=new{local="fresh"}});
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.kind==='set'&&n.local==='borrowed'&&n.id!=='assign')");
            second=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.kind==='set'&&n.local==='borrowed'&&n.id!=='assign').id")).S();
            await q.Confirm(graph,"arg:"+second+":value",new{local="fresh"});
            await BindingDraft(q,graph,"arg:"+second+":value",new{constant=99});
            string cell="cell:presence:"+second;
            await p.Input(graph,cell,"false");await Rebut(p,q,graph,cell,graph,cell,store,"셀 삭제 저장");
            await q.Button(graph,"arg:"+second+":value","초안 취소");await p.Button(graph,cell,"초안 취소");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        await Run("20,20,20");Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,"arg:"+first+":value",new{constant=20});
            await Toggle(p,graph,"cell:presence:"+second,false,compound:false);await p.Confirm(graph,"cell:presence:"+second,false);
        }
        await Run("8,20,8");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await Toggle(p,graph,"cell:presence:"+second,true,compound:false);await p.Confirm(graph,"cell:presence:"+second,true);
            await p.Confirm(graph,"arg:"+second+":value",new{local="fresh"});
            await BindingSave(p,graph,ret,new{node="seed"});
            await Toggle(p,graph,"cell:presence:"+second,false,compound:false);await p.Confirm(graph,"cell:presence:"+second,false);
            await Toggle(p,graph,"cell:presence:"+first,false,compound:false);await p.Confirm(graph,"cell:presence:"+first,false);
            var before=Snapshot(store);
            await p.Input(graph,presence,"false");await p.Button(graph,presence,"로컬 삭제 저장");
            await p.Wait(Page.State(graph,presence)+".state.textContent.includes('graph_dependency')");Same(store,before);
            await p.Button(graph,presence,"초안 취소");
            await Toggle(p,graph,"cell:presence:"+first,true,compound:false);await p.Confirm(graph,"cell:presence:"+first,true);
            await Toggle(p,graph,"cell:presence:"+second,true,compound:false);await p.Confirm(graph,"cell:presence:"+second,true);
            await BindingSave(p,graph,ret,new{local="fresh"});
        }
        await Run("20,20,20");Same(source+"-offline",original);
        pass("native typed value-setting cell creation and independent binding edit, actual local/alias write, no C# record, peer rebuttal and grouped removal/Undo, archived storage dependency guard, replay and Build/Run");
    }

    async Task SetCellHome()
    {
        string source=Path.Combine(tools.Root,"set-value-home"),store=source+"-store",config=source+".json";
        await tools.Emit(source,"--emit-overlay-plain-io-fixture");
        string path=Path.Combine(source,"alpha","graph.json");
        var tree=Parse(File.ReadAllText(path));
        var locals=tree["locals"]!.AsArray();
        locals.Add(Parse(J(new{id="flag",name="Counter",type="bool",initial=new{constant=true}})));
        locals.Add(Parse(J(new{id="note",name="Counter",type="string",initial=new{constant="seed"}})));
        File.WriteAllText(path,tree.ToJsonString());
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
        async Task Run(HomeHost host,Page p,int revision,string expected)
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
            That(proof.Code==0&&proof.Out.Contains("plain="+expected)&&proof.Out.Contains("again="+expected),"Runtime used wrong source "+proof.Out+proof.Err);
            Console.WriteLine("Approved r"+revision+" "+proof.Out.Trim());
            Same(source,original);That(Frames(store).Count==revision,"Build wrote a revision");
        }
        const string slot="insert:assign:out_total";
        string State(string name)=>Page.State(graph,name);
        string F(string name)=>In(State(name));
        string At(string selector)=>In(Page.Field(graph,slot)+"?.querySelector("+J(selector)+")");
        string kind=At("[data-part=insert-kind]"),target=At("[data-part=set-local]"),binding=At("[data-set-binding]"),value=At("[data-set-value]");
        string candidate=In("setDraft("+State(slot)+")");
        async Task Commit(Page p,string field,int revision)
        {
            await p.Click(F(field)+".save");await p.Wait("!"+F(field)+".pending");
            That((await p.Eval("!"+F(field)+".dirty"))!.GetValue<bool>(),"Save rejected "+await p.Eval(F(field)+".state.textContent"));
            await p.Wait(model+".info.revision==="+revision);
            That(Frames(store).Count==revision,"Extra journal frame");
            Console.WriteLine("SET r"+revision+" "+field+" · "+Frames(store)[^1].Commit["Changes"]!.AsArray().Count+" targets");
        }
        const string outName="$output-binding:total";
        string outputField=F(outName),outputChoice=outputField+".bindingForm.choice";
        string exportLink=Part(primary,"[data-export-declaration=out_total]"),back=Part(primary,"[data-export-back]");
        async Task OutputEditor(Page p)
        {
            await p.Click(exportLink);
            await p.Wait(Part(primary,"[data-export-origin=out_total] [data-export-sites=total]")+".matches(':focus')");
            await p.Click(Part(primary,"[data-document-target='$output-binding:total']"));
            await p.Wait(outputChoice+".matches(':focus')&&"+back);
        }
        const string create="$local-new",edge="insert:seed:assign";
        string D(string css)=>In(Page.Field(graph,create)+"?.querySelector("+J(css)+")");
        string S(string css)=>In(Page.Field(graph,edge)+"?.querySelector("+J(css)+")");
        string name=D("[data-local-name]"),type=D("[data-local-type]"),initial=D("[data-local-initial]"),
            add=S("[data-create-local]"),destination=S("[data-part=set-local]"),declaration=F(create);
        string key,created,inserted;
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"flow");
            await p.Fill(E("#catalog-search"),"Counter");
            var localHit=E("[data-finder-call='"+graph+"'][data-script-pin='$local-binding:flag']");
            await p.Wait(localHit+"?.textContent.includes('bool')");
            await p.Wait(E("[data-script-pin='$local-binding:note']")+"?.textContent.includes('string')");
            await FlowPointer(p,localHit,"Counter bool variable");
            await p.Wait(F("$local-binding:flag")+".bindingForm.choice===document.querySelector('iframe[data-project=shared]').contentDocument.activeElement");
            await p.Fill(E("#catalog-search"),"FirstBody");
            Console.WriteLine("WIRING project search disambiguated same-named bool/string variables");
            var seed=F("node:seed")+".input";
            await p.Fill(seed,"return x + 41;");
            await p.Fill(kind,"set");await p.Wait(F(slot)+".input.hidden&&"+F(slot)+".save.disabled");
            await p.Wait("[..."+target+".options].filter(o=>o.textContent.includes('Counter')).length===3");
            await p.Fill(target,"flag");await p.Fill(binding,"constant");await p.Fill(value,"false");
            await p.Wait(candidate+".value.constant===false&&![..."+binding+".options].some(o=>o.value==='local:counter')");
            await p.Fill(target,"note");await p.Wait("!"+binding+".value&&"+F(slot)+".save.disabled");
            await p.Fill(binding,"constant");await p.Fill(value,"가\\n\"<tag>\"");await p.Wait(candidate+".value.constant==="+J("가\\n\"<tag>\""));
            await p.Fill(value,new string('x',4097));await p.Wait(F(slot)+".save.disabled&&"+candidate+"===null");
            await p.Fill(target,"borrowed");await p.Fill(binding,"constant");
            foreach(string invalid in new[]{"","1.5","1e3","2147483648","-2147483649"})
            {
                await p.Fill(value,invalid);await p.Wait(candidate+"===null&&"+F(slot)+".save.disabled");
            }
            await p.Fill(value,"-2147483648");await p.Wait(candidate+".value.constant===-2147483648");
            await p.Fill(value,"0");await p.Wait(candidate+".value.constant===0");
            await p.Fill(binding,"input:n");await p.Wait(candidate+".value.input==='n'");
            await p.Fill(binding,"node:seed");await p.Wait(candidate+".value.node==='seed'");
            await p.Wait("![..."+binding+".options].some(o=>['local:note','local:flag','input:total','node:out_total'].includes(o.value))");
            await p.Click(F(slot)+".reset");await p.Wait(kind+".value==='code'&&!"+F(slot)+".dirty");
            That(Frames(store).Count==0&&host.Results==0,"Typing or cancel wrote or built");
            Console.WriteLine("SET duplicate labels by ID, bool false, string limit, int bounds, zero, n and seed, wrong types excluded, cancel");
            var invite=await host.ParticipantReply("invite shared SetReader viewer",true);
            await using var viewer=await browser.NewPage(host.Url+"project/shared/");
            await viewer.Fill(Q("#token"),invite["invitation"].S());await viewer.Click(Q("#join"));await viewer.Wait("connected");
            await viewer.Open(graph);await viewer.Wait(State(slot)+".compoundForm.mode.disabled");
            That((await ApiResult(viewer,"/project/shared/api/script-pins",new{}))[0].I()==403,"Viewer read owner wiring");
            That((await ApiResult(viewer,"/project/shared/api/propose",new{id=graph,field=slot,version=0}))[0].I()==403,"Viewer proposed set");
            await p.Fill(kind,"set");await p.Fill(target,"note");await p.Fill(binding,"constant");await p.Fill(value,"keep");
            await p.Fill(F("$local-presence:note")+".input","false");
            await Commit(p,"$local-presence:note",1);
            await p.Wait(target+".value==='note'&&"+target+".selectedOptions[0].disabled&&"+candidate+"===null&&"+F(slot)+".save.disabled");
            await p.Wait(value+".value==='keep'&&"+seed+".value==='return x + 41;'");
            await p.Click(F(slot)+".reset");
            Console.WriteLine("SET stale target removed, no fallback, text kept, viewer 403");
            await p.Fill(kind,"set");await p.Fill(target,"borrowed");await p.Fill(binding,"local:counter");
            await p.Wait(candidate+".value.local==='counter'&&"+seed+".value==='return x + 41;'");
            await viewer.Wait(State(slot)+".saved.value===null&&!"+State(slot)+".dirty");
            await viewer.Wait(State(create)+".localCreation.name.disabled");
            await p.Click(At("[data-create-local]"));await p.Wait(name+".matches(':focus')&&"+type+".disabled");
            await p.Fill(name,"NotAdded");await p.Wait("!"+declaration+".save.disabled");
            await Commit(p,slot,2);
            await p.Wait(declaration+".save.disabled&&"+D("[data-local-feedback]")+".textContent.includes('실행선')");
            await p.Click(declaration+".reset");await p.Wait("!"+declaration+".dirty");
            That(Frames(store).Count==2,"Stale edge created a declaration");
            Console.WriteLine("CREATE viewer locked, actual edge replaced while editing, stale declaration blocked and cancelled");
            await viewer.Confirm(graph,slot,new{kind="set",local="borrowed",value=new{local="counter"}});
            key=(await p.Eval(F(slot)+".callKey")).S();
            string argument="arg:"+key+":value";
            await p.Wait(F(argument)+"?.saved.value.local==='counter'");
            await Select(p,primary,"locals");
            await p.Click(Part(primary,"[data-local-sites=counter]"));
            await p.Click(E("[data-local-use=read][data-local-cell='"+key+"']"));
            await p.Wait(Part(primary,"[data-cell-id='"+key+"'] [data-input-pin=value]")+".matches(':focus')");
            await p.Click(Part(primary,"[data-output-back]"));
            await p.Click(Part(primary,"[data-local-sites=borrowed]"));
            await p.Wait(E("[data-local-use=write][data-local-cell='"+key+"']"));
            await p.KeyPress("Escape","Escape",27,0);
            await p.Wait(seed+".value==='return x + 41;'");
            That(Frames(store).Count==2&&host.Results==0,"Implicit submit");
            Console.WriteLine("SET read counter and write borrowed, exact inserted cell and pin, separate body draft isolated");
            await Run(host,p,2,"3,3,3");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"flow");
            string presence="cell:presence:"+key,argument="arg:"+key+":value";
            await p.Wait(F(argument)+"?.saved.value.local==='counter'&&"+F(presence)+".saved.value===true");
            string link=Part(primary,"[data-local-declaration='"+key+"']");
            await p.Eval(In("window.formerLink="+Card(graph)+".querySelector('[data-local-declaration="+key+"]');true"));
            await p.Wait(link+".dataset.localIdentity==='borrowed'");
            await p.Fill(F(presence)+".input","false");await Commit(p,presence,3);
            await p.Wait(F(argument)+".input.disabled");
            await p.Wait("!"+link);await p.Eval(In("formerLink.click()"));
            await p.Wait(Body(primary)+".dataset.functionPage==='flow'&&!"+Part(primary,"[data-local-return]"));
            Console.WriteLine("DECLARE removed inserted set link inert");
            await Run(host,p,3,"8,3,8");
            await p.Fill(F(presence)+".input","true");await Commit(p,presence,4);
            await p.Wait(F(argument)+".saved.value.local==='counter'&&!"+F(argument)+".input.disabled");
            await p.Click(link);await p.Wait(Part(primary,"[data-local-sites=borrowed]")+".matches(':focus')");
            await p.Click(Part(primary,"[data-local-return]"));
            await p.Wait(Part(primary,"[data-cell-id='"+key+"']")+".dataset.selected==='true'");
            await Run(host,p,4,"3,3,3");
            Console.WriteLine("SET restart, undo removal and same binding restored");
            string seed=F("node:seed")+".input";
            await p.Fill(seed,"return x + 42;");
            await p.Fill(S("[data-part=insert-kind]"),"set");await p.Click(add);
            await p.Wait(name+".matches(':focus')");
            await p.Fill(name,"  COUNTER  ");await p.Wait(declaration+".save.disabled&&"+D("[data-local-feedback]")+".textContent.includes('이름')");
            await p.Fill(name,"결과");await p.Fill(type,"bool");await p.Wait(initial+".value==='false'&&!"+declaration+".save.disabled");
            await p.Fill(type,"string");await p.Wait(initial+".value===''&&!"+declaration+".save.disabled");
            await p.Fill(initial,new string('a',4097));await p.Wait(declaration+".save.disabled");
            await p.Fill(type,"int");await p.Fill(initial,"2147483648");await p.Wait(declaration+".save.disabled");
            await p.KeyPress("Escape","Escape",27,0);
            await p.Wait(destination+".matches(':focus')&&!"+destination+".value&&!"+declaration+".dirty");
            That(Frames(store).Count==4,"Cancel committed");
            await p.Fill(destination,"counter");await p.Fill(S("[data-set-binding]"),"constant");await p.Fill(S("[data-set-value]"),"21");
            await p.Click(add);await p.Fill(name," 결과 ");await p.Fill(initial,"23");
            await p.Wait(type+".disabled&&!"+declaration+".save.disabled");
            created=(await p.Eval(D("[data-local-id]")+".textContent")).S();
            That(created.StartsWith("local_")&&Frames(store).Count==4,"Draft declared without Save");
            await Commit(p,create,5);
            await p.Wait(destination+".value==="+J(created)+"&&"+destination+".matches(':focus')");
            await p.Wait(F("$local-binding:"+created)+".saved.value.constant===23&&"+F(edge)+".saved.value===null&&"+F(edge)+".dirty");
            await p.Wait(S("[data-set-value]")+".value==='21'&&"+seed+".value==='return x + 42;'");
            That(Frames(store).Count==5,"Return auto-inserted");
            Console.WriteLine("CREATE duplicate, primitive defaults, invalid bounds, Escape, exact ID and focus, value kept, declaration alone r5");
            await Commit(p,edge,6);
            // The journal acknowledgement can precede the new field announcement.
            await p.Wait(F(edge)+".callKey");inserted=(await p.Eval(F(edge)+".callKey")).S();
            await p.Wait(F("arg:"+inserted+":value")+"?.saved.value.constant===21");
            await p.Fill(E("#catalog-search"),"결과");
            await p.Wait(E("[data-script-pin='arg:"+inserted+":value']")+"?.textContent.includes('21')");
            await p.Fill(F(argument)+".bindingForm.choice","local:"+created);await Commit(p,argument,7);
            await p.Wait(E("[data-script-pin='arg:"+key+":value']")+"?.textContent.includes('결과')");
            await p.Fill(E("#catalog-search"),"FirstBody");
            await p.Wait(seed+".value==='return x + 42;'");
            await p.Click(Part(primary,"[data-local-declaration='"+inserted+"']"));
            await p.Wait(Part(primary,"[data-local-sites='"+created+"']")+"?.matches(':focus')");
            await p.Click(Part(primary,"[data-local-sites='"+created+"']"));
            await p.Wait(E("[data-local-use=read][data-local-cell='"+key+"']")+"&&"+E("[data-local-use=write][data-local-cell='"+inserted+"']"));
            await p.KeyPress("Escape","Escape",27,0);await p.Click(Part(primary,"[data-local-return]"));
            await p.Wait(seed+".value==='return x + 42;'&&"+Part(primary,"[data-cell-id='"+inserted+"']")+".dataset.selected==='true'");
            That(Frames(store).Count==7,"Created declaration visit saved a change");
            Console.WriteLine("DECLARE fresh stable ID, direct reader and writer, Escape and body preserved");
            await Run(host,p,7,"21,3,21");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"flow");
            string presence="cell:presence:"+inserted;
            await p.Wait(F("arg:"+key+":value")+".saved.value.local==="+J(created)+"&&"+F(edge)+".saved.value.local==="+J(created));
            await p.Fill(F(presence)+".input","false");await Commit(p,presence,8);
            await Run(host,p,8,"23,3,23");
            await p.Fill(F(presence)+".input","true");await Commit(p,presence,9);
            await Run(host,p,9,"21,3,21");
            Console.WriteLine("CREATE restart, initializer after cell removal, same declaration, cell and argument after grouped Undo");
            await Select(p,primary,"locals");
            await p.Click(Part(primary,"[data-document-target='$local-new']"));await p.Wait(name+".matches(':focus')");
            await p.Fill(name,"표시");await p.Fill(type,"bool");
            var flag=(await p.Eval(D("[data-local-id]")+".textContent")).S();
            string active="$local-presence:"+flag,stored=F("$local-binding:"+flag);
            await Commit(p,create,10);await p.Wait(stored+"?.saved.value.constant===false");
            await p.Fill(F(active)+".input","false");await Commit(p,active,11);await p.Wait(stored+".input.disabled");
            await p.Fill(F(active)+".input","true");await Commit(p,active,12);
            await p.Wait("!"+stored+".input.disabled&&"+stored+".saved.value.constant===false");
            await p.Fill(name,"표시문");await p.Fill(type,"string");await p.Fill(initial,"007");
            var text=(await p.Eval(D("[data-local-id]")+".textContent")).S();
            await Commit(p,create,13);await p.Wait(F("$local-binding:"+text)+"?.saved.value.constant==='007'");
            That(flag!=created&&text!=flag&&text!=created,"Declaration ID reused");
            await Run(host,p,13,"21,3,21");
            Console.WriteLine("CREATE locals tab, false stored and presence Undo, string 007 preserved, distinct IDs and approved r13");
            await Select(p,primary,"flow");
            var seed=F("node:seed")+".input";
            await p.Fill(seed,"return x + 99;");await p.Eval(seed+".setSelectionRange(2,7)");
            await OutputEditor(p);
            await p.Wait(outputChoice+".value==='local:borrowed'&&![..."+outputChoice+".options].some(o=>['local:note','local:flag','input:total','node:out_total'].includes(o.value))");
            await p.Fill(outputChoice,"constant");await p.Fill(outputField+".input","2147483648");
            await p.Wait(outputField+".save.disabled&&"+outputField+".dirty");
            await p.Click(outputField+".reset");await p.Wait(outputChoice+".value==='local:borrowed'");
            await p.Click(back);await p.Wait(Part(primary,"[data-cell-id=out_total]")+".dataset.selected==='true'&&"+seed+".value==='return x + 99;'");
            That(Frames(store).Count==13,"Lookup or cancel wrote a revision");
            Console.WriteLine("EXPORT exact total, unsupported sources excluded, overflow blocked, cancel, unrelated seed retained");
            await OutputEditor(p);await p.Fill(outputChoice,"constant");await p.Fill(outputField+".input","47");
            await p.Wait(outputField+".saved.value.local==='borrowed'&&"+outputField+".dirty");
            await Commit(p,outName,14);await p.Wait(outputField+".saved.value.constant===47&&!"+back+".disabled");
            await p.Click(back);await p.Wait(Part(primary,"[data-cell-id=out_total]")+".dataset.selected==='true'&&"+seed+".value==='return x + 99;'");
            await Run(host,p,14,"21,3,47");
            Console.WriteLine("EXPORT out total constant 47 approved, returned to out_total");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"flow");await OutputEditor(p);
            await p.Wait(outputChoice+".value==='constant'&&"+outputField+".input.value==='47'");
            await p.Click(Part(primary,"[data-export-undo=total]"));
            await p.Wait(outputField+".dirty&&"+outputChoice+".value==='local:borrowed'&&"+outputField+".saved.value.constant===47");
            That(Frames(store).Count==14,"Undo preview wrote a revision");
            await Commit(p,outName,15);await p.Wait(outputField+".saved.value.local==='borrowed'&&!"+back+".disabled");
            await p.Click(back);await Run(host,p,15,"21,3,21");
            Console.WriteLine("EXPORT restart r14, prior local as private draft, explicit Undo r15 and approved execution");
        }
    }
}
