using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task AtomicPrivateSlotCopy()
    {
        string source=Path.Combine(tools.Root,"atomic-private-slot"),store=source+"-store",caller=Id("StartBody"),anchor=Id("Anchorone"),owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=feature+"_Body",prior=ns+"::Prior_Body",copy=ns+"::Private_Body",module=ns+"::Rules",
            form="provider:new",overrideField="$module-override:"+feature,defaultField="$module-default:"+feature,attachment="$module-attachment",node="node:result";
        await tools.Emit(source);Append(source,"project.cproj",$"always {owner};");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("private-slot="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string controls=Page.Field(feature,form),marker="provider:private:"+owner+"|Private",baseState=Page.State(feature,form);
        async Task CopyForm(Page page)
        {
            await page.Fill(controls+".querySelector('[data-provider-donor]')",donor);
            await page.Fill(controls+".querySelector('[data-provider-name]')","Private");
            await page.Fill(controls+".querySelector('[data-provider-owner]')",owner);
        }
        async Task UndoForm(Page page)
        {
            await page.Wait(baseState+".saved.privateCopies.some(r=>r.owner==="+J(owner)+"&&r.name==='Private')");
            await page.Fill(controls+".querySelector('[data-provider-history]')",owner+"|Private");
            await page.Click(controls+".querySelector('[data-provider-undo]')");
        }
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{caller,anchor,owner})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string f=Page.Field(caller,"function:new");
            await p.Fill(f+".querySelector('[data-part=function-pack]')",ns);await p.Fill(f+".querySelector('[data-part=function-kind]')","module-provider");
            await TypedFunction(p,caller,"Workslot",[("value","int")],"int","return this is object ? value + 10 : -1;");
            await p.Button(caller,"function:new");foreach(var page in new[]{p,q,r})await page.Open(feature);
            string mf=Page.Field(anchor,"contract:new");
            await p.Fill(mf+".querySelector('[data-part=contract-pack]')",ns);
            await p.Fill(mf+".querySelector('[data-part=contract-kind]')","module");
            await p.Fill(mf+".querySelector('[data-part=contract-name]')","Rules");
            await p.Fill(mf+".querySelector('[data-part=contract-definition]')",J(new[]{new{function=feature,provider=donor}}));
            await p.Button(anchor,"contract:new");foreach(var page in new[]{p,q,r})await page.Open(module);
            await p.Save(owner,attachment,module,module);
            await p.Input(feature,form,J(new{name="Prior",source="return value + 5;"}));await p.Button(feature,form);await p.Open(prior);
            await p.Wait("[..."+Page.State(owner,overrideField)+".input.options].some(o=>o.value==="+J(prior)+")");
            await p.Save(owner,overrideField,prior,prior);await q.Confirm(owner,overrideField,prior);
            await p.Click(controls+".querySelector('[data-provider-refresh]')");await p.Wait(baseState+".saved.privateOwners.includes("+J(owner)+")");
            int sent=(await p.Eval("recorded.length")).I();await CopyForm(p);
            That((await p.Eval("recorded.length")).I()==sent,"Private copy draft transmitted");
            await q.Input(owner,overrideField,donor);
            int before=Frames(store).Count;
            await p.Button(feature,form);await q.Wait(Page.State(owner,overrideField)+".incoming?.needsDecision");
            await q.Button(owner,overrideField,"반박");await p.Wait(baseState+".dirty&&!"+baseState+".pending");
            That(Frames(store).Count==before,"Rebutted private copy partially committed");
            await q.Button(owner,overrideField,"초안 취소");
            await p.Button(feature,form);
            await p.Confirm(owner,overrideField,copy);await q.Confirm(owner,overrideField,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await r.Confirm(copy,node,"return this is object ? value + 10 : -1;");
            var receipt=Frames(store).Last(frame=>frame.Commit["Changes"]!.AsArray().Any(c=>c!["Target"]!["FieldId"].S()==marker));
            That(receipt.Commit["Changes"]!.AsArray().Count==4,"Copy+slot binding is not one exact receipt");
            await p.Wait("!"+Page.State(owner,overrideField)+".canWrite&&![..."+Page.State(module,defaultField)+".input.options].some(o=>o.value==="+J(copy)+")");
            await ProposeRefusal(p,owner,overrideField,2,403);
            await p.Save(copy,node,"return this is object ? value + 30 : -1;","return this is object ? value + 30 : -1;");await q.Confirm(copy,node,"return this is object ? value + 30 : -1;");
            await q.Save(owner,"Name","unrelated","unrelated");await p.Confirm(owner,"Name","unrelated");
            await UndoForm(p);await q.Input(copy,node,"return value + 99;");await q.Close(copy);
            before=Frames(store).Count;await p.Button(feature,form);
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(node)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,node,"반박");await p.Wait(baseState+".dirty&&!"+baseState+".pending");
            That(Frames(store).Count==before,"Rebutted group undo partially committed");
            await q.Button(copy,node,"초안 취소");await p.Button(feature,form);
            await p.Confirm(owner,overrideField,prior);await q.Confirm(owner,overrideField,prior);
            await p.Wait("windows.get("+J(copy)+")?.semanticRetired&&!"+Page.State(copy,node)+".canWrite");
            receipt=Frames(store).Last();That(receipt.Commit["Changes"]!.AsArray().Count==4,"Group inverse is not one receipt");
            await TargetOnly(p);await TargetOnly(q);revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Private copy Save accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string expected,int result)
        {
            var built=await Build(store,revision,digest,"portable");
            try
            {
                var bindings=built["report"]!["bindings"]!.AsArray();
                That(bindings.Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==expected),"Exact slot provider differs");
                That(built["stdout"].S().Contains("private-slot="+result,StringComparison.Ordinal),"Private slot output differs: "+built["stdout"].S());
                That(Element(built,owner)["typedData"]!["Name"]!["scalar"].S()=="unrelated","Independent value lost");
                string copyFile=Path.Combine(built["output"].S(),"lib","overlay-function-Private-body.celem");
                That(File.Exists(copyFile)==(expected==copy),"Retired copy registration materialized as active");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(prior,10);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);
            await p.Confirm(owner,overrideField,prior);
            await UndoForm(p);await p.Button(feature,form);await p.Confirm(owner,overrideField,copy);await p.Open(copy);
            await p.Confirm(copy,node,"return this is object ? value + 30 : -1;");revision=Frames(store).Count;
        }
        await Run(copy,35);Same(source+"-offline",original);
        pass("native atomic private slot copy and grouped inverse, exact prior provider/restored latest body, closed-draft rebuttal, private provider isolation, source-offline replay and actual final native Build/Run");
    }
}
