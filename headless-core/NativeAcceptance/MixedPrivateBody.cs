using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task MixedPrivateBody()=>MixedPrivateBodyCore(false);
    public Task MixedOriginalPrivateBody()=>MixedPrivateBodyCore(true);
    async Task MixedPrivateBodyCore(bool originalGroup)
    {
        string source=Path.Combine(tools.Root,originalGroup?"mixed-original-private-body":"mixed-private-body"),store=source+"-store",owner=Id("Other"),body=Id("StartBody");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",form="provider:new",
            slot="$module-override:"+feature,insert="insert:group/inner:group/tail",bodyField="body:common";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        string originalBody=$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("mixed-private-old="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """.ReplaceLineEndings("\r\n");
        string newBody=originalBody.Replace("mixed-private-old","mixed-private-new",StringComparison.Ordinal).ReplaceLineEndings("\n");
        Write(source,"start.csbody",originalBody);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form),presence="",leaf="";
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module,body})await page.Open(id);
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
            await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            if(originalGroup){presence="cell:presence:group";leaf="node:group/inner";}
            else
            {
                await CompoundDraft(p,copy,insert,LogBody("private-mixed-one"),LogBody("private-mixed-two"));
                await p.Button(copy,insert);await r.Confirm(copy,insert,CompoundValue(LogBody("private-mixed-one"),LogBody("private-mixed-two")));
                var graph=await Graph(r,copy,"$graph",2);string nested="group/"+ByKind(Node(graph,"group")["graph"]!,"graph")["id"].S();
                presence="cell:presence:"+nested;leaf="node:"+nested+"/first";
            }
            await q.Save(copy,leaf,LogBody("private-mixed-latest"),LogBody("private-mixed-latest"));
            await p.Confirm(copy,leaf,LogBody("private-mixed-latest"));
            await Monitor(p);await p.Input(copy,presence,"false");await p.Input(body,bodyField,newBody);
            // The original inserted compound presence is a proven virtual
            // true target; it acquires its first durable version in this group.
            await p.Wait(Page.State(copy,presence)+".saved.version===0");
            await MixedChoose(p,(copy,presence),(body,bodyField));
            int before=Frames(store).Count;await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(copy,presence,false);await r.Confirm(body,bodyField,newBody);
            var changes=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(changes.Count==2&&changes.Single(c=>c!["Target"]!["FieldId"].S()==presence)!["BaseVersion"].I()==0,"Mixed virtual presence not exact");
            if(originalGroup)
            {
                var replay=await p.Eval("""
                    (async()=>{const request=recorded.filter(r=>r.path==='/api/submit'&&r.body.saveGroup).at(-1).body;
                    const saved=await call('/api/submit',request);return saved.changes.length===2&&saved.confirmations.length===2})()
                    """);
                That(replay!.GetValue<bool>()&&Frames(store).Count==before+1,"Exact mixed confirmation replay was not idempotent");
            }
            await MixedTargetOnly(p);revision=Frames(store).Count;Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool restored)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                string output=built["stdout"].S();
                That(output.Contains(restored?"mixed-private-old=7":"mixed-private-new=7",StringComparison.Ordinal)&&
                    output.Contains("private-mixed-latest",StringComparison.Ordinal)==restored&&
                    output.Contains(originalGroup?"tail-old":"private-mixed-two",StringComparison.Ordinal)==restored,"Mixed private native execution differs: "+output);
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["implementation"].S()==copy),"Private slot changed during mixed presence operation");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(copy);await p.Open(body);
            await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            await p.Confirm(copy,presence,true);await p.Confirm(copy,leaf,LogBody("private-mixed-latest"));await p.Confirm(body,bodyField,originalBody);
        }
        await Run(true);Same(source+"-offline",original);
        pass((originalGroup?"original copied compound plus idempotent replay: ":"inserted copied compound: ")+"mixed private compound and detached C# body in one direct frame; exact virtual prior true and CRLF inverse with private slot and latest child preserved");
    }
}
