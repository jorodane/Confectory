using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task PrivateRefForwardContracts()=>PrivateRefForwardContracts(false);
    public Task ExplicitWrapperMigration()=>PrivateRefForwardContracts(true);
    async Task PrivateRefForwardContracts(bool authored)
    {
        string source=Path.Combine(tools.Root,authored?"explicit-wrapper-migration":"private-ref-forward-contracts");string store=source+"-store",owner=Id("Other"),caller=Id("StartBody");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            callee=ns+"::Forwardable",form="provider:new",slot="$module-override:"+feature,reorder="$contract-reorder",
            insert="insert:seed:invoke",initial="(int n, int bonus, out int reported, out bool ready) -> int",changed="(ref int n, int bonus, out int reported, out bool ready) -> int",
            literal="reported = 42; ready = true; return n * 10 + bonus;";
        string Variant(string target)=>target=="common"?copy:copy+"#blueprint-"+target;
        string[] variants=["common","windows","linux"];
        var sites=variants.Select((v,i)=>(Variant:Variant(v),Target:v,N:i+1,Bonus:i+2)).ToArray();
        await tools.Emit(source,"--emit-overlay-scoped-closed-methods-fixture");
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var(digest,_)=await tools.Inspect(source,store,scope);
        object[] args=[new{name="n",type="int",mode="ref"},new{name="bonus",type="int"},new{name="reported",type="int",mode="out"},new{name="ready",type="bool",mode="out"}];
        const string after="return Adjust(@originalResult);";
        string Helpers(string target)=>"private static int Adjust(int value) { return value + "+(target=="common"?5:target=="windows"?6:7)+"; }";
        string Migration(bool wrong=false,bool incomplete=false,bool wrongWrapper=false)
        {
            var bindings=sites.Take(incomplete?2:3).Select((site,index)=>new{objectId=site.Variant,fieldId=insert,value=wrong&&index==1?(object)new{constant=5}:new{node="seed"}}).ToArray();
            return authored?J(new{parameters=args,returns="int",bindings,wrappers=sites.Select((site,index)=>new{objectId=site.Variant,fieldId=insert,
                source=after,helpers=wrongWrapper&&index==1?"private static int Adjust(int value) { return value / 0; }":Helpers(site.Target)}).ToArray()}):
                J(new{parameters=args,returns="int",bindings});
        }
        var nodes=new Dictionary<string,string>();var originalBindings=new Dictionary<string,string>();var refBindings=new Dictionary<string,string>();var hashes=new Dictionary<string,string>();
        string oldBinding(string id)=>originalBindings[id];
        const string invalid="Invalid field value: migration must preserve return contract and proven body, change one parameter or reorder, and supply exact typed bindings for every affected native call";
        async Task OpenAll(Page p){foreach(var id in variants.Select(Variant).Append(callee).Append(owner).Append(caller))await p.Open(id);}
        string FindNode(string scopeId)=>Page.State(scopeId,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(callee)+")";
        async Task<string> BindingName(Page p,string id,string node,string mode)
        {
            string find="[...windows.get("+J(id)+").fields.values()].find(f=>!f.removed&&f.bindingOwner==="+J(node)+"&&f.bindingName==='n'"+(mode=="ref"?"&&f.bindingForm?.options.some(o=>o.key==='node:seed')":"")+")";
            await p.Wait(find+"!==undefined");return (await p.Eval(find+".name")).S();
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{owner,feature,donor,module,caller})await page.Open(id);
            string fn=Page.Field(caller,"function:new");
            await p.Fill(fn+".querySelector('[data-part=function-pack]')",ns);await p.Fill(fn+".querySelector('[data-part=function-kind]')","unbound");
            await TypedFunction(p,caller,"Forwardable",[("n","int"),("bonus","int"),("reported","int"),("ready","bool")],"int",literal);
            await p.Fill(fn+".querySelector('[data-parameter-mode=\"2\"]')","out");await p.Fill(fn+".querySelector('[data-parameter-mode=\"3\"]')","out");
            await p.Button(caller,"function:new");await r.Open(callee);await r.Confirm(callee,"$contract",initial);
            await p.Save(owner,"$module-attachment",module,module);
            string control=Page.Field(feature,form),state=Page.State(feature,form);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})await OpenAll(page);
            foreach(var site in sites)
            {
                var draft=await CallDraft(p,site.Variant,insert,callee,new(){{"n",new{constant=site.N}},{"bonus",new{constant=site.Bonus}}});
                await p.Click(Page.Field(site.Variant,insert)+".querySelector('[data-part=call-forward]')");
                draft["signature"]=initial;draft["forward"]=true;
                await p.Button(site.Variant,insert);await r.Confirm(site.Variant,insert,draft);
                var n=FindNode(site.Variant);await r.Wait(n+"?.postCall?.contractHash");
                nodes.Add(site.Variant,(await r.Eval(n+".id")).S());hashes.Add(site.Variant,(await r.Eval(n+".postCall.contractHash")).S());
                originalBindings.Add(site.Variant,await BindingName(r,site.Variant,nodes[site.Variant],"value"));
            }
            await p.Wait(Page.State(callee,reorder)+".saved.migrationSites.length===3&&!"+Page.State(callee,reorder)+".input.disabled");
            if(authored)await p.Wait(Page.State(callee,reorder)+".saved.wrapperSites?.length===3&&"+Page.State(callee,reorder)+".saved.wrapperSites.every(w=>w.source==='return @originalResult;'&&w.helpers==='')");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string peer=Variant("windows");await BindingDraft(q,peer,oldBinding(peer),new{constant=99});await q.Wait(Page.State(peer,oldBinding(peer))+".dirty");await q.Close(peer);
            await p.Input(callee,reorder,Migration());int before=Frames(store).Count;await p.Button(callee,reorder);
            await q.Wait(Page.State(callee,reorder)+".incoming?.needsDecision");await q.Button(callee,reorder,"반박");
            await p.Wait(Page.State(callee,reorder)+".dirty&&!"+Page.State(callee,reorder)+".pending");
            That(Frames(store).Count==before,"Ref forwarding migration partially committed on rebuttal");
            await q.Open(peer);await q.Button(peer,oldBinding(peer),"초안 취소");
            await RejectSubmit(p,callee,reorder,Migration(wrong:true),store,invalid);await RejectSubmit(p,callee,reorder,Migration(incomplete:true),store,invalid);
            if(authored)await RejectSubmit(p,callee,reorder,Migration(wrongWrapper:true),store,invalid);
            await p.Button(callee,reorder);await r.Confirm(callee,"$contract",changed);That(Frames(store).Count==before+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==5,"Ref/out wrapper set not one exact receipt");
            foreach(var site in sites)
            {
                string n=FindNode(site.Variant);
                await r.Wait(n+".signature.args[0].mode==='ref'&&"+n+".signature.args[2].mode==='out'&&"+n+".postCall.contractHash!=="+J(hashes[site.Variant]));
                if(authored)await r.Wait(n+".postCall.source==="+J(after)+"&&"+n+".postCall.helpers==="+J(Helpers(site.Target)));
                await r.Wait("!"+Page.State(site.Variant,oldBinding(site.Variant))+"||"+Page.State(site.Variant,oldBinding(site.Variant))+".removed");
                string fresh=await BindingName(r,site.Variant,nodes[site.Variant],"ref");That(fresh!=oldBinding(site.Variant),"Storage ABI change reused an incompatible binding identity");
                refBindings[site.Variant]=fresh;await r.Confirm(site.Variant,fresh,new{node="seed"});
            }
            if(authored)
            {
                // Even a complete value/ref binding plan cannot silently
                // discard an already authored wrapper on another rebind.
                string missing=J(new{parameters=new object[]{new{name="n",type="int"},new{name="bonus",type="int"},new{name="reported",type="int",mode="out"},new{name="ready",type="bool",mode="out"}},
                    returns="int",bindings=sites.Select(site=>new{objectId=site.Variant,fieldId=insert,value=new{constant=site.N}}).ToArray()});
                await p.Input(callee,reorder,missing);await RejectSubmit(p,callee,reorder,missing,store,invalid);
                await p.Button(callee,reorder,"초안 취소");
            }
            await TargetOnly(p);Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Ref wrapper Save accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string target,bool migrated,bool execute=false)
        {
            var result=await Build(store,Frames(store).Count,digest,target);
            try
            {
                // Read only the detached generated native declarations. All
                // target bodies share the exact native implementation import.
                string path=result["output"].S();
                var implementation=File.ReadAllText(Path.Combine(path,"lib","overlay-function-Copied-body.celem"));
                That(implementation.Contains("import "+callee+" as",StringComparison.Ordinal)&&implementation.Contains(migrated?"(ref int, int, out int, out bool) -> int":"(int, int, out int, out bool) -> int",StringComparison.Ordinal)&&
                    implementation.Split("import "+callee+" ",StringSplitOptions.None).Length==2,"Native wrapper import signature differs");
                foreach(var site in sites)
                {
                    string file="overlay-function-Copied"+(site.Target=="common"?"":"-"+site.Target)+".graph.json";
                    var graph=Parse(File.ReadAllText(Path.Combine(path,"lib",file)));
                    var n=graph["nodes"]!.AsArray().Single(row=>row?["id"].S()==nodes[site.Variant]);
                    That(n!["feature"].S()==callee&&n["postCall"]?["source"].S()==(authored&&migrated?after:"return @originalResult;")&&
                        (n["postCall"]?["helpers"]?.S()??"")== (authored&&migrated?Helpers(site.Target):"")&&
                        (n["postCall"]!["contractHash"].S()==hashes[site.Variant])!=migrated&&
                        n["signature"]!["args"]![0]!["mode"]?.S()==(migrated?"ref":null)&&
                        n["signature"]!["args"]![2]!["mode"].S()=="out"&&n["signature"]!["args"]![3]!["mode"].S()=="out","Detached native forwarding wrapper differs");
                }
                if(execute)That(result["stdout"].S().Trim()=="private-ref="+(target=="portable"?(authored?77:72):target=="windows"?(authored?79:73):42),"Actual target-specific forwarding output differs: "+result["stdout"].S());
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        await Run("portable",true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await OpenAll(p);
            await p.Button(callee,reorder,"값 그룹 Undo 저장");await p.Confirm(callee,"$contract",initial);
            foreach(var site in sites)
            {
                await p.Confirm(site.Variant,oldBinding(site.Variant),new{constant=site.N});
                await p.Wait(FindNode(site.Variant)+".postCall.contractHash==="+J(hashes[site.Variant]));
            }
        }
        await Run("windows",false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await OpenAll(p);
            await p.Input(callee,reorder,Migration());await p.Button(callee,reorder);await p.Confirm(callee,"$contract",changed);
            // Explicitly make the copied native final cell return one
            // actual forwarded native output; after opaque instrumentation
            // contract migration must no longer be advertised.
            foreach(var site in sites)
            {
                string field="arg:result:result";
                await BindingSave(p,site.Variant,field,site.Target=="linux"?(object)new{node=nodes[site.Variant],output="reported"}:new{node=nodes[site.Variant]});
                await p.Save(site.Variant,"node:result","return result;","return result;");
            }
            string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
            string run=$$"""
                var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
                System.Console.WriteLine("private-ref="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
                return 0;
                """;
            await p.Save(caller,"body:common",run,run);await p.Wait(Page.State(callee,reorder)+".input.disabled");
        }
        await Run("portable",true,true);await Run("windows",true,true);if(OperatingSystem.IsLinux())await Run("linux",true,true);
        Same(source+"-offline",original);
        pass(authored?"native existing private forwarded call explicit re-application of After body and bounded static helper on exact value/ref contract refresh, three copied target graphs, omitted/invalid wrapper refusal, target-only rebuttal, exact native default inverse and reapply, actual CLR outputs":
            "native generated serial forwarding After and exact value/ref storage migration with retained out contracts in three private copied target graphs; complete binding proof, target-only rebuttal, cold inverse/reapply and actual CLR outputs");
    }
}
