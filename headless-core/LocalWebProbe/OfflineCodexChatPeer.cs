using System.Text.Json;
using System.Text.Json.Nodes;

// Portable counterpart of tests/protocol/codex_owned_stdio.py's UI branch.
// Accept only text addressed to one project Helper. No real CLI discovery.
internal static partial class OfflineCodexChat
{
    internal static void Peer(string[] flags)
    {
        static void Require(bool ok){if(!ok)throw new InvalidDataException("Unexpected fixture contract");}
        static JsonNode Read(string method)
        {
            var request=JsonNode.Parse(Console.ReadLine()!)!;
            Require(request["method"]?.ToString()==method);
            return request;
        }
        static void Write(object value)=>Console.WriteLine(JsonSerializer.Serialize(value));
        static void Reply(JsonNode call,object result)=>Write(new{id=call["id"],result});
        bool signedOut=flags.FirstOrDefault()=="--signed-out";
        if(signedOut)flags=flags[1..];
        bool loop=flags.FirstOrDefault()=="--helper-loop-peer";
        if(loop)flags=flags[1..];
        Require(flags is ["app-server","--stdio","--strict-config","-c","web_search=\"disabled\"",..]);
        var disabled=flags.Select((flag,i)=>(flag,i)).Where(t=>t.flag=="--disable").ToDictionary(t=>flags[t.i+1],_=>false);
        Require(disabled.Count==25);
        string thread="owned-thread-"+Environment.ProcessId,turn="owned-turn-"+Environment.ProcessId;
        Reply(Read("initialize"),new{userAgent="confectory/"+AgentConnectionDeclarations.SupportedCodexVersion+" (OWNED FIXTURE ONLY)"});
        Read("initialized");
        Reply(Read("config/read"),new{config=new{model_provider="openai",model_providers=new{},features=disabled,
            web_search="disabled",plugins=new{},mcp_servers=new{}}});
        var account=Read("account/read");Require(account["params"]!["refreshToken"]!.GetValue<bool>()==false);
        if(signedOut){Reply(account,new{account=(object?)null,requiresOpenaiAuth=true});return;}
        Reply(account,new{account=new{type="chatgpt",email="OWNED FIXTURE, NOT A REAL ACCOUNT",planType="unknown"},requiresOpenaiAuth=true});
        Reply(Read("experimentalFeature/list"),new{data=disabled.Keys.Select(name=>new{name,enabled=false,stage="stable"}),nextCursor=(string?)null});
        Reply(Read("configRequirements/read"),new{requirements=(object?)null});
        Reply(Read("model/list"),new{data=new[]{new{id=Model,model=Model,displayName="OWNED FIXTURE ONLY",inputModalities=new[]{"text"}}},nextCursor=(string?)null});
        var start=Read("thread/start");var setup=start["params"]!;
        Require(setup["model"]?.ToString()==Model&&setup["ephemeral"]!.GetValue<bool>()&&
            setup["sandbox"]?.ToString()=="read-only"&&setup["approvalPolicy"]?.ToString()=="never"&&
            setup["environments"]!.AsArray().Count==0&&(loop||setup["dynamicTools"]!.AsArray().Count==0));
        Reply(start,new{thread=new{id=thread,environments=Array.Empty<string>()},instructionSources=Array.Empty<string>(),model=Model,modelProvider="openai"});
        if(Console.ReadLine() is not { } line)return; // verification only
        var request=JsonNode.Parse(line)!;var args=request["params"]!;
        Require(request["method"]?.ToString()=="turn/start"&&args["threadId"]?.ToString()==thread&&
            args["environments"]!.AsArray().Count==0&&!args["sandboxPolicy"]!["networkAccess"]!.GetValue<bool>());
        var content=JsonNode.Parse(args["input"]![0]!["text"]!.GetValue<string>())!;
        string helper=content["context"]!["profile"]!["helper"]!.GetValue<string>();
        string project=content["projectId"]!.GetValue<string>(),message=content["message"]!.GetValue<string>();
        Require(JsonNode.DeepEquals(content,JsonSerializer.SerializeToNode(new{kind="helper-chat",projectId=project,message,
            context=new{projectId=project,profile=new{helper}},task=(object?)null})));
        var running=new{id=turn,status="inProgress"};
        Write(new{method="turn/started",@params=new{threadId=thread,turn=running}});
        Reply(request,new{turn=running});
        if(loop)
        {
            var definitions=setup["dynamicTools"]!.AsArray();
            Require(helper=="chief"&&project=="shared"&&definitions.All(d=>
                d!["name"]!.ToString()!="workspace_helper"&&new[]{"turn","scopeId","projectId"}.All(k=>
                    !d["inputSchema"]!["properties"]!.AsObject().ContainsKey(k))));
            JsonNode Tool(string tool,int id,object arguments)
            {
                Require(definitions.Any(d=>d!["name"]!.ToString()==tool));
                Write(new{id,method="item/tool/call",@params=new{threadId=thread,turnId=turn,tool,arguments,callId="call-"+id}});
                var reply=JsonNode.Parse(Console.ReadLine()!)!;
                Require(reply["id"]!.GetValue<int>()==id&&reply["result"]!["success"]!.GetValue<bool>());
                return JsonNode.Parse(reply["result"]!["contentItems"]![0]!["text"]!.GetValue<string>())!;
            }
            var listing=Tool("workspace_list",501,new{});
            string entry=listing["blankPanel"]?["entry"]?.ToString()??"";
            if(message=="점수와 버튼을 유지하고 A키로 준비 상태를 전환하게 해 줘")
            {
                var widget=listing["widget"]!;
                Require(widget["states"]!.AsArray().Count==1&&widget["controls"]!.AsArray().Count==2&&
                    widget["add"]!["keys"]!.AsArray().Any(k=>k!.ToString()=="KeyA"));
                var follow=Tool("workspace_stage_binding",503,new{revision=listing["revision"]!.GetValue<int>(),root=widget["root"]!.ToString(),
                    id="Toggle",label="준비 전환",key="KeyA",y=widget["add"]!["freeY"]![0]!.GetValue<int>(),state="Ready",type="bool",initial=false,
                    function="Flip",input="ready",expression="!ready"});
                Require(follow["task"]!=null);
                message="기존 화면에 전환 버튼 제안 완료";
            }
            else
            if(message=="응답 전에 종료")return; // no completion, no proposal
            else if(message is "화면 제안 뒤 연결 끊기" or "두 점 더하기와 세 배 버튼이 있는 게임을 만들어 줘")
            {
                bool drop=message=="화면 제안 뒤 연결 끊기";
                Require(listing["blankPanel"]?["widgetInputs"]?.ToString().Contains("literals")==true&&
                    definitions.Single(d=>d!["name"]!.ToString()=="workspace_stage_widget")!["inputSchema"]!["properties"]!["buttons"]!["items"]!["properties"]!["literals"]!["maxItems"]!.GetValue<int>()==3);
                var proposal=Tool("workspace_stage_widget",502,new{revision=0,entry,screen="Preview",state=drop?"Count":"Points",type="int",initial=2,
                    buttons=new[]{new{id="Left",key="Enter",label="가산",function="Boost",input="amount",expression="amount + 2"},
                        new{id="Right",key="Space",label="곱셈",function="Triple",input="n",expression="n * 3"}}});
                Require(proposal["task"]!=null);
                if(drop)return; // lose completion after the engine has accepted the proposal
                message="게임 화면 제안 완료";
            }
            else
            {
                Require(message=="빈 프로젝트의 진입점을 알려줘");
                message=entry;
            }
        }
        if(message=="ui-hold")
        {
            Write(new{method="item/agentMessage/delta",@params=new{threadId=thread,turnId=turn,itemId="answer",delta="fixture waiting"}});
            var stop=Read("turn/interrupt")["params"]!;
            Require(stop["turnId"]?.ToString()==turn&&stop["threadId"]?.ToString()==thread);
            return;
        }
        Write(new{method="item/completed",@params=new{threadId=thread,turnId=turn,
            item=new{id="answer",type="agentMessage",text="Codex fixture / "+helper+" / "+message}}});
        Write(new{method="turn/completed",@params=new{threadId=thread,turn=new{id=turn,status="completed"}}});
    }
}
