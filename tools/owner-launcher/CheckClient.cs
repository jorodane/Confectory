using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
static class CheckClient {
 public static async Task<int> Run(string tools,string instances,bool lab){
  Console.WriteLine("Isolated | local protocol check, NO AI. Requires the matching Home and explicit grant.");
  if(!Directory.Exists(instances)){Console.WriteLine(lab?"Open Lab first":"Open Practice first");return 2;}
  var psi=new ProcessStartInfo(Package.DotNet){WorkingDirectory=Package.ChildDirectory,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,ArgumentList={Path.Join(tools,"Confectory.Mcp.dll"),"--instances",instances}};
  using var adapter=Process.Start(psi)!;
  int i=0;
  async Task<JsonNode> Call(string method,object arg){
   await adapter.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{jsonrpc="2.0",id=++i,method,@params=arg}));
   while(true){
    var reply=JsonNode.Parse(await adapter.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(25))??throw new IOException())!;
    if(reply["id"]?.GetValue<int>()==i)return reply["result"]??throw new IOException("No result");
   }
  }
  async Task<JsonNode> Tool(string name,object arg){
   var data=await Call("tools/call",new{name,arguments=arg});
   var body=data["content"]![0]!["text"]!.GetValue<string>();
   if(data["isError"]!.GetValue<bool>())throw new InvalidOperationException(name+" refused: "+body);
   return JsonNode.Parse(body)!;
  }
  try{
   await Call("initialize",new{protocolVersion="2025-06-18",capabilities=new{},clientInfo=new{name="r12-local-check",version="1"}});
   await adapter.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{jsonrpc="2.0",method="notifications/initialized"}));
   var list=(await Tool("confectory_instances",new{}))["instances"]!.AsArray();
   if(list.Count!=1)throw new InvalidOperationException("One matching Home required");
   await Tool("confectory_connect",new{instanceId=list.Single()!["instanceId"]!.ToString()});
   const string projectId="shared",field="body:common";
   string function=lab?"Integrated.App::Bonus":"Blank.Panel::Boost",provider=lab?"Integrated.App::BonusBody":function+"_Body",owner=lab?"Integrated.App::Actionowner":function;
   string target=lab?"portable":OperatingSystem.IsWindows()?"windows":"linux";
   string scopeId="",task="",actionId="",pairCode="",requestId="";
   Task<JsonNode> Stage(object action)=>Tool("workspace_stage",new{scopeId,projectId,action});
   Task<JsonNode> Read()=>Tool("workspace_changes",new{scopeId,projectId,actionId});
   while(true){
    Console.WriteLine(lab?"Command: status propose register view chat read pair restored quit":"Command: status propose packs bind register invoke read quit");
    string cmd=Console.ReadLine()?.Trim()??"quit";if(cmd=="quit")return 0;
    try{
     var status=await Tool("confectory_status",new{});
     var s=status["scope"]?["id"]?.ToString();
     if(s==null){Console.WriteLine("Grant access in Home first.");continue;}
     if(scopeId!=""&&scopeId!=s){Console.WriteLine("Scope changed. Restart this client.");return 2;}
     scopeId=s;
     const string offset="Confectory.IntegerOffset",scale="Confectory.IntegerScale";
     switch(cmd){
      case "packs" when !lab:{
       async Task<object> Need(string pack){
        var offer=await Tool("workspace_list",new{scopeId,projectId,packs=true,pack,target});
        if(offer["revision"]?.ToString()!="1"||offer["proof"]==null)
            throw new InvalidOperationException("Approve the fresh panel first. Check current grants.");
        var f=offer["functions"]!.AsArray().Single(x=>x!["id"]!.ToString()==pack+"::Apply")!;
        return new{pack,version=offer["version"],proof=offer["proof"],target,function=f["id"]};
       }
       var needs=new[]{await Need(offset),await Need(scale)};
       var pending=await Tool("workspace_request_pack",new{scopeId,projectId,revision=1,needs});
       Console.WriteLine("Pack request "+pending["ticket"]+" - refresh Home and check both packs.");break;
      }
      case "bind" when !lab:{
       var catalog=await Tool("workspace_list",new{scopeId,projectId});
       if(catalog["revision"]?.ToString()!="2")throw new InvalidOperationException("Approve both packs on the new panel first.");
       var spec=catalog["widget"]!;
       const string board="Blank.Panel::Widget__Board";
       object Bind(string side,string pack,string pin,int literal){
        var b=spec["controls"]!.AsArray().Single(x=>x!["id"]!.ToString()==board+"__"+side)!;
        var f=spec["functions"]!.AsArray().Single(x=>x!["id"]!.ToString()==pack+"::Apply")!;
        return new{id=b["id"],field="Action",version=b["version"],value=new Dictionary<string,object>{
         {"$ref",f["id"]!},{"signature",f["signature"]!},{"packVersion",f["packVersion"]!},
         {"arguments",new object[]{new{name="amount",source=board},new{name=pin,literal}}},{"result",board}}};
       }
       var changes=new[]{Bind("Left",offset,"step",2),Bind("Right",scale,"factor",0)};
       var result=await Tool("workspace_stage",new{scopeId,projectId,revision=2,changes});
       Console.WriteLine("Bindings proposed "+result["task"]+" - review both changes in Home.");break;
      }
      case "status":
       var cat=await Tool("workspace_list",new{scopeId,projectId});
       Console.WriteLine("Connected. Blank panel: "+(cat["blankPanel"]!=null)+" revision="+cat["revision"]);break;
      case "propose" when task=="":
       JsonNode receipt;
       if(lab){
        var impl=await Tool("workspace_inspect",new{scopeId,projectId,id=provider});
        var rule=impl["fields"]!.AsArray().Single(x=>x!["field"]!.ToString()==field)!["returnExpression"]!;
        int version=(await Tool("workspace_read",new{scopeId,projectId,id=provider,field}))["version"]!.GetValue<int>();
        var value=new{kind=rule["kind"],function,contractHash=rule["contractHash"],implementationHash=rule["implementationHash"],expression="eligible && units >= 3 ? units * 5 + 7 : 0"};
        receipt=await Tool("workspace_stage",new{scopeId,projectId,changes=new[]{new{id=provider,field,version,value}}});
       }else{
        var info=(await Tool("workspace_list",new{scopeId,projectId}))["blankPanel"];
        if(info?["entry"]?.ToString()!="Blank.Panel::Entry")throw new InvalidOperationException("A fresh writable Practice project required");
        if(info["editableDocument"]?.ToString()!="workspace_stage_widget"||
           info["widgetInputs"]?.ToString().Contains("literals")!=true)throw new InvalidOperationException("Editable widget inputs unavailable");
        receipt=await Tool("workspace_stage_widget",new{scopeId,projectId,revision=0,entry=info["entry"],screen="Board",state="Points",type="int",initial=0,
         buttons=new object[]{new{id="Left",key="Enter",label="획득",function="Boost",input="amount",expression="amount + step",literals=new[]{new{name="step",literal=2}}},
            new{id="Right",key="Space",label="초기화",function="Reset",input="n",expression="n * 0"}}});
       }
       task=receipt["task"]!.ToString();Console.WriteLine("Proposed only. Review in Home, then approved "+target+" Build or Run. Keep this client open.");break;
      case "register" when task!=""&&actionId=="":
       actionId=(await Stage(new{operation="register",task,revision=1,target,owner,function,provider}))["actionId"]!.ToString();
       Console.WriteLine("Registered "+function);break;
      case "invoke" when !lab&&actionId!="":
       requestId=(await Stage(new{operation="invoke",actionId,inputs=new{amount=4,step=2}}))["requestId"]!.ToString();Console.WriteLine("Requested Boost(4,2). Review and approve in the owner window.");break;
      case "read" when actionId!="":
       if(lab)Console.WriteLine("Published snapshot: "+((await Read())["chat"]?["snapshot"]?.ToJsonString()??"none"));
       else if(requestId!=""){var r=await Tool("workspace_changes",new{scopeId,projectId,actionId,requestId});Console.WriteLine("Boost(4,2) "+r["status"]+" value="+r["value"]);}
       break;
      case "view" when lab&&actionId!="":
       var source=(await Tool("workspace_inspect",new{scopeId,projectId,id="Integrated.App::Sourceview"}))["projectView"]!;
       await Stage(new{operation="registerView",actionId,example=source["target"],schema="Integrated.App::PairSchema",title="수량 계산기",layout=source["renderer"],button="계산",caption="Name",output="Count",controls=new object[]{new{name="eligible",label="계산 허용"},new{name="units",label="개수",field="Count"}}});
       Console.WriteLine("View ready");break;
      case "chat" when lab&&actionId!="":
       var bind=(await Read())["chat"]?["binding"]??throw new InvalidOperationException("Bind the Action in Helper first");
       await Stage(new{operation="setChat",actionId,binding=bind,version=0,title="계산 도구",button="계산",result="합계",controls=new[]{new{name="units",label="수량",kind="integer"},new{name="eligible",label="대상",kind="choice"}}});
       Console.WriteLine("Chat controls ready");break;
      case "pair" when lab&&actionId=="":
       pairCode=(await Stage(new{operation="requestPair"}))["pairCode"]!.ToString();Console.WriteLine("Pair "+pairCode);break;
      case "restored" when lab&&pairCode!="":
       var links=(await Tool("workspace_changes",new{scopeId,projectId,pairCode}))["tools"]!.AsArray();
       actionId=links.Single()!["actionId"]!.ToString();Console.WriteLine("Restored "+links.Single()!["function"]+" views="+(await Read())["views"]!.AsArray().Count);break;
      default:Console.WriteLine("Check command and order.");break;
     }
    }catch(Exception e){Console.WriteLine("Not completed. Check Home and permissions. "+e.Message);}
   }
  }finally{adapter.StandardInput.Close();await adapter.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));}
 }
}
