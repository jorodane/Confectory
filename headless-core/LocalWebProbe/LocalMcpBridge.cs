using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Confectory.Headless.Legacy;

// The repository's existing Confectory.Mcp stdio adapter speaks this
// same-user local discovery/IPC envelope. No TCP listener, provider call,
// file operation, confirmation, build or runtime execution is a tool.
internal sealed partial class LocalMcpBridge : IAsyncDisposable
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    const int MaxFrame=1024*1024;
    readonly object gate=new();
    readonly CancellationTokenSource stop=new();
    readonly string instance=Guid.NewGuid().ToString("N"),descriptor,address,transport;
    readonly byte[] descriptorBytes;
    readonly Socket? listener;
    readonly Task serve,clock;
    readonly string instances;
    Scope? scope;
    long scopeVersion;
    bool disposed;
    sealed class Scope(string project,string label,TargetCollaborationProbe state,bool readOnly,bool shareStatus,bool allowActions)
    {
        public TargetCollaborationProbe.ContextChoice? Context {get;init;}
        public TargetCollaborationProbe.ContextChoice[] Additional {get;init;}=[];
        public DocumentVisit? Visit;
        public bool AllowActions=>ShareStatus&&allowActions;
        public volatile bool Closed;
        public PlatformSuggestion? BuildSuggestion;
        public HelperChannel? Channel;
        public Dictionary<string,string> Authors{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,PackTicket> PackTickets{get;}=new();
        public Dictionary<string,MediaClient> Media{get;}=new();
        public Dictionary<string,OfferedWiring> WiringOffers{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,string> PairCodes{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,ApprovedReceipt> Builds{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,WorkshopOffer> WorkshopOffers{get;}=new();
        public Dictionary<string,WorkshopItem> Workshop{get;}=new();
        public Dictionary<string,ChatBinding> Chats{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,EditorChange> EditorChanges{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,HelperEditor> Editors{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,EditorRun> EditorRuns{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,Registration> Actions{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,Invocation> Invocations{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,(string Fingerprint,object Reply)> ActionCalls{get;}=new(StringComparer.Ordinal);
        public bool ShareStatus=>shareStatus&&!readOnly;
        public Dictionary<string,ApprovedReceipt> Receipts{get;}=new(StringComparer.Ordinal);
        public string Id{get;set;}=Guid.NewGuid().ToString("N");
        public string Project=>project;public string Label=>label;public TargetCollaborationProbe State=>state;public bool ReadOnly=>readOnly;
        public DateTimeOffset Expires{get;init;}=DateTimeOffset.UtcNow.AddMinutes(15);
        public Dictionary<string,WorkerScalarProposal> Proposals{get;}=new(StringComparer.Ordinal);
        public HashSet<string> Rejected{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,(string Fingerprint,string Task)> Calls{get;}=new(StringComparer.Ordinal);
    }
    readonly SavedClient[] savedClients;
    readonly Func<string,bool> independentPath;
    public LocalMcpBridge(string root,SavedClient[] clients,Func<string,bool> independent)
    {
        savedClients=clients;independentPath=independent;
        instances=Path.GetFullPath(root);PrivateDirectory(instances);
        transport=OperatingSystem.IsWindows()?"named-pipe":"unix";address="confectory-mcp-"+instance;
        NamedPipeServerStream? first=null;
        if(OperatingSystem.IsLinux())
        {
            string owner=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))).ToLowerInvariant()[..16];
            string parent=Path.Combine(Path.GetTempPath(),"confectory-mcp-"+owner);
            // The adapter checks this exact owned path. Do not follow links
            // or reuse an unexpected shared directory.
            PrivateDirectory(parent);address=Path.Combine(parent,instance+".sock");
            listener=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
            try{listener.Bind(new UnixDomainSocketEndPoint(address));File.SetUnixFileMode(address,UnixFileMode.UserRead|UnixFileMode.UserWrite);listener.Listen(4);}
            catch{listener.Dispose();throw;}
        }
        else if(OperatingSystem.IsWindows())first=NewPipe();
        else throw new PlatformNotSupportedException("Local MCP requires Linux or Windows");
        descriptor=Path.Combine(instances,instance+".json");
        descriptorBytes=JsonSerializer.SerializeToUtf8Bytes(new{schema=1,instance,pid=Environment.ProcessId,transport,address},Web);
        try
        {
            var options=new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.Read};
            if(OperatingSystem.IsLinux())options.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite;
            using var file=new FileStream(descriptor,options);file.Write(descriptorBytes);file.Flush(true);
        }
        catch{listener?.Dispose();first?.Dispose();if(OperatingSystem.IsLinux()&&File.Exists(address))File.Delete(address);throw;}
        serve=Serve(first);clock=Clock();
    }
    static void PrivateDirectory(string path,bool create=true)
    {
        if(OperatingSystem.IsLinux())
        {
            LinuxSourceFiles.RequireDirectories(Path.GetDirectoryName(path)!);
            if(!Directory.Exists(path)){if(!create)throw new IOException("Private MCP directory disappeared");LinuxSourceFiles.CreatePrivateDirectory(path);}
            _=LinuxSourceFiles.ObserveOwnedDirectory(path);
            if(File.GetUnixFileMode(path)!=(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute))throw new IOException("Private MCP directory required");
        }
        else if(OperatingSystem.IsWindows())
        {
            using var identity=WindowsIdentity.GetCurrent();var sid=identity.User??throw new IOException("Current owner required");
            var pins=new List<Microsoft.Win32.SafeHandles.SafeFileHandle>();
            try{WindowsFixtureFiles.PinNtfsParent(path,pins,pinDirectory:true);
            if(!Directory.Exists(path)){if(!create)throw new IOException("Private MCP directory disappeared");WindowsFixtureFiles.CreatePrivateDirectory(path,sid);}
            using var pin=WindowsFixtureFiles.Open(path,true,pinDirectory:true);
            var acl=new DirectoryInfo(WindowsLocalPath.Native(path)).GetAccessControl();var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
            if(!Equals(acl.GetOwner(typeof(SecurityIdentifier)),sid)||!acl.AreAccessRulesProtected||rules.Count!=1||
                rules[0] is not FileSystemAccessRule{AccessControlType:AccessControlType.Allow} rule||!Equals(rule.IdentityReference,sid))
                throw new IOException("Private MCP discovery ACL required");
            }finally{foreach(var pin in pins)pin.Dispose();}
        }
        else throw new PlatformNotSupportedException();
    }
    NamedPipeServerStream NewPipe()=>new(address,PipeDirection.InOut,4,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
    async Task Serve(NamedPipeServerStream? first)
    {
        // One paired long wait must not monopolize discovery or cancellation.
        var exchanges=new List<Task>();
        async Task Handle(Stream stream)
        {
            using(stream)
            try{await Exchange(stream);}
            catch(Exception error) when(error is IOException or SocketException or OperationCanceledException or ObjectDisposedException){}
        }
        try
        {
            while(!stop.IsCancellationRequested)
            {
                if(exchanges.Count>=4)await Task.WhenAny(exchanges);
                foreach(var done in exchanges.Where(t=>t.IsCompleted).ToArray()){await done;exchanges.Remove(done);}
                Stream stream=listener is not null?new NetworkStream(await listener.AcceptAsync(stop.Token),true):first??NewPipe();
                first=null;
                try{if(stream is NamedPipeServerStream pipe)await pipe.WaitForConnectionAsync(stop.Token);}
                catch{stream.Dispose();throw;}
                exchanges.Add(Handle(stream));
            }
        }
        catch(Exception error) when(stop.IsCancellationRequested&&(error is OperationCanceledException or ObjectDisposedException or SocketException or IOException)){}
        finally{first?.Dispose();await Task.WhenAll(exchanges);}
    }
    async Task Clock()
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(1));
        try{while(await timer.WaitForNextTickAsync(stop.Token)){lock(gate)Expire();}}
        catch(OperationCanceledException){}
    }
    // Only a single model string may cross the normal 1 MiB IPC limit.
    // Scan tokens before allocating a JSON DOM. Keep the adapter's 8 MiB
    // ceiling, including escaped base64, and the normal reply budget.
    static bool ModelFrame(ReadOnlySpan<byte> bytes,bool final)
    {
        var r=new Utf8JsonReader(bytes,final,default);
        while(r.Read()){
            if(r.TokenType!=JsonTokenType.PropertyName||r.CurrentDepth!=3||!r.ValueTextEquals("fbxBase64"))continue;
            if(!r.Read())return !final;
            return r.TokenType==JsonTokenType.String&&bytes.Length-r.ValueSpan.Length<MaxFrame;
        }
        return false;
    }
    static async Task<string> Frame(Stream stream,CancellationToken token)
    {
        using var output=new MemoryStream();byte[] buf=new byte[4096];
        int limit=MaxFrame;
        while(output.Length<limit)
        {
            int n=await stream.ReadAsync(buf.AsMemory(0,Math.Min(buf.Length,limit-(int)output.Length)),token);
            if(n==0)throw new IOException("Truncated MCP request");
            int end=Array.IndexOf(buf,(byte)'\n',0,n);
            if(end>=0){
                if(end!=n-1)throw new InvalidDataException("Single MCP request required");
                output.Write(buf,0,end);
                if(limit!=MaxFrame&&!ModelFrame(output.GetBuffer().AsSpan(0,(int)output.Length),true))throw new InvalidDataException();
                return new UTF8Encoding(false,true).GetString(output.GetBuffer(),0,(int)output.Length);
            }
            output.Write(buf,0,n);
            if(output.Length==MaxFrame&&ModelFrame(output.GetBuffer().AsSpan(0,MaxFrame),false))limit=8*MaxFrame;
        }
        throw new InvalidDataException("MCP request exceeds budget");
    }
    async Task Exchange(Stream stream)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);timeout.CancelAfter(TimeSpan.FromSeconds(4));
        JsonObject reply;
        try
        {
            string raw=await Frame(stream,timeout.Token);
            // Bound frame I/O independently. Waiting for the project lock or
            // planning targets must not consume the reply's write deadline.
            timeout.CancelAfter(Timeout.InfiniteTimeSpan);
            timeout.Token.ThrowIfCancellationRequested();
            var request=JsonNode.Parse(raw) as JsonObject??throw new InvalidDataException();
            Shape(request,"instance","operation","payload");
            if(Text(request,"instance",32)!=instance||request["payload"] is not JsonObject payload)throw new InvalidDataException();
            if(raw.Length>=MaxFrame&&(Text(request,"operation",32)!="tools/call"||Text(payload,"name",64)!="workspace_list"||
                payload["arguments"] is not JsonObject arguments||!arguments.ContainsKey("fbxBase64")))throw new InvalidDataException();
            object result;
            lock(gate){Expire();result=Dispatch(Text(request,"operation",32),payload);}
            if(result is ChannelWait or DocumentVisit)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(result is ChannelWait?95:10));
                using var watch=CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                async Task PeerClosed()
                {
                    try{await stream.ReadExactlyAsync(new byte[1],watch.Token);}
                    catch(OperationCanceledException) when(watch.IsCancellationRequested){return;}
                    catch(IOException){}
                    if(!watch.IsCancellationRequested)timeout.Cancel();
                }
                var closed=PeerClosed();
                try{result=result is ChannelWait wait?await AwaitChannel(wait,timeout.Token):await WaitForVisit((DocumentVisit)result,timeout.Token);}
                finally{watch.Cancel();await closed;}
            }
            reply=new(){["ok"]=true,["result"]=JsonSerializer.SerializeToNode(result,Web)};
        }
        catch(McpRefusal error){reply=new(){["ok"]=false,["code"]=error.Code};}
        catch(Exception error) when(error is JsonException or InvalidDataException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or FormatException or OverflowException)
        {reply=new(){["ok"]=false,["code"]="operation_refused"};}
        byte[] bytes=Encoding.UTF8.GetBytes(reply.ToJsonString()+"\n");
        if(bytes.Length>MaxFrame)bytes=Encoding.UTF8.GetBytes("{\"ok\":false,\"code\":\"operation_refused\"}\n");
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        await stream.WriteAsync(bytes,timeout.Token);await stream.FlushAsync(timeout.Token);
    }
    internal sealed class McpRefusal(string code):Exception{public string Code=>code;}
    static void Shape(JsonObject value,params string[] keys)
    {if(value.Any(pair=>!keys.Contains(pair.Key,StringComparer.Ordinal)))throw new InvalidDataException("Unsupported argument");}
    static string Text(JsonObject v,string key,int max=512)
    {
        string text=v[key]?.GetValue<string>()??throw new InvalidDataException("Required text");
        if(text.Length is <1||text.Length>max||text.Any(char.IsControl))throw new InvalidDataException("Bounded text required");return text;
    }
    static string? Optional(JsonObject v,string key,int max=512)=>v[key] is null?null:Text(v,key,max);
    void Expire(){if(scope is { } current&&(DateTimeOffset.UtcNow>=current.Expires||current.Channel?.Permitted()==false))RevokeLocked();}
    bool stopping;
    public void BeginShutdown()
    {
        lock(gate){stopping=true;RevokeLocked();}
    }
    internal bool ActiveHelper(string project)
    {
        lock(gate){Expire();return scope?.Project==project&&scope.Channel!=null;}
    }
    void RevokeLocked()
    {
        if(scope is null)return;
        scope.Visit?.Done.TrySetResult(false);
        scope.Channel?.LaunchStop?.Cancel();scope.Closed=true;scope.Channel?.Pulse();
        foreach(var action in scope.Actions.Values)action.Disconnect();
        foreach(var item in scope.Workshop.Values)item.Owner.Disconnect();
        foreach(var proposal in scope.Proposals.Values)scope.State.WithdrawWorkerReviews(proposal.Task);
        scope=null;scopeVersion++;
    }
    public object Grant(string project,string label,TargetCollaborationProbe state,bool readOnly,bool shareStatus,bool allowActions,int minutes=15,TargetCollaborationProbe.ContextChoice? context=null,TargetCollaborationProbe.ContextChoice[]? additional=null)
    {
        if(minutes is not (1 or 15))throw new InvalidOperationException("Choose 1 or 15 minutes");
        lock(gate)
        {
            if(disposed||stopping||!state.McpAvailable)throw new InvalidOperationException("Enrolled local owner scope required");
            Expire();if(scope?.Channel!=null)throw new InvalidOperationException("Close the Helper channel first");
            additional??=[];
            if(additional.Length!=0&&(context is null||additional.Append(context).Distinct().Count()!=additional.Length+1||
                additional.Any(c=>c is null||c.Revision!=context.Revision||state.LoanedContext(c,null)==null)))
                throw new InvalidOperationException("Choose distinct eligible contracts at the same revision");
            if(context!=null&&(readOnly||!shareStatus||!allowActions||state.LoanedContext(context,null)==null))
                throw new InvalidOperationException("Select an available public function at the current revision");
            RevokeLocked();scope=new(project,label,state,readOnly,shareStatus,allowActions){Context=context,Additional=additional,Expires=DateTimeOffset.UtcNow.AddMinutes(minutes)};scopeVersion++;return HostStatusLocked(project);
        }
    }
    public object Revoke(string project)
    {lock(gate){Expire();if(scope?.Project==project)RevokeLocked();return HostStatusLocked(project);}}
    public object HostStatus(string project)
    {lock(gate){Expire();return HostStatusLocked(project);}}
    object HostStatusLocked(string project)
    {
        var current=scope?.Project==project?scope:null;
        return new{instance,locations=OwnerLocations(current),buildSuggestion=PendingPlatform(current),mediaRequests=OwnerAccessStatus(current),packUse=OwnerPackStatus(current),helperChannel=current?.Channel!=null,workshop=OwnerWorkshop(current),objectViewCount=OwnerEditorCount(current),context=current?.Context,additional=current?.Additional,allowActions=current?.AllowActions??false,
            invocations=current?.Invocations.Values.Select(item=>item.View(owner:true)).ToArray(),shareStatus=current?.ShareStatus??false,active=current is not null,readOnly=current?.ReadOnly??true,expiresAt=current?.Expires.ToUnixTimeMilliseconds(),scopeVersion,
            proposals=current?.Proposals.Values.Select(p=>new{task=p.Task,count=p.Native?.Changes.Length??p.Deltas.Length,rejected=current.Rejected.Contains(p.Task),
                confirmedRevision=p.Delta.Projection is null&&p.Native?.Site is null&&p.Native?.Panel is null&&p.Native?.Binding is null&&p.Native?.Kind is not ("script-region" or "script-field" or "script-batch" or "script-pin" or "motion" or "language" or "composition-edit" or "composition-batch" or "widget-presence" or "widget-button" or "widget-screen" or "widget-state" or "widget-function" or "reference-function" or "widget-call")?null:current.State.McpConfirmed(p),approvedResult=current.Receipts.GetValueOrDefault(p.Task),
                subject=p.Native?.Subject??p.Deltas[0].Target.Id.Split("::").Last(),field=TargetCollaborationProbe.MethodReviewLabel(p.Native?.Kind)??p.Native?.Kind switch
                {"schema-add"=>"스키마 필드 추가","expression-edit"=>"공개 함수 본문 변경","script-region"=>"문서 지역 함수","script-field"=>"스키마 필드 읽기 추가","script-batch"=>"시각 함수 연결 묶음","script-pin"=>"시각 함수 연결 변경","view-group"=>"합성 View 생성","view-layout"=>"합성 View 배치","view-target"=>"공유 대상 변경","project-view"=>"객체 View 생성","motion"=>"동작 재생 설정","language"=>"언어 정의 선택 검토","composition-batch"=>"여러 본문 선택 검토","composition-edit"=>"합성 함수 호출·입력 변경","widget-presence"=>"버튼·상태 제거 또는 복원","widget-button"=>"기존 함수로 버튼 추가","widget-screen"=>"게임 화면 추가","widget-state"=>"독립 게임 상태 추가","widget-call"=>"기존 버튼 함수 연결","reference-function"=>"객체 참조 함수 선언","widget-function"=>"공개 함수 선언","widget-binding"=>"새 버튼과 상태 연결","game-panel"=>"새 게임 화면 및 버튼 연결","game-function"=>"새 공개 함수 및 호출","declaration"=>"새 선언","declaration-group"=>"새 분류 + 개념","object"=>"새 객체","relation"=>"관계 추가","remove-group"=>"의존 그룹 제거",_=>p.Deltas[0].Target.Field}}).ToArray()};
    }
    Scope OwnerScope(string project,string task)
    {
        Expire();if(scope is not {ReadOnly:false} current||current.Project!=project||!current.Proposals.ContainsKey(task)||current.Rejected.Contains(task))
            throw new InvalidOperationException("Current MCP proposal scope required");
        return current;
    }
    public object Review(string project,string task,bool approve,int[]? selection)
    {lock(gate){var current=OwnerScope(project,task);
        return current.State.ReviewWorker(current.Proposals[task],approve,selection);}}
    public object Reject(string project,string task)
    {lock(gate){var current=OwnerScope(project,task);var proposal=current.Proposals[task];current.State.WithdrawWorkerReviews(task,proposal.Worker);current.Rejected.Add(task);current.Channel?.UpdateTask(task);return HostStatusLocked(project);}}
    object Status()=>new{state="ready",instance,title="Confectory local editor",scopeVersion,
        scope=scope is { } current?new{id=current.Id,projectId=current.Project,title=current.Label,readOnly=current.ReadOnly,expiresAt=current.Expires.ToUnixTimeMilliseconds()}:null};
    // Only the exact revision accepted from a proposal in the live grant.
    // Do not expose console text, job IDs, source, artifacts or approvals.
    public void ObserveApproved(string project,long revision,string target,bool execute,string status,bool player=false)
    {
        lock(gate)
        {
            if(disposed||scope is not {ShareStatus:true} current||current.Project!=project||player&&current.Channel is null||
                current.Expires<=DateTimeOffset.UtcNow||status is not ("completed" or "failed"))return;
            if(current.AllowActions)current.Builds[target]=new(revision,target,execute?"run":"build",status);
            foreach(var p in current.Proposals.Values)
                if(!current.Rejected.Contains(p.Task)&&current.State.McpConfirmed(p)==revision)
                {
                    current.Receipts[p.Task]=new(revision,target,execute?"run":"build",status);
                    if(!execute&&current.Channel is {} channel)channel.FinishedBuilds[p.Task]=current.Receipts[p.Task];
                    current.Channel?.UpdateTask(p.Task);
                }
        }
    }
    static JsonObject Descriptor(string name,string description,JsonObject additional,params string[] required)
    {
        var props=new JsonObject{["scopeId"]=new JsonObject{["type"]="string",["maxLength"]=32},["projectId"]=new JsonObject{["type"]="string",["maxLength"]=32}};
        foreach(var item in additional)props[item.Key]=item.Value?.DeepClone();
        return new(){["name"]=name,["description"]=description,["parameters"]=new JsonObject{["type"]="object",["properties"]=props,
            ["required"]=new JsonArray(new[]{"scopeId","projectId"}.Concat(required).Select(v=>(JsonNode?)JsonValue.Create(v)).ToArray()),["additionalProperties"]=false}};
    }
    static JsonObject String(int n)=>new(){["type"]="string",["maxLength"]=n};
    static JsonObject InspectTool(bool readOnly)
    {
        var fields=new JsonObject{["id"]=String(512),["bindingRevision"]=new JsonObject{["type"]="integer",["minimum"]=0}};
        string help="Inspect confirmed fields, versions and direct function signatures. mediaProperties shows managed uses, permission and your compatible grants. A copied value is not a live dependency. For a matched control pass bindingRevision for typed inputs and outputs.";
        fields["alternatives"]=new JsonObject{["type"]="boolean"};
        fields["additionalIds"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=3,
            ["uniqueItems"]=true,["items"]=String(512)};
        fields["after"]=String(512);
        help+=" For compatible approved Widget pack calls use id + bindingRevision + alternatives=true (page with after). Optional additionalIds selects 1-3 other exact button IDs. Only common replacements for the entire group are offered.";
        if(!readOnly){
            fields["replacement"]=String(512);
            fields["replacements"]=new JsonObject{["type"]="array",["minItems"]=2,["maxItems"]=4,
                ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                    ["required"]=new JsonArray("id","function"),["properties"]=new JsonObject{["id"]=String(512),["function"]=String(512)}}};
            help+=" For different functions inspect each button separately at one revision, then send id + additionalIds and replacements=[{id,function}] exactly once per selected button, without replacement or after.";
            help+=" With alternatives=true pass replacement=exact approved Function ID to preview all pin mappings by type, mode and order. Review each caller and send proposal.changes together in workspace_stage.";
            fields["preview"]=new JsonObject{["type"]="object",["required"]=new JsonArray("name"),["additionalProperties"]=false,
                ["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("literal")},new JsonObject{["required"]=new JsonArray("source")},new JsonObject{["required"]=new JsonArray("state")}),
                ["properties"]=new JsonObject{["name"]=String(128),["source"]=String(512),["state"]=String(512),["literal"]=new JsonObject{["type"]=new JsonArray("integer","boolean","string")}}};
            help+=" With bindingRevision, optional preview {name,literal} or {name,source:stateId} for inputs, {name,state:stateId} for named outputs or return (name=return), validates one literal edit or typed state connection and returns a proposal for workspace_stage without submitting. For a writable returnExpression use its exact proof and input names.";
        }
        fields["referenceSearch"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
            ["properties"]=new JsonObject{["within"]=String(512),["query"]=String(128),["after"]=String(512)}};
        help+=" For compatible object references pass id=required schema and referenceSearch={} with optional within (category, concept or object), query (name), after (last result ID). Discovery only. Recheck each field or provider contract.";
        fields["referenceImpact"]=new JsonObject{["type"]="boolean"};
        help+=" Use referenceImpact=true for direct local object uses and prior links or schema dependents and function ports.";
        if(!readOnly){
            fields["referenceList"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                ["required"]=new JsonArray("field","version","items"),["properties"]=new JsonObject{
                    ["field"]=String(128),["version"]=new JsonObject{["type"]="integer",["minimum"]=0},
                    ["items"]=new JsonObject{["type"]="array",["maxItems"]=128,["items"]=new JsonObject{
                        ["type"]="object",["additionalProperties"]=false,["required"]=new JsonArray("$ref"),
                        ["properties"]=new JsonObject{["$ref"]=String(512)}}}}};
            help+=" If collection.canEditMembers, preview referenceList={field,version,items:[{$ref:id}]} for this object. Find objects via workspace_list objectName. Send returned value at same version to workspace_stage.";
            fields["impactRevision"]=new JsonObject{["type"]="integer",["minimum"]=0};
            fields["checkAddition"]=AdditionShape();
            help+=" For a schema id add impactRevision and checkAddition={name,type,value} to dry-run a field addition, no mutation.";
        }
        fields["pinField"]=String(128);
        if(!readOnly)fields["pinValue"]=new JsonObject{["type"]="object"};
        help+=" With id, pinField and bindingRevision from workspace_list(wiring), inspect a confirmed script pin. To preview, also send pinValue matching one option: {constant:value}, {local:id}, {input:name}, {node:id,output?:name}. Send the returned revision and changes to workspace_stage.";
        fields["methodSearch"]=String(256);
        fields["methodOffset"]=new JsonObject{["type"]="integer",["minimum"]=0};
        fields["methodRevision"]=new JsonObject{["type"]="integer",["minimum"]=0};
        help+=" For an object or module id, methodSearch=<module, feature, signature or implementation words; * lists compatible slots>. Module results describe defaults, object results describe attachments and overrides. For the next page pass methodOffset=next and methodRevision=revision. Only effective applies on attachment. Use workspace_stage_method with the selected command plus scopeId/projectId. Attach changes the whole module, not the override. Reinspect after review for overrides and methodScope.bindings.";
        fields["relationshipTarget"]=String(256);
        help+=" With relationshipTarget=<confirmed destination ID> and id=<source>, inspect only this pair. Use referenceLists for compatible fields, positions and proposal rights. Distinguish typed reference fields, direct schema, parent, use and contain. Only canPropose entries admit owner review.";
        return Descriptor("workspace_inspect",help,fields,"id");
    }
    object Tools()
    {
        if(scope is null)return Array.Empty<object>();
        var list=new List<JsonObject>{
            Descriptor("workspace_list","For a confirmed linear composition preview wiring=extract-flow FUNCTION FIRST LAST [LOCAL_ID] with bindingRevision. Use returned calls with workspace_stage_function to extract, or replace the range with an existing local definition. Search wiring=region plus function/cell words to extract a confirmed run or invoke a document-local definition. Use wiring=region replace plus name and cell to remap one cell. Match ports.inputs to sources and ports.outputs to distinct results by type and order. Set inputs/outputs key arrays in the proposal value JSON string. Pass its proposal to workspace_stage for approval. Search wiring=<words> for current script calls, arguments, variables, outputs and button inputs/outputs (including return). Follow matches[].inspect. For schema-field select frame and edge, preview exact pinValue, stage separately and search again for output. Search item, valid, length, copy, update, live, follow, write or repeat plus a source function or object name. follow checks the selected destination. write changes only a bound runtime instance; connect replacement and enabled together. repeat uses $count (0..255) or $items (up to 128), with a scoped item and optional accumulator seed. Rewire index (starts at 0) and replacement pins before running. For another page send wiringOffset=next plus bindingRevision=revision. Use motion=true and optional motionId (rig id) for confirmed actions and playback defaults. For a read-only joint preview send motion=true with fbxBase64 (your own binary 7400/7500 file up to 4 MiB) instead of motionId. No project files read or written. Use platforms=true for confirmed build proof, requirements, layouts and unsupported targets. Check targets[].blocked and readiness (selected pack bodies, receiver links, entry ports, axis and pixel bounds) before a request. For Confectory.Language 0.2.0 pass language=true, locale (en,ko,etc), optional query, missing, after or exact languageId for confirmed uses and editable fields or an object/function ID for linked names and display.sources. Sentence details include the Format program. Use packs=true and exact pack with usage=true for active callers, shared dependencies and recovery blockers. Use packs=true with optional query, pack (exact namespace), target and after for registry, project use, dependencies and callable contracts. With proposal scope use media=true (optional query by exact asset or Function ID or asset name fragment) for pairing code and granted media or scalar input/output links for a button (query by visible label or ID), then workspace_stage_media. With media=true and forLink=pin link ID, find same-type state owners by query and page by after. For objects pass only objectName (name fragment) to find direct objects by label, then workspace_inspect and workspace_read for each selected field. List confirmed declarations and widget states, typed actions, owner IDs and available button positions in the granted project. For a change request first pass goal containing the visible button label (any language), optional screenId. Returns up to 3 confirmed calls and grants instead of the full catalog. For initial or managed calls use media=true, forCaller=button ID and bindingRevision=revision for public resource contracts, missing permissions and scoped offers. Optional query filters Function ID. For named pins use media=true and query=button ID. For others select by id and inspect with bindingRevision=revision.",new(){["motion"]=new JsonObject{["type"]="boolean"},["motionId"]=String(512),["fbxBase64"]=String(FbxSkeleton.McpChars),["language"]=new JsonObject{["type"]="boolean"},["locale"]=String(12),["languageId"]=String(512),["missing"]=new JsonObject{["type"]="boolean"},["platforms"]=new JsonObject{["type"]="boolean"},["usage"]=new JsonObject{["type"]="boolean"},["packs"]=new JsonObject{["type"]="boolean"},["pack"]=String(512),["target"]=String(80),["media"]=new JsonObject{["type"]="boolean"},["query"]=String(128),["forCaller"]=String(512),["bindingRevision"]=new JsonObject{["type"]="integer",["minimum"]=0},["forLink"]=String(32),["wiring"]=String(128),["wiringOffset"]=new JsonObject{["type"]="integer",["minimum"]=0},["objectName"]=String(128),["after"]=String(512),["goal"]=String(256),["screenId"]=String(512)}),
            InspectTool(scope.ReadOnly),
            Descriptor("workspace_read","Read one confirmed authorized field; never reads local drafts or files",new(){["id"]=String(512),["field"]=String(128)},"id","field"),
            Descriptor("workspace_changes","Read scoped proposals and current Review. Multi-control Widget tasks are private to their submitting client and the Home reviewer. Optional task filter. approvedResult is the latest ordinary approved build/run status for that exact revision if owner enabled it. No logs.",new(){["task"]=String(64)})
        };
        if(!scope.ReadOnly)list.Add(Descriptor("workspace_stage","For 1-8 distinct script pins in one function combine exact changes at the same revision from workspace_inspect(pinField,pinValue) after workspace_list(wiring). For playback set motion=true, revision and one change from workspace_list(motion=true): id=rig, field=action id, version, value with loop (bool) and/or frameRate (integer 1..240, retains frame numbers and extends end if needed). For translation changes use language=true with revision and exact fields from workspace_list(language=true, languageId, locale). Owner selects by definition. For proposalKind=collection use one change with the entire ordered JSON array as value and the current field version. Inspect collection.elementType, length and limit. No index writes. For explicit link/unlink use the referenceList preview value with kind=reference-list for one whole field. For reference-order send one whole-field permutation of collection.items at the exact field version. Keep all IDs and multiplicities. No execution grant. For fields with proposalKind=reference use exact referenceTarget.value from the chosen object without revision; 1–8 reference-only changes are atomic. For proposalKind=scalar send the typed JSON value and exact field version. Optional revision also checks the project at staging. For widget.states use id, field Initial and version from that state if inspect permits scalar. For Widget Action, StatusLabels or KeyCode always send revision and keep separate from scalars. Read widget.inputActions for physical routes on controls, independent of Action. Use inputVersion for KeyCode. See widget.navigation and widget.displayRule for screen movement or formatted state labels. For function bindings: Copy $ref=id, signature and (only for pack functions) packVersion exactly from widget.functions or widget.outputFunctions. For the latter include outputs:[{name,state}] for every named out in order with distinct state IDs including result; arguments in declared order as {name,source} or {name,literal}; result=state ID, optional next=screen ID. enabledWhen=bool state ID gates the call before input. nextWhen requires next and tests a bool state ID after assignment, or $result for this call’s bool return. Only with nextWhen=$result, nextElse can select another screen for false. Use two distinct non-current screen IDs, next for true and nextElse for false. Omit nextElse to stay on false. Otherwise propose existing typed scalar changes (one or independent group), or one existing native metadata/relation change or a supported exact literal-return/compound-removal recipe. For a returnExpression field send one change with value {kind, function, contractHash, implementationHash, expression} from inspect. Expression only, no statements. Human Review required; no file or execution access.",new(){["motion"]=new JsonObject{["type"]="boolean"},["language"]=new JsonObject{["type"]="boolean"},["revision"]=new JsonObject{["type"]="integer",["minimum"]=0},["changes"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=8,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["id"]=String(512),["field"]=String(128),["version"]=new JsonObject{["type"]="integer",["minimum"]=0},["value"]=new JsonObject()},["required"]=new JsonArray("id","field","version","value"),["additionalProperties"]=false}}},"changes"));
        if(!scope.ReadOnly)
        {
            var mediaTool=Descriptor("workspace_stage_media","For initial=true send requestAccess=[1–4 initial offers, one per button] and purpose (1–160 chars describing why, no private data). Owner chooses compatible project sources. For managed Function transfers, requestAccess=[1–4 offer tokens] alone asks Home for missing grants without staging. Otherwise use link IDs returned by workspace_list(media=true). For a Function, include all resource pin links and binding {arguments:[{name,source OR literal}] in scalar input order, outputs:[{name,state}] if declared, optional enabledWhen/next/nextWhen}. For 2–4 initial buttons or 1–4 with empty Image/Sound properties use links (all granted pins and properties, max 8) and bindings=[{id:button ID,functionId:exact Function ID,binding:scalar/output mapping or {}}] instead of binding. Optional bindings[].fromFields=[{parameter,link}] copies the asset of that direct property link into the named pin once. Both grants must match. Only explicit copies are inseparable. Owner selects rows. Check review.appliedFields and review.complete. Result is slot.function.result. For slot.pin changes send only granted arguments or outputs by parameter name, kept separate from resource edits. For slot.transfer use replaceFunctions=true and all existing resource pins per caller, 1–4 callers, no binding. Omit bindings for atomic transfer. For selectable transfers include bindings=[{id,functionId,fromFields?}] with destination Function IDs, no binding. An optional fromFields entry pairs the destination pin name with a granted empty property link for the same confirmed resource. Include that link in links. Calls preserve inputs, named outputs and conditions. Other replace=true links take no binding. preview=true validates only. Or propose 1–8 empty Image/Sound links. Owner Review required. No paths or file changes.",
                new(){["bindings"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=4,
                        ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                            ["properties"]=new JsonObject{["id"]=String(512),["functionId"]=String(512),["binding"]=new JsonObject{["type"]="object"},
                                ["fromFields"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=8,
                                    ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                                        ["properties"]=new JsonObject{["parameter"]=String(128),["link"]=String(32)},
                                        ["required"]=new JsonArray("parameter","link")}}},
                            ["required"]=new JsonArray("id","functionId")}},
                    ["purpose"]=String(160),["requestAccess"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=4,["items"]=String(32)},["replaceFunctions"]=new JsonObject{["type"]="boolean"},["preview"]=new JsonObject{["type"]="boolean"},["binding"]=new JsonObject{["type"]="object"},["links"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=8,["items"]=String(32)}});
            mediaTool["parameters"]!["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("links")},
                new JsonObject{["required"]=new JsonArray("requestAccess")});
            list.Add(mediaTool);
            JsonObject Revision()=>new(){["type"]="integer",["minimum"]=0};
            JsonObject Choice(params string[] values)=>new(){["type"]="string",["enum"]=new JsonArray(values.Select(value=>(JsonNode?)JsonValue.Create(value)).ToArray())};
            if(scope.State.CanRequestPack){
                string[] fields=["pack","version","proof","target","function"];
                JsonObject need=new(){["pack"]=String(512),["version"]=String(80),["proof"]=String(128),
                        ["target"]=String(80),["function"]=String(512)};
                var request=Descriptor("workspace_request_pack","Ask Home for one project-wide approval. From workspace_list(packs=true,pack=namespace), use current revision and needs:[{pack,version,proof,target,function}] with one entry per required direct Function pack. Do not add indirect or already direct dependencies. No import, execution or asset permissions. Re-read after approval.",
                    need,"revision");
                var schema=request["parameters"]!;
                schema["properties"]!["revision"]=Revision();
                schema["properties"]!["needs"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=8,
                    ["items"]=new JsonObject{["type"]="object",["properties"]=need,["required"]=new JsonArray(fields.Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray()),["additionalProperties"]=false}};
                schema["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("needs")},
                    new JsonObject{["required"]=new JsonArray(fields.Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray())});
                list.Add(request);
            }
            list.Add(Descriptor("workspace_stage_declaration","Propose one root-owned native Category or Concept. Optional already-admitted metadata-only parent; exact atomic native definition, mandatory human Review.",
                new(){["revision"]=Revision(),["kind"]=Choice("category","concept"),["name"]=String(32),["description"]=String(1024),
                    ["group"]=Choice("concept","info","feature","module"),["parent"]=String(256)},"revision","kind","name","description"));
            list.Add(Descriptor("workspace_stage_declaration_group","Propose one fresh ProjectPack Category and one fresh Concept with their native containment, in a single eight-change reviewed frame.",
                new(){["revision"]=Revision(),["root"]=String(32),["description"]=String(1024),["child"]=String(32),["childDescription"]=String(1024)},"revision","root","description","child","childDescription"));
            list.Add(Descriptor("workspace_stage_membership","Review removal or restoration of a direct button or standalone state in widget.membership.items. Exact ID, no unresolved uses. Does not change functions.",
                new(){["revision"]=Revision(),["id"]=String(512),["operation"]=Choice("remove","restore")},"revision","id","operation"));
            list.Add(Descriptor("workspace_stage_button","Propose a new button on widget.screens[].addButton.screen. Use a fresh local id [A-Z][a-z0-9]{0,31}, one listed key and freeY. binding is the complete typed Action from workspace_stage: $ref, signature, packVersion for packs only, ordered arguments, result, optional enabledWhen, next, nextWhen, nextElse. Existing functions and states only. Owner Review required.",
                new(){["revision"]=Revision(),["screen"]=String(512),["id"]=String(32),["label"]=String(32),["key"]=String(64),
                    ["y"]=new JsonObject{["type"]="integer",["minimum"]=64,["maximum"]=264},
                    ["binding"]=new JsonObject{["type"]="object",["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("$ref","signature","arguments","result")},new JsonObject{["required"]=new JsonArray("$ref","navigate")})}},
                    "revision","screen","id","label","key","y","binding"));
            list.Add(Descriptor("workspace_stage_screen","Propose a document using widget.addScreen. Use a listed button count with distinct keys. For a blank UI omit type and initial and use buttons:[]. For state provide type from stateTypes and matching initial (legacy buttons default to int). Use function (listed unary int) or binding as in workspace_stage_button. Only confirmed IDs except this declaration's own state (ownerPrefix + id).",
                new(){["revision"]=Revision(),["root"]=String(512),["id"]=String(32),["title"]=String(60),
                    ["type"]=Choice(FunctionCreation.StateTypes),["initial"]=new JsonObject(),
                    ["buttons"]=new JsonObject{["type"]="array",["minItems"]=0,["maxItems"]=FunctionCreation.InitialCapacity,["items"]=new JsonObject{
                        ["type"]="object",["properties"]=new JsonObject{["id"]=String(32),["label"]=String(32),["key"]=String(64),["function"]=String(512),
                            ["binding"]=new JsonObject{["type"]="object",["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("$ref","signature","arguments","result")},new JsonObject{["required"]=new JsonArray("$ref","navigate")})}},
                        ["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("function")},new JsonObject{["required"]=new JsonArray("binding")}),
                        ["required"]=new JsonArray("id","label","key"),["additionalProperties"]=false}}},
                "revision","root","id","title","buttons"));
            list.Add(Descriptor("workspace_stage_state","Propose one independent state using workspace_list.blankPanel.createState.root or widget.createState.root without creating a button or a function. Fresh id [A-Z][a-z0-9]{0,31}, display labels may repeat. Read the qualified ID after owner approval before binding.",
                new(){["revision"]=Revision(),["root"]=String(512),["id"]=String(32),["label"]=String(32),
                    ["type"]=Choice(FunctionCreation.StateTypes),["initial"]=new JsonObject()},"revision","root","id","label","type","initial"));
            list.Add(Descriptor("workspace_stage_binding","Propose one new button and public unary function on workspace_list.widget.root. Use a freeY and unused key. Either create state+typed initial, or use existing source ID. int/bool use a typed return expression, string uses literal only. Requires owner Review.",
                new(){["revision"]=Revision(),["root"]=String(512),["id"]=String(32),["label"]=String(32),["key"]=String(64),
                    ["y"]=new JsonObject{["type"]="integer",["minimum"]=64,["maximum"]=264},
                    ["state"]=String(32),["initial"]=new JsonObject(),["source"]=String(512),["type"]=Choice("int","bool","string"),
                    ["function"]=String(32),["input"]=String(32),["expression"]=String(512),["literal"]=String(32)},
                "revision","root","id","label","key","y","type","function","input"));
            foreach(var tool in new[]{"workspace_stage_widget","workspace_stage_panel"})
            {
            var buttonFields=new JsonObject{["id"]=String(32),["label"]=String(32),["key"]=tool=="workspace_stage_widget"?String(64):Choice("Enter","Space","KeyA","KeyB"),
                ["function"]=String(32),["input"]=String(32),["expression"]=String(512)};
            if(tool=="workspace_stage_widget"){
                buttonFields["signature"]=String(512);
                buttonFields["binding"]=new JsonObject{["type"]="object",["required"]=new JsonArray("$ref","signature","arguments","result")};
            }
            if(tool=="workspace_stage_widget")buttonFields["literals"]=new JsonObject{
                ["type"]="array",["minItems"]=1,["maxItems"]=3,["items"]=new JsonObject{
                    ["type"]="object",["additionalProperties"]=false,["required"]=new JsonArray("name","literal"),
                    ["properties"]=new JsonObject{["name"]=String(32),["literal"]=new JsonObject{
                        ["type"]="integer",["minimum"]=int.MinValue,["maximum"]=int.MaxValue}}}};
            list.Add(Descriptor(tool,(tool=="workspace_stage_widget"?"Editable independent Widget document. For blankPanel.emptyDocument send buttons:[] and omit state, type, initial and states to start without inputs. Otherwise include state, type, initial. For typed buttons use {id,label,key,binding} from blankPanel.functions and blankPanel.wiring, without function, input or expression. To call an existing import, use one button with function, input and signature from blankPanel.actions instead of expression. input reads the state. For editable constants add literals with distinct input names and int32 values; refer to those names in expression, e.g. amount + step when input is amount. ":"Legacy generated entry. ")+"For workspace_list.blankPanel only. Propose a state (use stateTypes for typed bindings, int otherwise), screen and "+(tool=="workspace_stage_widget"?"the listed number of typed or one or two inline":"two")+" button IDs, each with a distinct new public int function and key. Atomic owner review, no execution.",
                new(){["revision"]=Revision(),["entry"]=String(512),["screen"]=String(32),["state"]=String(32),
                    ["states"]=new JsonObject{["type"]="array",["maxItems"]=tool=="workspace_stage_widget"?FunctionCreation.StateLimit:0,["items"]=new JsonObject{["type"]="object"}},
                    ["type"]=tool=="workspace_stage_widget"?Choice(FunctionCreation.StateTypes):Choice("int"),
                    ["initial"]=tool=="workspace_stage_widget"?new JsonObject():new JsonObject{["type"]="integer",["minimum"]=int.MinValue,["maximum"]=int.MaxValue},
                    ["buttons"]=new JsonObject{["type"]="array",["minItems"]=tool=="workspace_stage_widget"?0:2,["maxItems"]=tool=="workspace_stage_widget"?FunctionCreation.InitialCapacity:2,["items"]=new JsonObject{
                        ["type"]="object",["properties"]=buttonFields,
                        ["required"]=tool=="workspace_stage_widget"?new JsonArray("id","label","key"):new JsonArray("id","label","key","function","input","expression"),["additionalProperties"]=false}}},
                tool=="workspace_stage_widget"?["revision","entry","screen","buttons"]:["revision","entry","screen","state","type","initial","buttons"]));
            }
            JsonObject PortMoves()=>new(){["type"]="array",["maxItems"]=4,["items"]=new JsonObject{["type"]="object",
                ["properties"]=new JsonObject{["from"]=String(32),["name"]=String(32),["type"]=Choice("int","bool","string")},
                ["required"]=new JsonArray("from","name","type"),["additionalProperties"]=false}};
            var localEditSchema=new JsonObject{["type"]="object",["properties"]=new JsonObject{
                ["id"]=String(32),["signature"]=String(512),["inputs"]=PortMoves(),["outputs"]=PortMoves(),
                ["uses"]=new JsonObject{["type"]="array",["minItems"]=1,["items"]=new JsonObject{["type"]="object",
                    ["properties"]=new JsonObject{["owner"]=String(32),["cell"]=String(29)},["required"]=new JsonArray("owner","cell"),["additionalProperties"]=false}},
                ["split"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["id"]=String(32),["name"]=String(60)},
                    ["required"]=new JsonArray("id","name"),["additionalProperties"]=false}},
                ["required"]=new JsonArray("id","signature","inputs","outputs","uses"),["additionalProperties"]=false};
            list.Add(Descriptor("workspace_stage_function","For a versioned signature change use a NEW name, expression, parameters, optional outputs and adopt from widget.controls. For vertical graphs instead supply only graph rows {body:composition id,version,signature,uses:[...]} from widget.compositions. Copy each selected adoptable entry (owner,cell,function,signature) with pins mapping every old name to its new name. One row per body, owner selects whole rows. Re-register the new personal Action only after an approved Build. Each button adopt row uses the current mapped button id, version, function ID, signature and pins object (all old input and output names to new names, matching direction and type). Owner selects calls. Original function retained. For multiple existing compositions use site + revision + name (first function short name) + bodies only. Read widget.compositions for function id, version, signature and calls. Each edit uses the same revision, signature and replacement calls or localEdit. Owner may select whole bodies. For a private signature edit use function + signature and localEdit instead of calls. Read widget.compositions[].localContracts. Inspect a selected project object for referenceAuthoring to declare a supplier, checked property projection, receiver method or list operation with reference instead of expression. For one flat value array input return its exact array type using the input or a bounded initializer, e.g. new int[] { values[0] }. Guard indexes with ?: and .Length. See workspace_list.declareFunction for optional named scalar outputs. Inspect a project function ID for projectExpression.edit to replace a typed common body without changing pins. This imports a public function without invoking it. To edit an existing composition read widget.compositions and widget.editComposition; include function and signature. For sequential or nested calls see widget.compose.linear (layout, ports and budgets) including optional named exports on the first cell. For fixed layouts follow widget.compose.cellOrder. Use widget.compose to create a native two-call Blueprint or three-call join (widget.compose.join) or conditional join (widget.compose.branch) instead of supplying expression. For workspace_list.widget.declare use site=widget.root and parameters instead of input to import without changing buttons. Otherwise use workspace_list.gameFunction and input. Propose one new ProjectPack function, typed common return expression and entry import. Wrap exactly one indicated assignment call result or explicit local initial value in the new function. No execution. Owner Review required.",
                new(){["adopt"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=60,["items"]=new JsonObject{["oneOf"]=new JsonArray(
                    new JsonObject{["type"]="object",["additionalProperties"]=false,["required"]=new JsonArray("body","version","signature","uses"),
                     ["properties"]=new JsonObject{["body"]=String(512),["version"]=Revision(),["signature"]=String(2048),
                      ["uses"]=new JsonObject{["type"]="array",["minItems"]=1,["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                        ["properties"]=new JsonObject{["owner"]=String(32),["cell"]=String(29),["function"]=String(512),["signature"]=String(2048),
                        ["pins"]=new JsonObject{["type"]="object",["additionalProperties"]=String(32)}},
                        ["required"]=new JsonArray("owner","cell","function","signature","pins")}}}},
                    new JsonObject{["type"]="object",["additionalProperties"]=false,
                    ["properties"]=new JsonObject{["id"]=String(512),["version"]=Revision(),["function"]=String(512),["signature"]=String(2048),
                    ["pins"]=new JsonObject{["type"]="object",["additionalProperties"]=String(32)}},
                    ["required"]=new JsonArray("id","version","function","signature","pins")})}},
                    ["bodies"]=new JsonObject{["type"]="array",["minItems"]=2,["maxItems"]=32,["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                    ["properties"]=new JsonObject{["function"]=String(512),["version"]=Revision(),["edit"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{
                    ["revision"]=Revision(),["signature"]=String(2048),["calls"]=new JsonObject{["type"]="array",["items"]=new JsonObject{["type"]="object"}},["localEdit"]=localEditSchema.DeepClone()},
                    ["required"]=new JsonArray("revision","signature"),["additionalProperties"]=false}},["required"]=new JsonArray("function","version","edit")}},
                    ["localEdit"]=localEditSchema,["revision"]=Revision(),["name"]=String(32),["site"]=String(512),["reference"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{
                        ["owner"]=String(512),["schema"]=String(512),["operation"]=Choice("supply","same","length","read","method","list"),
                        ["lifetime"]=Choice("run"),["values"]=new JsonObject{["type"]="object",["minProperties"]=1,["maxProperties"]=5},
                        ["route"]=String(32768),["member"]=String(1024),["action"]=Choice("count","get","append","remove","replace"),
                        ["method"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["function"]=String(512),["signature"]=String(2048),["input"]=String(128),["write"]=String(128),["packVersion"]=String(128),["binding"]=String(64)},["required"]=new JsonArray("function","signature","input","write"),["additionalProperties"]=false},["supplier"]=String(512),["fieldHash"]=String(64),["version"]=String(128),["field"]=String(128),["initial"]=new JsonObject{["type"]=new JsonArray("integer","boolean","string"),["maxLength"]=512}},
                        ["required"]=new JsonArray("owner","schema","operation"),["additionalProperties"]=false},["bodyVersion"]=Revision(),["outputs"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=3,
                    ["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["name"]=String(32),["type"]=Choice("int","bool"),["expression"]=String(512)},
                    ["required"]=new JsonArray("name","type","expression"),["additionalProperties"]=false}},
                    ["function"]=String(512),["signature"]=String(512),["input"]=String(32),["parameters"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=4,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["name"]=String(32),["type"]=Choice("int","bool","string","int[]","bool[]","string[]")},["required"]=new JsonArray("name","type"),["additionalProperties"]=false}},["type"]=Choice("int","bool","string","int[]","bool[]","string[]"),["calls"]=new JsonObject{["type"]="array",["minItems"]=2,["maxItems"]=FunctionCreation.MaxCalls,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["id"]=String(512),["signature"]=String(512),["packVersion"]=String(80),["input"]=String(32),
                    ["outputStore"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{
                        ["pin"]=String(128),["supplier"]=String(512),["route"]=String(16384),["owner"]=String(512),["schema"]=String(512),
                        ["field"]=String(128),["fieldId"]=String(1024),["fieldHash"]=String(64),["type"]=String(8),["version"]=String(128)},
                        ["required"]=new JsonArray("pin","supplier","route","owner","schema","field","fieldId","fieldHash","type","version"),["additionalProperties"]=false},
                    ["async"]=new JsonObject{["type"]="boolean"},["executionTarget"]=Choice("server","client","remote"),["localFunctionId"]=String(32),["frameMode"]=Choice("cooperative","completion"),["frameContract"]=String(128),["onCompletionOf"]=String(29),
                    ["localFunctions"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=32,["items"]=new JsonObject{["type"]="object",
                        ["properties"]=new JsonObject{["id"]=String(32),["name"]=String(60),["frameMode"]=Choice("cooperative","completion"),["type"]=Choice("int","bool","string"),["parameters"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=4,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["name"]=String(32),["type"]=Choice("int","bool","string")},["required"]=new JsonArray("name","type"),["additionalProperties"]=false}},["exports"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=3,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["name"]=String(32),["type"]=Choice("int","bool","string"),["node"]=String(128)},["required"]=new JsonArray("name","type","node"),["additionalProperties"]=false}},["feature"]=String(512),["signature"]=String(512),["packVersion"]=String(128),["calls"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=FunctionCreation.MaxCalls,["items"]=new JsonObject{["type"]="object"}},["arguments"]=new JsonObject{["type"]="object"}},
                        ["required"]=new JsonArray("id","name"),["additionalProperties"]=false}},
                    ["locals"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=FunctionCreation.MaxLocals,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["id"]=String(128),["name"]=String(256),["type"]=Choice("int","string","bool"),["initial"]=new JsonObject{["type"]="object",["required"]=new JsonArray("constant")}},["required"]=new JsonArray("id","name","type","initial"),["additionalProperties"]=false}},
                    ["layout"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=FunctionCreation.MaxCalls,["items"]=new JsonObject{["type"]=new JsonArray("string","object")}},
                    ["exports"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=3,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["name"]=String(32),["type"]=Choice("int","bool","string"),["node"]=String(128)},["required"]=new JsonArray("name","type","node"),["additionalProperties"]=false}},
                    ["parameters"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=4,["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["name"]=String(32),["type"]=String(128),["supplier"]=String(512)},["required"]=new JsonArray("name","type"),["additionalProperties"]=false}},
                    ["cell"]=String(29),["port"]=Choice("true","false"),["arguments"]=new JsonObject{["type"]="object",["minProperties"]=0,["maxProperties"]=5,["additionalProperties"]=new JsonObject{["type"]="object",
                        ["properties"]=new JsonObject{["binary"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{["operator"]=Choice("+","-","*","/","%","AND","OR","XOR"),["operands"]=new JsonObject{["type"]="array",["minItems"]=2,["maxItems"]=2,["items"]=new JsonObject{["type"]="object"}}},["required"]=new JsonArray("operator","operands"),["additionalProperties"]=false},["node"]=String(128),["constant"]=new JsonObject{["type"]=new JsonArray("integer","boolean","string"),["maxLength"]=32},["local"]=String(128),["input"]=String(32)},["minProperties"]=1,["maxProperties"]=1,["additionalProperties"]=false}}},["required"]=new JsonArray("id","signature"),["additionalProperties"]=false}},["expression"]=String(512)},"revision","name","site"));
            list.Add(Descriptor("workspace_stage_field","Propose one scalar field and initialize every confirmed instance together. Inspect referenceImpact/checkAddition first. Supply the same revision, exact schema ID and field. No implicit defaults, structural deletion or automatic execution.",
                new(){["revision"]=Revision(),["schema"]=String(256),["field"]=AdditionShape()},"revision","schema","field"));
            list.Add(Descriptor("workspace_stage_view_layout","Propose an ordered project menu composition. Supply a new local name OR existing composition id, title, layout and complete ordered distinct children IDs from workspace_inspect.projectView.compose. Max depth 4, 32 occurrences including root. No modules, personal windows or startup changes.",
                new(){["revision"]=Revision(),["name"]=String(32),["id"]=String(512),["title"]=String(160),["layout"]=Choice("base-ui-stack","base-ui-grid"),
                    ["children"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=8,["uniqueItems"]=true,["items"]=String(512)}},
                "revision","title","layout","children"));
            list.Add(Descriptor("workspace_stage_view_target","Rebind a shared leaf View id from projectView.target to another object. Applies to ALL projectView.parents. Supply new object's schemaId as schema when present. Create a distinct leaf for a single placement instead.",
                new(){["revision"]=Revision(),["id"]=String(512),["from"]=String(512),["object"]=String(512),["schema"]=String(512)},"revision","id","from","object"));
            list.Add(Descriptor("workspace_stage_view","Propose a shared project menu View for workspace_inspect(object).viewAuthoring. Supply exact object ID, its schemaId as schema when present, new local name, title and renderer. For inheritance inspect a view from workspace_list and copy viewTemplate.id, version and renderer as template, templateVersion and renderer together. Alternatively supply your current actionId and viewId together for a reviewed, reusable context function and matching editor (same object, schema, renderer, title up to 48). Graph bindings require unchanged reviewed dependencies and target providers. No permissions, calls or private labels. Reopen via workspace_inspect.projectView.binding.",
                new(){["revision"]=Revision(),["name"]=String(32),["title"]=String(160),["object"]=String(512),["schema"]=String(512),
                    ["renderer"]=Choice(NativeProjectView.Layouts.ToArray()),["template"]=String(512),["templateVersion"]=String(128),["actionId"]=String(32),["viewId"]=String(32)},
                "revision","name","title","object","renderer"));
            list.Add(Descriptor("workspace_stage_object","Reuse an existing qualified schema ID with exact values per workspace_inspect.objectCreation. Only when workspace_list.schemaCreation exists, create schema + first object together using two distinct local names (schema, name), fieldTypes and matching values. Use a JSON array (0..128) for int[], bool[] or string[]. For a local single reference copy workspace_inspect(target).referenceTarget.type and .value exactly. For an ordered list use .listType with an explicit array of .value (0..128, duplicates allowed). No defaults or implicit providers. This locks the target schema structure. Owner review required.",
                new(){["revision"]=Revision(),["schema"]=String(256),["name"]=String(32),["fieldTypes"]=new JsonObject{["type"]="object",["minProperties"]=1,["maxProperties"]=5,["additionalProperties"]=new JsonObject{["type"]="string",["maxLength"]=300,["pattern"]="^((int|bool|string)(\\[\\])?|native:(single|multiple):reference:[A-Za-z0-9_.]+::[A-Za-z0-9_]+)$"}},["values"]=new JsonObject{["type"]="object",["minProperties"]=1,["maxProperties"]=5}},"revision","schema","name","values"));
            JsonObject MethodPairs(string first,string second,JsonNode type,int max)=>new(){
                ["type"]="array",["minItems"]=1,["maxItems"]=max,["items"]=new JsonObject{
                    ["type"]="object",["properties"]=new JsonObject{[first]=String(512),[second]=type},
                    ["required"]=new JsonArray(first,second),["additionalProperties"]=false}};
            list.Add(Descriptor("workspace_stage_method","Use workspace_list.methodAuthoring and workspace_inspect.methodScope. declare at declarationSite with pack/name/parameters/type/expression, module at moduleSite with pack/name/members. forward at a module site with function, signature, new project function name to call a forwardable slot with an explicit typed receiver. This locks the module interface. bind at receiver site with function/signature from methodScope.bindings and new name to expose an exact object call to vertical cells and Widget actions. Use receive with destination copied from bindings[].consumers[].consumer to pass the receiver to a typed public consumer. Sync only, no cancellation. extend a fresh child to a signatureUse parent or attach at receiver site with destination module. For all other operations copy function and exact signature. provider at function with name/expression. target at implementation with variant/expression. default at module or override at receiver with destination implementation. inherit removes the explicit receiver override. Each requires Review, no execution.",
                new(){["revision"]=Revision(),["site"]=String(512),["operation"]=Choice("declare","module","extend","attach","forward","bind","receive","provider","target","default","override","inherit"),
                    ["pack"]=String(256),["name"]=String(32),["function"]=String(512),["signature"]=String(2048),
                    ["destination"]=String(512),["variant"]=Choice("linux","windows"),["expression"]=String(512),["type"]=Choice("int","bool"),
                    ["parameters"]=MethodPairs("name","type",Choice("int","bool"),4),["members"]=MethodPairs("function","provider",String(512),16)},
                    "revision","site","operation"));
            list.Add(Descriptor("workspace_stage_relation","Propose one missing eligible native use/contain relationship between confirmed declarations. Inspect relationshipTarget first. Use may be cyclic. Containment cannot form a structural cycle.",
                new(){["revision"]=Revision(),["source"]=String(256),["destination"]=String(256),["kind"]=Choice("use","contain")},"revision","source","destination","kind"));
            list.Add(Descriptor("workspace_stage_group_removal","Propose removal of one complete existing native dependency-closed declaration group (at most eight journal changes). Human Review only; no arbitrary subset or execution.",
                new(){["revision"]=Revision(),["root"]=String(256)},"revision","root"));
        }
        if(scope.AllowActions&&scope.Channel==null)
            list.Add(Descriptor("open_semantic_object_editor","Show an existing authorized workspace_list object or function in the active Home editor. Reuse its document without reading drafts, changing data or invoking a tool. Requires owner action access.",
                new(){["objectId"]=String(512)},"objectId"));
        if(scope.AllowActions)OfferActions(list,scope.Context!=null&&scope.Channel==null);
        if(!scope.ReadOnly)list.Add(Descriptor("workspace_request_build","Suggest a non-export mode from workspace_list(platforms=true), or mode=resolution with display.screens id as screen and one unoccupied display.items size (WIDTHxHEIGHT, pixels) for a display.targets platform. Owner imports a draft only. One pending request. Owner may adopt settings and independently start and approve execution. No command, automatic run or deployment.",
            new(){["proof"]=String(64),["target"]=String(32),["mode"]=String(32),["reason"]=String(160),["screen"]=String(512),["size"]=String(16)},"proof","target","mode","reason"));
        return scope.Channel is null?list.ToArray():ChannelTools(list,scope.ReadOnly,scope.Channel.CanAssign());
    }
    object Dispatch(string method,JsonObject payload)
    {
        if(disposed)throw new McpRefusal("engine_unavailable");
        if(method=="status"){Shape(payload);return Status();}
        if(method=="tools/list"){Shape(payload);return Tools();}
        if(method=="engine/forget")
        {
            Shape(payload,"clientId");
            if(scope is {} active){
                var client=Text(payload,"clientId",32);
                if(active.BuildSuggestion?.Client==client)active.BuildSuggestion=null;
                if(active.Visit?.Client==client)active.Visit.Done.TrySetResult(false);
                if(active.Channel is {} bound&&bound.Client==client)Detach(active,bound);
                else{active.Channel?.Pending.Remove(client);active.Channel?.Candidates.Remove(client);ForgetActions(active,client);}
            }
            return new{forgotten=true};
        }
        if(method!="tools/call")throw new McpRefusal("operation_refused");
        Shape(payload,"name","callId","arguments");
        if(scope is not { } current)throw new McpRefusal("no_project_scope");
        string name=Text(payload,"name",64);
        var args=payload["arguments"] as JsonObject??throw new InvalidDataException();
        if(Text(args,"scopeId",32)!=current.Id||Text(args,"projectId",32)!=current.Project)throw new McpRefusal("scope_changed");
        string call=Text(payload,"callId",97);
        if(!Regex.IsMatch(call,"^[a-f0-9]{32}:[a-f0-9]{64}$",RegexOptions.CultureInvariant))throw new InvalidDataException("Bounded call identity");
        if(current.Channel is {} channel)return ChannelCall(current,channel,name,call,args);
        return WorkspaceCall(current,name,call,args);
    }
    object WorkspaceCall(Scope current,string name,string call,JsonObject args)
    {
        switch(name)
        {
            case "open_semantic_object_editor":
                Shape(args,"scopeId","projectId","objectId");
                return RequestVisit(current,call[..32],Text(args,"objectId"));
            case "workspace_list" when args.ContainsKey("wiring"):
                Shape(args,"scopeId","projectId","wiring","wiringOffset","bindingRevision");
                return current.State.FindWiring(Text(args,"wiring",128),args["wiringOffset"]?.GetValue<int>()??0,
                    args["bindingRevision"]?.GetValue<long>(),current.ReadOnly);
            case "workspace_inspect" when args.ContainsKey("pinField"):
                Shape(args,"scopeId","projectId","id","pinField","bindingRevision","pinValue");
                if(args.ContainsKey("pinValue")&&(current.ReadOnly||args["pinValue"] is not JsonObject))
                    throw new McpRefusal("operation_refused");
                return current.State.InspectPin(Text(args,"id"),Text(args,"pinField",128),
                    args["bindingRevision"]?.GetValue<long>()??-1,args["pinValue"] is {} pinValue?JsonSerializer.SerializeToElement(pinValue):null,current.ReadOnly);
            case "workspace_list" when args.ContainsKey("platforms"):
                Shape(args,"scopeId","projectId","platforms");
                if(args["platforms"]?.GetValue<bool>()!=true)throw new InvalidDataException();
                return current.State.Platforms();
            case "workspace_request_build":return SuggestPlatform(current,call[..32],args);
            case "workspace_request_pack":return RequestPack(current,call[..32],args);
            case "workspace_list" when args.ContainsKey("motion"):
                if(args.ContainsKey("fbxBase64")){
                    Shape(args,"scopeId","projectId","motion","fbxBase64");
                    if(args["motion"]?.GetValue<bool>()!=true)throw new InvalidDataException();
                    return current.State.InspectFbx(Text(args,"fbxBase64",FbxSkeleton.McpChars));
                }
                Shape(args,"scopeId","projectId","motion","motionId");
                if(args["motion"]?.GetValue<bool>()!=true)throw new InvalidDataException();
                return current.State.MotionChoices(Optional(args,"motionId"),current.ReadOnly);
            case "workspace_list" when args.ContainsKey("language"):
                Shape(args,"scopeId","projectId","language","locale","languageId","query","after","missing");
                if(args["language"]?.GetValue<bool>()!=true)throw new InvalidDataException();
                return current.State.LanguageSearch(Optional(args,"languageId"),Optional(args,"locale",12),Optional(args,"query",128),
                    Optional(args,"after"),args["missing"]?.GetValue<bool>()??false,current.ReadOnly);
            case "workspace_list" when args.ContainsKey("usage"):
                Shape(args,"scopeId","projectId","packs","pack","usage");
                if(args["usage"]?.GetValue<bool>()!=true||args["packs"]?.GetValue<bool>()!=true)throw new McpRefusal("operation_refused");
                return current.State.PackImpact(Text(args,"pack"));
            case "workspace_list" when args.ContainsKey("packs"):
                Shape(args,"scopeId","projectId","packs","pack","target","query","after");
                if(args["packs"]?.GetValue<bool>()!=true)throw new McpRefusal("operation_refused");
                return current.State.PackLookup(Optional(args,"query",128),Optional(args,"pack"),Optional(args,"target",80),Optional(args,"after"),!current.ReadOnly);
            case "workspace_list" when args.ContainsKey("media"):return MediaList(current,call[..32],args);
            case "workspace_list" when args.ContainsKey("objectName"):
                Shape(args,"scopeId","projectId","objectName");
                return current.State.DiscoverObjects(Text(args,"objectName",128),current.ReadOnly);
            case "workspace_list" when args.ContainsKey("goal"):
                Shape(args,"scopeId","projectId","goal","screenId");
                return current.State.McpDiscover(Text(args,"goal",256),Optional(args,"screenId"),current.ReadOnly,
                    current.ShareStatus,current.AllowActions&&current.Channel is null,current.Channel is {ProposalRequested:false});
            case "workspace_inspect" when args.ContainsKey("referenceSearch"):
                Shape(args,"scopeId","projectId","id","referenceSearch");
                if(args["referenceSearch"] is not JsonObject search)throw new McpRefusal("operation_refused");
                Shape(search,"within","query","after");
                return current.State.McpReferenceChoices(new(Text(args,"id"),Optional(search,"within"),Optional(search,"query",128),After:Optional(search,"after")));
            case "workspace_inspect" when args.ContainsKey("referenceList"):
                Shape(args,"scopeId","projectId","id","referenceList");
                if(current.ReadOnly||args["referenceList"] is not JsonObject spec||spec["items"] is not JsonArray)
                    throw new McpRefusal("operation_refused");
                Shape(spec,"field","version","items");
                return current.State.McpListChange(Text(args,"id"),Text(spec,"field",128),spec["version"]?.GetValue<long>()??-1,
                    JsonSerializer.SerializeToElement(spec["items"]));
            case "workspace_inspect" when args.ContainsKey("referenceImpact"):
                Shape(args,"scopeId","projectId","id","referenceImpact","impactRevision","checkAddition");
                if(args["referenceImpact"]?.GetValue<bool>()!=true||args.ContainsKey("impactRevision")!=args.ContainsKey("checkAddition"))
                    throw new InvalidDataException("Use referenceImpact=true and pair addition with revision");
                return current.State.McpImpact(Text(args,"id"),current.ReadOnly,
                    args.ContainsKey("checkAddition")?JsonSerializer.SerializeToElement(args["checkAddition"]):null,
                    args.ContainsKey("impactRevision")?args["impactRevision"]?.GetValue<long>():null);
            case "workspace_inspect" when args.ContainsKey("methodSearch"):
                Shape(args,"scopeId","projectId","id","methodSearch","methodOffset","methodRevision");
                return current.State.McpMethodSearch(Text(args,"id"),Text(args,"methodSearch",256),
                    args["methodOffset"]?.GetValue<int>()??0,args["methodRevision"]?.GetValue<long>(),current.ReadOnly);
            case "workspace_inspect" when args.ContainsKey("relationshipTarget"):
                Shape(args,"scopeId","projectId","id","relationshipTarget");
                return current.State.McpRelationships(Text(args,"id"),Text(args,"relationshipTarget",256),current.ReadOnly);
            case "workspace_inspect" when args.ContainsKey("alternatives"):
                Shape(args,"scopeId","projectId","id","bindingRevision","alternatives","after","replacement","additionalIds","replacements");
                Dictionary<string,string>? byCaller=null;
                if(args.ContainsKey("replacements")){
                    if(current.ReadOnly||args.ContainsKey("replacement")||args.ContainsKey("after")||
                       args["replacements"] is not JsonArray {Count:>=2 and <=4} pairs)
                        throw new McpRefusal("operation_refused");
                    byCaller=new(StringComparer.Ordinal);
                    foreach(var pair in pairs){
                        if(pair is not JsonObject row||row.Count!=2||
                           !byCaller.TryAdd(Text(row,"id",512),Text(row,"function",512)))
                            throw new McpRefusal("operation_refused");
                    }
                }
                string[] others=[];
                if(args.ContainsKey("additionalIds")){
                    if(args["additionalIds"] is not JsonArray {Count:>=1 and <=3} ids||
                       ids.Any(x=>x is not JsonValue v||!v.TryGetValue<string>(out var t)||t.Length is <1 or >512))
                        throw new McpRefusal("operation_refused");
                    others=ids.Select(x=>x!.GetValue<string>()).ToArray();
                }
                if(args["alternatives"]?.GetValue<bool>()!=true)throw new McpRefusal("operation_refused");
                return current.State.PackAlternatives(Text(args,"id"),args["bindingRevision"]?.GetValue<long>()??-1,
                    Optional(args,"after"),Optional(args,"replacement"),current.ReadOnly,others,byCaller);
            case "workspace_inspect" when args.ContainsKey("bindingRevision"):
                Shape(args,"scopeId","projectId","id","bindingRevision","preview");
                var preview=args["preview"] as JsonObject;
                if(args.ContainsKey("preview")){
                    if(current.ReadOnly)throw new McpRefusal("read_only");
                    if(preview is null||preview.Count!=2||preview["literal"] is not JsonValue&&preview["source"] is not JsonValue&&preview["state"] is not JsonValue)
                        throw new InvalidDataException();
                    Shape(preview,"name","literal","source","state");
                }
                return current.State.McpBinding(Text(args,"id"),args["bindingRevision"]?.GetValue<long>()??throw new InvalidDataException(),
                    current.ReadOnly,preview==null?null:Text(preview,"name",128),preview==null?default:JsonSerializer.SerializeToElement(preview["literal"]),preview==null?null:Optional(preview,"source"),preview==null?null:Optional(preview,"state"));
            case "workspace_list":Shape(args,"scopeId","projectId","after");return current.State.McpList(Optional(args,"after"),current.ReadOnly);
            case "workspace_inspect":Shape(args,"scopeId","projectId","id");return current.State.McpInspect(Text(args,"id"),current.ReadOnly,
                current.Media.TryGetValue(call[..32],out var ownMedia)?ownMedia.Edges.Values:[]);
            case "workspace_read":Shape(args,"scopeId","projectId","id","field");return current.State.McpRead(Text(args,"id"),Text(args,"field",128),current.ReadOnly);
            case "workspace_changes":
                if(args.ContainsKey("contextAction"))return ContextRegistration(current,call[..32],args,false);
                if(args.ContainsKey("referenceOwner"))return SelectedReferences(current,call[..32],args,false);
                if(args.ContainsKey("pairCode"))return Paired(current,call[..32],args);
                if(args.ContainsKey("actionId"))return ActionStatus(current,call[..32],args);
                if(args.ContainsKey("example"))return EditorDiscovery(current,call[..32],args);
                Shape(args,"scopeId","projectId","task");
                var task=Optional(args,"task",64);
                return current.Proposals.Values.Where(p=>(task is null||task==p.Task)&&
                    // Confirmed project bindings are shared. A staged batch can
                    // contain independent, unconfirmed values from one client.
                    (p.Media==null&&p.Results==null&&p.Native?.Adoption==null&&p.Native is not {Kind:"language" or "motion" or "script-region" or "script-field" or "script-batch" or "script-pin"}&&p.Native is not {Kind:"widget-call" or "composition-batch",Changes.Length:>1}||current.Authors.GetValueOrDefault(p.Task)==call[..32]&&p.Media?.Links.Any(edge=>edge.Withdrawn)!=true)).Select(p=>{
                    var options=task is null?null:Options(current,call[..32],p.Task);
                    return new{task=p.Task,rejected=current.Rejected.Contains(p.Task),
                    approvedResult=current.Receipts.GetValueOrDefault(p.Task),
                    actionOptions=options?.Select(a=>a.Spec()).ToArray(),
                    // The accepted task supplies the exact registration. Never copy a
                    // private tool, its state or a previous grant into the journal.
                    actionAdoption=p.Native?.Adoption!=null&&options is [var a]&&a.PackVersion==null
                        ?new{action=new{operation="register",task=p.Task,revision=a.Revision,target=a.Target,
                            owner=a.Owner,function=a.Function,provider=a.Provider},
                            effect="Send action to workspace_stage in this client. Separate session registration. Existing tools unchanged. Invocation requires explicit approval."}:null,
                    review=p.Native?.Adoption!=null||p.Native?.Kind is "motion" or "language" or "composition-batch"||p.Media!=null&&p.Native!=null?current.State.MediaStatus(p):current.State.ReviewWorker(p,false)};}).ToArray();
            case "workspace_stage_media" when args.ContainsKey("requestAccess"):
                return RequestMediaAccess(current,call[..32],args);
            case "workspace_stage_media":
            case "workspace_stage":
            case "workspace_stage_declaration":
            case "workspace_stage_declaration_group":
            case "workspace_stage_membership":
            case "workspace_stage_button":
            case "workspace_stage_screen":
            case "workspace_stage_state":
            case "workspace_stage_binding":
            case "workspace_stage_widget":
            case "workspace_stage_panel":
            case "workspace_stage_function":
            case "workspace_stage_field":
            case "workspace_stage_view_layout":
            case "workspace_stage_view_target":
            case "workspace_stage_view":
            case "workspace_stage_object":
            case "workspace_stage_method":
            case "workspace_stage_relation":
            case "workspace_stage_group_removal":
                if(current.ReadOnly)throw new McpRefusal("read_only");
                string fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name+"\n"+args.ToJsonString())));
                if(name=="workspace_stage"&&args.ContainsKey("action"))return StageAction(current,call,fingerprint,args);
                if(current.ActionCalls.ContainsKey(call))throw new McpRefusal("operation_refused");
                if(current.Calls.TryGetValue(call,out var prior))
                {if(prior.Fingerprint!=fingerprint)throw new McpRefusal("operation_refused");return new{task=prior.Task,staged=true,repeated=true};}
                if(name=="workspace_stage_media"&&args.ContainsKey("preview")&&args["preview"] is null)throw new InvalidDataException();
                if(name=="workspace_stage_media"&&args["preview"]?.GetValue<bool>()==true){
                    var check=MediaProposal(current,call[..32],args);
                    return new{validated=true,staged=false,reviewRequired=true,revision=check.Delta.Target.Revision,
                        units=check.Media?.Calls==null?null:check.Media.Units().Select((unit,i)=>new{unit,id=check.Native!.Changes[i].Target.ObjectId,field=check.Native.Changes[i].Target.FieldId}),
                        selected=check.Media!.Links.Select(e=>new{e.Slot.Id,e.Slot.Field,parameter=e.Slot.Function?.Parameter,from=e.Slot.Action,to=e.Slot.Function?.Id,version=e.Slot.Function?.PackVersion}).ToArray()};
                }
                if(current.Proposals.Count>=24)throw new McpRefusal("operation_refused");
                WorkerScalarProposal proposal;
                if(name=="workspace_stage_media")proposal=MediaProposal(current,call[..32],args);
                else if(name=="workspace_stage")
                {
                    Shape(args,"scopeId","projectId","changes","revision","language","motion");
                    var rows=args["changes"] as JsonArray??throw new InvalidDataException();
                    if(rows.Count is <1 or >8)throw new InvalidDataException();
                    foreach(var row in rows){if(row is not JsonObject item)throw new InvalidDataException();Shape(item,"id","field","version","value");if(item.Count!=4)throw new InvalidDataException();}
                    var changes=rows.Deserialize<TargetCollaborationProbe.McpChange[]>(Web)??throw new InvalidDataException();
                    proposal=args.ContainsKey("motion")?
                        (args["motion"]?.GetValue<bool>()==true&&!args.ContainsKey("language")&&args["revision"]?.GetValue<long>() is long rev?
                            current.State.StageMotion(changes,rev):throw new InvalidDataException()):
                        args.ContainsKey("language")?
                        (args["language"]?.GetValue<bool>()==true&&args["revision"]?.GetValue<long>() is long at?
                            current.State.StageLanguage(changes,at):throw new InvalidDataException()):
                        args.ContainsKey("revision")?current.State.CaptureMcpProposal(changes,args["revision"]?.GetValue<long>()??throw new InvalidDataException()):
                        current.State.CaptureMcpProposal(changes);
                }
                else
                {
                    long revision=args["revision"]?.GetValue<long>()??throw new InvalidDataException("Exact revision required");
                    if(revision<0)throw new InvalidDataException();
                    if(name=="workspace_stage_method"){
                        string op=Text(args,"operation",16);
                        string[] keys=op switch{
                            "declare"=>["pack","name","parameters","type","expression"],
                            "module"=>["pack","name","members"],
                            "extend" or "attach"=>["destination"],
                            "receive"=>["function","signature","name","destination"],
                            "forward" or "bind"=>["function","signature","name"],
                            "provider"=>["function","signature","name","expression"],
                            "target"=>["function","signature","variant","expression"],
                            "default" or "override"=>["function","signature","destination"],
                            "inherit"=>["function","signature"],
                            _=>throw new InvalidDataException()};
                        Shape(args,["scopeId","projectId","revision","site","operation",..keys]);
                        if(keys.Any(k=>args[k]==null))throw new InvalidDataException();
                        proposal=current.State.StageMethod(revision,op,Text(args,"site"),Optional(args,"pack",256),Optional(args,"name",32),
                            Optional(args,"function"),Optional(args,"signature",2048),Optional(args,"destination"),Optional(args,"variant",16),
                            Optional(args,"expression"),Optional(args,"type",4),
                            args["parameters"] is {} pars?JsonSerializer.SerializeToElement(pars):null,
                            args["members"] is {} members?JsonSerializer.SerializeToElement(members):null);
                    }
                    else if(name=="workspace_stage_declaration")
                    {
                        Shape(args,"scopeId","projectId","revision","kind","name","description","group","parent");
                        string description=args["description"]?.GetValue<string>()??throw new InvalidDataException("Description required");
                        proposal=current.State.McpDeclare(Text(args,"kind",16),Text(args,"name",32),description,Optional(args,"group",16),Optional(args,"parent",256),revision);
                    }
                    else if(name=="workspace_stage_declaration_group")
                    {
                        Shape(args,"scopeId","projectId","revision","root","description","child","childDescription");
                        string description=args["description"]?.GetValue<string>()??throw new InvalidDataException("Description required");
                        string childDescription=args["childDescription"]?.GetValue<string>()??throw new InvalidDataException("Child description required");
                        proposal=current.State.McpDeclareGroup(Text(args,"root",32),description,Text(args,"child",32),childDescription,revision);
                    }
                    else if(name=="workspace_stage_membership"){
                        Shape(args,"scopeId","projectId","revision","id","operation");
                        proposal=current.State.McpMembership(Text(args,"id"),Text(args,"operation") switch{
                            "remove"=>false,"restore"=>true,_=>throw new InvalidDataException()},revision);
                    }
                    else if(name=="workspace_stage_button"){
                        Shape(args,"scopeId","projectId","revision","screen","id","label","key","y","binding");
                        proposal=current.State.McpButton(new(Text(args,"screen"),Text(args,"id",32),Text(args,"label",32),
                            Text(args,"key",64),args["y"]?.GetValue<int>()??throw new InvalidDataException(),
                            JsonSerializer.SerializeToElement(args["binding"])),revision);
                    }
                    else if(name=="workspace_stage_screen"){
                        Shape(args,"scopeId","projectId","revision","root","id","title","type","initial","buttons");
                        if(args["buttons"] is not JsonArray {Count:<=FunctionCreation.InitialCapacity} items||
                           (items.Count!=0||args.ContainsKey("type"))!=(args["initial"]!=null)||
                           args.ContainsKey("initial")&&args["initial"]==null)throw new InvalidDataException();
                        var controls=items.Select(item=>{
                            if(item is not JsonObject b)throw new InvalidDataException();
                            Shape(b,"id","label","key","function","binding");
                            bool typed=b.ContainsKey("binding");
                            if(typed==b.ContainsKey("function"))throw new InvalidDataException();
                            return new FunctionCreation.ScreenButton(Text(b,"id",32),Text(b,"label",32),Text(b,"key",64),
                                typed?null:Text(b,"function"),typed?JsonSerializer.SerializeToElement(b["binding"]):null);
                        }).ToArray();
                        proposal=current.State.McpScreen(new(Text(args,"root"),Text(args,"id",32),Text(args,"title",60),
                            args["initial"]==null?null:JsonSerializer.SerializeToElement(args["initial"]),controls,
                            args.ContainsKey("type")?Text(args,"type",8):null),revision);
                    }
                    else if(name=="workspace_stage_state"){
                        Shape(args,"scopeId","projectId","revision","root","id","label","type","initial");
                        proposal=current.State.McpState(new(Text(args,"root"),Text(args,"id",32),Text(args,"label",32),
                            Text(args,"type",8),JsonSerializer.SerializeToElement(args["initial"])),revision);
                    }
                    else if(name=="workspace_stage_binding")
                    {
                        Shape(args,"scopeId","projectId","revision","root","id","label","key","y","type","state","initial","source","function","input","expression","literal");
                        string type=Text(args,"type",6);
                        bool reuse=args.ContainsKey("source");
                        if(args.ContainsKey("state")==reuse||args.ContainsKey("initial")==reuse||
                           args.ContainsKey(type=="string"?"expression":"literal"))throw new InvalidDataException();
                        var b=new FunctionCreation.Button(Text(args,"id",32),Text(args,"label",32),Text(args,"key",64),
                            Text(args,"function",32),Text(args,"input",32),type=="string"?
                            args["literal"]?.GetValue<string>()??throw new InvalidDataException():Text(args,"expression",512));
                        proposal=current.State.McpBinding(new(Text(args,"root"),b,args["y"]?.GetValue<int>()??throw new InvalidDataException(),
                            type,reuse?"":Text(args,"state",32),reuse?Text(args,"source"):null,reuse?null:JsonSerializer.SerializeToElement(args["initial"])),revision);
                    }
                    else if(name is "workspace_stage_panel" or "workspace_stage_widget")
                    {
                        Shape(args,"scopeId","projectId","revision","entry","screen","state","type","initial","buttons","states");
                        if(args["buttons"] is not JsonArray {Count:<=FunctionCreation.InitialCapacity} list||name=="workspace_stage_panel"&&list.Count!=2)throw new InvalidDataException();
                        if(list.Count==0&&(args.ContainsKey("type")||args.ContainsKey("state")||args.ContainsKey("initial")))throw new InvalidDataException();
                        string? signature=null;
                        List<JsonElement> links=[];
                        FunctionCreation.Button ReadButton(JsonNode? node)
                        {
                            if(node is not JsonObject o)throw new InvalidDataException();
                            if(name=="workspace_stage_widget"&&o["binding"] is JsonObject call){
                                Shape(o,"id","label","key","binding");
                                signature??=Text(call,"signature",512);
                                links.Add(JsonSerializer.SerializeToElement(call));
                                return new(Text(o,"id",32),Text(o,"label",32),Text(o,"key",64),Text(call,"$ref",512),"","");
                            }
                            Shape(o,"id","label","key","function","input","expression","literals","signature");
                            if(o.ContainsKey("signature")){
                                if(name!="workspace_stage_widget"||list.Count!=1||o.ContainsKey("expression")||o.ContainsKey("literals"))throw new InvalidDataException();
                                signature=Text(o,"signature",512);
                            }
                            FunctionCreation.ButtonLiteral[]? constants=null;
                            if(o.ContainsKey("literals")){
                                if(name!="workspace_stage_widget"||o["literals"] is not JsonArray {Count:>=1 and <=3} pins)
                                    throw new InvalidDataException();
                                constants=pins.Select(pin=>{
                                    if(pin is not JsonObject item)throw new InvalidDataException();
                                    Shape(item,"name","literal");
                                    return new FunctionCreation.ButtonLiteral(Text(item,"name",32),item["literal"]?.GetValue<int>()??throw new InvalidDataException());
                                }).ToArray();
                            }
                            return new(Text(o,"id",32),Text(o,"label",32),Text(o,"key",64),Text(o,"function",32),Text(o,"input",32),signature==null?Text(o,"expression",512):"",constants);
                        }
                        var controls=list.Select(ReadButton).ToArray();
                        var anchor=Text(args,"entry",512);
                        if(args.ContainsKey("states")&&(links.Count==0||args["states"] is not JsonArray{Count:<=FunctionCreation.StateLimit})||
                           links.Count!=0&&links.Count!=controls.Length)throw new InvalidDataException();
                        var states=(args["states"] as JsonArray??new JsonArray()).Select(node=>{
                            if(node is not JsonObject slot)throw new InvalidDataException();
                            Shape(slot,"id","label","type","initial");
                            return new FunctionCreation.StateDefinition(anchor,Text(slot,"id",32),Text(slot,"label",32),
                                Text(slot,"type",8),JsonSerializer.SerializeToElement(slot["initial"]));
                        }).ToArray();
                        proposal=current.State.McpPanel(list.Count==0?
                            new(anchor,Text(args,"screen",32),"","",JsonSerializer.SerializeToElement<object?>(null),[],true,Wiring:new([],[])):
                            new(anchor,Text(args,"screen",32),Text(args,"state",32),
                            Text(args,"type",8),JsonSerializer.SerializeToElement(args["initial"]),controls,name=="workspace_stage_widget",
                            signature,links.Count==0?null:new(states,links.ToArray())),revision);
                    }
                    else if(name=="workspace_stage_function"&&args.ContainsKey("bodies"))
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","bodies");
                        proposal=current.State.McpFlows(Text(args,"site"),Text(args,"name",32),JsonSerializer.SerializeToElement(args["bodies"]),revision);
                    }
                    else if(name=="workspace_stage_function"&&args.ContainsKey("localEdit"))
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","type","localEdit","function","signature");
                        proposal=current.State.McpRewire(Text(args,"function"),Text(args,"signature"),JsonSerializer.SerializeToElement(args["localEdit"]),
                            revision,Text(args,"site"),Text(args,"name",32),Text(args,"type",6),true);
                    }
                    else if(name=="workspace_stage_function"&&args.ContainsKey("reference"))
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","reference");
                        proposal=current.State.McpReferenceFunction(Text(args,"site",512),Text(args,"name",32),
                            JsonSerializer.SerializeToElement(args["reference"]),revision);
                    }
                    else if(name=="workspace_stage_function"&&args.ContainsKey("bodyVersion"))
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","function","signature","type","expression","outputs","bodyVersion");
                        proposal=current.State.McpEditExpression(Text(args,"function"),Text(args,"site",512),Text(args,"name",32),
                            Text(args,"signature"),args["bodyVersion"]!.GetValue<long>(),Text(args,"type",8),Text(args,"expression",512),
                            args.ContainsKey("outputs")?JsonSerializer.SerializeToElement(args["outputs"]):null,revision);
                    }
                    else if(name=="workspace_stage_function"&&args.ContainsKey("function"))
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","type","calls","function","signature");
                        proposal=current.State.McpRewire(Text(args,"function"),Text(args,"signature"),JsonSerializer.SerializeToElement(args["calls"]),
                            revision,Text(args,"site"),Text(args,"name",32),Text(args,"type",8));
                    }
                    else if(name=="workspace_stage_function"&&args.ContainsKey("calls"))
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","type","calls");
                        proposal=current.State.McpComposition(Text(args,"site",512),Text(args,"name",32),
                            JsonSerializer.SerializeToElement(args["calls"]),Text(args,"type",8),revision);
                    }
                    else if(name=="workspace_stage_function"&&args.ContainsKey("parameters"))
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","parameters","type","expression","outputs","adopt");
                        proposal=current.State.McpWidgetFunction(Text(args,"site",512),Text(args,"name",32),
                            JsonSerializer.SerializeToElement(args["parameters"]),Text(args,"type",8),Text(args,"expression",512),revision,
                            args.ContainsKey("outputs")?JsonSerializer.SerializeToElement(args["outputs"]):null,
                            args.ContainsKey("adopt")?JsonSerializer.SerializeToElement(args["adopt"]):null);
                    }
                    else if(name=="workspace_stage_function")
                    {
                        Shape(args,"scopeId","projectId","revision","name","site","input","type","expression");
                        proposal=current.State.McpGameFunction(Text(args,"name",32),Text(args,"site",128),Text(args,"input",32),
                            Text(args,"type",4),Text(args,"expression",512),revision);
                    }
                    else if(name=="workspace_stage_field")
                    {
                        Shape(args,"scopeId","projectId","revision","schema","field");
                        proposal=current.State.McpAddField(Text(args,"schema",256),JsonSerializer.SerializeToElement(args["field"]),revision);
                    }
                    else if(name=="workspace_stage_view_layout"){
                        Shape(args,"scopeId","projectId","revision","name","id","title","layout","children");
                        if(args.ContainsKey("id")==args.ContainsKey("name")||args["children"] is not JsonArray {Count:>=1 and <=8} kids)
                            throw new InvalidDataException();
                        var ordered=kids.Select(item=>item?.GetValue<string>() is {Length:>0 and <=512} key?key:throw new InvalidDataException()).ToArray();
                        proposal=current.State.StageMenuLayout(revision,Optional(args,"name",32),Optional(args,"id"),Text(args,"title",160),Text(args,"layout",32),ordered);
                    }
                    else if(name=="workspace_stage_view_target"){
                        Shape(args,"scopeId","projectId","revision","id","from","object","schema");
                        proposal=current.State.StageViewTarget(revision,Text(args,"id"),Text(args,"from"),Text(args,"object"),Optional(args,"schema"));
                    }
                    else if(name=="workspace_stage_view"){
                        Shape(args,"scopeId","projectId","revision","name","title","object","schema","renderer","template","templateVersion","actionId","viewId");
                        proposal=current.State.ProposeView(revision,Text(args,"name",32),Text(args,"title",160),Text(args,"object"),
                            Optional(args,"schema"),Optional(args,"template"),Optional(args,"templateVersion",128),Text(args,"renderer",32),EditorBinding(current,call[..32],args));
                    }
                    else if(name=="workspace_stage_object")
                    {
                        Shape(args,"scopeId","projectId","revision","schema","name","values","fieldTypes");
                        if(args["values"] is not JsonObject values||values.Count<1||values.Count>(args["schema"]?.GetValue<string>()==WidgetLayouts.SoundType&&!args.ContainsKey("fieldTypes")?6:5))throw new InvalidDataException("Bounded typed values required");
                        proposal=current.State.McpCreateObject(Text(args,"schema",256),Text(args,"name",32),JsonSerializer.SerializeToElement(values),revision,args.ContainsKey("fieldTypes")?JsonSerializer.SerializeToElement(args["fieldTypes"]):null);
                    }
                    else if(name=="workspace_stage_relation")
                    {
                        Shape(args,"scopeId","projectId","revision","source","destination","kind");
                        proposal=current.State.McpAddRelation(Text(args,"source",256),Text(args,"destination",256),Text(args,"kind",16),revision);
                    }
                    else
                    {
                        Shape(args,"scopeId","projectId","revision","root");
                        proposal=current.State.McpRemoveGroup(Text(args,"root",256),revision);
                    }
                }
                if(current.Channel!=null)proposal=proposal with {Confirmed=new(TaskCreationOptions.RunContinuationsAsynchronously)};
                current.Proposals.Add(proposal.Task,proposal);current.Authors.Add(proposal.Task,call[..32]);current.Calls.Add(call,(fingerprint,proposal.Task));
                return new{task=proposal.Task,staged=true,repeated=false,reviewRequired=true,count=proposal.Native?.Changes.Length??proposal.Deltas.Length};
            default:throw new McpRefusal("operation_refused");
        }
    }
    static JsonObject AdditionShape()=>new JsonObject{["type"]="object",["additionalProperties"]=false,
                ["required"]=new JsonArray("name","type","value"),["properties"]=new JsonObject{
                    ["name"]=String(128),["type"]=new JsonObject{["enum"]=new JsonArray("int","bool","string")},
                    ["value"]=new JsonObject{["type"]=new JsonArray("integer","boolean","string")}}};
    public async ValueTask DisposeAsync()
    {
        lock(gate){if(disposed)return;disposed=true;RevokeLocked();}
        stop.Cancel();listener?.Dispose();
        try{await Task.WhenAll(serve,clock,launcher);}finally
        {
            // Retire only our descriptor if its exact content remains.
            try{PrivateDirectory(instances,create:false);if(new FileInfo(descriptor).LinkTarget is null&&File.Exists(descriptor)&&File.ReadAllBytes(descriptor).AsSpan().SequenceEqual(descriptorBytes))File.Delete(descriptor);}catch(Exception error) when(error is IOException or UnauthorizedAccessException){}
            if(OperatingSystem.IsLinux())try{PrivateDirectory(Path.GetDirectoryName(address)!,create:false);if(new FileInfo(address).LinkTarget is null)File.Delete(address);}catch(Exception error) when(error is IOException or UnauthorizedAccessException){}
            stop.Dispose();
        }
    }
}
