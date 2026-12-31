using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateSharedCallContracts()
    {
        string source=Path.Combine(tools.Root,"private-shared-call-contracts"),store=source+"-store",owner=Id("Other"),caller=Id("StartBody");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",scale=ns+"::Scale",
            form="provider:new",slot="$module-override:"+feature,callee=ns+"::Reorderable",calleeBody=callee+"_Body",
            insert="insert:seed:invoke",secondInsert="insert:invoke:result",reorder="$contract-reorder",initial="(int n, int bonus) -> int",added="(int n, int bonus, int spare) -> int";
        string Variant(string target)=>target=="common"?copy:copy+"#blueprint-"+target;
        string[] variants=["common","windows","linux"];
        string[] targets=["portable","windows","linux"];
        var sites=new[]{(Scope:Variant("common"),Edge:insert,Number:1,Bonus:2,Spare:4),(Scope:Variant("common"),Edge:secondInsert,Number:3,Bonus:4,Spare:5),
            (Scope:Variant("windows"),Edge:insert,Number:5,Bonus:6,Spare:6),(Scope:Variant("linux"),Edge:insert,Number:7,Bonus:8,Spare:7)};
        await tools.Emit(source,"--emit-overlay-scoped-closed-variants-fixture");
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var(digest,_)=await tools.Inspect(source,store,scope);
        string Add(bool incomplete=false,bool invalid=false)=>J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"},new{name="spare",type="int"}},returns="int",
            bindings=sites.Take(incomplete?sites.Length-1:sites.Length).Select((site,index)=>new{objectId=site.Scope,fieldId=site.Edge,value=invalid&&index==2?(object)new{constant=true}:new{constant=site.Spare}}).ToArray()});
        string migration=Add();
        var named=new Dictionary<(string,string),(string Arg,string Extra)>();
        string peerScope=Variant("windows"),peerArg="";
        const string invalidMigration="Invalid field value: migration must preserve return contract and proven body, change one parameter or reorder, and supply exact typed bindings for every affected native call";
        async Task ToggleSlot(Page p,string expected)
        {
            await p.Open(feature);await p.Open(owner);
            string control=Page.Field(feature,form),state=Page.State(feature,form);
            await p.Wait(state+".saved.privateCopies.some(r=>r.name==='Copied')");
            await p.Fill(control+".querySelector('[data-provider-history]')",owner+"|Copied");
            await p.Click(control+".querySelector('[data-provider-undo]')");
            await p.Button(feature,form);await p.Confirm(owner,slot,expected);
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module,caller})await page.Open(id);
            string newFunction=Page.Field(caller,"function:new");
            await p.Fill(newFunction+".querySelector('[data-part=function-pack]')",ns);
            await p.Fill(newFunction+".querySelector('[data-part=function-kind]')","unbound");
            await TypedFunction(p,caller,"Reorderable",[("n","int"),("bonus","int")],"int","return n * 10 + bonus;");
            await p.Button(caller,"function:new");await r.Open(callee);
            string control=Page.Field(feature,form),state=Page.State(feature,form);
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
            await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})
                foreach(string id in variants.Select(Variant).Append(callee).Append(calleeBody))await page.Open(id);
            foreach(var site in sites)
            {
                var value=await CallDraft(p,site.Scope,site.Edge,callee,new(){{"n",new{constant=site.Number}},{"bonus",new{constant=site.Bonus}}});value["signature"]=initial;
                await p.Button(site.Scope,site.Edge);await r.Confirm(site.Scope,site.Edge,value);
                string findNode=Page.State(site.Scope,"$graph")+
                    ".saved.graph.nodes.find(n=>n.feature==="+J(callee)+"&&n.arguments.n.constant==="+site.Number+")";
                await r.Wait(findNode+"!==undefined");
                string node=(await r.Eval(findNode+".id")).S();
                named[(site.Scope,site.Edge)]=("arg:"+node+":n",node);
            }
            peerArg=named[(peerScope,insert)].Arg;
            await p.Wait(Page.State(callee,reorder)+".saved.migrationSites.length===4&&!"+Page.State(callee,reorder)+".input.disabled");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await BindingDraft(q,peerScope,peerArg,new{constant=99});await q.Wait(Page.State(peerScope,peerArg)+".dirty");await q.Close(peerScope);
            await p.Input(callee,reorder,migration);
            int before=Frames(store).Count;await p.Button(callee,reorder);
            await q.Wait(Page.State(callee,reorder)+".incoming?.needsDecision");
            That((await q.Eval("documents.get("+J(peerScope)+").fields.get("+J(peerArg)+").dirty"))!.GetValue<bool>(),"Closed specialized argument draft lost");
            await q.Button(callee,reorder,"반박");await p.Wait(Page.State(callee,reorder)+".dirty&&!"+Page.State(callee,reorder)+".pending");
            That(Frames(store).Count==before,"Shared target migration partly committed");
            await q.Open(peerScope);await q.Button(peerScope,peerArg,"초안 취소");
            await RejectSubmit(p,callee,reorder,Add(incomplete:true),store,invalidMigration);
            await RejectSubmit(p,callee,reorder,Add(invalid:true),store,invalidMigration);
            await q.Input(owner,"Name","independent shared draft");
            await p.Button(callee,reorder);await r.Confirm(callee,"$contract",added);
            That(Frames(store).Count==before+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==6,"Four callers and contract not one exact frame");
            That((await q.Eval(Page.State(owner,"Name")+".dirty"))!.GetValue<bool>(),"Independent owner draft lost on shared migration");
            await q.Button(owner,"Name");await r.Confirm(owner,"Name","independent shared draft");
            foreach(var site in sites)
            {
                var (arg,node)=named[(site.Scope,site.Edge)];
                await r.Wait(Page.State(site.Scope,"$graph")+".saved.graph.nodes.some(n=>n.id==="+J(node)+"&&n.arguments.spare?.constant==="+site.Spare+")");
                string find="[...windows.get("+J(site.Scope)+").fields.values()].find(f=>!f.removed&&f.bindingOwner==="+J(node)+"&&f.bindingName==='spare')";
                await r.Wait(find+"!==undefined");string extra=(await r.Eval(find+".name")).S();
                named[(site.Scope,site.Edge)]=(arg,extra);await r.Confirm(site.Scope,arg,new{constant=site.Number});await r.Confirm(site.Scope,extra,new{constant=site.Spare});
            }
            await TargetOnly(p);Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Shared private migration accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string target,bool expanded,bool executeSlot=false)
        {
            var receipt=await Build(store,Frames(store).Count,digest,target);try
            {
                string output=receipt["output"].S(),text=File.ReadAllText(Path.Combine(output,"lib","overlay-function-Copied-body.celem"));
                That(text.Contains(scale,StringComparison.Ordinal)&&text.Contains("(int) -> int",StringComparison.Ordinal)&&
                    text.Contains(callee,StringComparison.Ordinal)&&text.Contains(expanded?"(int, int, int) -> int":"(int, int) -> int",StringComparison.Ordinal)&&
                    text.Split("import "+callee+" ",StringSplitOptions.None).Length==2,"Shared canonical import union differs");
                foreach(string v in variants)
                {
                    string file="overlay-function-Copied"+(v=="common"?"":"-"+v)+".graph.json";
                    var graph=Parse(File.ReadAllText(Path.Combine(output,"lib",file)));
                    That(graph["nodes"]!.AsArray().Any(n=>n?["feature"]?.ToString()==scale),"Captured native import call changed");
                    var rows=graph["nodes"]!.AsArray().Where(n=>n?["feature"]?.ToString()==callee).ToArray();
                    var expected=sites.Where(site=>site.Scope==Variant(v)).ToArray();
                    That(rows.Length==expected.Length&&expected.All(site=>rows.Any(row=>row!["arguments"]!["n"]!["constant"].I()==site.Number&&
                        (row["arguments"]!["spare"] is not null)==expanded&&( !expanded||row["arguments"]!["spare"]!["constant"].I()==site.Spare))),"Target-specific named binding differs");
                }
                if(executeSlot)
                {
                    string stdout=receipt["stdout"].S();string selected=target=="portable"?"common":target;
                    int expectedResult=selected=="common"?19:selected=="windows"?27:37;
                    That(stdout.Contains("private-target="+expectedResult,StringComparison.Ordinal),"Actual selected native result differs: "+stdout);
                    foreach(var site in sites)
                        That(stdout.Contains("private-shared="+(site.Number*10+site.Bonus)+":"+site.Spare,StringComparison.Ordinal)==(site.Scope==Variant(selected)),"Selected target executed an incorrect call: "+stdout);
                }
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await Run("portable",true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");
            foreach(string id in variants.Select(Variant).Append(callee))await p.Open(id);
            await ToggleSlot(p,"");await p.Wait(Page.State(callee,reorder)+".input.disabled");
            await ProposeRefusal(p,callee,reorder,1,403);
            await ToggleSlot(p,copy);await p.Wait("!"+Page.State(callee,reorder)+".input.disabled");
            foreach(var site in sites)
            {
                await p.Open(site.Scope);await p.Confirm(site.Scope,named[(site.Scope,site.Edge)].Extra,new{constant=site.Spare});
            }
            await p.Button(callee,reorder,"값 그룹 Undo 저장");await p.Confirm(callee,"$contract",initial);
            foreach(var site in sites)await p.Confirm(site.Scope,named[(site.Scope,site.Edge)].Arg,new{constant=site.Number});
        }
        await Run("windows",false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");foreach(string id in variants.Select(Variant).Append(callee).Append(calleeBody).Append(caller))await p.Open(id);
            await p.Input(callee,reorder,migration);await p.Button(callee,reorder);await p.Confirm(callee,"$contract",added);
            const string instrument="System.Console.WriteLine(\"private-shared=\"+(n*10+bonus)+\":\"+spare); return n*10+bonus;";
            await p.Save(calleeBody,"body:common",instrument,instrument);
            string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
            string run=$$"""
                var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
                System.Console.WriteLine("private-target="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
                return 0;
                """;
            await p.Save(caller,"body:common",run,run);await p.Wait(Page.State(callee,reorder)+".input.disabled");
        }
        await Run("portable",true,true);await Run("windows",true,true);
        if(OperatingSystem.IsLinux())await Run("linux",true,true);
        Same(source+"-offline",original);
        pass("four tracked private native callers across common/windows/linux, exact captured import union, complete explicit binding proof and closed peer rebuttal, one grouped migration/inverse, archive restore and actual target-specific execution");
    }
}
