using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalMcpStructure()
    {
        string source=Path.Combine(tools.Root,"mcp-structure"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        const string description="$description",project="shared";
        string root=W("Newroot"),child=W("Newchild"),variant=W("Variant"),outside=W("Outside");
        await LegacyFixture(source,closed:true);
        Append(source,"project.cproj","""element Outside concept "outside.celem";""");
        Write(source,"outside.celem",$$"""concept {{outside}} { description "A metadata-only parent"; }""");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store,["--integrated-data-only"]);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=project,label="Native structure",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,closedDataOnly=true,collaborationOwnerHash=hash}}}));
        var adapterBuild=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers"]);
        That(adapterBuild.Code==0,"Existing MCP adapter build failed: "+adapterBuild.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var environment=McpEnvironment();
        string Model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string Slot(string id,string field)=>Page.State(id,field);
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));
            await p.Wait("!"+UI("catalog")+".hidden");await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait(Model+"?.ready===true");await p.Click(UI("mcp-toggle"));await p.Wait(Model+".mcpState!==null");return p;
        }
        async Task Open(Page p,string id)
        {await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));}
        async Task Review(Page p,string task)
        {
            await p.Wait("!"+Model+".mcpSending");await p.Click(UI("mcp-refresh"));
            await p.Wait("!"+Model+".mcpSending&&"+Model+".mcpState.proposals.some(x=>x.task==="+J(task)+")");
            await p.Fill(UI("mcp-proposals"),task);
            await p.Wait(UI("mcp-proposals")+".value==="+J(task)+"&&!"+UI("mcp-review-open")+".disabled");
            await OpenFreshReview(p,"mcp-review-open",task,Model+".workerReview.native");
            That((await p.Eval(UI("worker-group-review")+".textContent.includes('부분 선택 불가')&&!"+UI("worker-group-review")+".querySelector('input')"))!.GetValue<bool>(),"Dependent Review permits partial selection");
        }
        async Task Accept(Page p,string task,int revision)
        {
            await Review(p,task);await p.Click(UI("worker-approve"));
            await p.Wait(UI("worker-review-status")+".textContent.includes('구조 확정 r"+revision+"')");
            That(Frames(store).Count==revision,"Expected one confirmed native frame");
            await Review(p,task);That((await p.Eval(Model+".workerReview.confirmedRevision==="+revision+"&&"+UI("worker-approve")+".disabled"))!.GetValue<bool>(),"Exact reviewed native receipt unavailable");
        }
        int removed;
        await using(var host=await StartHome(config,environment:environment))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:environment)))
        {
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await host.ParticipantReply("owner shared "+new string('0',64),false);
            That(!Directory.Exists(store),"Wrong creator secret created closed-data store");
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await using var p=await Owner(host);await p.Click(UI("mcp-grant"));await p.Wait(Model+".mcpState.active&&"+Model+".mcpState.readOnly");
            string scope=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            That(!(await client.Names()).Any(n=>n.StartsWith("workspace_stage",StringComparison.Ordinal)),"Read-only scope advertised structure proposal");
            await client.Tool("workspace_stage_declaration",new{scopeId=scope,projectId=project,revision=0,kind="category",name="Newroot",description="Root",group="concept"},error:true);
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+Model+".mcpState.active");await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-grant"));
            await p.Wait(Model+".mcpState.active&&!"+Model+".mcpState.readOnly");scope=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            var names=await client.Names();That(names.IsSupersetOf(["workspace_stage_declaration","workspace_stage_relation","workspace_stage_group_removal"])&&!names.Contains("workspace_create"),"Native proposal tool contract missing");
            async Task<JsonNode> Stage(string tool,object payload,bool error=false)=>await client.Tool(tool,payload,error);
            async Task<JsonNode> Declare(string kind,string name,string desc,string? group=null,string? parent=null,bool error=false,int? revision=null)
            {
                var req=new JsonObject{["scopeId"]=scope,["projectId"]=project,["revision"]=revision??Frames(store).Count,["kind"]=kind,["name"]=name,["description"]=desc};
                if(group is not null)req["group"]=group;if(parent is not null)req["parent"]=parent;
                return await Stage("workspace_stage_declaration",req,error);
            }
            async Task<JsonNode> Relation(string sourceId,string destination,string kind,bool error=false)=>
                await Stage("workspace_stage_relation",new{scopeId=scope,projectId=project,revision=Frames(store).Count,source=sourceId,destination,kind},error);
            async Task<JsonNode> Removal(bool error=false)=>
                await Stage("workspace_stage_group_removal",new{scopeId=scope,projectId=project,revision=Frames(store).Count,root},error);
            var invitation=await host.ParticipantReply("invite shared Peer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(UI("token"),invitation["invitation"].S());await peer.Click(UI("join"));await peer.Wait("connected");
            var observerInvite=await host.ParticipantReply("invite shared Observer scoped-viewer "+Settings,true);
            await using var observer=await browser.NewPage(host.Url+"project/shared/");
            await observer.Fill(UI("token"),observerInvite["invitation"].S());await observer.Click(UI("join"));await observer.Wait("connected");
            await observer.Eval("(()=>{window.structureNotices=[];const original=window.fetch;window.fetch=async(path,options)=>{const r=await original(path,options);if(path.startsWith(apiBase+'/api/events')&&r.ok)r.clone().json().then(x=>structureNotices.push(...x.events));return r}})()");
            await Open(p,Settings);await peer.Open(Settings);
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await Declare("category","OtherPack/Newroot","Invalid owner","concept",error:true);
            await Declare("category","Newroot","Invalid kind group","wrong",error:true);
            await Declare("concept","Newchild","Missing parent",parent:W("Missing"),error:true);
            var create=await Declare("category","Newroot","Native root","concept");string task=create["task"].S();
            That(create["count"].I()==4&&Frames(store).Count==0,"Stage wrote native declaration");
            await Review(p,task);
            That((await p.Eval(UI("worker-review-title")+".textContent.includes('Newroot')&&"+UI("worker-group-review")+".textContent.includes('Native root')"))!.GetValue<bool>(),"Friendly declaration Review missing");
            That(!(await p.Eval("(async()=>{try{await request('/home/mcp/review',{id:'shared',task:"+J(task)+",approve:true,selected:[0]});return true}catch{return false}})()"))!.GetValue<bool>(),"Partial native creation approved");
            string form=Page.Field(Settings,"semantic:new");
            await p.Fill(Inside(form+".querySelector('[data-part=semantic-kind]')"),"category");
            await p.Fill(Inside(form+".querySelector('[data-part=semantic-name]')"),"Newroot");
            await p.Fill(Inside(form+".querySelector('[data-part=semantic-description]')"),"Own uncommitted");
            await p.Click(UI("worker-approve"));await p.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");
            That((await p.Eval(Inside(Slot(Settings,"semantic:new")+".dirty")))!.GetValue<bool>()&&Frames(store).Count==0,"Own creation draft lost");
            await p.Click(Inside(Slot(Settings,"semantic:new")+".reset"));
            await DraftSemantic(peer,Settings,"category","Newroot","Peer uncommitted");await peer.Close(Settings);
            await peer.Eval("(()=>{window.mcpStructureNotices=[];const original=window.fetch;window.fetch=async(path,options)=>{const r=await original(path,options);if(path.startsWith(apiBase+'/api/events')&&r.ok)r.clone().json().then(x=>mcpStructureNotices.push(...x.events));return r}})()");
            await Review(p,task);await p.Click(UI("worker-approve"));
            await peer.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(UI("worker-review-status")+".textContent.includes('반박')");
            That(Frames(store).Count==0,"Peer rebuttal partially created declaration");
            await peer.Open(Settings);That((await peer.Eval(form+".querySelector('[data-part=semantic-description]').value")).S()=="Peer uncommitted","Peer creation draft lost");
            await peer.Click(Slot(Settings,"semantic:new")+".reset");
            await Accept(p,task,1);await peer.Wait(Listed(root));
            var frame=Frames(store).Last().Commit;That(frame["Changes"]!.AsArray().Count==4&&frame["WorkerOrigin"]!["Helper"].S()=="local-mcp","Creation not one reviewed native frame");
            await Declare("category","Newroot","Duplicate","concept",error:true);
            await Declare("concept","Newchild","Stale",error:true,revision:0);
            await Accept(p,(await Declare("concept","Newchild","Native child"))["task"].S(),2);await peer.Wait(Listed(child));
            // The optional direct parent is captured in the same native
            // declaration frame; no second implicit relationship Save.
            await Accept(p,(await Declare("concept","Variant","Inherited metadata",parent:outside))["task"].S(),3);
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==4,"Parent not one native declaration transaction");
            Task<JsonNode> Pair(string id,string relationshipTarget)=>client.Tool("workspace_inspect",new{scopeId=scope,projectId=project,id,relationshipTarget});
            async Task<JsonNode> Edge(string id,string dest,string kind)=>(await Pair(id,dest))["relations"]!.AsArray().Single(e=>e!["kind"].S()==kind)!;
            That((await Pair(variant,outside))["directParent"]!.GetValue<bool>()&&
                (await Edge(root,child,"contain"))["canPropose"]!.GetValue<bool>()&&Frames(store).Count==3,"Missing parent or containment proof");
            await Accept(p,(await Relation(root,child,"contain"))["task"].S(),4);
            That(!(await Edge(child,root,"contain"))["canPropose"]!.GetValue<bool>()&&
                (await Edge(child,root,"use"))["canPropose"]!.GetValue<bool>()&&
                (await Edge(root,child,"contain"))["connected"]!.GetValue<bool>()&&Frames(store).Count==4,"Structural cycle preview crossed relationship kinds");
            Console.WriteLine("RELATION MCP pair-only parent, use allowed, reverse containment refused, exact confirmed containment");
            await Relation(child,root,"contain",true);await Relation(root,child,"contain",true);
            await Open(p,root);await Open(p,child);await peer.Open(root);await peer.Open(child);
            // Exact proof may become stale from a peer's independent
            // confirmed edit of any affected declaration member.
            string stale=(await Removal())["task"].S();await peer.Save(child,description,"Latest child","Latest child");
            await Review(p,stale);That((await p.Eval("!"+Model+".workerReview.current&&"+UI("worker-approve")+".disabled"))!.GetValue<bool>(),"Stale native closure approved");
            string deletion=(await Removal())["task"].S();await Review(p,deletion);
            That((await p.Eval(Model+".workerReview.rows.some(x=>x.subject==='Newroot'&&x.label.includes('포함'))&&"+Model+".workerReview.rows.some(x=>x.subject==='Newchild')"))!.GetValue<bool>(),"Friendly closure Review omitted member/edge");
            await p.Fill(Inside(Slot(child,description)+".input"),"Owner child draft");await p.Click(UI("worker-approve"));
            await p.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");That(Frames(store).Count==5,"Owner dirty group saved");
            await p.Click(Inside(Slot(child,description)+".reset"));
            await peer.Input(child,description,"Parked peer child");await peer.Close(child);
            await Review(p,deletion);await p.Click(UI("worker-approve"));await peer.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(UI("worker-review-status")+".textContent.includes('반박')");That(Frames(store).Count==5,"Rebuttal partially retired group");
            // Revoking an open reviewed native group must cancel its
            // exact outstanding preflight and release all group locks.
            await Review(p,deletion);await p.Click(UI("worker-approve"));await peer.Wait("document.querySelector('#closed-drafts').textContent.includes('승인')");
            string revokedScope=scope;await p.Click(UI("mcp-revoke"));
            await p.Wait("!"+Model+".mcpState.active&&"+Inside("workerGroup===null"));
            await peer.Wait("!documents.get("+J(child)+").fields.get('$description').incoming");
            That(Frames(store).Count==5&& (await peer.Eval("documents.get("+J(child)+").fields.get('$description').dirty"))!.GetValue<bool>(),"Revocation committed or dropped draft");
            await client.Tool("workspace_read",new{scopeId=revokedScope,projectId=project,id=child,field=description},error:true);
            await p.Click(UI("mcp-grant"));await p.Wait(Model+".mcpState.active&&!"+Model+".mcpState.readOnly");
            scope=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();That(scope!=revokedScope,"Revoked scope reused");
            deletion=(await Removal())["task"].S();
            // Consent on a real closed draft preserves it. A malformed
            // approved submission is refused before the exact full retry.
            await p.Eval(Inside("""
                (()=>{const original=window.fetch;window.fetch=async(path,options)=>{
                  if(path.endsWith('/api/submit')&&options.body){const body=JSON.parse(options.body);if(body.saveGroup){
                    window.nativeExact=body;window.fetch=original;
                    window.nativePartialStatus=(await original(path,{...options,body:JSON.stringify({...body,saveGroup:body.saveGroup.slice(0,-1)})})).status;
                  }}return original(path,options)
                }})()
                """));
            await Review(p,deletion);await p.Click(UI("worker-approve"));await peer.Wait("document.querySelector('#closed-drafts').textContent.includes('승인')");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(UI("worker-review-status")+".textContent.includes('구조 확정 r6')");
            removed=Frames(store).Count;That(removed==6&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==3&&Frames(store).Last().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp","Closure removal not one reviewed frame");
            That((await p.Eval(Inside("nativePartialStatus"))).I()==409,"Partial reviewed closure accepted");
            var exactReplay=await p.Eval(Inside("(async()=>{const r=await fetch(apiBase+'/api/submit',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify(nativeExact)});return [r.status,await r.json()]})()"));
            That(exactReplay![0].I()==200&&exactReplay[1]!["revision"].I()==removed&&Frames(store).Count==removed,"Exact reviewed group replay not idempotent");
            await peer.Wait("documents.get("+J(child)+").semanticRetired");
            That((await peer.Eval("documents.get("+J(child)+").fields.get('$description').input.value")).S()=="Parked peer child","Consent discarded peer draft");
            That((await peer.Eval("mcpStructureNotices.filter(n=>n.kind==='proposal').every(n=>!('value' in n)&&!('after' in n)&&(n.affected??[]).every(t=>Object.keys(t).every(k=>['id','field','version'].includes(k))))"))!.GetValue<bool>(),"Preflight disclosed proposed values");
            That((await observer.Eval("!canWrite&&catalogEntries.size===1&&catalogEntries.has("+J(Settings)+")&&structureNotices.every(n=>n.kind!=='proposal'&&(!n.id||n.id==="+J(Settings)+"))"))!.GetValue<bool>(),"Scoped observer received hidden structure or preflight");
            if(host.Trace is { } trace)
            {
                string activity=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!activity.Contains("execve(",StringComparison.Ordinal)&&!activity.Contains("csc.dll",StringComparison.Ordinal)&&!activity.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !activity.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                    "Stage/Review/Save compiled or accessed original/project DLL");
            }
            Same(source,original);await host.GracefulQuit();
        }
        var removedBuild=await Build(store,removed,approval,"portable",authored:false);
        try
        {
            string output=File.ReadAllText(Path.Combine(removedBuild["output"].S(),"project.cproj"));
            That(!output.Contains("element Newroot ")&&!output.Contains("element Newchild ")&&output.Contains("element Variant "),"Build did not consume exact confirmed closure removal");
        }
        finally{DeleteBuild(removedBuild,tools.BuildTemp);}
        await using(var host=await StartHome(config,environment:environment))
        {
            await using var p=await Owner(host);
            That((await p.Eval("!"+Model+".mcpState.active"))!.GetValue<bool>(),"Review scope restored across restart");
            await Open(p,root);await Open(p,child);
            string controls="windows.get("+J(root)+").semanticGroup";
            await p.Wait(Inside(controls+"!=null"));
            await p.Click(Inside(controls+".plan"));await p.Wait(Inside(controls+".receipt?.undoRevision==="+removed));
            await p.Click(Inside(controls+".confirm"));await p.Wait(Inside(controls+".status.textContent.includes('그룹 Undo 확정 r')"));
            That(Frames(store).Count==removed+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==3&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Human grouped Undo not one direct native frame");
            await p.Wait(Inside(Slot(child,description)+".saved.value==='Latest child'"));await host.GracefulQuit();
        }
        var restored=await Build(store,removed+1,approval,"portable",authored:false);
        try
        {
            string output=restored["output"].S();
            That(File.ReadAllText(Path.Combine(output,"overlay-declaration-Newroot.celem")).Contains("contain concept "+child)&&
                File.ReadAllText(Path.Combine(output,"overlay-declaration-Newchild.celem")).Contains("Latest child")&&
                File.ReadAllText(Path.Combine(output,"overlay-declaration-Variant.celem")).Contains("extends "+outside),"Restored native declaration/edge/parent differs");
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        Same(source,original);
        pass("actual MCP native Category/Concept and direct parent creation, exact new relation, closed group Review and one-frame removal, read-only/stale/cycle/subset rejection, local and closed peer draft rebuttal/consent, exact replay/restart, human grouped Undo and actual native Build/Run");
    }
}
