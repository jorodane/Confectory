using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ConfirmedCheckpoint()
    {
        int saves=Environment.GetEnvironmentVariable("CONFECTORY_CHECKPOINT_TEST_SAVES") is { } size&&int.TryParse(size,out int selected)&&selected is >=3000 and <=12000?selected:3000;
        string source=Path.Combine(tools.Root,"checkpoint-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string creator=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="checkpoint",label="Confirmed checkpoint",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=creator}}}));
        string one=Id("Anchorone"),two=Id("Anchortwo"),other=Id("Other"),caller=Id("StartBody"),created=Id("Checkpointcell_Body"),createdObject=Id("Checkpointobject");
        string Inside(string expression)=>"document.querySelector('iframe[data-project=checkpoint]').contentWindow.eval("+J(expression)+")";
        string Model="editors.get('checkpoint')";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner checkpoint "+secret,true);
            var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=checkpoint]')");await p.Wait(Model+"?.ready");
            return p;
        }
        async Task Open(Page p,string id)
        {
            await p.Wait(Inside("[...document.querySelector('#objects').options].some(o=>o.value==="+J(id)+")"));
            await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));
        }
        async Task<JsonNode> Call(Page p,string path,object? body=null)=>(await p.Eval(Inside("call("+J(path)+(body is null?"":","+J(body))+")")))!;
        async Task Save(Page p,string id,string field,string text,object expected)
        {
            await p.Fill(Inside(Page.State(id,field)+".input"),text);await p.Click(Inside(Page.State(id,field)+".save"));
            await p.Wait(Inside("JSON.stringify("+Page.State(id,field)+".saved.value)===JSON.stringify("+J(expected)+")&&!"+Page.State(id,field)+".pending"));
        }
        async Task<long> Version(Page p,string id,string field)=>(await Call(p,"/api/read",new{id}))["fields"]![field]!["version"]!.GetValue<long>();
        async Task<JsonNode> Group(Page p,JsonArray targets,JsonArray values,long? undo=null)
        {
            var first=targets[0]!;
            var request=new JsonObject{["id"]=first["id"]!.S(),["field"]=first["field"]!.S(),["version"]=first["version"]!.GetValue<long>(),["saveGroup"]=targets.DeepClone()};
            if(undo is not null)request["undoRevision"]=undo.Value;
            var proposal=await Call(p,"/api/propose",request);That(proposal["ready"]!.GetValue<bool>(),"Group not ready in solo owner");
            var submitted=new JsonArray(targets.Select((target,i)=>{var item=target!.DeepClone().AsObject();item["value"]=values[i]!.DeepClone();return (JsonNode)item;}).ToArray());
            return await Call(p,"/api/submit",new{proposal=proposal["proposal"].S(),id=first["id"]!.S(),field=first["field"]!.S(),version=first["version"]!.GetValue<long>(),value=values[0],saveGroup=submitted});
        }
        JsonNode? firstSubmit=null;
        long prefix,groupRevision;
        byte[] baseline;
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Owner(host))
        {
            long version=await Version(p,one,"Count");
            // Through the actual authenticated proposal/submit entry, not
            // manufactured frame bytes. One connected owner, no hidden
            // peer to auto-approve. Batches bound DevTools request time.
            for(int start=0;start<saves;start+=100)
            {
                int count=Math.Min(100,saves-start);
                var result=(await p.Eval(Inside($$$"""
                    (async()=>{let version={{{version}}},first=null,revision=0;
                    for(let i=0;i<{{{count}}};i++){
                      const id={{{J(one)}}},field='Count',proposal=await call('/api/propose',{id,field,version});
                      if(!proposal.ready)throw Error('Unexpected voter in solitary bulk Save');
                      const submit={proposal:proposal.proposal,id,field,version,value:10000+{{{start}}}+i};
                      const saved=await call('/api/submit',submit);if(!first)first=submit;version=saved.version;revision=saved.revision}
                    return {version,revision,first}})()
                    """)))!;
                version=result["version"]!.GetValue<long>();firstSubmit??=result["first"]!.DeepClone();
            }
            await p.Wait(Model+".info.revision==="+saves);
            await Open(p,caller);
            string form=Page.Field(caller,"function:new");
            await p.Fill(Inside(form+".querySelector('[data-part=\"function-kind\"]')"),"blueprint");
            await p.Fill(Inside(form+".querySelector('[data-part=\"function-name\"]')"),"Checkpointcell");
            await p.Fill(Inside(form+".querySelector('[data-parameter-name=\"0\"]')"),"value");
            await p.Fill(Inside(form+".querySelector('[data-part=\"function-source\"]')"),"return value + 10;");
            await p.Click(Inside(Page.State(caller,"function:new")+".save"));await Open(p,created);
            await Save(p,created,"node:result","return value + 11;","return value + 11;");
            await Save(p,created,"$node-icon:result","★","★");await Open(p,Id("Checkpointcell"));
            await Save(p,Id("Checkpointcell"),"$argument-label:value","시험 입력","시험 입력");
            string objectAnchor=(await p.Eval(Inside("[...catalogEntries.values()].find(e=>e.operations?.includes('create-schema-object'))?.id"))).S();
            await Open(p,objectAnchor);string objectForm=Page.Field(objectAnchor,"object:new");
            await p.Fill(Inside(objectForm+".querySelector('[data-part=\"schema-name\"]')"),"Checkpointschema");
            await p.Fill(Inside(objectForm+".querySelector('[data-part=\"name\"]')"),"Checkpointobject");
            await p.Fill(Inside(objectForm+".querySelector('[data-field-name=\"0\"]')"),"Count");
            await p.Fill(Inside(objectForm+".querySelector('[data-field-value=\"0\"]')"),"9");
            await p.Click(Inside(Page.State(objectAnchor,"object:new")+".save"));await Open(p,createdObject);
            await Save(p,createdObject,"$editor-icon","◆","◆");
            await Save(p,caller,"body:common","Console.WriteLine(\"checkpoint=\"+calls.Checkpointcell.Invoke(7)); return 0;","Console.WriteLine(\"checkpoint=\"+calls.Checkpointcell.Invoke(7)); return 0;");
            long v1=await Version(p,one,"Count"),v2=await Version(p,two,"Count");
            var targets=Parse(J(new[]{new{id=one,field="Count",version=v1},new{id=two,field="Count",version=v2}})).AsArray();
            var group=await Group(p,targets,Parse("[71,72]").AsArray());
            groupRevision=group["revision"]!.GetValue<long>();prefix=groupRevision;
            await p.Wait(Model+".info.revision==="+prefix);
            That(Frames(store).Count==prefix,"Grouped real journal revision differs");
            baseline=ReadObservedBytes(Path.Combine(store,"baseline.json"));
        }

        async Task<JsonNode> Projection(Page p)
        {
            var state=new JsonObject();
            foreach(string id in new[]{one,two,other,createdObject,created,Id("Checkpointcell"),caller})
            {
                var document=(await Call(p,"/api/read",new{id})).AsObject();document.Remove("eventCursor");
                state[id]=document.DeepClone();
            }
            state["history"]=(await Call(p,"/api/history?limit=20")).DeepClone();
            state["undo"]=(await Call(p,"/api/table-undo?revision="+groupRevision)).DeepClone();
            return state;
        }
        byte[] journal=ReadObservedBytes(Path.Combine(store,"confirmed.journal"));
        JsonNode? fullProjection=null;
        var full=new List<double>();var accelerated=new List<double>();var fullCore=new List<double>();var acceleratedCore=new List<double>();
        async Task Observe(bool restored,bool publish=false)
        {
            await using var host=await StartHome(config,traceLinux:false);
            await using var p=await Owner(host);
            var info=(await p.Eval(Model+".info"))!;
            var replay=info["checkpointReplay"]!;
            That(info["revision"]!.GetValue<long>()==prefix&&replay["status"].S()==(restored?"restored":"absent"),"Unexpected replay receipt "+replay.ToJsonString());
            if(restored)
            {
                That(replay["prefixRevision"]!.GetValue<long>()==prefix&&replay["fastFrames"]!.GetValue<long>()>=saves&&replay["validatedFrames"]!.GetValue<long>()>=5,"Checkpoint skipped structural validation or no scalar acceleration");
                accelerated.Add(info["journalOpenMilliseconds"].D());acceleratedCore.Add(replay["milliseconds"].D());
            }
            else{full.Add(info["journalOpenMilliseconds"].D());fullCore.Add(replay["milliseconds"].D());}
            var projection=await Projection(p);
            That(projection[created]!["fields"]!["$node-icon:result"]!["value"].S()=="★"&&
                projection[Id("Checkpointcell")]!["fields"]!["$argument-label:value"]!["value"].S()=="시험 입력"&&
                projection[createdObject]!["fields"]!["$editor-icon"]!["value"].S()=="◆","Dynamic presentation receipt missing during checkpoint replay");
            if(fullProjection is null)fullProjection=projection;
            else That(JsonNode.DeepEquals(fullProjection,projection),"Current values, target versions, dynamic catalog, history or group inverse differs");
            if(publish)
            {
                await host.Checkpoint("checkpoint checkpoint "+(prefix-1),false);
                var receipt=await host.Checkpoint("checkpoint checkpoint "+prefix,true);
                That(receipt["revision"]!.GetValue<long>()==prefix&&receipt["historyRetained"]!.GetValue<bool>(),"Checkpoint publication receipt");
                await host.Checkpoint("checkpoint checkpoint "+prefix,false);
            }
            That(ReadObservedBytes(Path.Combine(store,"confirmed.journal")).SequenceEqual(journal)&&ReadObservedBytes(Path.Combine(store,"baseline.json")).SequenceEqual(baseline),"Checkpoint/restart changed authoritative input bytes");
        }
        await Observe(false);await Observe(false,publish:true);await Observe(true);await Observe(true);
        // Pair reversed order using only the disposable fixture. Preserve
        // the exact checkpoint generation; production never moves it.
        string generation=Directory.GetDirectories(store,"checkpoint-generation-*").Single(),held=Path.Combine(tools.Root,"held-checkpoint");
        Directory.Move(generation,held);try{await Observe(false);}finally{Directory.Move(held,generation);}
        await Observe(true);
        double Median(List<double> values)=>values.Order().ElementAt(values.Count/2);
        Console.WriteLine($"CHECKPOINT_PERF full={Median(full):F2}ms accelerated={Median(accelerated):F2}ms core={Median(fullCore):F2}/{Median(acceleratedCore):F2}ms");
        // Preserve all samples; timing is observed, not a flaky wall-time
        // correctness condition. Actual fast/full frame counts above are.
        File.WriteAllText(Path.Combine(tools.Evidence,"checkpoint-performance.json"),J(new{prefix,full,accelerated,fullCore,acceleratedCore,fullMedian=Median(full),acceleratedMedian=Median(accelerated)}));
        long after;
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            var replay=await Call(p,"/api/submit",firstSubmit!);
            That(replay["revision"]!.GetValue<long>()==1&&Frames(store).Count==prefix,"Exact prior commit retry not idempotent after checkpoint");
            var altered=firstSubmit!.DeepClone().AsObject();altered["value"]=-77;
            bool rejected=(await p.Eval(Inside("(async()=>{try{await call('/api/submit',"+altered.ToJsonString()+");return false}catch{return true}})()")))! .GetValue<bool>();
            That(rejected&&Frames(store).Count==prefix,"Changed duplicate commit accepted");
            var plan=await Call(p,"/api/table-undo?revision="+groupRevision);
            var undo=await Group(p,plan["targets"]!.AsArray(),plan["values"]!.AsArray(),groupRevision);
            That(undo["revision"]!.GetValue<long>()==prefix+1,"Group Undo not a single confirmed frame");
            await Open(p,other);long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await Save(p,other,"Name","tail","tail");
            if(host.Trace is { } trace)
            {
                string warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(")&&!warm.Contains(source+Path.DirectorySeparatorChar)&&!warm.Contains("checkpoint-generation-")&&!warm.Contains("checkpoint-authority-")&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Ordinary Save entered checkpoint, compiler, project DLL or original");
            }
            after=prefix+2;await p.Wait(Model+".info.revision==="+after);
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Owner(host))
        {
            var info=(await p.Eval(Model+".info"))!;var replay=info["checkpointReplay"]!;
            That(info["revision"]!.GetValue<long>()==after&&replay["status"].S()=="restored"&&replay["prefixRevision"]!.GetValue<long>()==prefix&&replay["validatedFrames"]!.GetValue<long>()>=7,"Independent tail replay missing");
            await Open(p,one);await Open(p,two);await Open(p,createdObject);
            That((await p.Eval(Inside(Page.State(one,"Count")+".saved.value==="+(10000+saves-1)+"&&"+Page.State(two,"Count")+".saved.value===4&&"+Page.State(createdObject,"Count")+".saved.value===9")))!.GetValue<bool>(),"Undo or dynamic state lost after restart");
            // Distinct guest, actual local dirty conflict after checkpoint.
            var invitation=await host.ParticipantReply("invite checkpoint Peer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/checkpoint/");
            await peer.Fill("document.querySelector('#token')",invitation["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");await peer.Open(one);
            await p.Fill(Inside(Page.State(one,"Count")+".input"),"80");await peer.Input(one,"Count","81");await peer.Button(one,"Count");
            await p.Wait(Inside(Page.State(one,"Count")+".incoming?.needsDecision===true"));await p.Click(Inside(Page.State(one,"Count")+".deny"));
            await peer.Wait("!"+Page.State(one,"Count")+".pending");
            That(Frames(store).Count==after&&(await p.Eval(Inside(Page.State(one,"Count")+".input.value==='80'&&"+Page.State(one,"Count")+".dirty")))!.GetValue<bool>(),"Conflict after restore committed or lost draft");
            await p.Click(Inside(Page.State(one,"Count")+".reset"));await peer.Button(one,"Count","초안 취소");
            // Explicit Build remains the exact original journal snapshot
            // path, not a checkpoint-created executable input.
            await p.Click("document.querySelector('#run')");await p.Wait(Model+".jobs.some(j=>j.state==='awaiting-approval')");
            string job=(await p.Eval(Model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();var review=await host.Review(job);
            That(review["revision"]!.GetValue<long>()==after,"Build used checkpoint instead of current tail");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(Model+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
            await p.Wait("jobLogs.get("+J(job)+")?.includes('checkpoint=18')");
        }
        byte[] finalJournal=ReadObservedBytes(Path.Combine(store,"confirmed.journal"));
        string part=Directory.GetFiles(generation).Order(StringComparer.Ordinal).First(),partHeld=part+".fixture-held";
        byte[] originalPart=File.ReadAllBytes(part);
        async Task Fallback(string status)
        {
            await using var host=await StartHome(config,traceLinux:false);await using var p=await Owner(host);
            var info=(await p.Eval(Model+".info"))!;var replay=info["checkpointReplay"]!;
            That(info["revision"]!.GetValue<long>()==after&&replay["status"].S()==status&&replay["fastFrames"]!.GetValue<long>()==0&&replay["validatedFrames"]!.GetValue<long>()==after,"Invalid checkpoint not fully replayed");
            await Open(p,other);await p.Wait(Inside(Page.State(other,"Name")+".saved.value==='tail'"));
            That(ReadObservedBytes(Path.Combine(store,"confirmed.journal")).SequenceEqual(finalJournal),"Fallback rewrote authoritative journal");
        }
        byte[] corrupt=(byte[])originalPart.Clone();corrupt[^1]^=1;File.WriteAllBytes(part,corrupt);
        await Fallback("invalid");That(File.ReadAllBytes(part).SequenceEqual(corrupt),"Corrupt checkpoint overwritten");
        File.WriteAllBytes(part,originalPart);
        File.Move(part,partHeld);try{await Fallback("invalid");}finally{File.Move(partHeld,part);}
        string authority=Path.Combine(store,"checkpoint-authority-v1"),authorityHeld=Path.Combine(tools.Root,"held-authority");
        Directory.Move(authority,authorityHeld);try{await Fallback("invalid");That(!Directory.Exists(authority),"Missing authority silently regenerated");}
        finally{Directory.Move(authorityHeld,authority);}
        // Simulate a trusted writer's inconsistent receipt rather than
        // merely a broken MAC: it gets as far as applying dynamic indexes,
        // then must open a completely fresh context for full replay.
        var parts=Directory.GetFiles(generation).Order(StringComparer.Ordinal).ToArray();
        var originalParts=parts.Select(File.ReadAllBytes).ToArray();
        var envelope=originalParts.SelectMany(bytes=>bytes).ToArray();
        byte[] magic=Encoding.ASCII.GetBytes("CFCT-CHECKPOINT-1\n");
        var payload=Parse(Encoding.UTF8.GetString(envelope.AsSpan(magic.Length,envelope.Length-magic.Length-32))).AsObject();
        string digest=payload["StateDigest"]!.S();payload["StateDigest"]=(digest[0]=='0'?"1":"0")+digest[1..];
        byte[] key=File.ReadAllBytes(Path.Combine(store,"checkpoint-authority-v1","key.bin"));
        byte[] json=Encoding.UTF8.GetBytes(payload.ToJsonString());byte[] content=magic.Concat(json).ToArray();
        byte[] inconsistent=content.Concat(HMACSHA256.HashData(key,content)).ToArray();CryptographicOperations.ZeroMemory(key);
        const int chunk=1024*1024;
        That((inconsistent.Length+chunk-1)/chunk==parts.Length,"Fault fixture checkpoint part count differs");
        for(int i=0;i<parts.Length;i++)File.WriteAllBytes(parts[i],inconsistent.AsSpan(i*chunk,Math.Min(chunk,inconsistent.Length-i*chunk)).ToArray());
        await Fallback("fallback");That(parts.SelectMany(File.ReadAllBytes).SequenceEqual(inconsistent),"Inconsistent checkpoint evidence overwritten");
        for(int i=0;i<parts.Length;i++)File.WriteAllBytes(parts[i],originalParts[i]);
        // A corrupted complete authoritative prefix frame is never
        // replaced by a valid-looking checkpoint. Refusal preserves bytes.
        string journalPath=Path.Combine(store,"confirmed.journal");
        foreach(int offset in new[]{Encoding.ASCII.GetBytes("CFCT-DELTA-1\n").Length+32+8+20,finalJournal.Length-1})
        {
            byte[] damaged=(byte[])finalJournal.Clone();damaged[offset]^=1;
            File.WriteAllBytes(journalPath,damaged);
            try
            {
                await using var host=await StartHome(config,traceLinux:false);
                await host.ParticipantReply("owner checkpoint "+secret,false);
                That(File.ReadAllBytes(journalPath).SequenceEqual(damaged),"Complete corrupt journal was rewritten");
            }
            finally{File.WriteAllBytes(journalPath,finalJournal);}
        }
        // Retain the existing incomplete-tail recovery policy: only the
        // uncommitted trailing bytes may be removed, never accepted frames.
        using(var append=new FileStream(journalPath,FileMode.Append))append.Write(new byte[]{1,2,3});
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Owner(host))
        {
            var replay=(await p.Eval(Model+".info.checkpointReplay"))!;
            That(replay["status"].S()=="restored"&&ReadObservedBytes(journalPath).SequenceEqual(finalJournal),"Incomplete tail recovery altered confirmed prefix");
        }
        Same(source,original);That(ReadObservedBytes(Path.Combine(store,"baseline.json")).SequenceEqual(baseline),"Original baseline changed");
        pass($"Confirmed checkpoint: exact original prefix and retained history, {saves} actual scalar Saves, full structural replay and dynamic Blueprint/object index, idempotent retry, grouped Undo, independent tail, real conflict and Build/Run, invalid/incomplete checkpoint full fallback without source/journal writes");
    }
}
