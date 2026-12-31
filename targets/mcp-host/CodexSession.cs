using System.Text.Json;
using System.Text.Json.Nodes;

// An owner-launched external client. The normal stdio server and Home never
// start a provider. This mode uses the same Adapter, not a second editor API.
internal static partial class CodexSession
{
    static readonly CancellationTokenSource Stop=new();
    static Adapter adapter=null!;
    static bool home;
    static string? pinned;
    static void CheckInstallation()
    {
        if(pinned==null)return;
        var settings=JsonNode.Parse(config)!;
        var file=new FileInfo(Str(settings,"executable"));
        Require(file.Exists&&file.LinkTarget==null&&file.Length is >0 and <=536870912);
        foreach(var root in new[]{file.Directory,new DirectoryInfo(Str(settings,"managedHome"))})
            for(var dir=root;dir!=null;dir=dir.Parent)
                Require(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)==0);
        using var input=file.OpenRead();
        Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)).ToLowerInvariant()==pinned);
    }
    static async Task ParentLease()
    {
        try{_=await Console.OpenStandardInput().ReadAsync(new byte[1]);}
        finally{Stop.Cancel();}
    }
    static async Task<bool> Decide(string step,CancellationToken token,string? turn=null)
    {
        string decision=Guid.NewGuid().ToString("N");
        var request=Obj(new{operation="wait",step,decision});
        if(turn!=null)request.Add("turn",turn);
        while(true)
        {
            var reply=await Channel(request,token);
            if(Str(reply,"kind")=="idle")continue;
            if(step=="bind")return Str(reply,"kind")=="bound";
            Require(Str(reply,"kind")=="decision"&&Str(reply,"decision")==decision);
            return reply["allow"]!.GetValue<bool>();
        }
    }
    static async Task Report(string result,CancellationToken token)
    {
        if(home)Require((await Channel(new{operation="report",result},token))["accepted"]!.GetValue<bool>());
    }
    static string project="",helper="",scope="",config="";
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    static string Str(JsonNode node,string field)=>node[field]!.GetValue<string>();
    static JsonObject Obj(object value)=>JsonSerializer.SerializeToNode(value,Json)!.AsObject();
    static void Require(bool ok){if(!ok)throw new InvalidDataException();}
    static async Task<bool> Consent(string message,string keyword,CancellationToken token)
    {
        Console.WriteLine(message+" ["+keyword+"]");
        return await Task.Run(Console.ReadLine,token).WaitAsync(token)==keyword;
    }
    static async Task<JsonNode> Call(string name,JsonObject args,CancellationToken token,string? id=null)
    {
        token.ThrowIfCancellationRequested();
        if(name.StartsWith("workspace_",StringComparison.Ordinal))
        {
            args.Add("scopeId",scope);args.Add("projectId",project);
        }
        var reply=await adapter.Call(name,args,id??Guid.NewGuid().ToString("N"),token);
        Require(reply["isError"]?.GetValue<bool>()==false);
        return JsonNode.Parse(Str(reply["content"]![0]!,"text"))!;
    }
    static Task<JsonNode> Channel(object args,CancellationToken token)=>Call("workspace_helper",Obj(args),token);
    static async Task<JsonNode> Session(CancellationToken token)
    {
        var status=await Channel(new{operation="session"},token);
        Require(Str(status,"projectId")==project&&Str(status,"helper")==helper);
        return status;
    }
    sealed record Grant(string Turn,string Definitions,HashSet<string> Names,CancellationToken Token)
    {
        public string Scope()=>JsonSerializer.Serialize(new{projectId=project});
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,Grant> grants=new();
    static Grant Active(string id)
    {
        var grant=grants[id];grant.Token.ThrowIfCancellationRequested();return grant;
    }
    static string InvokeTool(string capability,string call,string name,string arguments)
    {
        var grant=Active(capability);
        Require(grant.Names.Contains(name));
        var args=JsonNode.Parse(arguments)!.AsObject();
        Require(!args.ContainsKey("action"));
        args.Add("turn",grant.Turn);
        var result=Call(name,args,grant.Token,call).GetAwaiter().GetResult();
        Active(capability);
        return result.ToJsonString();
    }
    static async Task<Grant> Discover(string turn,CancellationToken token)
    {
        var definitions=new JsonArray();
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in await adapter.Tools(token))
        {
            string name=Str(row!,"name");
            if(!name.StartsWith("workspace_",StringComparison.Ordinal)||name=="workspace_helper")continue;
            var schema=row!["inputSchema"]!.DeepClone().AsObject();
            foreach(string field in new[]{"turn","scopeId","projectId"})
            {
                Require(schema["properties"]!.AsObject().Remove(field));
                var required=schema["required"]!.AsArray();
                required.Remove(required.Single(x=>x!.GetValue<string>()==field));
            }
            names.Add(name);
            definitions.Add(Obj(new{name,description=Str(row,"description"),parameters=schema}));
        }
        Require(names.Contains("workspace_list"));
        return new(turn,definitions.ToJsonString(),names,token);
    }
    static async Task Check(CancellationToken token)
    {
        Require(home?await Decide("check",token):await Consent("선택한 Codex 설치 실행, 기존 로그인 메타데이터·구성 확인 및 관리 폴더 사용 허용","CHECK",token));
        CheckInstallation();
        Verification(config,"start",JsonSerializer.Serialize(new{checkProcessApproved=true,checkAccountApproved=true,
            checkConfigurationApproved=true,checkStorageApproved=true}));
        while(true)
        {
            await Task.Delay(50,token);
            var status=JsonNode.Parse(Verification(config,"status","{}"))!;
            if(status["state"]?.ToString()=="verified")break;
            if(status["state"]?.ToString()!="checking")
            {
                await Report(status["code"]?.ToString() switch{
                    "provider-auth-required"=>"login","provider-auth-mode-unsupported"=>"auth-mode",
                    "provider-version-unverified" or "provider-version-unsupported"=>"unsupported",_=>"blocked"},token);
                Console.Error.WriteLine(status["code"]?.ToString() switch{
                    "provider-auth-required"=>"선택한 CODEX_HOME에 로그인이 없습니다. 공식 CLI에서 직접 로그인하세요.",
                    "provider-auth-mode-unsupported"=>"기존 ChatGPT 로그인이 필요합니다.",
                    "provider-version-unverified"=>"이 설치 버전은 현재 프로필에서 검증되지 않았습니다.",
                    _=>"Codex 확인 실패 · 공식 CLI 로그인, 설치 버전, 모델 및 구성 확인 필요"
                });
                throw new InvalidOperationException();
            }
        }
        CheckInstallation();
        await Report("verified",token);
        Console.WriteLine("설치·계정 메타데이터 확인 완료 · 운영 서비스 인증은 별도입니다.");
    }
    // Hold an independent, read-only lease during consent and model activity.
    // Disconnection/revocation cancels the owned turn, never reissues it.
    static async Task Watch(string turn,CancellationTokenSource lifetime)
    {
        try
        {
            while(!lifetime.IsCancellationRequested)
                Require(Str(await Channel(new{operation="wait",turn,after=0,seconds=60},lifetime.Token),"kind")=="idle");
        }
        finally{lifetime.Cancel();}
    }
    static async Task<string> Answer(JsonNode message)
    {
        string turn=Str(message,"turn"),execution=Guid.NewGuid().ToString("N");
        using var life=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
        var guard=Watch(turn,life);
        bool opened=false,complete=false;
        try
        {
            var grant=await Discover(turn,life.Token);
            if(!home)Console.WriteLine(JsonSerializer.Serialize(new{project,helper,turn,message=message["message"],tools=grant.Names},
                new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.BasicLatin,System.Text.Unicode.UnicodeRanges.HangulSyllables)}));
            if(JsonNode.Parse(Verification(config,"status","{}"))!["state"]?.ToString()!="verified")
                await Check(life.Token);
            if(!(home?await Decide("send",life.Token,turn):await Consent("이 요청의 내용과 허용 도구 결과 전송, 사용량 발생 및 위 설치·계정·구성·저장소 사용 승인 (취소 CANCEL)","SEND",life.Token)))
                return "클라이언트에서 요청 전송을 취소했습니다.";
            var status=await Session(life.Token);
            Require(Str(status,"turn")==turn&&Str(status,"phase")=="processing");
            CheckInstallation();
            var authorization=JsonNode.Parse(Authorize(Permission(config),project,JsonSerializer.Serialize(new{
                contentApproved=true,usageApproved=true,processApproved=true,managedCredentialApproved=true,
                managedConfigurationApproved=true,managedStorageApproved=true})));
            Require(grants.TryAdd(execution,grant));
            opened=true;
            Provider(config,execution,"open",JsonSerializer.Serialize(new{kind="helper-chat",message=Str(message,"message"),
                context=new{projectId=project,profile=new{helper}},toolCapability=execution,authorization}));
            var reply=new System.Text.StringBuilder();
            while(true)
            {
                life.Token.ThrowIfCancellationRequested();
                var update=JsonNode.Parse(Provider(config,execution,"next",""))!;
                switch(update["kind"]?.ToString())
                {
                    case "wait": await Task.Delay(30,life.Token);break;
                    case "delta": reply.Append(Str(update,"text"));Require(reply.Length<=2048);break;
                    case "completed" when reply.Length>0:complete=true;return reply.ToString();
                    default:throw new InvalidOperationException();
                }
            }
        }
        finally
        {
            grants.TryRemove(execution,out _);
            life.Cancel();
            try{await guard;}catch(OperationCanceledException){}
            finally
            {
                if(opened)
                {
                    if(!complete)Provider(config,execution,"cancel","");
                    Provider(config,execution,"close","");
                }
            }
        }
    }
    static string Summary(JsonNode status)
    {
        var rows=status["tasks"]!.AsArray();
        if(rows.Count==0)return "확인된 제안 없음 · 처리 여부 미확정. 재실행하지 않았습니다.";
        return string.Join("\n",rows.Select(t=>{
            var receipt=t!["approvedResult"];
            return Str(t,"task")+" · "+(t["confirmedRevision"] is {} r?"확정 r"+r:
                t["rejected"]!.GetValue<bool>()?"반려":"확정 미확인")+
                (receipt==null?" · 종료 결과 없음":" · "+Str(receipt,"operation")+" "+Str(receipt,"status")+" r"+receipt["revision"]);
        }));
    }
    static async Task<string> Finish(JsonNode status,CancellationToken token)
    {
        string phase=Str(status,"phase");
        if(home)Require(await Decide("finish",token,Str(status,"turn")));
        // A user may finish immediately or explicitly wait for the next
        // exact proposal event. No credential or original content replay.
        while(!home)
        {
            Console.WriteLine("확인된 상태로 마치려면 FINISH, 제안 결과를 기다리려면 WAIT <task> [FINISH]");
            string? command=await Task.Run(Console.ReadLine,token).WaitAsync(token);
            if(command=="FINISH")break;
            if(command==null||!command.StartsWith("WAIT ",StringComparison.Ordinal))throw new InvalidOperationException();
            string task=command[5..],turn=Str(status,"turn");
            int change=status["tasks"]!.AsArray().Single(t=>Str(t!,"task")==task)!["change"]!.GetValue<int>();
            var update=await Channel(new{operation="wait",turn,task,after=change,seconds=60},token);
            Require(Str(update,"kind") is "idle" or "update");
            status=await Session(token);
            Require(Str(status,"turn")==turn&&Str(status,"phase")==phase);
            Console.WriteLine(Summary(status));
        }
        var current=await Session(token);
        Require(Str(status,"turn")==Str(current,"turn"));
        string text=Summary(current);
        return text.Length<=2048?text:"여러 제안이 있습니다. Home에서 각 제안과 해당 리비전의 결과를 확인하세요.";
    }
    static async Task Loop(CancellationToken token)
    {
        var status=await Session(token);
        int after=status["sequence"]!.GetValue<int>();
        if(status["tasks"]!.AsArray().Count>0)Console.WriteLine(Summary(status));
        switch(Str(status,"phase"))
        {
            case "interrupted":
                Console.WriteLine("RECOVERY "+status.ToJsonString());
                var summary=await Finish(status,token);
                await Channel(new{operation="reply",turn=Str(status,"turn"),text=summary},token);
                break;
            case "queued":after--;break;
            case "ready":case "answered":break;
            default:throw new InvalidOperationException();
        }
        while(true)
        {
            var next=await Channel(new{operation="wait",after,seconds=60},token);
            if(Str(next,"kind")=="idle")continue;
            Require(Str(next,"kind")=="message"&&Str(next,"helper")==helper&&Str(next,"projectId")==project&&
                next["sequence"]!.GetValue<int>()==after+1);
            var text=await Answer(next);
            var final=await Session(token);
            Require(Str(final,"turn")==Str(next,"turn")&&Str(final,"phase")=="processing");
            if(final["tasks"]!.AsArray().Count>0)
            {
                Console.WriteLine(Summary(final));
                string outcome=await Finish(final,token);
                if(text.Length+outcome.Length+2<=2048)text+="\n\n"+outcome;
            }
            var result=await Channel(new{operation="reply",turn=Str(next,"turn"),text},token);
            Require(result["delivered"]!.GetValue<bool>()&&result["sequence"]!.GetValue<int>()==after+1);
            after++;
        }
    }
    internal static async Task<int> Run(string[] args)
    {
        home=args[0] is "--codex-home" or "--codex-saved";
        if(args[0]=="--codex-saved")
        {
            if(args.Length!=9||!Console.IsInputRedirected||args[^1].Length!=64)return 2;
            pinned=args[^1];args=args[..^1];
            _=Task.Run(ParentLease);
        }
        if(args is not [_,var directory,var instance,var projectId,var actor,var executable,var managedHome,var model]||
            !Path.IsPathFullyQualified(managedHome)||!Path.IsPathFullyQualified(directory)||!Path.IsPathFullyQualified(executable)||!home&&(!File.Exists(executable)||!Directory.Exists(managedHome)))
        {
            Console.Error.WriteLine("Codex 연결 없음 · --codex-helper <instances> <instanceId> <projectId> <helper> <CLI absolute path> <CODEX_HOME> <model>");
            return 2;
        }
        Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;Stop.Cancel();};
        project=projectId;helper=actor;adapter=new Adapter(directory,true);
        config=JsonSerializer.Serialize(new{provider="codex",protocol="app-server-stdio",model,credentialReference="codex:managed",executable,managedHome});
        try
        {
            var token=Stop.Token;
            var engine=await Call("confectory_connect",Obj(new{instanceId=instance}),token);
            Require(Str(engine["scope"]!,"projectId")==project);
            scope=Str(engine["scope"]!,"id");
            Console.WriteLine(JsonSerializer.Serialize(new{instance,project,helper,executable,managedHome,model}));
            string installation=!File.Exists(executable)?"missing":!Directory.Exists(managedHome)?"no-home":"found";
            if(!home)await Check(token);
            var pair=home?await Channel(new{operation="pair",model,helper,installation},token):
                await Channel(new{operation="pair"},token);
            Console.WriteLine("PAIR "+Str(pair,"code"));
            if(home)
            {
                Require(await Decide("bind",token)&&installation=="found");
                await Session(token);
                await Check(token);
            }
            else Require(await Consent("Home의 같은 Helper에서 코드 승인 후 대기 시작","START",token));
            await Loop(token);
            return 0;
        }
        catch
        {
            if(home&&!Stop.IsCancellationRequested)
                try{await Report("provider-error",CancellationToken.None);}catch{}
            Console.Error.WriteLine("연결 중지 · 권한·로그인·확인 기한 및 Home 상태를 확인하세요. 자동 재시도 없음.");
            return 1;
        }
        finally
        {
            try{await Call("confectory_disconnect",new(),CancellationToken.None);}catch{}
            try{Verification(config,"close","{}");}catch{Console.Error.WriteLine("검증 세션 종료 상태 미확인");}
        }
    }
}
