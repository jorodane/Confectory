// Fixed owner-thread adapter using the existing native Helper, Agent and
// WorkerTasks/Augment APIs. Typed scalar proposals and read-only narrative
// cards never write project source or directly mutate the confirmed journal.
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
        string conversation="",conversationHelper="";int conversationSequence=-1;
        System.Text.Json.Nodes.JsonNode? conversationContext=null;
        bool augment=false;string augmentView="";
        System.Text.Json.Nodes.JsonNode? augmentBasis=null;
        string projectionRoot=System.IO.Path.Combine(Environment.GetEnvironmentVariable("CONFECTORY_SUPERVISION_WORK")!,"augmentation-projection");
        void SetProjection(System.Text.Json.Nodes.JsonNode basis){
          augmentBasis=basis.DeepClone();
          // Canonical source-free selected metadata only. The project
          // global revision is not part of the scoped field hash.
          string text=Encode(new{id=basis["id"],field=basis["field"],type=basis["type"],version=basis["version"],before=basis["before"]});
          System.IO.Directory.CreateDirectory(projectionRoot);
          System.IO.File.WriteAllText(System.IO.Path.Combine(projectionRoot,"projection.json"),text);
          AppDomain.CurrentDomain.SetData("Example.Supervision.Project",project);
          AppDomain.CurrentDomain.SetData("Example.Supervision.ProjectionRoot",projectionRoot);
          AppDomain.CurrentDomain.SetData("Example.Supervision.ProjectionText",text);
        }
        string Template(string id,string personality,string speciality)=>new System.Text.Json.Nodes.JsonObject{["helper"]=id,["owner"]=owner,["personality"]=personality,["speciality"]=speciality,
          ["membership"]=new System.Text.Json.Nodes.JsonObject{["kind"]="project",["projectId"]=project}}.ToJsonString();
        System.Text.Json.Nodes.JsonNode Context(string helper){
          var context=Json(calls.HelperProjectContext.Invoke(helpers,helper,owner,project,false));
          if(context["projectId"]?.ToString()!=project||context["legacyMemoryExcluded"]?.GetValue<bool>()!=true)
            throw new InvalidOperationException("Exact project memory scope required");
          var memory=context["memory"]!.AsArray();
          foreach(var entry in memory)
            if(entry?["scope"]?.ToString()!="project"||entry["projectId"]?.ToString()!=project)throw new InvalidOperationException("Foreign memory refused");
          while(memory.Count>16)memory.RemoveAt(0);
          while(memory.Count>0&&context.ToJsonString().Length>32000)memory.RemoveAt(0);
          return context;
        }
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
          object? augmentation=null;
          if(augmentView!=""){
            var snapshot=Json(calls.AugmentSnapshot.Invoke(augmentView));
            augmentation=new{current=snapshot["current"],cards=snapshot["cards"],selections=snapshot["selections"]!.AsObject().Count};
          }
          Console.WriteLine("SUPERVISION_STATE "+Encode(new{sequence,accepted,reason,helpers=profiles,tasks,leases,orders=tail,conversation,conversationHelper,conversationSequence,conversationContext,augmentAllowed=augment,augmentBasis,augmentation,counts=Json(calls.Counts.Invoke())}));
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
                if(augmentView!=""){calls.AugmentClose.Invoke(augmentView);augmentView="";}
                calls.WorkerTasksClose.Invoke(session);session="";calls.AgentClose.Invoke(agent);agent="";calls.HelperClose.Invoke(helpers);helpers="";
                Console.WriteLine("SUPERVISION_CLOSED "+sequence);Console.Out.Flush();return 0;
              }
              if(action=="recruit"){
                if(actor!=chief)throw new UnauthorizedAccessException();
                calls.HelperRecruit.Invoke(helpers,owner,Template(team,text,extra));
              }else if(action=="assign"||action=="assign-proposal"||action=="assign-source"||action=="assign-compound"||action=="assign-group"){
                if(Json(calls.WorkerTasksList.Invoke(session)).AsArray().Count>=32)throw new InvalidOperationException("Task limit");
                string spec=action=="assign-source"?Encode(new{goal=text,stage="authored source and public outline",completion="exact confirmed worker source and projection",rationale="Explicit local literal-return authoring recipe",workerTarget=command["basis"]}):action=="assign-compound"?Encode(new{goal=text,stage="dependency-coupled compound removal",completion="exact confirmed worker compound removal",rationale="Whole native compound and child dependencies",workerTarget=command["basis"]}):action=="assign-proposal"?Encode(new{goal=text,stage="typed scalar proposal",completion="exact confirmed worker scalar delta",
                  rationale="Explicit local mock Worker; no source edit",workerTarget=command["basis"]}):action=="assign-group"?Encode(new{goal=text,stage="typed independent group proposal",completion="exact confirmed worker group delta",rationale="Explicit local mock Worker; independent fields",workerTargets=command["group"]}):Encode(new{goal=text,stage="diagnostic",completion="exact diagnostic marker",rationale="Explicit local mock task"});
                calls.WorkerTasksAssign.Invoke(session,actor,epoch,directive,team,task,spec);
              }else if(action=="start"){
                var record=Json(calls.WorkerTasksInspect.Invoke(session,task));
                string[] chunks=new[]{"validated-","result"};
                object Candidate(System.Text.Json.Nodes.JsonNode basis){
                  var before=basis["before"]!;return basis["type"]!.ToString() switch{
                    "int" => checked(before.GetValue<int>()+1),"bool"=>!before.GetValue<bool>(),"string"=>before.GetValue<string>()+" [worker]",
                    "compound"=>false,
                    "source"=>"return "+checked(int.Parse(System.Text.RegularExpressions.Regex.Match(before.GetValue<string>(),@"\A\s*return\s+(0|-?[1-9][0-9]*)\s*;\s*\z").Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture)+1).ToString(System.Globalization.CultureInfo.InvariantCulture)+";",
                    _=>throw new InvalidOperationException()};
                  }
                if(record["specification"]?["workerTarget"] is { } basis){
                  var after=Candidate(basis);
                  if(basis["type"]!.ToString()=="source"){
                    var proof=basis["source"]!;string Hash(string value)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
                    string bodyHash=Hash((string)after);
                    object Node(string kind,string label,string position,object[] children)=>new{kind,label,callee=(string?)null,nodeID=Hash(bodyHash+"|"+position).Substring(0,24),certainty="syntax only; behavior unverified",children};
                    var projection=new{function=proof["function"],implementation=proof["implementation"],variant=proof["variant"],sourceVersion=basis["version"]!.GetValue<long>()+1,sourceRevision=0L,
                      bodyHash,contractHash=proof["contractHash"],implementationHash=proof["implementationHash"],status="syntax-projected",
                      claims=new{level="syntactic-outline",semanticReview="not-performed",behaviorValidated=false},
                      unknowns=new[]{"callee effects and dynamic dispatch","alias/data flow","termination and determinism","concurrency and cancellation correctness","pre/postcondition satisfaction"},
                      diagnosticCodes=Array.Empty<string>(),tree=Node("block","sequence","root",new[]{Node("return","return","root/0",Array.Empty<object>())}),truncated=false};
                    chunks=new[]{Encode(new{target=basis,after,projection})};
                  }else chunks=new[]{Encode(new{target=basis,after})};
                }
                else if(record["specification"]?["workerTargets"] is { } group)
                  chunks=new[]{Encode(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(group.AsArray(),target=>new{target,after=Candidate(target!)})))};
                calls.WorkerTasksStart.Invoke(session,actor,epoch,directive,task,agent,Encode(new{gate=task,chunks,context=Context(record["ownerHelper"]!.GetValue<string>())}));
              }else if(action=="release"){
                var current=Json(calls.WorkerTasksInspect.Invoke(session,task));var lease=Json(calls.WorkerTasksLease.Invoke(session,current["ownerHelper"]!.GetValue<string>()));
                if(lease["controller"]!.ToString()!=actor||lease["epoch"]!.GetValue<long>()!=epoch||!lease["connected"]!.GetValue<bool>()||current["status"]!.ToString()!="running")
                  throw new UnauthorizedAccessException();
                calls.Release.Invoke(task);
              }else if(action=="verify"||action=="verify-proposal"){
                string evidence=action=="verify-proposal"?"confirmed:"+command["verifiedRevision"]!.GetValue<long>().ToString(System.Globalization.CultureInfo.InvariantCulture):"marker-exact-check-passed";
                calls.WorkerTasksFinish.Invoke(session,actor,epoch,directive,task,evidence);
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
              }else if(action=="augment-open"||action=="augment-reroll"||action=="augment-select"||action=="augment-skip"){
                if(!calls.WorkerTasksAuthorize.Invoke(session,actor,"augment"))throw new UnauthorizedAccessException();
                if(action=="augment-open"){
                  if(augmentView!=""){calls.AugmentClose.Invoke(augmentView);augmentView="";}
                  var basis=command["basis"]!;SetProjection(basis);
                  augmentView=calls.AugmentOpen.Invoke(System.IO.Path.Combine(storage,"augment"),project,session,"revision-projection",actor,
                    new[]{basis["id"]!.GetValue<string>()},new[]{basis["field"]!.GetValue<string>()});
                }else{
                  if(augmentView==""||augmentBasis is null)throw new InvalidOperationException();
                  if(action=="augment-reroll"||action=="augment-select"){
                    var basis=command["basis"]!;
                    if(basis["id"]!.ToString()!=augmentBasis["id"]!.ToString()||basis["field"]!.ToString()!=augmentBasis["field"]!.ToString())
                      throw new InvalidOperationException("Projection scope differs");
                    SetProjection(basis);
                    if(action=="augment-reroll")calls.AugmentReroll.Invoke(augmentView,actor,directive,text);
                    else{
                      if(Json(calls.WorkerTasksList.Invoke(session)).AsArray().Count>=32)throw new InvalidOperationException("Task limit");
                      calls.AugmentSelect.Invoke(augmentView,actor,directive,other);
                    }
                  }else calls.AugmentCommand.Invoke(augmentView,actor,"skip-current",Encode(new{commandID=directive,expectedBatch=other,reason=text}));
                }
              }else if(action=="remember-project"){
                if(other.Length==0||string.IsNullOrWhiteSpace(text))throw new ArgumentException();
                _=Context(actor);
                calls.HelperRememberScoped.Invoke(helpers,actor,owner,"memo-"+other,"project",project,text);
                conversationHelper=actor;conversation="";conversationContext=Context(actor);
              }else if(action=="context"){
                var context=Context(actor);conversationHelper=actor;conversation="";conversationContext=context;
              }else if(action=="talk"){
                if(string.IsNullOrWhiteSpace(text)||text.Length>512)throw new ArgumentException("Bounded local conversation");
                var context=Context(actor);
                string run=calls.AgentStart.Invoke(agent,"helper:"+actor+":"+directive,Encode(new{kind="helper-chat",helper=actor,message=text,context}));
                string? reply=null;
                try{
                  var result=new System.Text.StringBuilder();var wait=System.Diagnostics.Stopwatch.StartNew();
                  while(wait.ElapsedMilliseconds<3000){
                    var poll=Json(calls.AgentPoll.Invoke(run));
                    foreach(var e in poll["events"]!.AsArray())if(e!["kind"]!.ToString()=="delta")result.Append(e["text"]!.GetValue<string>());
                    if(poll["state"]!.ToString()=="completed"){reply=result.ToString();break;}
                    System.Threading.Thread.Sleep(5);
                  }
                }finally{calls.AgentCloseRun.Invoke(run);}
                if(reply is null)throw new InvalidOperationException("Incomplete conversation not persisted");
                string turn=Encode(new{kind="helper-turn",message=text,reply});
                if(turn.Length>2048)throw new InvalidOperationException("Conversation entry exceeds native memory bound");
                calls.HelperRememberScoped.Invoke(helpers,actor,owner,"chat-"+directive,"project",project,turn);
                conversation=reply;conversationHelper=actor;conversationContext=Context(actor);conversationSequence=sequence;
              }else if(action!="refresh")throw new ArgumentException();
            }catch(UnauthorizedAccessException){ok=false;reason="authority refused";}
            catch(ArgumentException){ok=false;reason="invalid operation";}
            catch(InvalidOperationException){ok=false;reason="native state refused";}
            Reply(sequence,ok,reason);
          }
          return 1;
        }finally{if(augmentView!="")calls.AugmentClose.Invoke(augmentView);if(session!="")calls.WorkerTasksClose.Invoke(session);if(agent!="")calls.AgentClose.Invoke(agent);if(helpers!="")calls.HelperClose.Invoke(helpers);}
        """;
}
