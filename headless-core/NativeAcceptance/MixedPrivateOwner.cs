using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task MixedPrivateOwner()
    {
        string source=Path.Combine(tools.Root,"mixed-private-owner"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",slot="$module-override:"+feature,leaf="node:group/inner";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("mixed-owner="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form),oldName="";
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module})await page.Open(id);
            oldName=(await p.Eval(Page.State(owner,"Name")+".saved.value")).S();
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
            await p.Input(owner,"Name","atomic-owner");
            await q.Input(owner,"Name","peer-draft");await q.Close(owner);
            int before=Frames(store).Count;
            await MixedChoose(p,(feature,form),(owner,"Name"));await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get('Name').incoming?.needsDecision");}
            catch(TimeoutException error){
                var debug=await p.Eval("""
                    (async()=>{const fields=mixedSelected().sort((a,b)=>Number(b.type==='provider-create')-Number(a.type==='provider-create'));
                    const targets=fields.map(mixedWireTarget),plan=await call('/api/mixed-save-basis',{targets});
                    return plan.basis.map(item=>{const f=mixedBasisField(item);return {...item,localVersion:f&&mixedVersion(f,item),dirty:f?.dirty,
                    pending:!!f?.pending,incoming:!!f?.incoming,locked:!!f?.workerGroupLock,missing:!f,dirtyClaims:[...(dirtyClaims.get(item.id)||[])].map(f=>f.name),
                    dirtyFields:[...(dirtyObjects.get(item.id)||[])].map(f=>f.name)}})})()
                    """);
                throw new TimeoutException("Private owner group preflight: "+(await p.Eval(MixedStatus)).S()+" basis="+debug,error);
            }
            await q.Open(owner);await q.Button(owner,"Name","반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before&&(await p.Eval(state+".dirty&&"+Page.State(owner,"Name")+".dirty"))!.GetValue<bool>(),"Mixed private rebut applied/lost draft");
            await q.Button(owner,"Name","초안 취소");
            await MixedChoose(p,(feature,form),(owner,"Name"));
            await p.Eval("""
                (()=>{const f=window.fetch;window.fetch=async function(path,options){if(path==='/api/submit'&&options?.body){
                  const request=JSON.parse(options.body);if(request.saveGroup){request.saveGroup[1].value=42;options={...options,body:JSON.stringify(request)};window.fetch=f}
                }return f(path,options)}})()
                """);
            await MixedClick(p);await p.Wait("tableGroup===null&&"+MixedStatus+".includes('보존')");
            That(Frames(store).Count==before&&(await p.Eval(state+".dirty&&"+Page.State(owner,"Name")+".dirty"))!.GetValue<bool>(),"Invalid owner value allowed partial copy");
            await MixedChoose(p,(feature,form),(owner,"Name"));await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,slot,copy);await r.Confirm(owner,"Name","atomic-owner");
            var receipt=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(receipt.Count==8&&receipt.Last()!["Target"]!["FieldId"].S()=="Name","Private copy and value not in exact single receipt");
            revision=Frames(store).Count;
            await MixedTargetOnly(p);
            That((await q.Eval("notices.filter(n=>n.kind==='proposal'&&n.group).every(n=>n.affected.every(t=>Object.keys(t).sort().join(',')==='field,id,version'))"))!.GetValue<bool>(),"Private grouped peer notice transmitted values");
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await q.Save(copy,leaf,LogBody("private-owner-latest"),LogBody("private-owner-latest"));
            await p.Confirm(copy,leaf,LogBody("private-owner-latest"));
            Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Private owner group accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string expected,string name,bool latest)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                That(built["stdout"].S().Contains("mixed-owner=7",StringComparison.Ordinal)&&built["stdout"].S().Contains("private-owner-latest",StringComparison.Ordinal)==latest,"Actual private owner runtime differs");
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["implementation"].S()==expected),"Private owner slot differs");
                That(Element(built,owner)["typedData"]!["Name"]!["scalar"].S()==name,"Owner value differs");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(copy,"atomic-owner",true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);
            int before=Frames(store).Count;await MixedUndoClick(p,revision);await MixedDone(p,before+1);
            await p.Confirm(owner,slot,"");await p.Confirm(owner,"Name",oldName);revision=before+1;
        }
        await Run(donor,oldName,false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);
            await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            await p.Confirm(owner,slot,copy);await p.Confirm(owner,"Name","atomic-owner");
            await p.Open(copy);await p.Confirm(copy,leaf,LogBody("private-owner-latest"));
        }
        await Run(copy,"atomic-owner",true);Same(source+"-offline",original);
        pass("native private copy and captured owner scalar in one group, closed-owner rebuttal and invalid tail rejection, latest private child across restart inverse and redo, actual offline Build/Run");
    }
}
