using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Core;

internal sealed partial class LocalSupervisionHost : IAsyncDisposable
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Command([property:JsonRequired]string Id,[property:JsonRequired]string Action,
        [property:JsonRequired]int ExpectedSequence,string Actor="",string Team="",string Task="",long Epoch=0,
        string Other="",string Text="",string Extra="",string Target="",string Field="",WorkerTargetRequest[]? Targets=null,string[]? EntryPoints=null,long? EntryRevision=null,bool Watch=false);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record GlobalCommand([property:JsonRequired]string Action,[property:JsonRequired]int ExpectedSequence,
        string Helper="",string Text="",string Extra="",string Other="",bool Common=false,string? Profile=null,long? Version=null);
    internal sealed record WorkerTargetRequest(string Id,string Field);
    readonly object gate=new();
    readonly bool global,chatFixture;
    readonly Process child;
    readonly string work;
    readonly Task lifetime;
    string state="building",message="Preparing fixed native local supervision";
    JsonElement? runtime;
    int sequence;
    int? pending;
    bool closing;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal LocalSupervisionHost(string storage,string? project,bool chatFixture=false)
    {
        global=project is null;this.chatFixture=chatFixture;
        work=Path.Combine(Path.GetTempPath(),"confectory-local-supervision-"+Guid.NewGuid().ToString("N"));
        string dotnet=Processes.DotNet();
        var info=new ProcessStartInfo(dotnet){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        string[] args=global?[typeof(LocalSupervisionHost).Assembly.Location,"--local-global-helper-sidecar",work,storage]:
            [typeof(LocalSupervisionHost).Assembly.Location,"--local-supervision-sidecar",work,storage,project!];
        foreach(string arg in args)info.ArgumentList.Add(arg);
        if(global)
        {
            // Actual owned native build needs only the selected .NET tool
            // and OS paths. Do not inherit potential provider credentials.
            string temp=Path.GetTempPath();string? systemRoot=OperatingSystem.IsWindows()?Environment.GetEnvironmentVariable("SystemRoot"):null;
            info.Environment.Clear();
            info.Environment["CONFECTORY_DOTNET"]=dotnet;info.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(dotnet)!;
            info.Environment["PATH"]=Path.GetDirectoryName(dotnet)!;info.Environment["TEMP"]=temp;info.Environment["TMP"]=temp;info.Environment["TMPDIR"]=temp;
            string empty=Path.Combine(work,"private-cli-home");info.Environment["HOME"]=empty;info.Environment["USERPROFILE"]=empty;info.Environment["DOTNET_CLI_HOME"]=empty;
            if(systemRoot is not null)info.Environment["SystemRoot"]=systemRoot;
            info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";info.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"]="1";
        }
        info.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"]="0";info.Environment["MSBUILDDISABLENODEREUSE"]="1";
        child=Process.Start(info)??throw new IOException("Unable to start fixed local supervision");
        lifetime=Task.Run(Observe);
    }
    internal bool Terminal{get{lock(gate)return state is "closed" or "failed"&&lifetime.IsCompleted;}}
    // The child only sees an explicit field projection. Recheck a positive
    // native tag against this project's current journal on every status read,
    // including edits made by peers while the child is idle.
    JsonElement? VisibleRuntime(TargetCollaborationProbe? project)
    {
        if(runtime is not { } current||!current.TryGetProperty("augmentation",out var view)||view.ValueKind!=JsonValueKind.Object||
            view.GetProperty("activeImplementedTags").GetArrayLength()==0)return runtime;
        var active=view.GetProperty("activeTask").GetString();
        if(project is not null&&active is not null&&state=="ready")
        {
            foreach(var task in current.GetProperty("tasks").EnumerateArray())
                if(task.GetProperty("task").GetString()==active&&WorkerScalar.Read(task) is {Augment:true,Status:"completed"} proposal)
                {
                    try
                    {
                        if(project.VerifiedWorkerRevision(proposal)==view.GetProperty("activeRevision").GetInt64())return runtime;
                    }
                    catch(InvalidOperationException){ /* Historical only. */ }
                    break;
                }
        }
        var copy=JsonNode.Parse(current.GetRawText())!;
        var stale=copy["augmentation"]!;
        stale["activeImplementedTags"]=new JsonArray();stale["activeTask"]=null;stale["activeRevision"]=null;
        return JsonSerializer.SerializeToElement(copy);
    }
    internal object Info(TargetCollaborationProbe? project=null,(string Id,long Version)? profile=null,bool chatReady=false,object? chatTurn=null)
    {
        lock(gate)
        {
            // Observe sets the outcome before its finally block removes the
            // private process workspace. Do not publish a terminal/available
            // connection state while the same host still holds the lease.
            bool settling=(state is "closed" or "failed")&&!lifetime.IsCompleted;
            return new{state=settling?"finishing":state,message=settling?"Native supervision cleanup pending":message,
                sequence,pending,runtime=VisibleRuntime(project),
                taskSignals=state=="ready"&&runtime is {} snapshot?project?.TaskSignals(snapshot):null,profile=profile?.Id,version=profile?.Version,chatTurn,chatReady,provider=chatFixture?"codex-stdio-fixture":"deterministic-local-mock"};
        }
    }
    static bool Identity(string? text)=>text is {Length:<=64}&&text.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
    internal WorkerScalarProposal? Proposal(string task)
    {
        lock(gate)
        {
            if(state!="ready"||pending is not null||runtime is not { } current)return null;
            foreach(var item in current.GetProperty("tasks").EnumerateArray())
                if(item.GetProperty("task").GetString()==task)
                {
                    var p=WorkerScalar.Read(item);
                    return p!=null&&Watching(item)?p with{Dependencies=item.GetProperty("specification")
                        .GetProperty("publicDependencies").Deserialize<WorkerDependencies>(Web)}:p;
                }
            return null;
        }
    }
    internal JsonElement NodeAssignment(Command request)
    {
        lock(gate)
        {
            if(state=="ready"&&pending is null&&sequence==request.ExpectedSequence&&runtime is { } current&&request.Actor=="chief")
            foreach(var task in current.GetProperty("tasks").EnumerateArray())
            {
                if(task.GetProperty("task").GetString()!=request.Task||task.GetProperty("status").GetString()!="ready"||
                    task.GetProperty("ownerHelper").GetString()!=request.Actor)continue;
                var spec=task.GetProperty("specification");
                if(spec.TryGetProperty("blueprintNode",out var plan)&&plan.GetProperty("assignmentHash").GetString()==request.Other&&
                    spec.GetProperty("location").GetProperty("id").GetString()==request.Target&&
                    spec.GetProperty("location").GetProperty("field").GetString()==request.Field)return plan.Clone();
            }
            throw new InvalidOperationException("Exact assigned node and explicit local Worker permission required");
        }
    }
    internal WorkerScalarTarget? AugmentBasis()
    {
        lock(gate)return runtime is { } current&&current.TryGetProperty("augmentBasis",out var basis)&&basis.ValueKind==JsonValueKind.Object?
            basis.Deserialize<WorkerScalarTarget>(Web):null;
    }
    internal string ChatInstance{get;}=Guid.NewGuid().ToString("N");
    internal bool HasChat(string actor)
    {
        lock(gate)return !global&&!closing&&state=="ready"&&Identity(actor)&&runtime is {} current&&
            current.GetProperty("helpers").EnumerateArray().Any(h=>h.GetProperty("helper").GetString()==actor);
    }
    // Only the owner-facing acceptance of a live, paired channel can send
    // chief-transfer. It is intentionally absent from Send's public commands.
    internal (long Epoch,int Sequence)? ClaimBasis(string actor)
    {
        lock(gate)
        {
            if(actor is "chief" or "local-owner"||!HasChat(actor)||pending!=null||shared!=null||sequence>=4096||
               runtime is not {} current||!current.GetProperty("leases").TryGetProperty("chief",out var lease)||
               lease.GetProperty("connected").GetBoolean()||lease.GetProperty("reason").GetString() is not ("failed" or "ended"))return null;
            return (lease.GetProperty("epoch").GetInt64(),sequence);
        }
    }
    internal bool Transfer(string actor,long epoch,int expected)
    {
        lock(gate)
        {
            if(ClaimBasis(actor)!=(epoch,expected))return false;
            pending=sequence+1;
            try{
                child.StandardInput.WriteLine(JsonSerializer.Serialize(new{sequence=pending,action="chief-transfer",
                    team="chief",actor="local-owner",other=actor,epoch},Web));
                child.StandardInput.Flush();return true;
            }catch(Exception e) when(e is IOException or InvalidOperationException){
                state="failed";message="Uncertain controller change; reopen ledger";TryKill();return false;
            }
        }
    }
    internal void WithdrawChief(TargetCollaborationProbe project,Command request)
    {
        // Called only under the supervisor gate after sequence validation.
        if(runtime is not {} current||!current.GetProperty("leases").TryGetProperty("chief",out var lease)||
           lease.GetProperty("controller").GetString()!=request.Actor||lease.GetProperty("epoch").GetInt64()!=request.Epoch)return;
        foreach(var t in current.GetProperty("tasks").EnumerateArray())
            if(t.GetProperty("ownerHelper").GetString()=="chief")project.WithdrawWorkerReviews(t.GetProperty("task").GetString()!);
    }
    internal object? ChiefWork(string actor,TargetCollaborationProbe project)
    {
        lock(gate)
        {
            if(!HasChat(actor)||pending!=null||runtime is not {} current||
                !current.GetProperty("leases").TryGetProperty("chief",out var lease))return null;
            bool controller=lease.GetProperty("connected").GetBoolean()&&lease.GetProperty("controller").GetString()==actor;
            if(!controller&&actor!="chief")return null;
            var work=current.GetProperty("tasks").EnumerateArray().Where(t=>t.GetProperty("ownerHelper").GetString()=="chief")
                .Select(t=>{
                    var spec=t.GetProperty("specification");
                    string status=t.GetProperty("status").GetString()!;
                    // Only the owner's project assignment is shared. No private
                    // conversation, execution request, provider result or delta.
                    return new{task=t.GetProperty("task"),worker=t.GetProperty("worker"),status,
                        goal=spec.GetProperty("goal"),stage=spec.GetProperty("stage"),completion=spec.GetProperty("completion"),
                        startedBy=t.TryGetProperty("startedBy",out var starter)?starter.GetString():null,
                        verifiedBy=t.TryGetProperty("verifiedBy",out var verifier)?verifier.GetString():null,
                        adoption=project.ChiefAdoption(t.GetProperty("task").GetString()!,t.GetProperty("worker").GetString()!),
                        verified=status=="completed",needsReview=status=="awaiting-verification",
                        pending=status is "ready" or "running" or "awaiting-verification"};
                }).ToArray();
            return new{epoch=lease.GetProperty("epoch"),controller,work};
        }
    }
    internal bool Remaining(string actor,string id)
    {
        lock(gate)
        {
            if(runtime is not {} current||pending!=null||!HasChat(actor)||
               !current.GetProperty("leases").TryGetProperty("chief",out var lease)||
               !lease.GetProperty("connected").GetBoolean()||lease.GetProperty("controller").GetString()!=actor)return false;
            return current.GetProperty("tasks").EnumerateArray().Any(t=>t.GetProperty("task").GetString()==id&&
                t.GetProperty("ownerHelper").GetString()=="chief"&&
                t.GetProperty("status").GetString() is "ready" or "running" or "awaiting-verification");
        }
    }
    internal bool CanTalk(Command command)
    {
        lock(gate)return chatFixture&&!global&&state=="ready"&&pending is null&&sequence==command.ExpectedSequence&&sequence<4096&&
            command==new Command(command.Id,"talk",sequence,Actor:command.Actor,Text:command.Text)&&
            Identity(command.Actor)&&!string.IsNullOrWhiteSpace(command.Text)&&command.Text.Length<=512&&
            runtime is { } current&&current.GetProperty("helpers").EnumerateArray().Any(h=>h.GetProperty("helper").GetString()==command.Actor);
    }
    internal IResult Send(Command request,WorkerScalarTarget? basis=null,long? verifiedRevision=null,Action? withdraw=null,WorkerScalarTarget[]? group=null,object? recommendations=null,object? nodeEvidence=null,string? fixtureReply=null,TargetCollaborationProbe? project=null)
    {
        if(request.Action=="talk"&&chatFixture!=(fixtureReply is not null))return Results.Conflict(new{error="Helper provider changed"});
        if(request.ExpectedSequence<0||request.Epoch<0||!Identity(request.Actor)||!Identity(request.Team)||!Identity(request.Task)||!Identity(request.Other)||
            request.Text is not {Length:<=1024}||request.Extra is not {Length:<=128}||request.Target is not {Length:<=512}||request.Field is not {Length:<=128}||
            (request.Action is "assign-proposal" or "assign-source" or "assign-compound" or "augment-open" or "augment-reroll" or "augment-custom" or "augment-select" or "augment-decision" or "augment-exact" or "node-inspect" or "node-assign" or "node-work")!=(basis is not null)||(request.Action=="verify-proposal")!=(verifiedRevision is not null)||(request.Action=="assign-group")!=(group is not null)||
            request.Action is not ("recruit" or "assign" or "assign-proposal" or "assign-source" or "assign-compound" or "assign-group" or "verify-proposal" or "start" or "release" or "verify" or "reject" or "cancel" or "detach" or "recover" or "handoff" or "augment" or "augment-open" or "augment-reroll" or "augment-custom" or "augment-select" or "augment-skip" or "augment-archive" or "augment-cancel" or "augment-decision" or "augment-history" or "augment-exact" or "node-inspect" or "node-assign" or "node-work" or "node-cancel" or "talk" or "context" or "remember-project" or "refresh" or "close"))
            return Results.BadRequest(new{error="Bounded native supervision command required"});
        lock(gate)
        {
            if(state!="ready"||shared!=null||pending is not null||sequence!=request.ExpectedSequence||sequence>=4096)return Results.Conflict(new{error="Current supervision sequence required"});
            List<WorkerNotice>? notices=null;
            if(request.Action=="start"&&runtime is {} now&&now.GetProperty("tasks").EnumerateArray()
                .Any(t=>t.GetProperty("task").GetString()==request.Task&&Watching(t)))
            {
                if(project==null||!project.TaskSignals(now).TryGetValue(request.Task,out notices)||
                    notices.Any(n=>n.Kind is "contract-changed" or "target-changed"))
                    return Results.Conflict(new{error="확정 계약 또는 대상 변경 · 현재 기준으로 다시 배정하세요."});
            }
            withdraw?.Invoke();
            int next=sequence+1;pending=next;closing=request.Action=="close";
            try
            {
                child.StandardInput.WriteLine(JsonSerializer.Serialize(new{sequence=next,request.Action,request.Actor,request.Team,request.Task,request.Epoch,request.Other,request.Text,request.Extra,fixtureReply,basis,group,verifiedRevision,nodeEvidence,recommendations,request.Watch,notices,variation=request.Action=="augment-reroll"?WorkerScalar.Candidate(basis!):(JsonElement?)null},Web));
                child.StandardInput.Flush();return Results.Json(new{sequence=next});
            }
            catch(Exception error) when(error is IOException or InvalidOperationException or ObjectDisposedException)
            {state="failed";message="Uncertain command delivery; restart required";TryKill();return Results.Conflict(new{error=message});}
        }
    }
    internal IResult SendGlobal(GlobalCommand request)
    {
        if(!global||request.ExpectedSequence<0||!Identity(request.Helper)||!Identity(request.Other)||
            request.Text is not {Length:<=512}||request.Extra is not {Length:<=128}||
            (request.Action=="send"&&(request.Common||request.Extra!=""||request.Other!=""||string.IsNullOrWhiteSpace(request.Text)))||
            request.Action is not ("send" or "recruit" or "remember-common" or "context" or "prepare" or "approve" or "cancel" or "refresh" or "close"))
            return Results.BadRequest(new{error="Bounded global Helper command required"});
        lock(gate)
        {
            if(state!="ready"||pending is not null||sequence!=request.ExpectedSequence||sequence>=4096)
                return Results.Conflict(new{error="Current global Helper sequence required"});
            int next=sequence+1;pending=next;closing=request.Action=="close";
            try
            {
                child.StandardInput.WriteLine(JsonSerializer.Serialize(new{sequence=next,request.Action,request.Helper,request.Text,request.Extra,request.Other,request.Common},Web));
                child.StandardInput.Flush();return Results.Json(new{sequence=next});
            }
            catch(Exception error) when(error is IOException or InvalidOperationException or ObjectDisposedException)
            {state="failed";message="Uncertain global command delivery; reopen required";TryKill();return Results.Conflict(new{error=message});}
        }
    }
    async Task Observe()
    {
        var stderr=child.StandardError.ReadToEndAsync();
        try
        {
            while(await child.StandardOutput.ReadLineAsync() is { } line)
            {
                if(line.StartsWith("SHARED_REPLY ",StringComparison.Ordinal))ReceiveShared(line);
                else if(line.StartsWith("SUPERVISION_STATE ",StringComparison.Ordinal))
                {
                    if(line.Length>512*1024)throw new InvalidDataException("Native supervision state exceeds budget");
                    using var document=JsonDocument.Parse(line["SUPERVISION_STATE ".Length..]);
                    var root=document.RootElement;
                    int observed=root.GetProperty("sequence").GetInt32();
                    bool accepted=root.GetProperty("accepted").GetBoolean();
                    if(root.GetProperty("reason").GetString() is not {Length:<=64}||
                        root.GetProperty("helpers").GetArrayLength()>256||root.GetProperty("tasks").GetArrayLength()>32||
                        root.GetProperty("orders").GetArrayLength()>30||global&&(root.GetProperty("projectId").GetString()!=""||root.GetProperty("tasks").GetArrayLength()!=0))throw new InvalidDataException("Invalid native state");
                    lock(gate)
                    {
                        if(observed==0?runtime is not null||pending is not null||!accepted:pending!=observed)throw new InvalidDataException("Native supervision sequence differs");
                        PublishListings(root);sequence=observed;pending=null;runtime=root.Clone();state="ready";message="Native local mock supervision";
                    }
                }
                else if(line.StartsWith("SUPERVISION_CLOSED ",StringComparison.Ordinal))
                {
                    lock(gate)
                    {
                        if(!closing||!int.TryParse(line["SUPERVISION_CLOSED ".Length..],out int observed)||pending!=observed)
                            throw new InvalidDataException("Unexpected native close");
                        sequence=observed;pending=null;state="finishing";message="Native session closed; preserving task records";
                    }
                }
            }
            await child.WaitForExitAsync();await stderr;
            lock(gate)
            {
                if(child.ExitCode!=0||state!="finishing")throw new InvalidDataException("Native supervision ended without closure receipt");
                state="closed";message="Native supervision closed";
            }
        }
        catch(Exception error)
        {
            // Host-only diagnostic. Browser receives no path, provider
            // text or raw stack trace for startup/transport failures.
            Console.WriteLine("HOME_SUPERVISION_FAILURE "+error.GetType().Name);
            TryKill();
            try{await child.WaitForExitAsync();await stderr;}catch{}
            lock(gate){state="failed";message="Native supervision stopped; reopen to inspect durable state";pending=null;}
        }
        finally
        {
            lock(gate){Listed=[];FinishShared(null);}
            try{if(Directory.Exists(work))Directory.Delete(work,true);}catch(Exception error) when(error is IOException or UnauthorizedAccessException){Console.WriteLine("HOME_SUPERVISION_CLEANUP_PENDING");}
        }
    }
    // The sidecar starts a runtime which inherits the same standard streams.
    // Killing only its immediate parent can leave the runtime waiting on our
    // input while Observe waits on its output. Always release the writer.
    void EndInput()
    {
        try{child.StandardInput.Close();}
        catch(Exception e) when(e is IOException or InvalidOperationException){}
    }
    void TryKill()
    {
        EndInput();
        try{if(!child.HasExited)child.Kill(entireProcessTree:true);}
        catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    public async ValueTask DisposeAsync()
    {
        bool retiring;
        lock(gate)
        {
            if(state=="ready"&&pending is null&&!closing&&shared is null)
            {
                // Use the same sequenced close as the operator. Never submit
                // pending tasks, chat messages or project edits on disposal.
                closing=true;pending=sequence+1;
                try
                {
                    child.StandardInput.WriteLine(JsonSerializer.Serialize(new{sequence=pending,action="close"}));
                    child.StandardInput.Flush();
                }
                catch(Exception e) when(e is IOException or InvalidOperationException){closing=false;}
            }
            retiring=closing;
            EndInput();
        }
        if(retiring)
        {
            try{await lifetime.WaitAsync(TimeSpan.FromSeconds(2));}
            catch(TimeoutException){TryKill();}
        }
        else TryKill();
        await lifetime;
        child.Dispose();
    }
}
