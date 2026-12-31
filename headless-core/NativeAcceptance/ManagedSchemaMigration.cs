using System.Text;
using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task ManagedSchemaMigration()
    {
        string source=Path.Combine(tools.Root,"managed-schema-migration"),store=source+"-store",anchor=Id("Anchorone");
        const string ns="Integrated.Lib",schema=ns+"::ExternalSchema",first=ns+"::External",second=ns+"::Peer",info=ns+"::Existinginfo";
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        Append(source,"lib/pack.cpack","element Peer object \"peer.celem\"; element Existinginfo schema \"info.celem\"; element Blockedinfo schema \"blocked.celem\";");
        Write(source,"lib/peer.celem",$"object {second} {{ use schema {schema}; data Count = 11; }}");
        Write(source,"lib/info.celem",$"schema {info} {{ field Name single general string; }}");
        string blocked=ns+"::Blockedinfo";
        string Symbol(string id)=>"E"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(id)))).ToLowerInvariant()[..24];
        Write(source,"lib/blocked.celem",$"schema {blocked} {{ /* reserved nominal identity */ field Name single general string; }}".Replace("/* reserved nominal identity */",
            $"// Unknown nominal use Confectory.Information.{Symbol(ns)}.{Symbol(blocked)}\n",StringComparison.Ordinal));
        Append(source,"project.cproj",$"always {second};");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        const string key="Integrated.Lib/ExternalSchema",infoKey="Integrated.Lib/Existinginfo";
        int firstCount=0;
        async Task Rename(Page page,string from,string to)
        {
            await FormMode(page,anchor,"rename",key);
            await page.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"0\"]')",from);
            await page.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"1\"]')",to);
        }
        async Task Lifecycle(Page page,string mode,string name)
        {
            await FormMode(page,anchor,mode,key);
            await page.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"0\"]')",name);
            await page.Button(anchor,"object:new");await FormReady(page,anchor);
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{anchor,first,second})await page.Open(id);
            await p.Wait("windows.get("+J(anchor)+").schemas.has("+J(key)+")&&windows.get("+J(anchor)+").schemas.has("+J(infoKey)+")");
            await ProposeRefusal(p,anchor,"schema:field:Integrated.Lib/Blockedinfo:Unsafe",0,403);
            That((await ApiResult(r,"/api/managed-field-scope",new{id=schema,schemaVersion=0}))[0].I()==403,"Reader saw authoring scope");
            await ProposeRefusal(r,anchor,"schema:field:"+key+":Flag",0,403);
            That((await ApiResult(r,"/api/managed-field-scope",new{id=schema,schemaVersion=0,rename=true}))[0].I()==403,"Reader saw rename scope");
            await ProposeRefusal(r,anchor,"schema:rename:"+key+":Count:Amount",0,403);
            await Monitor(p);await Monitor(q);
            await FormMode(p,anchor,"field",key);await Define(p,anchor,0,"Flag","bool","true");
            await FormMode(q,anchor,"field",key);await Define(q,anchor,0,"Flag","bool","false");
            await Rebut(p,q,anchor,"object:new",anchor,"object:new",store);
            await q.Button(anchor,"object:new","초안 취소");
            await q.Input(second,"Count","17");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);
            await r.Confirm(first,"Flag",true);await r.Confirm(second,"Flag",true);
            foreach(string mode in new[]{"remove","restore"}){
                That((await ApiResult(r,"/api/managed-field-scope",new{id=schema,schemaVersion=1,archiveMode=mode,field="Count"}))[0].I()==403,"Reader saw archive values");
                await ProposeRefusal(r,anchor,"schema:"+mode+":"+key+":Count",1,403);
            }
            await ProposeRefusal(p,anchor,"schema:remove:"+key+":count",1,409,"field_unavailable");
            await ProposeRefusal(p,anchor,"schema:remove:"+key+":Count",0,409,"stale_revision");
            await ProposeRefusal(p,anchor,"schema:field:"+key+":Late",0,409,"stale_revision");
            await ProposeRefusal(p,anchor,"schema:rename:"+key+":Count:Amount",0,409,"stale_revision");
            await ProposeRefusal(p,anchor,"schema:rename:"+key+":Count:fLAG",1,409,"field_unavailable");
            await ProposeRefusal(p,anchor,"schema:rename:"+key+":count:Amount",1,409,"field_unavailable");
            await q.Button(second,"Count");await p.Confirm(second,"Count",17);
            await p.Save(first,"Flag","false",false);await r.Confirm(first,"Flag",false);
            await FormMode(p,anchor,"field",infoKey);await Define(p,anchor,0,"Count","int","0");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);
            await p.Wait("windows.get("+J(anchor)+").schemas.get("+J(infoKey)+")?.fields.Count==='int'");
                        await p.Wait("windows.get("+J(anchor)+").schemas.get("+J(key)+")?.fieldLifecycle===true");
            firstCount=(await p.Eval(Page.State(first,"Count")+".saved.value")).I();
            await q.Close(anchor);await q.Input(first,"Count","99");
            await Rename(p,"Count","Amount");
            await Rebut(p,q,anchor,"object:new",first,"Count",store);
            await Consent(p,q,anchor,"object:new",first,"Count");
            await FormReady(p,anchor);
            await q.Wait(Page.State(first,"Count")+".removed===true&&"+Page.State(first,"Count")+".dirty");
            await q.Button(first,"Count","초안 취소");
            await r.Confirm(first,"Amount",firstCount);await r.Confirm(second,"Amount",17);
            await ProposeRefusal(p,first,"Count",1,403);
            await q.Save(second,"Amount","23",23);await p.Confirm(second,"Amount",23);
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Captured schema migration Save accessed source/compiler");
            }
            Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==6,"Captured schema migration not atomic");
        var renameFrame=Frames(store)[^2].Commit["Changes"]!.AsArray();
        That(renameFrame.Count==6&&renameFrame[0]!["Target"]!["FieldId"].S()=="schema:rename:"+key+":Count:Amount","Rename did not group both consumers and definition");
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string path=receipt["output"].S();
            That(File.ReadAllText(Path.Combine(path,"lib","schema.celem")).Contains("field Flag single general bool;",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(path,"lib","info.celem")).Contains("field Count single general int;",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(path,"lib","object.celem")).Contains("data Flag = false",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(path,"lib","schema.celem")).Contains("field Amount single general int;",StringComparison.Ordinal)&&
                !File.ReadAllText(Path.Combine(path,"lib","schema.celem")).Contains("field Count ",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(path,"lib","peer.celem")).Contains("data Amount = 23",StringComparison.Ordinal)&&
                !File.ReadAllText(Path.Combine(path,"lib","peer.celem")).Contains("data Count ",StringComparison.Ordinal),"Native captured schema migration differs");
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(anchor);await p.Open(first);await p.Open(second);
            await p.Confirm(first,"Flag",false);await p.Confirm(second,"Flag",true);await p.Confirm(second,"Amount",23);
            await Rename(p,"Amount","Count");await p.Button(anchor,"object:new");await FormReady(p,anchor);
            await p.Confirm(first,"Count",firstCount);await p.Confirm(second,"Count",23);
            await Lifecycle(p,"remove","Count");await p.Wait("!"+Page.State(second,"Count"));
        }
        receipt=await Build(store,Frames(store).Count,digest,"portable");
        try
        {
            string path=receipt["output"].S();
            That(!File.ReadAllText(Path.Combine(path,"lib","schema.celem")).Contains("field Count ",StringComparison.Ordinal)&&
                 !File.ReadAllText(Path.Combine(path,"lib","peer.celem")).Contains("data Count ",StringComparison.Ordinal)&&
                 File.ReadAllText(Path.Combine(path,"lib","schema.celem")).Contains("field Flag single general bool;",StringComparison.Ordinal),"Native captured field deletion differs");
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(anchor);await p.Open(first);await p.Open(second);
            await Lifecycle(p,"restore","Count");await p.Confirm(first,"Count",firstCount);await p.Confirm(second,"Count",23);
            await p.Save(second,"Count","29",29);
            await Lifecycle(p,"remove","Count");await p.Wait("!"+Page.State(second,"Count"));
            await Lifecycle(p,"restore","Count");await p.Confirm(second,"Count",29);
            await p.Open(Id("StartBody"));await p.Save(Id("StartBody"),"body:common","return 0+0;","return 0+0;");
            await ProposeRefusal(p,anchor,"schema:field:"+key+":Unproved",7,409,"reference_unverified");
            await ProposeRefusal(p,anchor,"schema:rename:"+key+":Count:NewCount",7,409,"reference_unverified");
            await ProposeRefusal(p,anchor,"schema:remove:"+key+":Count",7,409,"reference_unverified");
        }
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(anchor);await p.Open(second);
            await p.Confirm(second,"Count",29);await ProposeRefusal(p,anchor,"schema:field:"+key+":Unproved",7,409,"reference_unverified");
            Same(source+"-offline",original);
        }
        receipt=await Build(store,Frames(store).Count,digest,"portable");
        try{That(File.ReadAllText(Path.Combine(receipt["output"].S(),"lib","peer.celem")).Contains("data Count = 29",StringComparison.Ordinal),"Captured restore latest value differs");}
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("reader and stale field refusal including rename and archive, captured managed Schema field add/rename/inverse, repeated removal and grouped restore of exact same-pack consumers, preservation of latest values and local dirty draft, source-offline restart and native Build/Run, closed proof invalidation");
    }
}
