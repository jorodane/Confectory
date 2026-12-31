using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpSelected()=>SelectedActions(false);
    public Task LocalMcpVector()=>SelectedActions(true);
    public Task LocalMcpChain()=>SelectedActions(true,true);
    public Task LocalMcpSupplied()=>SelectedActions(true,false,true);
    async Task SelectedActions(bool vector,bool chain=false,bool supplied=false)
    {
        const string n="Integrated.Property::",one=n+"Monster",two=n+"Other",sample=n+"Sample",field="$data:CountList";
        const string projectId="shared",m="editors.get('shared')",target="portable";
        string source=Path.Combine(tools.Root,"selected"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        await tools.Emit(source,"--emit-context-reference-fixture");
        foreach(string path in new[]{"monster.celem","other.celem"}){
            string text=File.ReadAllText(Path.Combine(source,path));
            File.WriteAllText(Path.Combine(source,path),text.Replace("value editorContextMenu = true;","value editorContextMenu = true; value editorName = \"Twin\";"));
        }
        if(!vector){
            // A private Action may retain a process-wide reference and its input.
            // A second invocation (including recovery after failure) must never see it.
            string measure=Path.Combine(source,"Measure.csbody");
            File.WriteAllText(measure,"""
                const string marker="Confectory.NativeAcceptance.Selected.Target";
                if(System.AppDomain.CurrentDomain.GetData(marker)!=null)
                    throw new System.InvalidOperationException("Prior reference escaped its invocation");
                System.AppDomain.CurrentDomain.SetData(marker,new object[]{first.Target,amount});
                if(amount==41)throw new System.InvalidOperationException("Selected call failed");
                """+Environment.NewLine+File.ReadAllText(measure));
        }
        const string members="$data:Members",empty="$data:Vacant";
        const string third=n+"Extra";
        Dictionary<string,string> Link(string id)=>new(){{"$ref",id}};
        if(chain){
            var project=Path.Combine(source,"project.cproj");
            File.WriteAllText(project,File.ReadAllText(project).TrimEnd()[..^1]+" element Extra object \"extra.celem\"; }");
            File.WriteAllText(Path.Combine(source,"extra.celem"),"object "+third+" { use schema "+n+"Vitals; value editorName = \"Twin\"; data health = 77; }");
        }
        int final=chain?6:4;
        string? former=null;
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="선택",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        string Q(string s)=>"document.querySelector("+J(s)+")";
        string Inner(string js)=>Q("iframe[data-project=shared]")+".contentWindow.eval("+J(js)+")";
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);
            if(supplied)await p.Viewport(1780,1100);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!"+Q("#catalog")+".hidden");
            await p.Click(Q("#project-list [data-open-project=shared]"));await p.Wait(m+"?.ready===true");
            await p.Click(Q("#mcp-toggle"));await p.Wait(m+".mcpState!==null");
            return p;
        }
        NativeMcpClient Client()=>new(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
        async Task Connect(NativeMcpClient c){
            await c.Initialize();var engines=await c.Tool("confectory_instances",new{});
            await c.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        }
        async Task Job(HomeHost host,Page p,int revision,int? amount=null,bool failure=false){
            if(amount==null){await p.Wait("!"+Q("#run")+".disabled");await p.Click(Q("#run"));}
            string pending=m+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending+"!=null",90);
            string job=(await p.Eval(pending+".id")).S();
            var proof=await host.Review(job);
            That(proof["revision"].I()==revision&&proof["target"].S()==target,"Revision or target");
            if(amount!=null){
                var args=proof["context"]!["args"]!;
                if(chain&&amount==0)That(args[0]!.AsArray().Count==0&&args[1]!.ToJsonString()=="[2,9]","Empty context changed");
                else if(vector){
                    var ids=args[0]!.AsArray().Select(x=>x!["$reference"]!["owner"].S());
                    That(ids.SequenceEqual(new[]{two,one,two})&&args[1]!.ToJsonString()==J(new[]{amount.Value,1,amount.Value}),"Vector or snapshot changed");
                }
                else That(args[0]!["$reference"]!["function"].S()==n+"Supply"&&args[1].I()==amount&&
                    args[2]!["$reference"]!["owner"].S()==one&&args[3]!["$reference"]!["owner"].S()==two,"Wrong provider review");
            }
            await host.Command("approve "+job+" "+proof["approval"].S());
            var state=m+".jobs.find(j=>j.id==="+J(job)+").state";
            await p.Wait("['completed','failed'].includes("+state+")",120);
            if(failure){
                That((await p.Eval(state)).S()=="failed","Invalid execution succeeded");
                return;
            }
            That((await p.Eval(state)).S()=="completed","Job failed "+host.FailureReason(job));
            if(amount==null)await p.Wait("jobLogs.get("+J(job)+")?.includes('wrong-owner-refused')");
            if(amount!=null)
            {
                var samples=host.ActionTiming();
                var sample=samples.Last();
                Console.WriteLine("REFERENCE "+J(sample));
                if(samples.Any(prior=>prior!=sample&&prior["Code"].S()==sample["Code"].S()))
                    That(sample["Compiled"].I()==0&&sample["Reused"].I()==1&&
                        sample["stages"]!["replay"].I()==1,"Rebuilt identical reference implementation");
            }
            Console.WriteLine("SELECTED approved "+(amount==null?"independent Run":"context input "+amount)+" r"+revision);
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var client=Client())
        await using(var peer=Client())
        {
            await Connect(client);await Connect(peer);
            await using var p=await Open(host);
            async Task<string> Scope()=>(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await p.Click(Q("#mcp-grant"));await p.Wait(m+".mcpState.active");
            string scopeId=await Scope();
            object Discover(int revision=2,string other=two,string buildTarget=target)=>new{projectId,scopeId,referenceOwner=one,selection=new[]{one,other},target=buildTarget,revision};
            await client.Tool("workspace_changes",Discover(),true);
            async Task<JsonNode> Read(string key=field)=>await client.Tool("workspace_read",new{scopeId,projectId,id=sample,field=key});
            Task<JsonNode> Preview(string field,int version,object items,bool deny=false)=>client.Tool("workspace_inspect",new{scopeId,projectId,id=sample,referenceList=new{field,version,items}},deny);
            Task<JsonNode> Pair(string other)=>client.Tool("workspace_inspect",new{scopeId,projectId,id=sample,relationshipTarget=other});
            Task<JsonNode> Uses(string id)=>client.Tool("workspace_inspect",new{scopeId,projectId,id,referenceImpact=true});
            if(chain){
                await Preview(members,(await Read(members))["version"].I(),new[]{Link(third)},true);
                var list=(await Pair(two))["referenceLists"]!.AsArray().Single(x=>x!["field"].S()==members)!;
                That(!list["canRemove"]!.GetValue<bool>()&&!list["canAdd"]!.GetValue<bool>()&&list["positions"]!.ToJsonString()=="[0,2]","Read-only rights");
            }
            if(chain)That((await Read(members))["collection"]!["choices"]==null&&!(await Read(members))["collection"]!["canReorder"]!.GetValue<bool>(),"Read-only offered reorder");
            That(!(await Read())["collection"]!["canReplace"]!.GetValue<bool>(),"Read-only offered edit");
            await p.Click(Q("#mcp-revoke"));await p.Wait("!"+m+".mcpState.active");
            await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-share-status"));await p.Click(Q("#mcp-actions"));
            await p.Click(Q("#mcp-grant"));await p.Wait(m+".mcpState.active&&"+m+".mcpState.shareStatus");
            scopeId=await Scope();
            await client.Tool("workspace_changes",Discover(0),true);
            if(supplied){
                var spec=await client.Tool("workspace_inspect",new{scopeId,projectId,id=one});
                var type=spec["referenceTarget"]?["listType"]?.ToString();
                That(type=="native:multiple:reference:"+n+"Vitals","Missing captured list type "+spec["referenceTarget"]);
                const string owner=n+"Team";
                var order=new[]{Link(two),Link(one),Link(two)};
                Task<JsonNode> Make(object items,bool deny=false)=>client.Tool("workspace_stage_object",new{
                    scopeId,projectId,revision=0,name="Team",schema="Roster",fieldTypes=new{Links=type},values=new{Links=items}},deny);
                await Make(new[]{Link(one),Link(sample)},true);
                var task=(await Make(order))["task"].S();
                await p.Click(Q("#mcp-refresh"));await p.Wait(m+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
                await p.Fill(Q("#mcp-proposals"),task);await OpenFreshReview(p,"mcp-review-open",task,m+".workerReview.native");
                await p.Click(Q("#worker-approve"));await p.Wait(m+".info.revision===1");
                var listField=await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Links"});
                That(listField["value"]!.ToJsonString()==J(order),"List order");
                int v=listField["version"].I();
                Console.WriteLine("SUPPLY new list on approved local schema confirmed");
                await Job(host,p,1);
                var picked=new[]{sample,owner,one,two};
                Task<JsonNode> Sources(string[] selection,bool deny=false)=>client.Tool("workspace_changes",new{
                    scopeId,projectId,referenceOwner=sample,selection,target,revision=1,
                    collectionInput=new{listOwner=owner,field="Links",version=v,function=n+"MeasureList",input="ordered"}},deny);
                await Sources(new[]{sample,one,two},true);
                var choices=await Sources(picked);
                JsonObject Supply(string fn)=>new(){["$reference"]=choices["members"]!.AsArray()
                    .SelectMany(row=>row!["choices"]!.AsArray()).Single(x=>x!["function"].S()==n+fn)!.DeepClone()};
                object RegisterList(int at)=>new{operation="registerRefs",referenceOwner=sample,selection=picked,target,revision=1,
                    function=n+"MeasureList",provider=choices["provider"].S(),signature=choices["signature"].S(),
                    pins=new{ordered=new JsonObject{["$collection"]=new JsonObject{["listOwner"]=owner,["field"]="Links",["version"]=at,
                    ["suppliers"]=new JsonArray(Supply("Supply"),Supply("Another"))}}}};
                Task<JsonNode> Tool(object action,bool deny=false)=>client.Tool("workspace_stage",new{scopeId,projectId,action},deny);
                await Tool(RegisterList(v+1),true);
                var token=(await Tool(RegisterList(v)))["actionId"].S();
                var call=(await Tool(new{operation="invoke",actionId=token,inputs=new{weights=new[]{8,1,8}}}))["requestId"].S();
                string prompt=Q("[data-action-request='"+call+"']");
                await p.Wait(prompt+"?.textContent.includes('Team')");await p.Click(prompt+".querySelector('[data-accept=true]')");
                await Job(host,p,1,8);
                var receipt=await client.Tool("workspace_changes",new{scopeId,projectId,actionId=token,requestId=call});
                That(receipt["value"].I()==818,"Stored list did not supply approved handles");
                Console.WriteLine("SUPPLY approved invocation result 818, two distinct owners, same live handle at slots 0 and 2");
                await p.Eval(Inner(Page.OpenAction(owner)));
                var direct=Page.State(owner,"Links");
                await p.Wait(Inner(direct+"?.saved.version==="+v));
                var check=await client.Tool("workspace_inspect",new{scopeId,projectId,id=owner,
                    referenceList=new{field="Links",version=v,items=Array.Empty<object>()}});
                var patch=new{scopeId,projectId,changes=new[]{new{id=owner,field="Links",version=v,value=check["value"]}}};
                var clear=(await client.Tool("workspace_stage",patch))["task"].S();
                await p.Wait("!"+m+".mcpSending");await p.Click(Q("#mcp-refresh"));
                await p.Wait("!"+m+".mcpSending&&"+m+".mcpState.proposals.some(q=>q.task==="+J(clear)+")");
                await p.Fill(Q("#mcp-proposals"),clear);await OpenFreshReview(p,"mcp-review-open",clear,m+".workerReview.mcp");
                await p.Wait(Q("#worker-after")+".textContent.includes('원본 객체 삭제')");
                await p.Click(Q("#worker-approve"));await p.Wait(m+".info.revision===2");
                await client.Tool("workspace_stage",patch,true);
                await Sources(picked,true);
                await p.Wait(Inner(direct+".saved.value==='[]'&&!"+direct+".dataUndo.disabled"));
                await p.Click(Inner(direct+".dataUndo"));await p.Wait(m+".info.revision===3");
                var back=await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Links"});
                That(back["value"]!.ToJsonString()==J(order)&&back["version"].I()==v+2,"Approved list Undo");
                Console.WriteLine("SUPPLY approved clear r2, stale list and old invocation contract rejected, exact owner Undo r3");
                var rosterIds=back["collection"]!["choices"]!.AsArray().Select(x=>x!["id"].S()).ToArray();
                That(rosterIds.Contains(one)&&rosterIds.Contains(two)&&!rosterIds.Contains(sample),"Schema filtering");
                if((await p.Eval(m+".mcpOpen"))!.GetValue<bool>())await p.Click(Q("#mcp-toggle"));
                string Frame(string css)=>Inner(Q(css));
                if((await p.Eval(Inner(Q("#finder")+".hidden")))!.GetValue<bool>())await p.Click(Frame("#finder-toggle"));
                await p.Fill(Frame("#catalog-search"),"Team");
                await p.Click(Frame("[data-select-id='"+owner+"']"));await p.Click(Frame("#sheet-new"));
                const string edit="[data-table-field=Links] [data-table-action=edit]";
                if((await p.Eval(Q("#logs-toggle")+".getAttribute('aria-expanded')==='true'"))!.GetValue<bool>())await p.Click(Q("#logs-toggle"));
                await p.Wait(Frame(edit)+"?.getClientRects().length>0");await p.Capture(Path.Combine(tools.Evidence,"roster-table.png"));
                await p.Viewport(800,510);
                await p.Click(Frame("#finder-toggle"));
                await FlowPointer(p,Frame(edit),"table to property");
                string Slot(string css)=>Inner(direct+".section.querySelector("+J(css)+")");
                await p.Wait(Inner("activePanel==="+J(owner)+"&&"+direct+".input.hidden&&"+direct+".section.querySelectorAll('[data-reference-slot]').length===3"));
                await p.Capture(Path.Combine(tools.Evidence,"roster-field.png"));
                await FlowPointer(p,Slot("[data-reference-slot='0'] button"),"choose slot");
                await p.Capture(Path.Combine(tools.Evidence,"roster-compact.png"));
                await p.Viewport(1780,1100);
                const string sel="[data-member-picker] select";
                await p.Wait(Frame(sel)+"?.options.length>=2");
                await p.Fill(Frame("[data-member-picker] input"),"Monster");
                await p.Wait("!"+Frame(sel)+".disabled&&"+Frame(sel)+".options.length===1&&"+Frame(sel)+".options[0].value==="+J(one));
                await p.Fill(Frame(sel),one);
                await p.Capture(Path.Combine(tools.Evidence,"roster-picker.png"));
                await FlowPointer(p,Frame("[data-member-inspect]"),"inspect");
                await FlowPointer(p,Frame("[data-member-back]"),"return");
                await p.Wait("!"+Frame("[data-member-connect]")+".disabled");
                await FlowPointer(p,Frame("[data-member-connect]"),"replace");
                await p.Wait(Inner(direct+".dirty"));
                await FlowPointer(p,Slot("[data-reference-slot='1'] [data-remove-reference]"),"unlink");
                await FlowPointer(p,Slot("[data-add-reference]"),"append");
                await p.Wait(Frame(sel)+"?.options.length>=2");await p.Fill(Frame(sel),one);
                await FlowPointer(p,Frame("[data-member-connect]"),"append duplicate");
                await p.Wait(Slot("[data-reference-slot='2']"));
                await p.Eval(Slot("[data-reference-slot='2']")+".focus()");
                await p.KeyPress("ArrowUp","ArrowUp",38,0);
                var revised=J(new[]{Link(one),Link(one),Link(two)});
                await p.Wait(Inner(direct+".input.value==="+J(revised)));
                await p.Capture(Path.Combine(tools.Evidence,"roster.png"));
                await FlowPointer(p,Inner(direct+".save"),"owner save");
                await p.Wait(m+".info.revision===4");
                That((await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Links"}))["value"]!.ToJsonString()==revised,"List Save order");
                await FlowPointer(p,Inner(direct+".dataUndo"),"owner undo");
                await p.Wait(m+".info.revision===5");
                That((await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Links"}))["value"]!.ToJsonString()==J(order),"List Undo order");
                Console.WriteLine("ROSTER table, filtered picker, inspect and return, replace, unlink, duplicate, move, direct Save r4 and Undo r5");
                Same(source,original);
                return;
            }
            var flags=await Read("$data:Flags");var notes=await Read("$data:Notes");
            That(flags["collection"]!["items"]!.ToJsonString()=="[false,true]"&&notes["collection"]!["elementType"].S()=="string","Array element discovery");
            var prior=await Read();
            That(prior["proposalKind"].S()=="collection"&&prior["collection"]!["items"]!.ToJsonString()=="[3,1,3]","No list "+prior);
            string key=chain?members:field;
            var before=await Read(key);
            int version=before["version"].I();
            Task<JsonNode> Replace(object value,bool fail=true)=>client.Tool("workspace_stage",new{scopeId,projectId,changes=new[]{new{id=sample,field=key,version,value}}},fail);
            await Replace(new object[]{true,2});await Replace("[]");await Replace(new int[129]);await Replace(new[]{3,1,3});
            async Task Commit(object values,int rev,object? expected=null){
                var task=(await Replace(values,false))["task"].S();
                await p.Wait("!"+m+".mcpSending");await p.Click(Q("#mcp-refresh"));
                await p.Wait("!"+m+".mcpSending&&"+m+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
                await p.Fill(Q("#mcp-proposals"),task);
                await OpenFreshReview(p,"mcp-review-open",task,m+".workerReview.mcp");
                if(expected!=null)await p.Wait(Q("#worker-after")+".textContent.includes('원본 객체 삭제')&&"+Q("#worker-after")+".textContent.includes("+J(third)+")");
                await p.Click(Q("#worker-approve"));await p.Wait(m+".info.revision==="+rev);
                That((await Read(key))["collection"]!["items"]!.ToJsonString()==J(expected??values),"Lost array order");
            }
            if(chain){
                That(before["proposalKind"]?.ToString()=="reference-order"&&before["collection"]!["canReorder"]!.GetValue<bool>(),"Reference order missing "+before);

                await Replace(new[]{Link(one),Link(two),Link(one)});
                await Replace(new[]{Link(one),Link(two),Link(n+"Deleted")});
                await Replace(new[]{Link(one),Link(two)});
                await Replace(new[]{Link(two),Link(one),Link(two)});
                var requested=new[]{Link(one),Link(third),Link(one)};
                await Preview(members,version,new[]{Link(sample)},true);
                await Preview(members,version,new[]{Link(one),Link(n+"Missing")},true);
                await Preview(members,version,new[]{Link(one),Link("Outside::Secret")},true);
                await Preview(members,version,new[]{new{label="Twin"}},true);
                await Preview(members,version,Enumerable.Repeat(Link(one),129).ToArray(),true);
                await Replace(new{kind="reference-list",items=requested,delete=two});
                await Replace(new{kind="reference-list",items=new[]{Link(one),Link(sample)}});
                await Preview(empty,(await Read(empty))["version"].I(),new[]{Link(one)});
                await Preview(empty,(await Read(empty))["version"].I(),new[]{Link(third)});
                await Preview(members,version,Array.Empty<object>());
                var eligible=(await Pair(third))["referenceLists"]!.AsArray();
                That(eligible.Count==2&&eligible.All(x=>x!["canAdd"]!.GetValue<bool>()&&!x["canRemove"]!.GetValue<bool>())&&
                    (await Pair(sample))["referenceLists"]!.AsArray().Count==0,"Typed pair mismatch");
                var check=await Preview(members,version,requested);
                var diff=check["changes"]!.AsArray();
                That(diff.Count==3&&diff.Single(x=>x!["id"].S()==two)!["unlinked"]!.GetValue<bool>()&&
                    diff.Single(x=>x!["id"].S()==one)!["to"]!.ToJsonString()=="[0,2]"&&check["schema"].S()==n+"Vitals","Wrong preview");
                That((await Uses(two))["current"]![0]!["positions"]!.ToJsonString()=="[0,2]"&&(await Read(key))["version"].I()==version,"Preflight mutated links");
                Console.WriteLine("ROSTER preview readonly, malformed, out of project, wrong type and limit denied; empty, singleton and duplicates checked");
                await Commit(check["value"]!,1,requested);
                await Preview(members,version,new[]{Link(two)},true);
                await Replace(check["value"]!);
                var removed=await Uses(two);var kept=await Uses(one);var added=await Uses(third);
                That(removed["current"]!.AsArray().Count==0&&removed["history"]![0]!["positions"]!.ToJsonString()=="[0,2]"&&
                    removed["deletion"].S()=="unverified"&&kept["current"]![0]!["positions"]!.ToJsonString()=="[0,2]"&&
                    kept["history"]![0]!["stillLinked"]!.GetValue<bool>()&&added["current"]![0]!["positions"]!.ToJsonString()=="[1]","Wrong reverse edges");
                Console.WriteLine("ROSTER Home review add Extra, two Monster slots, unlink Other; displaced vs live positions, stale rejected");
                await Replace(new[]{Link(two),Link(one),Link(two)});
            }
            else await Commit(new[]{2,2,0,1},1);
            await Replace(new[]{8});
            var undo=Inner(Page.State(sample,key)+".dataUndo");
            await p.Wait("!"+undo+".disabled");await p.Click(undo);await p.Wait(m+".info.revision===2");
            That((await Read(key))["collection"]!["items"]!.ToJsonString()==before["collection"]!["items"]!.ToJsonString(),"Helper reorder Undo");
            if(chain){
                That((await Uses(two))["current"]![0]!["positions"]!.ToJsonString()=="[0,2]"&&(await Uses(third))["current"]!.AsArray().Count==0,"Undo reverse edges");
                Console.WriteLine("CHAIN full stable ID membership + approval + Undo, implicit membership edits/unknown/no-op/stale rejected");
            }
            var old=Inner(Page.State(sample,field)+".dataUndo");
            That((await Read())["collection"]!["items"]!.ToJsonString()=="[3,1,3]","Undo array");
            Console.WriteLine("SELECTED ordered field review + Undo, stale, read-only, type, length, no-op refused");
            await Job(host,p,2);
            await client.Tool("workspace_changes",Discover(1),true);
            await client.Tool("workspace_changes",Discover(other:n+"Deleted"),true);
            await client.Tool("workspace_changes",Discover(buildTarget:"linux"),true);
            var menu=await client.Tool("workspace_changes",Discover());
            That((await client.Tool("workspace_changes",Discover(other:sample)))["options"]!.ToJsonString().Contains("Another")==false,"Non-selected supplier");
            var option=menu["options"]!.AsArray().Single(x=>x!["function"].S()==n+"Measure")!;
            JsonObject Pin(string fn)=>new(){["$reference"]=option["sources"]!.AsArray().Single(x=>x!["function"].S()==n+fn)!.DeepClone()};
            Task<JsonNode> Stage(object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId,action},fail);
            if(vector)
            {
                var selection=new[]{sample,one,two};
                var list=await client.Tool("workspace_changes",new{projectId,scopeId,referenceOwner=sample,selection,target,revision=2});
                option=list["options"]!.AsArray().Single(x=>x!["function"].S()==n+"MeasureList")!;
                That(option["inputs"]![0]!["referenceArray"]!.GetValue<bool>()&&
                    option["inputs"]![1]!["collection"]!["kind"].S()=="values","No vector contract");
                object Vector(object ordered)=>new{operation="registerRefs",referenceOwner=sample,selection,target,revision=2,
                    function=n+"MeasureList",provider=option["provider"].S(),signature=option["signature"].S(),pins=new{ordered}};
                var forged=Pin("Another");forged["$reference"]!["owner"]=one;
                var mistyped=Pin("Another");mistyped["$reference"]!["returnType"]="string";
                var stalePin=Pin("Supply");stalePin["$reference"]!["signature"]="() -> bool";
                var unknown=Pin("Another");unknown["$reference"]!["owner"]=n+"Deleted";
                await Stage(Vector(Pin("Supply")),true);
                foreach(object bad in new object[]{two,forged,unknown,mistyped,stalePin,Pin("Mismatch"),new[]{Pin("Supply")}})
                    await Stage(Vector(new object[]{Pin("Another"),Pin("Supply"),bad}),true);
                await Stage(Vector(Enumerable.Range(0,129).Select(_=>Pin("Supply")).ToArray()),true);
                That((await p.Eval(m+".jobs.length")).I()==1,"Invalid provider scheduled work");
                JsonObject ListPin(string name,int v,params JsonObject[] suppliers)=>new(){["$collection"]=new JsonObject{
                    ["field"]=name,["version"]=v,["suppliers"]=new JsonArray(suppliers)}};
                object configured=new[]{Pin("Another"),Pin("Supply"),Pin("Another")};
                if(chain){
                    var sourceField=await Read(members);
                    var stored=sourceField["collection"]!;
                    That(stored["schema"].S()==n+"Vitals"&&stored["items"]!.AsArray().Select(i=>i!["$ref"].S()).SequenceEqual(new[]{two,one,two}),"Stable list metadata");
                    int v=sourceField["version"].I();
                    Task<JsonNode> Suppliers(string f,int at,string input,bool deny=false,string[]? subset=null)=>
                        client.Tool("workspace_changes",new{projectId,scopeId,referenceOwner=sample,selection=subset??selection,target,revision=2,
                            collectionInput=new{function=n+"MeasureList",input,field=f,version=at}},deny);
                    await Suppliers(members,0,"ordered",true);
                    await Suppliers(members,v,"weights",true);
                    await Suppliers(members,v,"ordered",true,new[]{sample,one});
                    var ready=await Suppliers(members,v,"ordered");
                    var offers=ready["members"]!.AsArray();
                    That(ready["covered"]!.GetValue<bool>()&&offers.Count==2&&offers[0]!["id"].S()==two&&
                        offers[0]!["positions"]!.ToJsonString()=="[0,2]"&&offers[0]!["choices"]![0]!["function"].S()==n+"Another"&&
                        offers[1]!["id"].S()==one,"Wrong supplier coverage");
                    That((await Suppliers(empty,(await Read(empty))["version"].I(),"ordered"))["members"]!.AsArray().Count==0,"Empty field offered providers");
                    Console.WriteLine("ROSTER approved port supplier discovery by unique ID, positions, empty list, wrong port, stale and missing selection denied");
                    await Stage(Vector(ListPin(field,v,Pin("Supply"),Pin("Another"))),true);
                    await Stage(Vector(ListPin(members,v+1,Pin("Supply"),Pin("Another"))),true);
                    await Stage(Vector(ListPin(members,v,Pin("Supply"))),true);
                    await Stage(Vector(ListPin(members,v,Pin("Another"),Pin("Supply"),Pin("Supply"))),true);
                    await Stage(Vector(ListPin(members,v,Pin("Supply"),forged)),true);
                    await Stage(Vector(ListPin(empty,0,Pin("Supply"))),true);
                    That((await p.Eval(m+".jobs.length")).I()==1,"Bad field scheduled a job");
                    var blank=await client.Tool("workspace_changes",new{projectId,scopeId,referenceOwner=sample,selection=new[]{sample},target,revision=2});
                    var fn=blank["options"]!.AsArray().Single(i=>i!["function"].S()==n+"MeasureList")!;
                    That(fn["sources"]!.AsArray().Count==0,"Empty scope leaked providers");
                    var blankTool=await Stage(new{operation="registerRefs",referenceOwner=sample,selection=new[]{sample},revision=2,target,
                        function=fn["function"].S(),signature=fn["signature"].S(),provider=fn["provider"].S(),pins=new{ordered=ListPin(empty,(await Read(empty))["version"].I())}});
                    string blankId=blankTool["actionId"].S();
                    var req=(await Stage(new{operation="invoke",actionId=blankId,inputs=new{weights=new[]{2,9}}}))["requestId"].S();
                    var notice=Q("[data-action-request='"+req+"']");
                    await p.Wait(notice+"?.textContent.includes('Vacant')");await p.Click(notice+".querySelector('[data-accept=true]')");
                    await Job(host,p,2,0);
                    That((await client.Tool("workspace_changes",new{scopeId,projectId,actionId=blankId,requestId=req}))["value"].I()==2,"Empty not executed");
                    Console.WriteLine("CHAIN empty confirmed field, no supplier selection, approved empty invocation returned 2");
                    configured=ListPin(members,v,Pin("Supply"),Pin("Another"));
                }
                var actionId=(await Stage(Vector(configured)))["actionId"].S();
                former=actionId;
                await peer.Tool("workspace_changes",new{scopeId,projectId,actionId},true);
                await client.Tool("workspace_changes",new{scopeId,projectId,actionId,example=two},true);
                object Invoke(object weights)=>new{operation="invoke",actionId,inputs=new{weights}};
                await Stage(Invoke(new[]{Pin("Supply")}),true);
                var requestId=(await Stage(Invoke(new[]{7,1,7})))["requestId"].S();
                string card=Q("[data-action-request='"+requestId+"']");
                await p.Wait(card+"?.textContent.includes('Another')");await p.Click(card+".querySelector('[data-accept=true]')");
                await Job(host,p,2,7);
                var outcome=await client.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId});
                That(outcome["value"].I()==717,"Repeated or reordered live binding");
                Console.WriteLine("VECTOR all pins checked before queue, repeated live identity, different owners with same label, headless 717");
                var info=(await client.Tool("workspace_changes",new{scopeId,projectId,actionId,example=sample}))["bindings"]!;
                That(info["fieldsByType"]!["int[]"]!.AsArray().Any(x=>x.S()==field)&&info["reason"]==null,"Missing array field "+info);
                var pin=info["inputs"]![0]!;
                object View(string name)=>new{operation="registerView",actionId,example=sample,schema=n+"Series",title="목록",layout="element-view-card",
                    button="계산",output="total",controls=new[]{new{name="weights",label="가중치",field=name}}};
                await Stage(View("$data:Flags"),true);
                await Stage(View(field));
                await Stage(new{operation="requestChat",actionId,title="검사",button="실행",result="결과",controls=new[]{pin["chat"]!.DeepClone()}});
                await p.Click(Q("#mcp-toggle"));await p.Click(Q("#helper-toggle"));await p.Click(Q("#helper-start"));
                await p.Wait(m+".helperState?.state==='ready'&&"+m+".helperSelected==='chief'",120);
                await p.Wait(Q("[data-chat-command=approve-panel]"));await p.Click(Q("[data-chat-command=approve-panel]"));
                await p.Wait(Q("[data-chat-field=weights]"));await FillOrderedValues(p,Q("[data-chat-field=weights]"),false,5,1);
                await p.Click(Q("[data-chat-command=invoke]"));await Job(host,p,2,5);
                await p.Wait(Q("[data-chat-result]")+"?.textContent.includes('515')");
                await p.Click(Q("#helper-panel-close"));await p.Click(Q("#mcp-toggle"));
                await p.Eval(Inner(Page.OpenAction(two)));await p.Fill(Inner(Page.State(two,"health")+".input"),"90517");
                await p.Wait(Q("[data-helper-view]"));await p.Fill(Q("[data-helper-view]"),sample);await p.Click(Q("[data-open-helper]"));
                var obj=Q("[data-helper-object='"+sample+"']");
                await p.Wait(Inner(obj+"?.textContent.includes('[3,1,3]')"));
                if(chain){
                    await p.Wait(Inner(obj+".querySelector('[data-reference-field]')?.textContent.includes('Members')"));
                    var link=Page.State(sample,members);
                    await p.Eval(Inner(Page.OpenAction(sample)));
                    await p.Click(Inner(link+".section.querySelector('[data-remove-reference]')"));
                    await p.Wait(Inner(link+".dirty"));
                    await p.Click(Inner(obj+".querySelector('[data-helper-run]')"));
                    await p.Wait(Inner(obj+".textContent.includes('초안 또는 변경')"));
                    await p.Click(Inner(link+".reset"));
                    await p.Wait(Inner("!"+link+".dirty"));
                    Console.WriteLine("CHAIN linked private change blocks View without submitting it");
                }
                await p.Click(Inner(obj+".querySelector('[data-helper-run]')"));await Job(host,p,2,3);
                await p.Wait(Inner(obj+".textContent.includes('313')"));await p.Click(Inner(obj+".querySelector('[data-helper-apply]')"));
                string property=Page.State(sample,field),total=Page.State(sample,"total");
                await p.Wait(Inner(total+".dirty&&"+total+".input.value==='313'"));
                await p.Eval(Inner(Page.OpenAction(sample)));
                if(chain){
                    string link=Page.State(sample,members);
                    var modified=J(new[]{new Dictionary<string,string>{{"$ref",one}}});
                    await p.Fill(Inner(link+".input"),modified);
                    await p.Wait(Inner(link+".dirty&&!"+link+".save.disabled"));await p.Click(Inner(link+".save"));
                    await p.Wait(m+".info.revision===3");
                    That((await Read(members))["collection"]!["items"]!.ToJsonString()==modified,"Direct reference Save");
                    await Stage(Invoke(new[]{3,1,3}),true);
                    await p.Wait(Inner("!"+link+".dataUndo.disabled"));await p.Click(Inner(link+".dataUndo"));
                    await p.Wait(m+".info.revision===4");
                    var back=await Read(members);
                    That(back["version"].I()>0&&back["collection"]!["items"]!.AsArray().Select(i=>i!["$ref"].S()).SequenceEqual(new[]{two,one,two}),"Lost order after Undo");
                    await Stage(Invoke(new[]{3,1,3}),true);
                    Console.WriteLine("CHAIN owner direct reference Save and Undo verified, both revisions invalidate old Action");
                }
                await p.Fill(Inner(property+".input"),"[4,2,4]");
                await p.Wait(Inner(property+".dirty&&!"+property+".save.disabled"));await p.Click(Inner(property+".save"));
                await p.Wait(m+".info.revision==="+(final-1));
                That((await Read())["collection"]!["items"]!.ToJsonString()=="[4,2,4]","Direct Save failed");
                await Stage(Invoke(new[]{3,1,3}),true);
                await p.Wait("!"+old+".disabled");await p.Click(old);await p.Wait(m+".info.revision==="+final);
                That((await Read())["collection"]!["items"]!.ToJsonString()=="[3,1,3]","Undo changed order");
                await p.Wait(Inner(Page.State(two,"health")+".input.value==='90517'&&"+total+".dirty&&"+total+".input.value==='313'"));
                if(!(await p.Eval(m+".mcpOpen"))!.GetValue<bool>())await p.Click(Q("#mcp-toggle"));
                int revokedVersion=chain?(await Read(members))["version"].I():0;
                await p.Click(Q("#mcp-revoke"));await p.Wait("!"+m+".mcpState.active");
                if(chain)await Preview(members,revokedVersion,new[]{Link(third)},true);
                await client.Tool("workspace_changes",new{scopeId,projectId,actionId},true);
                Console.WriteLine("VECTOR chat 515, confirmed array in View 313, owner Save/Undo preserves both drafts, obsolete and revoked denied");
            }
            else{
            object Register(object third)=>new{operation="registerRefs",referenceOwner=one,selection=new[]{one,two},target,revision=2,
                function=n+"Measure",provider=option["provider"].S(),signature=option["signature"].S(),pins=new{first=Pin("Supply"),second=Pin("Supply"),third}};
            await Stage(Register(two),true);await Stage(Register(Pin("Mismatch")),true);
            var forged=Pin("Another");forged["$reference"]!["owner"]=one;await Stage(Register(forged),true);
            var actionId=(await Stage(Register(Pin("Another"))))["actionId"].S();
            await peer.Tool("workspace_changes",new{projectId,scopeId,actionId},true);
            await client.Tool("workspace_changes",new{projectId,scopeId,actionId,example=two},true);
            await Stage(new{operation="invoke",actionId,inputs=new{amount=Pin("Supply")}},true);
            var requestId=(await Stage(new{operation="invoke",actionId,inputs=new{amount=11}}))["requestId"].S();
            string card=Q("[data-action-request='"+requestId+"']");
            await p.Wait(card+"?.textContent.includes('Another')");await p.Click(card+".querySelector('[data-accept=true]')");
            await Job(host,p,2,11);
            var outcome=await client.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId});
            That(outcome["value"].I()==18,"Handle reuse or source order");
            // A linked return only fills the unbound value. The three approved
            // reference providers must still be present in the next review.
            object Wire(string input)=>new{operation="linkInputs",actionId,links=new[]{new{input,actionId,requestId,source="$return"}}};
            await Stage(Wire("first"),true);
            var derived=(await Stage(Wire("amount")))["actionId"].S();
            var linkedCall=(await Stage(new{operation="invoke",actionId=derived,inputs=new{}}))["requestId"].S();
            string approvedCard=Q("[data-action-request='"+linkedCall+"']");
            await p.Wait(approvedCard+"?.textContent.includes('Another')&&"+approvedCard+".textContent.includes('$return')");
            await p.Click(approvedCard+".querySelector('[data-accept=true]')");
            await Job(host,p,2,18);
            var linkedResult=await client.Tool("workspace_changes",new{scopeId,projectId,actionId=derived,requestId=linkedCall});
            That(linkedResult["value"].I()==25,"Lost reference or previous output");
            Console.WriteLine("LINK fresh reference handles and completed return, 11 -> 18 -> 25, overriding reference input denied");
            foreach(int amount in new[]{41,11}){
                var attempt=(await Stage(new{operation="invoke",actionId,inputs=new{amount}}))["requestId"].S();
                string next=Q("[data-action-request='"+attempt+"']");
                await p.Wait(next+"?.textContent.includes('Another')");
                await p.Click(next+".querySelector('[data-accept=true]')");
                await Job(host,p,2,amount,failure:amount==41);
                var resolved=await client.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId=attempt});
                That(amount==41
                    ?resolved["status"].S()=="failed"&&resolved["value"]==null&&resolved["outputs"]==null
                    :resolved["value"].I()==18,"Failed invocation leaked a result or affected next call");
                await peer.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId=attempt},true);
            }
            Console.WriteLine("SELECTED process static and handle isolated, 11 -> 18, 41 failed without value, 11 -> 18, peer denied");
            var schema=(await client.Tool("workspace_changes",new{scopeId,projectId,actionId,example=one}))["bindings"]!;
            That(schema["reason"]==null,"No control binding "+schema);
            var pin=schema["inputs"]![0]!;
            var control=pin["editor"]!.DeepClone();control["field"]="health";
            await Stage(new{operation="registerView",actionId,example=one,schema=n+"Vitals",title="검사",layout="element-view-card",button="확인",output="health",controls=new[]{control}});
            await Stage(new{operation="requestChat",actionId,title="검사",button="실행",result="결과",controls=new[]{pin["chat"]!.DeepClone()}});
            await p.Click(Q("#mcp-toggle"));await p.Click(Q("#helper-toggle"));await p.Click(Q("#helper-start"));
            await p.Wait(m+".helperState?.state==='ready'&&"+m+".helperSelected==='chief'",120);
            await p.Wait(Q("[data-chat-command=approve-panel]"));await p.Click(Q("[data-chat-command=approve-panel]"));
            await p.Wait(Q("[data-chat-field=amount]"));await p.Fill(Q("[data-chat-field=amount]"),"13");
            await p.Click(Q("[data-chat-command=invoke]"));await Job(host,p,2,13);
            await p.Wait(Q("[data-chat-result]")+"?.textContent.includes('20')");
            await p.Click(Q("#helper-panel-close"));await p.Click(Q("#mcp-toggle"));
            await p.Eval(Inner(Page.OpenAction(two)));await p.Fill(Inner(Page.State(two,"health")+".input"),"90517");
            await p.Wait(Q("[data-helper-view]"));await p.Fill(Q("[data-helper-view]"),one);await p.Click(Q("[data-open-helper]"));
            var obj=Q("[data-helper-object='"+one+"']");
            await p.Wait(Inner(obj+"!=null"));
            await CheckBoundView(p,Inner,obj,one,"element-view-card");
            await p.Click(Inner(obj+".querySelector('[data-helper-run]')"));await Job(host,p,2,999);
            await p.Wait(Inner(obj+".textContent.includes('1006')"));await p.Click(Inner(obj+".querySelector('[data-helper-apply]')"));
            var f="documents.get("+J(one)+").fields.get('health')";
            var save=Inner(obj+".closest('.window').querySelector('[data-mirror-action=save]')");
            await p.Wait(Inner(f+".dirty&&"+f+".input.value==='1006'"));await p.Click(save);await p.Wait(m+".info.revision===3");
            await Stage(new{operation="invoke",actionId,inputs=new{amount=8}},true);
            await p.Click(Inner(obj+".querySelector('[data-helper-undo]')"));
            await p.Wait(Inner(f+".dirty&&"+f+".input.value==='999'"));await p.Click(save);await p.Wait(m+".info.revision===4");
            await p.Wait(Inner(Page.State(two,"health")+".input.value==='90517'&&"+f+".saved.value===999"));
            if(!(await p.Eval(m+".mcpOpen"))!.GetValue<bool>())await p.Click(Q("#mcp-toggle"));
            await p.Click(Q("#mcp-revoke"));await p.Wait("!"+m+".mcpState.active");
            await client.Tool("workspace_changes",new{scopeId,projectId,actionId},true);
            Console.WriteLine("SELECTED headless 18 chat 20 object draft 1006 direct Save Undo; stale, private draft and revoke");
            }
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var p=await Open(host))
        {
            await p.Wait(m+".info.revision==="+final+"&&!"+m+".mcpState.active");
            if(vector){
                await p.Eval(Inner(Page.OpenAction(sample)));
                await p.Wait(Inner(Page.State(sample,field)+"?.saved.value.local&&JSON.stringify(JSON.parse("+Page.State(sample,field)+".saved.value.text))==='[3,1,3]'&&"+Page.State(sample,"total")+"?.saved.value===0"));
                Console.WriteLine("VECTOR restart restored [3,1,3], no private result stored");
            }
            if(!chain)await Job(host,p,final);
            else{
                await using var next=Client();
                await Connect(next);
                await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-share-status"));await p.Click(Q("#mcp-actions"));
                await p.Fill(Q("#mcp-minutes"),"1");
                long start=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                await p.Click(Q("#mcp-grant"));await p.Wait(m+".mcpState.active&&"+m+".mcpState.allowActions");
                var auth=(await next.Tool("confectory_status",new{}))["scope"]!;
                string scopeId=auth["id"].S();long expires=auth["expiresAt"]!.GetValue<long>();
                That(expires-start is >=60000 and <65000,"Not one minute");
                await next.Tool("workspace_changes",new{scopeId,projectId,actionId=former},true);
                var current=await next.Tool("workspace_read",new{projectId,scopeId,id=sample,field=members});
                var version=current["version"].I();
                That(version>0&&current["collection"]!["items"]!.AsArray().Select(i=>i!["$ref"].S()).SequenceEqual(new[]{two,one,two}),"Restart order");
                var uses=await next.Tool("workspace_inspect",new{projectId,scopeId,id=two,referenceImpact=true});
                That(uses["current"]![0]!["positions"]!.ToJsonString()=="[0,2]","Replay reverse edges");
                var request=new{scopeId,projectId,id=sample,referenceList=new{field=members,version,items=new[]{Link(third)}}};
                await next.Tool("workspace_inspect",request);
                Console.WriteLine("ROSTER replay restored positions and exact scope preflight");
                await Job(host,p,final);
                var selection=new[]{sample,one,two};
                var list=await next.Tool("workspace_changes",new{projectId,scopeId,referenceOwner=sample,selection,target,revision=final});
                var fn=list["options"]!.AsArray().Single(x=>x!["function"].S()==n+"MeasureList")!;
                JsonObject Supply(string id)=>new(){["$reference"]=fn["sources"]!.AsArray().Single(i=>i!["function"].S()==n+id)!.DeepClone()};
                object Restore(int v)=>new{scopeId,projectId,action=new{operation="registerRefs",referenceOwner=sample,selection,target,revision=final,
                    function=n+"MeasureList",signature=fn["signature"].S(),provider=fn["provider"].S(),pins=new{ordered=new JsonObject{
                        ["$collection"]=new JsonObject{["field"]=members,["version"]=v,["suppliers"]=new JsonArray(Supply("Another"),Supply("Supply"))}}}}};
                await next.Tool("workspace_stage",Restore(0),true);
                var actionId=(await next.Tool("workspace_stage",Restore(version)))["actionId"].S();
                var attempt=new{scopeId,projectId,action=new{operation="invoke",actionId,inputs=new{weights=new[]{2,1,2}}}};
                var pending=(await next.Tool("workspace_stage",attempt))["requestId"].S();
                await p.Wait(Q("[data-action-request='"+pending+"']")+"?.textContent.includes('Members')");
                long left=expires-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                That(left>0,"Invocation not queued in live grant");
                await Task.Delay(TimeSpan.FromMilliseconds(left+100));
                await next.Tool("workspace_inspect",request,true);
                await next.Tool("workspace_stage",attempt,true);
                await next.Tool("workspace_changes",new{projectId,scopeId,actionId,requestId=pending},true);
                await p.Click(Q("#mcp-refresh"));await p.Wait("!"+m+".mcpState.active");
                That((await p.Eval(m+".jobs.length")).I()==1,"Expired invocation executed");
                Console.WriteLine("CHAIN restart, fresh build, stale version denied, grant expired after "+(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-start)+" ms with pending invocation, no extra job");
            }
        }
        Same(source,original);
    }
}
