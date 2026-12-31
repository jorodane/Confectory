using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ManagedBlueprintDependencies()
    {
        string source=Path.Combine(tools.Root,"managed-blueprint-dependencies"),store=source+"-store";
        await tools.Emit(source);
        const string owner="Integrated.Lib",leaf="Native.Leaf",deep="Native.Deep",feature=owner+"::Compute",managed=feature+"_Body",
            callee=leaf+"::Double",hidden=deep+"::Twice",slot="insert:result:exit:return";
        string anchor=Id("StartBody"),root=Id("Usemanaged_Body");
        Directory.CreateDirectory(Path.Combine(source,"leaf"));Directory.CreateDirectory(Path.Combine(source,"deep"));
        Append(source,"project.cproj",$"registry {leaf} \"leaf/pack.cpack\"; registry {deep} \"deep/pack.cpack\";");
        Append(source,"lib/pack.cpack",$"dependency {leaf} version \"1\";");
        Write(source,"leaf/pack.cpack",$"pack {leaf} version \"1\" {{ dependency {deep} version \"1\"; element Double function \"double.celem\"; element DoubleBody implementation \"body.celem\"; }}");
        Write(source,"leaf/double.celem",$"function {callee} (int n) -> int {{ provide {callee} with {leaf}::DoubleBody; }}");
        Write(source,"leaf/body.celem",$"implementation {leaf}::DoubleBody for {callee} (int n) -> int {{ body common \"double.csbody\"; import {hidden} as Twice (int) -> int; }}");
        Write(source,"leaf/double.csbody","Console.WriteLine(\"leaf=\"+n); return calls.Twice.Invoke(n);");
        Write(source,"deep/pack.cpack",$"pack {deep} version \"1\" {{ element Twice function \"twice.celem\"; element TwiceBody implementation \"body.celem\"; }}");
        Write(source,"deep/twice.celem",$"function {hidden} (int n) -> int {{ provide {hidden} with {deep}::TwiceBody; }}");
        Write(source,"deep/body.celem",$"implementation {deep}::TwiceBody for {hidden} (int n) -> int {{ body common \"twice.csbody\"; }}");
        Write(source,"deep/twice.csbody","return 2*n;");
        var original=Snapshot(source);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var (digest,_)=await tools.Inspect(source,store,scope);
        async Task CheckChoices(Page p,string graph,string included,params string[] excluded)
        {
            string cat="documents.get("+J(graph)+")?.callCatalog";
            await p.Wait(cat+"?.some(x=>x.id==="+J(included)+")");
            foreach(string id in excluded)
                That(!(await p.Eval(cat+".some(x=>x.id==="+J(id)+")"))!.GetValue<bool>(),"Unreachable call exposed: "+id);
        }
        async Task Denied(Page p,string graph,string disallowed)
        {
            // Select a valid, real editor call first. A request that substitutes
            // an unauthorized feature must be refused by the server itself.
            var before=Snapshot(store);
            await p.Eval("(()=>{const original=window.fetch;window.scopeRefusal=null;window.fetch=async(path,options)=>{if(path==='/api/submit'){const body=JSON.parse(options.body);if(body.id==="+J(graph)+"&&body.field==="+J(slot)+"){body.value={kind:'call',feature:"+J(disallowed)+",arguments:{n:{constant:3}}};options={...options,body:JSON.stringify(body)};window.fetch=original;const res=await original(path,options);window.scopeRefusal=res.status;return res}}return original(path,options)}})()");
            await p.Button(graph,slot);
            await p.Wait("window.scopeRefusal!==null");
            That((await p.Eval("window.scopeRefusal")).I()==403,"Unreachable call submission was not refused");
            await p.Wait("!"+Page.State(graph,slot)+".pending&&"+Page.State(graph,slot)+".dirty");Same(store,before);
        }
        await using(var server=await tools.Server(source,store,digest,trace:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            await p.Open(anchor);await Monitor(p);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await DraftFunction(p,anchor,"Compute","return value;",blueprint:true);
            await p.Fill(Page.Field(anchor,"function:new")+".querySelector('[data-part=function-pack]')",owner);
            await p.Button(anchor,"function:new");await p.Open(managed);await r.Open(managed);
            await CheckChoices(p,managed,callee,hidden,Id("Bonus"),Id("Start"));
            await CheckChoices(r,managed,callee,hidden,Id("Bonus"),Id("Start"));
            var call=await CallDraft(p,managed,slot,callee,new(){{"n",new{input="value"}}});
            await Denied(p,managed,hidden);await Denied(p,managed,Id("Bonus"));
            await p.Button(managed,slot);await r.Confirm(managed,slot,call);
            string node=ByKind(await Graph(r,managed,"$graph",2),"call")["id"].S();
            await BindingSave(p,managed,"$return-binding",new{node});
            await DraftFunction(p,anchor,"Usemanaged","return value;",blueprint:true);
            await p.Button(anchor,"function:new");await p.Open(root);await r.Open(root);
            await CheckChoices(p,root,feature,callee,hidden);
            var outer=await CallDraft(p,root,slot,feature,new(){{"value",new{input="value"}}});
            // Exact current contract is generated by the existing call editor.
            outer["signature"]=(await p.Eval("documents.get("+J(root)+").callCatalog.find(x=>x.id==="+J(feature)+").signature")).S();
            await Denied(p,root,callee);
            await p.Button(root,slot);await r.Confirm(root,slot,outer);
            string outerNode=ByKind(await Graph(r,root,"$graph",2),"call")["id"].S();
            await BindingSave(p,root,"$return-binding",new{node=outerNode});
            const string main="Console.WriteLine(\"managed-result=\"+calls.Usemanaged.Invoke(6)); return 0;";
            await p.Save(anchor,"body:common",main,main);
            await TargetOnly(p);Same(source,original);
            if(server.Trace is { } trace)
            {
                var observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal),"Ordinary managed Blueprint Save accessed source or compiler");
            }
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(managed);await p.Open(root);
            await CheckChoices(p,managed,callee,hidden,Id("Bonus"));await CheckChoices(p,root,feature,callee,hidden);
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["stdout"].S();
            That(output.Contains("leaf=6",StringComparison.Ordinal)&&output.Contains("managed-result=12",StringComparison.Ordinal),"Actual direct dependency result: "+output);
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native direct managed Blueprint creation, same/direct owner call choices, transitive/root-only denied at Submit, scoped reader catalog, typed chain and source-offline replay/Build/Run");
    }
}
