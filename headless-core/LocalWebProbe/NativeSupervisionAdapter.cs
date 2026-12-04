// Fixed owner-thread adapter using the existing native Helper, Agent and
// WorkerTasks API. It produces a diagnostic proposal only, not source edits.
internal static class NativeSupervisionAdapter
{
    internal const string Source="""
        var jsonOptions=new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        string Encode(object value)=>System.Text.Json.JsonSerializer.Serialize(value,jsonOptions);
        System.Text.Json.Nodes.JsonNode Json(string text)=>System.Text.Json.Nodes.JsonNode.Parse(text)!;
        string storage=Environment.GetEnvironmentVariable("CONFECTORY_SUPERVISION_DIR")??throw new InvalidOperationException("Private storage required");
        string project=Environment.GetEnvironmentVariable("CONFECTORY_SUPERVISION_PROJECT")??throw new InvalidOperationException("Project identity required");
        const string owner="local-owner",chief="chief";
        string helpers=calls.HelperOpen.Invoke(System.IO.Path.Combine(storage,"helpers")),session="",agent="";
        string conversation="",conversationHelper="";
        bool augment=false;
        string Template(string id,string personality,string speciality)=>new System.Text.Json.Nodes.JsonObject{["helper"]=id,["owner"]=owner,["personality"]=personality,["speciality"]=speciality,
          ["membership"]=new System.Text.Json.Nodes.JsonObject{["kind"]="project",["projectId"]=project}}.ToJsonString();
        void Reply(int sequence,bool accepted,string reason){
          var profiles=Json(calls.HelperCommand.Invoke(helpers,owner,"list","{}")).AsArray();
          var tasks=new System.Collections.Generic.List<System.Text.Json.Nodes.JsonNode>();
          var leases=new System.Collections.Generic.Dictionary<string,System.Text.Json.Nodes.JsonNode>(StringComparer.Ordinal);
          foreach(var id in Json(calls.WorkerTasksList.Invoke(session)).AsArray()){
            var task=Json(calls.WorkerTasksInspect.Invoke(session,id!.GetValue<string>()));
            if(task["status"]!.ToString()=="running")task=Json(calls.WorkerTasksPump.Invoke(session,id.GetValue<string>()));
            string team=task["ownerHelper"]!.GetValue<string>();
            if(!leases.ContainsKey(team)){
              var lease=Json(calls.WorkerTasksLease.Invoke(session,team));lease.AsObject().Remove("template");leases.Add(team,lease);
            }
            task.AsObject().Remove("request");task.AsObject().Remove("executionRequest");task.AsObject().Remove("executionKey");
            tasks.Add(task);
          }
          var orders=Json(calls.WorkerTasksChiefJournal.Invoke(session)).AsArray();
          var tail=new System.Collections.Generic.List<System.Text.Json.Nodes.JsonNode>();for(int i=Math.Max(0,orders.Count-30);i<orders.Count;i++)tail.Add(orders[i]!);
          Console.WriteLine("SUPERVISION_STATE "+Encode(new{sequence,accepted,reason,helpers=profiles,tasks,leases,orders=tail,conversation,conversationHelper,augmentAllowed=augment,counts=Json(calls.Counts.Invoke())}));
          Console.Out.Flush();
        }
        try{
          calls.HelperRecruit.Invoke(helpers,owner,Template(chief,"calm","coordination"));
          session=calls.WorkerTasksOpen.Invoke(System.IO.Path.Combine(storage,"tasks"),project,helpers,owner,chief);
          agent=calls.AgentOpen.Invoke("{\"provider\":\"deterministic-test\",\"model\":\"local-mock\"}");
          Reply(0,true,"ready");
          while(Console.ReadLine() is string line){
            var command=Json(line);int sequence=command["sequence"]!.GetValue<int>();
            string S(string name)=>command[name]?.GetValue<string>()??"";
            string action=S("action"),actor=S("actor"),team=S("team"),task=S("task"),other=S("other"),text=S("text"),extra=S("extra");
            long epoch=command["epoch"]?.GetValue<long>()??0;string directive=Guid.NewGuid().ToString("N");
            bool ok=true;string reason="accepted";
            try{
              if(action=="close"){
                calls.WorkerTasksClose.Invoke(session);session="";calls.AgentClose.Invoke(agent);agent="";calls.HelperClose.Invoke(helpers);helpers="";
                Console.WriteLine("SUPERVISION_CLOSED "+sequence);Console.Out.Flush();return 0;
              }
              if(action=="recruit"){
                if(actor!=chief)throw new UnauthorizedAccessException();
                calls.HelperRecruit.Invoke(helpers,owner,Template(team,text,extra));
              }else if(action=="assign"){
                if(Json(calls.WorkerTasksList.Invoke(session)).AsArray().Count>=32)throw new InvalidOperationException("Task limit");
                string spec=Encode(new{goal=text,stage="diagnostic",completion="exact diagnostic marker",rationale="Explicit local mock task"});
                calls.WorkerTasksAssign.Invoke(session,actor,epoch,directive,team,task,spec);
              }else if(action=="start"){
                calls.WorkerTasksStart.Invoke(session,actor,epoch,directive,task,agent,Encode(new{gate=task,chunks=new[]{"validated-","result"}}));
              }else if(action=="release"){
                var current=Json(calls.WorkerTasksInspect.Invoke(session,task));var lease=Json(calls.WorkerTasksLease.Invoke(session,current["ownerHelper"]!.GetValue<string>()));
                if(lease["controller"]!.ToString()!=actor||lease["epoch"]!.GetValue<long>()!=epoch||!lease["connected"]!.GetValue<bool>()||current["status"]!.ToString()!="running")
                  throw new UnauthorizedAccessException();
                calls.Release.Invoke(task);
              }else if(action=="verify"){
                calls.WorkerTasksFinish.Invoke(session,actor,epoch,directive,task,"marker-exact-check-passed");
              }else if(action=="reject"){
                if(Json(calls.WorkerTasksInspect.Invoke(session,task))["status"]!.ToString()!="awaiting-verification")throw new InvalidOperationException();
                calls.WorkerTasksCheckpoint.Invoke(session,actor,epoch,directive,task,Encode(new{verification="Rejected by owner; no source or data changed",blocker="Awaiting explicit verification"}));
              }else if(action=="cancel"){
                calls.WorkerTasksCancel.Invoke(session,actor,epoch,directive,task);
              }else if(action=="detach"){
                if(team==chief)throw new InvalidOperationException("Chief loss policy unsettled");
                calls.WorkerTasksDetach.Invoke(session,actor,epoch,directive,team,text);
              }else if(action=="recover"){
                if(team==chief)throw new InvalidOperationException("Chief loss policy unsettled");
                calls.WorkerTasksRecover.Invoke(session,actor,directive,team,other);
              }else if(action=="handoff"){
                if(team==chief||other!=team)throw new InvalidOperationException("Explicit original return only");
                calls.WorkerTasksHandoff.Invoke(session,actor,epoch,directive,team,other);
              }else if(action=="augment"){
                augment=calls.WorkerTasksAuthorize.Invoke(session,actor,"augment");
                if(!augment)throw new UnauthorizedAccessException();
              }else if(action=="talk"){
                string run=calls.HelperTalk.Invoke(helpers,actor,owner,agent,directive,text);
                try{
                  var result=new System.Text.StringBuilder();var wait=System.Diagnostics.Stopwatch.StartNew();
                  while(wait.ElapsedMilliseconds<3000){
                    var poll=Json(calls.AgentPoll.Invoke(run));
                    foreach(var e in poll["events"]!.AsArray())if(e!["kind"]!.ToString()=="delta")result.Append(e["text"]!.GetValue<string>());
                    if(poll["state"]!.ToString()=="completed"){conversation=result.ToString();conversationHelper=actor;break;}
                    System.Threading.Thread.Sleep(5);
                  }
                }finally{calls.AgentCloseRun.Invoke(run);}
              }else if(action!="refresh")throw new ArgumentException();
            }catch(UnauthorizedAccessException){ok=false;reason="authority refused";}
            catch(ArgumentException){ok=false;reason="invalid operation";}
            catch(InvalidOperationException){ok=false;reason="native state refused";}
            Reply(sequence,ok,reason);
          }
          return 1;
        }finally{if(session!="")calls.WorkerTasksClose.Invoke(session);if(agent!="")calls.AgentClose.Invoke(agent);if(helpers!="")calls.HelperClose.Invoke(helpers);}
        """;
}
