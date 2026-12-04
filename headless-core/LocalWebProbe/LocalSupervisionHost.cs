using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;

internal sealed class LocalSupervisionHost : IAsyncDisposable
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Command([property:JsonRequired]string Id,[property:JsonRequired]string Action,
        [property:JsonRequired]int ExpectedSequence,string Actor="",string Team="",string Task="",long Epoch=0,
        string Other="",string Text="",string Extra="",string Target="",string Field="",WorkerTargetRequest[]? Targets=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record GlobalCommand([property:JsonRequired]string Action,[property:JsonRequired]int ExpectedSequence,
        string Helper="",string Text="",string Extra="",string Other="",bool Common=false);
    internal sealed record WorkerTargetRequest(string Id,string Field);
    readonly object gate=new();
    readonly bool global;
    readonly Process child;
    readonly string work;
    readonly Task lifetime;
    string state="building",message="Preparing fixed native local supervision";
    JsonElement? runtime;
    int sequence;
    int? pending;
    bool closing;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal LocalSupervisionHost(string storage,string? project)
    {
        global=project is null;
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
    internal object Info()
    {
        lock(gate)
        {
            // Observe sets the outcome before its finally block removes the
            // private process workspace. Do not publish a terminal/available
            // connection state while the same host still holds the lease.
            bool settling=(state is "closed" or "failed")&&!lifetime.IsCompleted;
            return new{state=settling?"finishing":state,message=settling?"Native supervision cleanup pending":message,
                sequence,pending,runtime,provider="deterministic-local-mock"};
        }
    }
    static bool Identity(string? text)=>text is {Length:<=64}&&text.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
    internal WorkerScalarProposal? Proposal(string task)
    {
        lock(gate)
        {
            if(state!="ready"||pending is not null||runtime is not { } current)return null;
            foreach(var item in current.GetProperty("tasks").EnumerateArray())
                if(item.GetProperty("task").GetString()==task)return WorkerScalar.Read(item);
            return null;
        }
    }
    internal WorkerScalarTarget? AugmentBasis()
    {
        lock(gate)return runtime is { } current&&current.TryGetProperty("augmentBasis",out var basis)&&basis.ValueKind==JsonValueKind.Object?
            basis.Deserialize<WorkerScalarTarget>(Web):null;
    }
    internal IResult Send(Command request,WorkerScalarTarget? basis=null,long? verifiedRevision=null,Action? withdraw=null,WorkerScalarTarget[]? group=null)
    {
        if(request.ExpectedSequence<0||request.Epoch<0||!Identity(request.Actor)||!Identity(request.Team)||!Identity(request.Task)||!Identity(request.Other)||
            request.Text is not {Length:<=1024}||request.Extra is not {Length:<=128}||request.Target is not {Length:<=512}||request.Field is not {Length:<=128}||
            (request.Action is "assign-proposal" or "assign-source" or "assign-compound" or "augment-open" or "augment-reroll" or "augment-select")!=(basis is not null)||(request.Action=="verify-proposal")!=(verifiedRevision is not null)||(request.Action=="assign-group")!=(group is not null)||
            request.Action is not ("recruit" or "assign" or "assign-proposal" or "assign-source" or "assign-compound" or "assign-group" or "verify-proposal" or "start" or "release" or "verify" or "reject" or "cancel" or "detach" or "recover" or "handoff" or "augment" or "augment-open" or "augment-reroll" or "augment-select" or "augment-skip" or "talk" or "context" or "remember-project" or "refresh" or "close"))
            return Results.BadRequest(new{error="Bounded native supervision command required"});
        lock(gate)
        {
            if(state!="ready"||pending is not null||sequence!=request.ExpectedSequence||sequence>=4096)return Results.Conflict(new{error="Current supervision sequence required"});
            withdraw?.Invoke();
            int next=sequence+1;pending=next;closing=request.Action=="close";
            try
            {
                child.StandardInput.WriteLine(JsonSerializer.Serialize(new{sequence=next,request.Action,request.Actor,request.Team,request.Task,request.Epoch,request.Other,request.Text,request.Extra,basis,group,verifiedRevision},Web));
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
            request.Action is not ("recruit" or "remember-common" or "context" or "prepare" or "approve" or "cancel" or "refresh" or "close"))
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
                if(line.StartsWith("SUPERVISION_STATE ",StringComparison.Ordinal))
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
                        sequence=observed;pending=null;runtime=root.Clone();state="ready";message="Native local mock supervision";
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
            try{if(Directory.Exists(work))Directory.Delete(work,true);}catch(Exception error) when(error is IOException or UnauthorizedAccessException){Console.WriteLine("HOME_SUPERVISION_CLEANUP_PENDING");}
        }
    }
    void TryKill(){try{if(!child.HasExited)child.Kill(entireProcessTree:true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
    public async ValueTask DisposeAsync(){TryKill();await lifetime;child.Dispose();}
}
