using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateCallContractMigration()
    {
        string source=Path.Combine(tools.Root,"private-call-contract"),store=source+"-store",owner=Id("Other"),caller=Id("StartBody");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",slot="$module-override:"+feature,callee=ns+"::Reorderable",calleeBody=callee+"_Body",
            insert="insert:group/inner:group/tail",reorder="$contract-reorder",initial="(int n, int bonus) -> int",added="(int n, int bonus, int spare) -> int";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        Write(source,"start.csbody","return 0;");
        // Reuse the actual native graph identities, but require the existing
        // positive dependency proof rather than an exception for fixture IDs.
        foreach(string file in new[]{"lib/before.node.json","lib/other-inner.node.json","lib/other-tail.node.json"})
        {
            var node=Parse(File.ReadAllText(Path.Combine(source,file))).AsObject();
            node["source"]=file.EndsWith("before.node.json",StringComparison.Ordinal)?"return 7;":"return;";
            Write(source,file,node.ToJsonString());
        }
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string nodeKey="",arg="",extra="";
        string Add(object value)=>J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"},new{name="spare",type="int"}},
            returns="int",bindings=new[]{new{objectId=copy,fieldId=insert,value}}});
        string migration=Add(new{constant=4});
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
            foreach(var page in new[]{p,q,r}){await page.Open(copy);await page.Open(callee);await page.Open(calleeBody);}
            var call=await CallDraft(p,copy,insert,callee,new(){{"n",new{constant=5}},{"bonus",new{constant=7}}});call["signature"]=initial;
            await p.Button(copy,insert);await r.Confirm(copy,insert,call);
            var graph=await Graph(r,copy,"$graph",2);
            nodeKey="group/"+ByKind(Node(graph,"group")["graph"]!,"call")["id"].S();
            arg="arg:"+nodeKey+":n";
            await p.Wait("!"+Page.State(callee,reorder)+".input.disabled");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await BindingDraft(q,copy,arg,new{constant=6});await q.Wait(Page.State(copy,arg)+".dirty");await q.Close(copy);
            await p.Input(callee,reorder,migration);
            int before=Frames(store).Count;await p.Button(callee,reorder);
            try{await q.Wait(Page.State(callee,reorder)+".incoming?.needsDecision",10);}
            catch(TimeoutException error){
                throw new TimeoutException("Private migration proposer="+(await p.Eval(Page.State(callee,reorder)+".state.textContent"))+
                    " requests="+(await p.Eval("recorded.filter(x=>x.path==='/api/propose')"))+
                    " peer="+(await q.Eval("notices.filter(x=>x.kind==='proposal'&&x.field==="+J(reorder)+")"))+
                    " dirty="+(await q.Eval("documents.get("+J(copy)+").fields.get("+J(arg)+").dirty")),error);
            }
            // The established primary contract editor hosts the decision
            // when open; the conflicting input remains in the closed graph.
            That((await q.Eval("documents.get("+J(copy)+").fields.get("+J(arg)+").dirty"))!.GetValue<bool>(),"Closed private argument draft lost");
            await q.Button(callee,reorder,"반박");await p.Wait(Page.State(callee,reorder)+".dirty&&!"+Page.State(callee,reorder)+".pending");await q.Open(copy);
            That(Frames(store).Count==before,"Private call rebind partially committed after rebuttal");
            await q.Button(copy,arg,"초안 취소");
            await RejectSubmit(p,callee,reorder,Add(new{constant=true}),store,"Invalid field value: migration must preserve return contract and proven body, change one parameter or reorder, and supply exact typed bindings for every affected native call");
            await p.Button(callee,reorder);await r.Confirm(callee,"$contract",added);
            await r.Wait(Page.State(copy,"$graph")+".saved.graph.nodes.find(n=>n.id==='group').graph.nodes.find(n=>n.feature==="+J(callee)+")?.arguments.spare.constant===4");
            string find="[...windows.get("+J(copy)+").fields.values()].find(f=>!f.removed&&f.bindingOwner==="+J(nodeKey)+"&&f.bindingName==='spare')";
            await r.Wait(find+"!==undefined");extra=(await r.Eval(find+".name")).S();
            await r.Confirm(copy,arg,new{constant=5});await r.Confirm(copy,extra,new{constant=4});
            That(Frames(store).Count==before+1,"Private contract rebind was not one frame");
            await TargetOnly(p);Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Private call migration accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool expanded,bool executeSlot=false)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                string path=Path.Combine(built["output"].S(),"lib","overlay-function-Copied-body.celem");
                string text=File.ReadAllText(path);
                // Canonical native import signatures intentionally omit
                // argument names; the graph retains the named bindings.
                That(text.Contains(callee,StringComparison.Ordinal)&&text.Contains(expanded?"(int, int, int) -> int":"(int, int) -> int",StringComparison.Ordinal)&&
                    text.Contains("(int, int, int) -> int",StringComparison.Ordinal)==expanded,"Private call compiled import ABI differs");
                var graph=Parse(File.ReadAllText(Path.Combine(built["output"].S(),"lib","overlay-function-Copied.graph.json")));
                var call=ByKind(Node(graph,"group")["graph"]!,"call");
                That((call["arguments"]!["spare"] is not null)==expanded&&call["arguments"]!["n"]!["constant"].I()==5,"Native private named binding differs");
                if(executeSlot)That(built["stdout"].S().Contains("private-call=57",StringComparison.Ordinal)&&built["stdout"].S().Contains("private-abi-result=7",StringComparison.Ordinal),"Private callee not executed: "+built["stdout"].S());
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");
            foreach(string id in new[]{callee,calleeBody,copy,caller})await p.Open(id);
            await p.Confirm(callee,"$contract",added);await p.Confirm(copy,extra,new{constant=4});
            await p.Open(feature);await p.Open(owner);
            string control=Page.Field(feature,form);
            async Task ToggleSlot(string expected)
            {
                await p.Fill(control+".querySelector('[data-provider-history]')",owner+"|Copied");
                await p.Click(control+".querySelector('[data-provider-undo]')");
                await p.Button(feature,form);await p.Confirm(owner,slot,expected);
            }
            await ToggleSlot("");
            await p.Open(feature);await p.Click(control+".querySelector('[data-provider-refresh]')");
            await p.Wait(Page.State(feature,form)+".saved.privateCopies.some(row=>row.owner==="+J(owner)+"&&!row.active)");
            await ToggleSlot(copy);await p.Open(copy);await p.Confirm(copy,extra,new{constant=4});
            await p.Button(callee,reorder,"값 그룹 Undo 저장");await p.Confirm(callee,"$contract",initial);
            await p.Confirm(copy,arg,new{constant=5});
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");
            foreach(string id in new[]{callee,calleeBody,copy,caller})await p.Open(id);
            await p.Input(callee,reorder,migration);await p.Button(callee,reorder);await p.Confirm(callee,"$contract",added);
            // This deliberate explicit source change is outside the closed
            // contract proof and happens only after all migrations. It
            // instruments actual native execution; future migrations lock.
            const string instrument="System.Console.WriteLine(\"private-call=\"+(n*10+bonus)); return n*10+bonus;";
            await p.Save(calleeBody,"body:common",instrument,instrument);
            string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
            string run=$$"""
                var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
                System.Console.WriteLine("private-abi-result="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
                return 0;
                """;
            await p.Save(caller,"body:common",run,run);
            await p.Wait(Page.State(callee,reorder)+".input.disabled");
        }
        await Run(true,true);Same(source+"-offline",original);
        pass("closed private graph call creation and explicit typed added-argument ABI migration, target-only closed peer rebuttal, cold inverse, native registered imports and actual private slot execution");
    }
}
