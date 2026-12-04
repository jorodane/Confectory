using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios(HostTools tools,Browser browser,Action<string> pass)
{
    static string Id(string name)=>"Integrated.App::"+name;
    static Dictionary<string,string> Snapshot(string root)=>Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories)
        .ToDictionary(path=>Path.GetRelativePath(root,path),path=>
        {
            // The Linux writer marker is exclusively locked by the live
            // host; it has no data semantics. Compare its bounded length
            // and presence, and exact hashes of the actual state files.
            if(Path.GetFileName(path)==".writer")return "lease-marker:"+new FileInfo(path).Length;
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
            long length=file.Length;string digest=Convert.ToHexString(SHA256.HashData(file));
            That(file.Length==length&&file.Position==length,"Acceptance snapshot changed during observation");
            return digest;
        });
    static void Same(string root,Dictionary<string,string> expected)
    {
        var current=Snapshot(root);That(current.Count==expected.Count&&expected.All(x=>current.GetValueOrDefault(x.Key)==x.Value),"Files changed outside confirmed transaction");
    }
    // The native Windows writer opens with FILE_SHARE_READ: a simultaneous
    // observer must itself share the already-open writer's access. This
    // handle only requests read access, and does not permit a second writer
    // through the engine's original handle. Called at observed scenario
    // boundaries, not as a new production snapshot or journal reader.
    static byte[] ReadObservedBytes(string path)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        long length=file.Length;
        That(length is >=0 and <=64L*1024*1024,"Acceptance observation exceeded bounded size");
        var bytes=new byte[(int)length];
        file.ReadExactly(bytes);
        That(file.Length==length&&file.Position==length,"Acceptance observation changed during read; require a quiescent receipt");
        return bytes;
    }
    static List<(JsonNode Commit,int Size)> Frames(string store)
    {
        var bytes=ReadObservedBytes(Path.Combine(store,"confirmed.journal"));byte[] magic=Encoding.ASCII.GetBytes("CFCT-DELTA-1\n");
        That(bytes.AsSpan().StartsWith(magic),"Journal header");
        int offset=magic.Length+32;var frames=new List<(JsonNode,int)>();
        while(offset<bytes.Length)
        {
            That(offset+8<=bytes.Length,"Partial journal header");
            int size=BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset));
            That(size>0&&size<=1024*1024&&BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset+4))==~size&&offset+size+40<=bytes.Length,"Journal frame boundary");
            var payload=bytes.AsSpan(offset+8,size);
            That(SHA256.HashData(payload).AsSpan().SequenceEqual(bytes.AsSpan(offset+8+size,32)),"Journal checksum");
            var commit=Parse(Encoding.UTF8.GetString(payload));That(commit["Revision"].I()==frames.Count+1,"Journal revision sequence");
            frames.Add((commit,size+40));offset+=size+40;
        }
        return frames;
    }
    async Task<Page> Login(ProbeServer server,string role)
    {var page=await browser.NewPage(server.Url);await page.Login(server.Token(role));return page;}
    static async Task DraftObject(Page page,string anchor,string schema,string name,string field,string value)
    {
        string form=Page.Field(anchor,"object:new");
        await page.Fill(form+".querySelector('[data-part=\"schema-name\"]')",schema);
        await page.Fill(form+".querySelector('[data-part=\"name\"]')",name);
        await page.Fill(form+".querySelector('[data-field-name=\"0\"]')",field);
        await page.Fill(form+".querySelector('[data-field-value=\"0\"]')",value);
    }
    static async Task DraftFunction(Page page,string anchor,string name,string body,bool blueprint=false,bool twoParams=false)
    {
        string form=Page.Field(anchor,"function:new");
        if(blueprint)await page.Fill(form+".querySelector('[data-part=\"function-kind\"]')","blueprint");
        await page.Fill(form+".querySelector('[data-part=\"function-name\"]')",name);
        await page.Fill(form+".querySelector('[data-parameter-name=\"0\"]')",blueprint?"value":"n");
        if(twoParams)
        {
            await page.Fill(form+".querySelector('[data-parameter-name=\"1\"]')","enabled");
            await page.Fill(form+".querySelector('[data-parameter-type=\"1\"]')","bool");
        }
        await page.Fill(form+".querySelector('[data-part=\"function-source\"]')",body);
    }
    static async Task<int> Api(Page page,string path,object? body=null)
    {
        var result=await page.Eval("(async()=>{const res=await fetch("+J(path)+",{headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'}"+
            (body is null?"":",method:'POST',body:JSON.stringify("+J(body)+")")+"});return res.status})()");
        return result.I();
    }
    static async Task Monitor(Page page)=>_ = await page.Eval("""
        (()=>{window.recorded=[];window.notices=[];const original=window.fetch;
        window.fetch=async function(path,options){if(options?.method==='POST'&&options.body)recorded.push({path,body:JSON.parse(options.body)});
        const response=await original(path,options);if(path.startsWith('/api/events')&&response.ok)
        response.clone().json().then(r=>notices.push(...r.events));return response}})()
        """);
    static async Task TargetOnly(Page page)
    {
        await page.Wait("recorded.some(r=>r.path==='/api/propose')");
        That((await page.Eval("recorded.filter(r=>r.path==='/api/propose').every(r=>Object.keys(r.body).every(k=>['id','field','version','basis'].includes(k)))"))!.GetValue<bool>(),"Proposals leaked values");
        That((await page.Eval("notices.filter(n=>n.kind==='proposal').every(n=>Object.keys(n).every(k=>['kind','proposal','id','field','version','participant','vote','affected'].includes(k))&&(n.affected??[]).every(a=>Object.keys(a).length===3&&Object.keys(a).every(k=>['id','field','version'].includes(k))))"))!.GetValue<bool>(),"Notices leaked draft values or unexpected affected-target metadata");
    }
    async Task<JsonNode> Build(string store,int revision,string digest,string target,bool authored=true,bool execute=true)
    {
        var sourceApproval=authored?(await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest))["sourceApproval"]?.GetValue<string>():null;
        var before=Snapshot(store);
        var args=new List<string>{execute?"--run-overlay-approved-test":"--build-overlay-approved-test",store,revision.ToString(),digest,target};
        if(sourceApproval is not null)args.Add(sourceApproval);
        var receipt=await tools.Probe(args.ToArray());
        That(receipt["revision"].I()==revision&&receipt["target"].S()==target&&receipt["executed"]!.GetValue<bool>()==execute,"Wrong execution receipt");
        That(receipt["approval"].S()==digest&&receipt["count"] is null&&receipt["report"]!["artifactLayout"].S()=="pack-assemblies-v2","Wrong native pack receipt");
        string receiptFile=Path.Combine(receipt["output"].S(),"reconstruction-receipt.json");
        That(JsonNode.DeepEquals(Parse(File.ReadAllText(receiptFile)),receipt),"Persisted reconstruction receipt mismatch");
        Same(store,before);return receipt;
    }
    static void DeleteBuild(JsonNode receipt,string temp)
    {
        string output=Path.GetFullPath(receipt["output"].S());
        That(output.StartsWith(Path.GetFullPath(temp)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Refuse cleanup outside private build temp");
        Directory.Delete(output,true);
    }
    public async Task NewProject()
    {
        string source=Path.Combine(tools.Root,"fresh-source"),store=Path.Combine(tools.Root,"fresh-store");
        var result=await tools.Probe("--initialize-local-project",source,"Fresh");
        That(result["projectNamespace"].S()=="Project.Fresh","Native initialization namespace");
        var original=Snapshot(source);That(original.Count==7,"Unexpected native project files");
        if(OperatingSystem.IsWindows())await WindowsOwnership(source);
        await tools.Refuse("--initialize-local-project",source,"Fresh");Same(source,original);
        string empty=Path.Combine(tools.Root,"existing");Directory.CreateDirectory(empty);
        await tools.Refuse("--initialize-local-project",empty,"Fresh");That(!Directory.EnumerateFileSystemEntries(empty).Any(),"Existing directory modified");
        var (digest,_)=await tools.Inspect(source,store);
        pass("native initial project and no-overwrite boundary");
        const string ns="Project.Fresh::",caller=ns+"MainBody",obj=ns+"State",impl=ns+"Calculate_Body";
        const string main="""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(
            System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var element in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(element.GetProperty("id").GetString()=="Project.Fresh::State")
                    Console.WriteLine("result="+calls.Calculate.Invoke(element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32()));
            return 0;
            """;
        // Always send Windows-style source text through the actual textarea,
        // even on Linux. Its DOM value, not the C# raw literal's checkout
        // line endings, is what the editor submits.
        string expectedMain=TextareaValue(main),crlfMain=expectedMain.Replace("\n","\r\n",StringComparison.Ordinal);
        That(crlfMain!=expectedMain,"Multiline source fixture required");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await Monitor(p);await Monitor(q);
            long initial= new FileInfo(Path.Combine(store,"confirmed.journal")).Length;
            await DraftObject(p,caller,"Counter","Calculate","Count","3");await DraftFunction(q,caller,"Calculate","return n * 2;");
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Draft network traffic");
            await p.Button(caller,"object:new");
            await q.Wait(Page.State(caller,"function:new")+".incoming?.needsDecision===true");await q.Button(caller,"function:new","반박");
            await p.Wait("!"+Page.State(caller,"object:new")+".pending");
            That(new FileInfo(Path.Combine(store,"confirmed.journal")).Length==initial,"Denied declaration committed");
            await q.Button(caller,"function:new","초안 취소");
            await p.Fill(Page.Field(caller,"object:new")+".querySelector('[data-part=\"name\"]')","State");
            await DraftFunction(q,caller,"Calculate","return n * 2;");
            await p.Button(caller,"object:new");await q.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r}){await page.Open(obj);await page.Open(impl);await page.Confirm(obj,"Count",3);await page.Confirm(impl,"body:common","return n * 2;");}
            await p.Save(obj,"Count","11",11);await r.Confirm(obj,"Count",11);
            await q.Save(impl,"body:windows","return n * 3;","return n * 3;");await r.Confirm(impl,"body:windows","return n * 3;");
            await p.Input(caller,"body:common",crlfMain);
            That((await p.Eval(Page.State(caller,"body:common")+".input.value")).S()==expectedMain,"Textarea did not canonicalize CRLF to LF");
            await p.Button(caller,"body:common");
            await p.Confirm(caller,"body:common",expectedMain);await r.Confirm(caller,"body:common",expectedMain);
            await p.Wait("!"+Page.State(caller,"body:common")+".dirty&&!"+Page.State(caller,"body:common")+".pending");
            var submitted=(await p.Eval("recorded.filter(x=>x.path==='/api/submit'&&x.body.id==="+J(caller)+"&&x.body.field==='body:common').map(x=>x.body.value)"))!.AsArray();
            That(submitted.Count==1&&submitted[0].S()==expectedMain,"Exact LF source was not submitted after approval");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        var frames=Frames(store);
        That(frames.Count==5,"Expected five independent confirmed revisions");
        var sourceCommit=frames.SelectMany(x=>x.Commit["Changes"]!.AsArray()).Single(c=>c!["Target"]!["ObjectId"].S()==caller&&c["Target"]!["FieldId"].S()=="body:common");
        That(sourceCommit!["Value"].S()==expectedMain,"Journal failed exact LF source persistence");
        pass("native shared entry creation, target-only cross-kind rebuttal, typed field and source Save");
        string offline=source+"-offline";Directory.Move(source,offline);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(obj);await p.Open(impl);
            await p.Confirm(obj,"Count",11);await p.Confirm(impl,"body:windows","return n * 3;");
            await p.Open(caller);await p.Confirm(caller,"body:common",expectedMain);
        }
        foreach(var target in OperatingSystem.IsWindows()?new[]{"portable","windows"}:new[]{"portable","windows","linux"})
        {
            var receipt=await Build(store,5,digest,target);
            try
            {
                That(receipt["stdout"].S().Trim()==(target=="windows"?"result=33":"result=22"),"Unexpected native project execution");
                var catalog=Parse(File.ReadAllText(receipt["report"]!["publicCatalog"].S()));
                That(catalog["elements"]!.AsArray().Any(x=>x?["id"].S()==obj&&x["typedData"]!["Count"]!["scalar"].I()==11),"Build did not consume edited data");
                Same(offline,original);pass("explicit new-project "+target+" Build/Run and source-offline replay");
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        string journalPath=Path.Combine(store,"confirmed.journal"),baselinePath=Path.Combine(store,"baseline.json");
        byte[] valid=File.ReadAllBytes(journalPath),baseline=File.ReadAllBytes(baselinePath);
        File.AppendAllText(baselinePath," ");
        var changedBaseline=File.ReadAllBytes(baselinePath);
        var baselineRefusal=await tools.Command(tools.Dotnet,[tools.Dll,"--resume-project-overlay-test",store,"8765"],timeout:30,useTemp:true);
        That(baselineRefusal.Code!=0&&!baselineRefusal.Out.Contains("READY",StringComparison.Ordinal)&&File.ReadAllBytes(baselinePath).AsSpan().SequenceEqual(changedBaseline),"Tampered baseline accepted or overwritten");
        File.WriteAllBytes(baselinePath,baseline);
        using(var file=new FileStream(journalPath,FileMode.Append,FileAccess.Write,FileShare.None))
        {
            byte[] header=new byte[8];BinaryPrimitives.WriteInt32LittleEndian(header,100);BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4),~100);
            file.Write(header);file.Write("partial"u8);file.Flush(true);
        }
        byte[] interrupted=File.ReadAllBytes(journalPath);
        await tools.Refuse("--build-overlay-approved-test",store,"5",digest);
        That(File.ReadAllBytes(journalPath).AsSpan().SequenceEqual(interrupted),"Build modified interrupted journal");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(obj);await p.Confirm(obj,"Count",11);
        }
        That(File.ReadAllBytes(journalPath).AsSpan().SequenceEqual(valid),"Restart did not retain exactly the valid prefix");
        using(var file=new FileStream(journalPath,FileMode.Append,FileAccess.Write,FileShare.None))
        {
            byte[] frame=new byte[41];BinaryPrimitives.WriteInt32LittleEndian(frame,1);BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4),~1);frame[8]=(byte)'x';
            file.Write(frame);file.Flush(true);
        }
        byte[] corrupt=File.ReadAllBytes(journalPath);
        var refusal=await tools.Command(tools.Dotnet,[tools.Dll,"--resume-project-overlay-test",store,"8765"],timeout:30,useTemp:true);
        That(refusal.Code!=0&&refusal.Err.Contains("Journal checksum mismatch",StringComparison.Ordinal)&&!refusal.Out.Contains("READY",StringComparison.Ordinal)&&File.ReadAllBytes(journalPath).AsSpan().SequenceEqual(corrupt),"Complete corruption was not safely refused");
        pass("baseline tamper refusal, partial-tail Build refusal and verified restart recovery, complete checksum refusal preserves evidence");
    }

    public async Task Integrated()
    {
        string source=Path.Combine(tools.Root,"integrated-source"),store=Path.Combine(tools.Root,"integrated-store");
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string obj=Id("Anchorone"),other=Id("Other"),graph=Id("FirstBody"),second=Id("SecondBody"),caller=Id("StartBody"),func=Id("BonusBody");
        const string node="node:group/tail",tail="Console.WriteLine(\"retained child\"); return;";
        const string main="Console.WriteLine(\"compute=\" + calls.Compute.Invoke(7,true)); Console.WriteLine(\"external=\" + calls.Externalfn.Invoke()); return 0;";
        int port;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{obj,other,graph,func,caller})await page.Open(id);
            await Monitor(p);await Monitor(q);
            That(await Api(limited,"/api/history")==403,"Limited history disclosed");
            That(await Api(r,"/api/propose",new{id=obj,field="Count",version=1})==403,"Read-only write accepted");
            long before=new FileInfo(Path.Combine(store,"confirmed.journal")).Length;
            await p.Input(obj,"Count","101");await q.Input(obj,"Count","202");await p.Input(other,"Name","draft only");
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Typing sent traffic");
            await p.Button(obj,"Count");await q.Wait(Page.State(obj,"Count")+".incoming?.needsDecision===true");await q.Button(obj,"Count","반박");
            await p.Wait("!"+Page.State(obj,"Count")+".pending");
            That(new FileInfo(Path.Combine(store,"confirmed.journal")).Length==before,"Rebuttal committed");
            That((await p.Eval(Page.State(obj,"Count")+".input.value")).S()=="101"&&(await q.Eval(Page.State(obj,"Count")+".input.value")).S()=="202","Draft lost");
            await q.Button(obj,"Count","초안 취소");await p.Button(obj,"Count");await r.Confirm(obj,"Count",101);await p.Confirm(obj,"Count",101);
            // Withhold an actual unrelated open response. A peer's save
            // must still obtain the vote from this already opened function.
            await p.Eval("(()=>{const original=window.fetch;window.fetch=async (path,options)=>{const response=await original(path,options);if(path==='/api/read'&&JSON.parse(options.body).id==="+J(Id("Anchortwo"))+"){window.openHeld=true;await new Promise(resolve=>window.releaseOpen=resolve);window.fetch=original}return response}})()");
            await p.Eval(Page.OpenAction(Id("Anchortwo")));await p.Wait("window.openHeld===true");
            await q.Save(func,"body:common","return 99;","return 99;");await r.Confirm(func,"body:common","return 99;");
            That((await p.Eval("openingIds.has("+J(Id("Anchortwo"))+")"))!.GetValue<bool>(),"Open was not held");
            await p.Eval("window.releaseOpen()");await p.Wait("windows.has("+J(Id("Anchortwo"))+")");
            That((await p.Eval(Page.State(other,"Name")+".input.value")).S()=="draft only","Unrelated draft lost");
            await p.Close(other);That((await p.Eval("dirtyObjects.has("+J(other)+")&&!windows.has("+J(other)+")"))!.GetValue<bool>(),"Closed draft not retained");await p.Open(other);
            await TargetOnly(p);await TargetOnly(q);
            That(await Api(p,"/api/propose",new{id=obj,field="Count",version=1})==409,"Stale version accepted");
            pass("actual independent browser sessions, target-only conflict/rebuttal, authorization, unrelated draft and direct Save");
            await q.Open(Id("Child"));await q.Open("Integrated.Lib::External");await r.Open(Id("Anchortwo"));
            That((await q.Eval(Page.State(Id("Child"),"Count")+".input.disabled"))!.GetValue<bool>()&&
                (await q.Eval(Page.State("Integrated.Lib::External","Count")+".input.disabled"))!.GetValue<bool>(),"Inherited or external declaration became editable");
            string form=Page.Field(obj,"object:new");
            await p.Fill(form+".querySelector('[data-part=\"mode\"]')","field");
            await p.Fill(form+".querySelector('[data-part=\"schema-name\"]')","PairSchema");
            await p.Fill(form+".querySelector('[data-field-name=\"0\"]')","Extra");
            await p.Fill(form+".querySelector('[data-field-type=\"0\"]')","bool");
            await p.Fill(form+".querySelector('[data-field-value=\"0\"]')","true");
            await p.Button(obj,"object:new");await r.Confirm(obj,"Extra",true);await r.Confirm(Id("Anchortwo"),"Extra",true);
            await q.Open(Id("PairSchema"));await q.Wait("JSON.parse("+Page.State(Id("PairSchema"),"$definition")+".input.value).fields.some(f=>f.name==='Extra')");
            pass("automatic shared-schema evolution updates both consumers; inherited and external objects remain read-only");
            await q.Open(second);await r.Open(second);
            const string sibling="Console.WriteLine(\"independent graph\"); return;";
            await q.Input(second,node,sibling);
            await p.Save(graph,node,tail,tail);await r.Confirm(graph,node,tail);
            That((await q.Eval(Page.State(second,node)+".input.value")).S()==sibling,"Namespaced sibling draft lost");
            await q.Button(second,node);await r.Confirm(second,node,sibling);
            await p.Input(graph,"group","false");await p.Button(graph,"group","복합 셀 삭제 저장");await r.Confirm(graph,"group",false);await p.Confirm(graph,"group",false);
            await p.Input(graph,"group","true");await p.Button(graph,"group","그룹 Undo 저장");await r.Confirm(graph,"group",true);await p.Confirm(graph,"group",true);await p.Confirm(graph,node,tail);
            await r.Click("document.querySelector('#history-toggle')");await r.Wait("!historyBusy");
            var history=(await r.Eval("document.querySelector('#history').innerText")).S();
            That(history.Contains("Anchorone · Count",StringComparison.Ordinal)&&history.Contains("복합 셀 · group",StringComparison.Ordinal)&&history.Contains("이전: 제거",StringComparison.Ordinal)&&!history.Contains("draft only",StringComparison.Ordinal),"Passive history mismatch");
            pass("group removal and Undo retain child source; passive before/after history excludes drafts");
            await p.Button(other,"Name","초안 취소");
            var panelCalls=(await p.Eval("recorded.filter(r=>r.path==='/api/read'||r.path==='/api/close').length")).I();
            await p.Close(other);await p.Open(other);
            That((await p.Eval("recorded.filter(r=>r.path==='/api/read'||r.path==='/api/close').length")).I()==panelCalls,"Cached panel close/reopen made a request");
            await p.Close(func);await p.Open(func);await p.Confirm(func,"body:common","return 99;");
            await DraftFunction(p,caller,"Compute","return enabled ? value * 2 : 0;",blueprint:true,twoParams:true);
            await p.Button(caller,"function:new");string created=Id("Compute_Body");await p.Open(created);await r.Open(created);
            await p.Confirm(created,"node:result","return enabled ? value * 2 : 0;");
            await p.Save(created,"node:result","return enabled ? value + 10 : -1;","return enabled ? value + 10 : -1;");await r.Confirm(created,"node:result","return enabled ? value + 10 : -1;");
            const string firstSlot="insert:result:exit:return",inserted="Console.WriteLine(\"native inserted\"); return;";
            await p.Save(created,firstSlot,inserted,inserted);await r.Confirm(created,firstSlot,inserted);
            await p.Wait(Page.State(created,"$graph")+".saved.graph.nodes.length===2");
            string added=(await p.Eval(Page.State(created,"$graph")+".saved.graph.nodes.find(n=>n.id!=='result').id")).S();
            string next="insert:"+added+":exit:return";const string inserted2="Console.WriteLine(\"native second\"); return;";
            await p.Save(created,next,inserted2,inserted2);await r.Confirm(created,next,inserted2);
            await p.Input(created,"$serial-group","false");await p.Button(created,"$serial-group","부수 효과 셀 그룹 삭제 저장");
            try{await r.Confirm(created,"$serial-group",false);}catch(TimeoutException error){throw new InvalidOperationException("Group status: "+await p.Eval("({status:"+Page.State(created,"$serial-group")+".state.textContent,pending:"+Page.State(created,"$serial-group")+".pending,dirty:"+Page.State(created,"$serial-group")+".dirty,base:"+Page.State(created,"$serial-group")+".base,basis:"+Page.State(created,"$serial-group")+".baseBasis,current:currentBasis("+Page.State(created,"$serial-group")+")})"),error);}await p.Confirm(created,"$serial-group",false);
            await p.Input(created,"$serial-group","true");await p.Button(created,"$serial-group","그룹 Undo 저장");
            await r.Confirm(created,"$serial-group",true);await p.Confirm(created,"$serial-group",true);
            await p.Confirm(created,"node:"+added,inserted);
            pass("native inserted serial cells, dynamic next position and grouped delete/Undo preserve authored child text");
            await p.Save(caller,"body:common",main,main);await r.Confirm(caller,"body:common",main);
            await r.Click("document.querySelector('#history-refresh')");await r.Wait("!historyBusy");
            That((await r.Eval("document.querySelectorAll('.history-entry').length")).I()==10,"Recent history page size");
            await r.Click("document.querySelector('#history-older')");await r.Wait("!historyBusy");
            var firstHistory=(await r.Eval("document.querySelector('.history-entry[data-revision=\"1\"]').innerText")).S();
            That(firstHistory.Contains("이전: 3",StringComparison.Ordinal)&&firstHistory.Contains("이후: 101",StringComparison.Ordinal)&&firstHistory.Contains("시간 미기록",StringComparison.Ordinal),"Older history value proof");
            await p.Click("document.querySelector('#disconnect')");await p.Wait("document.querySelector('#workspace').hidden");
            await p.Login(server.Token("writerA"));await p.Wait("openingIds.size===0&&windows.has("+J(created)+")&&windows.has("+J(obj)+")&&windows.has("+J(graph)+")");
            Same(source,original);
            pass("independent panel close/reopen and workspace restoration; native typed Blueprint creation and body edit");
        }
        int revision=Frames(store).Count;That(revision==14,"Unexpected integrated revision count "+revision);
        string offline=source+"-offline";Directory.Move(source,offline);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        {
            await using var p=await Login(server,"reader");await p.Open(obj);await p.Confirm(obj,"Count",101);
            await p.Open(graph);await p.Confirm(graph,node,tail);await p.Confirm(graph,"group",true);
            await p.Open(Id("Compute_Body"));await p.Confirm(Id("Compute_Body"),"node:result","return enabled ? value + 10 : -1;");
            await p.Click("document.querySelector('#history-toggle')");await p.Wait("!historyBusy");
            That((await p.Eval("document.querySelector('#history').innerText")).S().Contains("리비전 "+revision,StringComparison.Ordinal),"History not replayed");
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["stdout"].S();That(output.Contains("compute=17",StringComparison.Ordinal)&&output.Contains("external=30",StringComparison.Ordinal)&&output.Contains("native inserted",StringComparison.Ordinal)&&output.Contains("native second",StringComparison.Ordinal),"Actual cross-pack Blueprint build output");
            var report=receipt["report"]!;
            That(report["includedPacks"]!.AsArray().Select(x=>x.S()).ToHashSet().SetEquals(["Integrated.App","Integrated.Lib"]),"Actual pack composition");
            Same(offline,original);
            await tools.Refuse("--build-overlay-approved-test",store,(revision-1).ToString(),digest);
            await tools.Refuse("--run-overlay-approved-test",store,revision.ToString(),digest,"portable");
            pass("source-offline replay, reviewed explicit Build/Run, registered cross-pack dependency and stale/unapproved build refusal");
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(Id("Compute_Body"));
                await p.Save(Id("Compute_Body"),"node:result","return + ;","return + ;");
            }
            var invalid=await tools.Probe("--inspect-overlay-authored",store,(revision+1).ToString(),digest);
            var savedState=Snapshot(store);
            var rejected=await tools.Command(tools.Dotnet,[tools.Dll,"--run-overlay-approved-test",store,(revision+1).ToString(),digest,"portable",invalid["sourceApproval"].S()],useTemp:true);
            That(rejected.Code!=0&&(rejected.Err.Contains("error CS",StringComparison.Ordinal)||rejected.Err.Contains("NODE_SYNTAX",StringComparison.Ordinal)&&rejected.Err.Contains("CS1525",StringComparison.Ordinal)),"Invalid authored source was executed");
            Same(store,savedState);
            var oldCommand=receipt["report"]!["run"]!.AsArray().Select(x=>x.S()).ToArray();
            var old=await tools.Command(oldCommand[0],oldCommand.Skip(1),timeout:30,useTemp:true);
            That(old.Code==0&&old.Out.Contains("compute=17",StringComparison.Ordinal),"Last good artifact no longer executable");
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(Id("Compute_Body"));
                await p.Confirm(Id("Compute_Body"),"node:result","return + ;");
                await p.Save(Id("Compute_Body"),"node:result","return enabled ? value + 20 : -1;","return enabled ? value + 20 : -1;");
            }
            var corrected=await Build(store,revision+2,digest,"portable");
            try{That(corrected["stdout"].S().Contains("compute=27",StringComparison.Ordinal),"Corrected source not executed");}
            finally{DeleteBuild(corrected,tools.BuildTemp);}
            pass("invalid authored text saves separately; explicit compilation rejects, previous artifact runs, correction builds");
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
    }
}
