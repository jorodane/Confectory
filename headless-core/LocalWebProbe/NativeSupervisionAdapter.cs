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
        bool augment=false;string augmentView="";int beforeDecision=0;
        System.Text.Json.Nodes.JsonNode? augmentBasis=null,nodePlan=null,exactItem=null;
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
            // Keep per-field decision history independent from the active
            // batch. Never return the complete project journal or raw commands.
            bool InScope(System.Text.Json.Nodes.JsonNode card){
              var scope=card["scope"]!.AsArray();
              return scope.Count==1&&scope[0]!["id"]!.ToString()==augmentBasis!["id"]!.ToString()&&
                scope[0]!["metadata"]!.AsObject().Count==1&&scope[0]!["metadata"]!.AsObject().ContainsKey(augmentBasis["field"]!.ToString());
            }
            var byId=new System.Collections.Generic.Dictionary<string,System.Text.Json.Nodes.JsonNode>(StringComparer.Ordinal);
            foreach(var batch in snapshot["batches"]!.AsArray())
              foreach(var card in batch!["cards"]!.AsArray())if(InScope(card!))byId[card!["id"]!.ToString()]=card;
            foreach(var card in snapshot["custom"]!.AsArray())if(InScope(card!))byId[card!["id"]!.ToString()]=card;
            string Caption(System.Text.Json.Nodes.JsonNode card)=>card["batch"]!.ToString()=="custom"?card["summary"]!.ToString():card["title"]!.ToString();
            var decisions=new System.Collections.Generic.List<object>();
            var events=snapshot["history"]!.AsArray();int older=0,last=0;
            for(int i=events.Count-1;i>=0;i--){
              var entry=events[i]!;int number=entry["sequence"]!.GetValue<int>();
              if(beforeDecision!=0&&number>=beforeDecision||entry["decision"] is not { } decision||
                 !byId.TryGetValue(decision["card"]!.ToString(),out var card))continue;
              if(decisions.Count==6){older=last;break;}
              last=number;
              string? replacement=decision["replacement"] is { } next&&byId.TryGetValue(next.ToString(),out var alternative)?Caption(alternative):null;
              decisions.Add(new{number,actor=entry["actor"],kind=decision["kind"],title=Caption(card),reason=decision["reason"],replacement,
                version=card["scope"]![0]!["revision"],revision=decision["revision"]});
            }
            var chosen=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            string? activeTask=null;long? activeRevision=null;
            var recorded=new System.Collections.Generic.List<string>();
            foreach(var pair in snapshot["selections"]!.AsObject()){
              var selection=pair.Value!;
              if(selection["state"]!.ToString() is not ("cancelled" or "assignment-failed"))chosen.Add(selection["card"]!.ToString());
              if(selection["verifiedRevision"] is not { } revision||!byId.ContainsKey(selection["card"]!.ToString()))continue;
              recorded.Add(selection["task"]!.ToString());
              if(selection["activeImplementation"]?.GetValue<bool>()==true){
                activeTask=selection["task"]!.ToString();activeRevision=revision.GetValue<long>();
              }
            }
            var custom=new System.Collections.Generic.List<object>();int customTotal=0;
            var ideas=snapshot["customCards"]!.AsArray();
            for(int i=ideas.Count-1;i>=0;i--){
              var card=ideas[i]!;if(!InScope(card))continue;
              if(++customTotal<=12)custom.Add(new{id=card["id"],summary=card["summary"],eligibility=card["eligibility"],
                disposition=card["disposition"],assigned=chosen.Contains(card["id"]!.ToString())});
            }
            var cards=new System.Text.Json.Nodes.JsonArray();
            foreach(var card in snapshot["cards"]!.AsArray())if(InScope(card!)){
              var item=card!.DeepClone();item["assigned"]=chosen.Contains(item["id"]!.ToString());cards.Add(item);
            }
            augmentation=new{current=cards.Count==0?null:snapshot["current"],cards,custom,customTotal,selections=snapshot["selections"]!.AsObject().Count,
              decisions,beforeDecision,older,recorded,activeTask,activeRevision,activeImplementedTags=activeTask is null?new System.Text.Json.Nodes.JsonArray():snapshot["activeImplementedTags"]};
          }
          Console.WriteLine("SUPERVISION_STATE "+Encode(new{sequence,accepted,reason,helpers=profiles,tasks,leases,orders=tail,conversation,conversationHelper,conversationSequence,conversationContext,augmentAllowed=augment,augmentBasis,augmentation,nodePlan,exactItem,counts=Json(calls.Counts.Invoke())}));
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
              if(action=="chief-transfer"){
                if(team!=chief||actor!=owner)throw new UnauthorizedAccessException();
                calls.WorkerTasksCommand.Invoke(session,owner,"chief-transfer",Encode(new{commandID=directive,epoch,replacement=other}));
              }else if(action=="binding-work"){
                var edit=command["input"]!;
                string spec=Encode(new{goal=edit["fields"] is null?"Widget 입력 변경안 작성":"객체 속성 변경안 작성",stage="typed binding",completion="checked binding delta",rationale="owner-approved single input",bindingEdit=edit});
                calls.WorkerTasksAssign.Invoke(session,actor,epoch,directive,actor,task,spec);
                calls.WorkerTasksStart.Invoke(session,actor,epoch,Guid.NewGuid().ToString("N"),task,agent,Encode(new{bindingEdit=edit}));
                // Only this fixed local provider is supported. No external wait, retries or project writes.
                for(int attempt=0;attempt<100;attempt++){
                  var result=Json(calls.WorkerTasksPump.Invoke(session,task));
                  if(result["status"]!.ToString()=="awaiting-verification"){
                    AppDomain.CurrentDomain.SetData("BindingExpected",command["expected"]!.ToJsonString());
                    try{calls.WorkerTasksFinish.Invoke(session,actor,epoch,Guid.NewGuid().ToString("N"),task,"checked binding delta");}
                    finally{AppDomain.CurrentDomain.SetData("BindingExpected",null);}
                    break;
                  }
                  if(result["status"]!.ToString()!="running"||attempt==99)throw new InvalidOperationException("Worker output unavailable");
                  System.Threading.Thread.Sleep(5);
                }
              }else if(action=="recruit"){
                if(actor!=chief)throw new UnauthorizedAccessException();
                calls.HelperRecruit.Invoke(helpers,owner,Template(team,text,extra));
              }else if(action=="node-inspect"||action=="node-assign"){
                if(actor!=chief)throw new UnauthorizedAccessException();
                var current=command["basis"]!;
                if(action=="node-inspect")nodePlan=current.DeepClone();
                else{
                  if(nodePlan is null||nodePlan["id"]!.ToString()!=current["id"]!.ToString()||
                     nodePlan["field"]!.ToString()!=current["field"]!.ToString()||
                     !System.Text.Json.Nodes.JsonNode.DeepEquals(nodePlan["before"],current["before"])||
                     other!=current["before"]!["assignmentHash"]!.ToString()||string.IsNullOrWhiteSpace(text)||
                     Json(calls.WorkerTasksList.Invoke(session)).AsArray().Count>=32)throw new InvalidOperationException("Inspect this cell again");
                  var plan=current["before"]!;
                  string spec=Encode(new{kind="blueprint-node",goal=plan["definition"]!["intent"],stage="node implementation",
                    completion="Assigned cell only. No execution or source grant.",rationale=text,blueprintNode=plan,
                    location=new{id=current["id"],field=current["field"]}});
                  calls.WorkerTasksAssign.Invoke(session,chief,0L,directive,chief,"node-"+directive,spec);
                  nodePlan=null;
                }
              }else if(action=="assign"||action=="assign-proposal"||action=="assign-source"||action=="assign-compound"||action=="assign-group"){
                if(Json(calls.WorkerTasksList.Invoke(session)).AsArray().Count>=32)throw new InvalidOperationException("Task limit");
                string spec=action=="assign-source"?Encode(new{goal=text,stage="authored source and public outline",completion="exact confirmed worker source and projection",rationale="Explicit local literal-return authoring recipe",workerTarget=command["basis"]}):action=="assign-compound"?Encode(new{goal=text,stage="dependency-coupled compound removal",completion="exact confirmed worker compound removal",rationale="Whole native compound and child dependencies",workerTarget=command["basis"]}):action=="assign-proposal"?Encode(new{goal=text,stage="typed scalar proposal",completion="exact confirmed worker scalar delta",
                  rationale="Explicit local mock Worker; no source edit",workerTarget=command["basis"]}):action=="assign-group"?Encode(new{goal=text,stage="typed independent group proposal",completion="exact confirmed worker group delta",rationale="Explicit local mock Worker; independent fields",workerTargets=command["group"]}):Encode(new{goal=text,stage="diagnostic",completion="exact diagnostic marker",rationale="Explicit local mock task"});
                if(command["recommendations"] is { } recommendations){
                  var taskSpec=Json(spec);
                  taskSpec[command["watch"]?.GetValue<bool>()==true?"publicDependencies":"recommendedEntryPoints"]=recommendations.DeepClone();
                  spec=Encode(taskSpec);
                }
                calls.WorkerTasksAssign.Invoke(session,actor,epoch,directive,team,task,spec);
              }else if(action=="start"||action=="node-work"){
                var record=Json(calls.WorkerTasksInspect.Invoke(session,task));
                // A diagnostic marker cannot implement a narrative idea.
                var spec=record["specification"]!;
                var plan=spec["blueprintNode"];
                if(spec["bindingEdit"] is not null||(plan is not null)!=(action=="node-work")||spec["augment"] is not null&&spec["workerTarget"] is null)
                  throw new InvalidOperationException("Explicit implementation scope required");
                if(plan is not null&&(actor!=chief||record["ownerHelper"]!.ToString()!=chief||record["status"]!.ToString()!="ready"||
                   other!=plan["assignmentHash"]!.ToString()||!System.Text.Json.Nodes.JsonNode.DeepEquals(plan,command["basis"]?["nodePlan"])||
                   command["basis"]!["id"]!.ToString()!=spec["location"]!["id"]!.ToString()||
                   command["basis"]!["field"]!.ToString()!=spec["location"]!["field"]!.ToString()))throw new UnauthorizedAccessException();
                string[] chunks=new[]{"validated-","result"};
                object Candidate(System.Text.Json.Nodes.JsonNode basis){
                  var before=basis["before"]!;return basis["type"]!.ToString() switch{
                    "int" => checked(before.GetValue<int>()+1),"bool"=>!before.GetValue<bool>(),"string"=>before.GetValue<string>()+" [worker]",
                    "compound"=>false,
                    "source"=>"return "+checked(int.Parse(System.Text.RegularExpressions.Regex.Match(before.GetValue<string>(),@"\A\s*return\s+(0|-?[1-9][0-9]*)\s*;\s*\z").Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture)+1).ToString(System.Globalization.CultureInfo.InvariantCulture)+";",
                    _=>throw new InvalidOperationException()};
                  }
                if(plan is not null){
                  var cell=command["basis"]!;
                  chunks=new[]{Encode(new{target=cell,after=Candidate(cell)})};
                }else if(record["specification"]?["workerTarget"] is { } basis){
                  var after=Candidate(basis);
                  if(record["specification"]!["augment"] is not null&&(!calls.WorkerTasksAuthorize.Invoke(session,actor,"augment")||
                     !System.Text.Json.Nodes.JsonNode.DeepEquals(Json(Encode(after)),record["specification"]!["changes"]![0]!["value"])))
                    throw new InvalidOperationException("Selected change differs");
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
                var input=Json(Encode(new{gate=task,chunks,context=plan is null&&record["ownerHelper"]!.ToString()==actor?Context(actor):null}));
                if(command["notices"] is {} signals)input["notices"]=signals.DeepClone();
                calls.WorkerTasksStart.Invoke(session,actor,epoch,directive,task,agent,Encode(input));
              }else if(action=="release"){
                var current=Json(calls.WorkerTasksInspect.Invoke(session,task));var lease=Json(calls.WorkerTasksLease.Invoke(session,current["ownerHelper"]!.GetValue<string>()));
                if(lease["controller"]!.ToString()!=actor||lease["epoch"]!.GetValue<long>()!=epoch||!lease["connected"]!.GetValue<bool>()||current["status"]!.ToString()!="running")
                  throw new UnauthorizedAccessException();
                calls.Release.Invoke(task);
              }else if(action=="verify"||action=="verify-proposal"){
                string evidence=action=="verify-proposal"?"confirmed:"+command["verifiedRevision"]!.GetValue<long>().ToString(System.Globalization.CultureInfo.InvariantCulture):"marker-exact-check-passed";
                var record=Json(calls.WorkerTasksInspect.Invoke(session,task));
                if(record["specification"]?["blueprintNode"] is not null){
                  var proof=command["nodeEvidence"];
                  if(action!="verify-proposal"||actor!=chief||proof?["check"]?["task"]?.ToString()!=task||
                    proof["check"]!["worker"]!.ToString()!=record["worker"]!.ToString()||
                    proof["check"]!["confirmedRevision"]!.ToString()!=command["verifiedRevision"]!.ToString())
                      throw new InvalidOperationException("Assigned cell compiler evidence required");
                  calls.WorkerTasksFinish.Invoke(session,actor,epoch,directive,task,Encode(proof));
                }else if(record["specification"]?["augment"] is { } selection){
                  var original=record["specification"]!["workerTarget"]!;
                  if(action!="verify-proposal"||augmentView==""||augmentBasis is null||
                     !calls.WorkerTasksAuthorize.Invoke(session,actor,"augment")||
                     original["id"]!.ToString()!=augmentBasis["id"]!.ToString()||original["field"]!.ToString()!=augmentBasis["field"]!.ToString())
                    throw new InvalidOperationException("Open the exact Augment scope");
                  // Only the parent can supply a verified receipt, after
                  // matching the native Worker origin, delta and live version.
                  // If the CAS append was interrupted, retry it without a
                  // second implementation, worker dispatch or Finish.
                  if(record["status"]!.ToString()!="completed")calls.WorkerTasksFinish.Invoke(session,actor,epoch,directive,task,evidence);
                  var confirmed=original.DeepClone();
                  confirmed["before"]=record["specification"]!["changes"]![0]!["value"]!.DeepClone();
                  confirmed["version"]=checked(original["version"]!.GetValue<long>()+1);
                  confirmed["revision"]=command["verifiedRevision"]!.DeepClone();
                  exactItem=null;beforeDecision=0;SetProjection(confirmed);
                  calls.AugmentCommand.Invoke(augmentView,actor,"record-verified",Encode(new{commandID=directive,selection,revision=command["verifiedRevision"]}));
                }else calls.WorkerTasksFinish.Invoke(session,actor,epoch,directive,task,evidence);
              }else if(action=="reject"){
                if(Json(calls.WorkerTasksInspect.Invoke(session,task))["status"]!.ToString()!="awaiting-verification")throw new InvalidOperationException();
                calls.WorkerTasksCheckpoint.Invoke(session,actor,epoch,directive,task,Encode(new{verification="Rejected by owner; no source or data changed",blocker="Awaiting explicit verification"}));
              }else if(action=="cancel"||action=="augment-cancel"||action=="node-cancel"){
                var record=Json(calls.WorkerTasksInspect.Invoke(session,task));
                if(record["specification"]?["blueprintNode"] is { } node){
                  if(action!="node-cancel"||actor!=chief||record["ownerHelper"]!.ToString()!=chief||
                     other!=node["assignmentHash"]!.ToString())throw new UnauthorizedAccessException();
                  var lease=Json(calls.WorkerTasksLease.Invoke(session,chief));
                  calls.WorkerTasksCancelReady.Invoke(session,chief,lease["epoch"]!.GetValue<long>(),directive,task);
                }else if(record["specification"]?["augment"] is { } selection){
                  if(action!="augment-cancel"||augmentView==""||other!=selection.ToString()||
                    !calls.WorkerTasksAuthorize.Invoke(session,actor,"augment"))throw new UnauthorizedAccessException();
                  beforeDecision=0;calls.AugmentCommand.Invoke(augmentView,actor,"cancel-ready",Encode(new{commandID=directive,selection=other,expectedTask=task,reason=text}));
                }else if(action=="cancel")calls.WorkerTasksCancel.Invoke(session,actor,epoch,directive,task);
                else throw new InvalidOperationException("Selected idea required");
              }else if(action=="detach"){
                if(team==chief&&text is not ("failed" or "ended"))throw new InvalidOperationException("Confirm end of chief session");
                calls.WorkerTasksDetach.Invoke(session,actor,epoch,directive,team,text);
                if(team==chief)augment=false;
              }else if(action=="recover"){
                if(team==chief)throw new InvalidOperationException("Use owner-approved chief transfer");
                calls.WorkerTasksRecover.Invoke(session,actor,directive,team,other);
              }else if(action=="handoff"){
                if(other!=team)throw new InvalidOperationException("Explicit original return only");
                calls.WorkerTasksHandoff.Invoke(session,actor,epoch,directive,team,other);
              }else if(action=="augment"){
                augment=calls.WorkerTasksAuthorize.Invoke(session,actor,"augment");
                if(!augment)throw new UnauthorizedAccessException();
              }else if(action=="augment-open"||action=="augment-decision"||action=="augment-history"||action=="augment-exact"||action=="augment-reroll"||action=="augment-custom"||action=="augment-archive"||action=="augment-select"||action=="augment-skip"){
                if(!calls.WorkerTasksAuthorize.Invoke(session,actor,"augment"))throw new UnauthorizedAccessException();
                if(action!="augment-history")beforeDecision=0;
                if(action=="augment-open"){
                  if(augmentView!=""){calls.AugmentClose.Invoke(augmentView);augmentView="";}
                  var basis=command["basis"]!;exactItem=null;SetProjection(basis);
                  augmentView=calls.AugmentOpen.Invoke(System.IO.Path.Combine(storage,"augment"),project,session,"revision-projection",actor,
                    new[]{basis["id"]!.GetValue<string>()},new[]{basis["field"]!.GetValue<string>()});
                }else{
                  if(augmentView==""||augmentBasis is null)throw new InvalidOperationException();
                  if(action=="augment-history"){
                    if(!int.TryParse(other,out int cursor)||cursor<0||cursor>2048)throw new ArgumentException();
                    beforeDecision=cursor;
                  }else if(action=="augment-exact"){
                    var current=command["basis"]!;
                    foreach(string key in new[]{"id","field","type","version","before"})
                      if(!System.Text.Json.Nodes.JsonNode.DeepEquals(augmentBasis[key],current[key]))throw new InvalidOperationException("Reopen current field");
                    string box=calls.YogiCreate.Invoke();
                    try{
                      calls.AugmentCommand.Invoke(augmentView,actor,"exactly",Encode(new{commandID=directive,box}));
                      var items=Json(calls.YogiSnapshot.Invoke(box))["items"]!.AsArray();
                      if(items.Count!=1||items[0]!["id"]!.ToString()!=current["id"]!.ToString()||
                        items[0]!["metadata"]!.AsObject().Count!=1||!System.Text.Json.Nodes.JsonNode.DeepEquals(
                          items[0]!["metadata"]![current["field"]!.ToString()],current["before"]))throw new InvalidOperationException("Exact item required");
                      exactItem=items[0]!.DeepClone();
                    }finally{calls.YogiDiscard.Invoke(box);}
                  }else if(action=="augment-reroll"||action=="augment-custom"||action=="augment-select"||action=="augment-decision"){
                    var basis=command["basis"]!;
                    if(basis["id"]!.ToString()!=augmentBasis["id"]!.ToString()||basis["field"]!.ToString()!=augmentBasis["field"]!.ToString())
                      throw new InvalidOperationException("Projection scope differs");
                    if(augmentBasis["version"]!.ToString()!=basis["version"]!.ToString())exactItem=null;
                    SetProjection(basis);
                    if(action=="augment-reroll"){
                      AppDomain.CurrentDomain.SetData("Example.Supervision.Variation",command["variation"]!.ToJsonString());
                      try{calls.AugmentReroll.Invoke(augmentView,actor,directive,text);}
                      finally{AppDomain.CurrentDomain.SetData("Example.Supervision.Variation",null);}
                    }
                    else if(action=="augment-decision")calls.AugmentCommand.Invoke(augmentView,actor,"decide",
                      Encode(new{commandID=directive,decision=extra,card=other,replacement=task,reason=text}));
                    else if(action=="augment-custom")calls.AugmentCommand.Invoke(augmentView,actor,"custom",Encode(new{commandID=directive,text}));
                    else{
                      if(Json(calls.WorkerTasksList.Invoke(session)).AsArray().Count>=32)throw new InvalidOperationException("Task limit");
                      var batch=Json(calls.AugmentSnapshot.Invoke(augmentView))["cards"]!.AsArray();
                      var typed=System.Linq.Enumerable.FirstOrDefault(batch,c=>c!["id"]!.ToString()==other&&c["changes"]!.AsArray().Count==1);
                      if(typed is not null)calls.AugmentCommand.Invoke(augmentView,actor,"select",Encode(new{commandID=directive,card=other,reason=text,workerTarget=basis}));
                      else if(string.IsNullOrWhiteSpace(text))calls.AugmentSelect.Invoke(augmentView,actor,directive,other);
                      else calls.AugmentCommand.Invoke(augmentView,actor,"select",Encode(new{commandID=directive,card=other,reason=text}));
                    }
                  }else if(action=="augment-archive")calls.AugmentCommand.Invoke(augmentView,actor,"discard-custom",Encode(new{commandID=directive,card=other}));
                  else calls.AugmentCommand.Invoke(augmentView,actor,"skip-current",Encode(new{commandID=directive,expectedBatch=other,reason=text}));
                }
              }else if(action=="remember-project"){
                if(other.Length==0||string.IsNullOrWhiteSpace(text))throw new ArgumentException();
                _=Context(actor);
                calls.HelperRememberScoped.Invoke(helpers,actor,owner,"memo-"+other,"project",project,text);
                conversationHelper=actor;conversation="";conversationContext=Context(actor);
              }else if(action=="context"){
                var context=Context(actor);conversationHelper=actor;conversation="";conversationContext=context;
              }else if(action is "talk" or "shared-talk"){
                if(string.IsNullOrWhiteSpace(text)||text.Length>512)throw new ArgumentException("Bounded local conversation");
                var context=action=="talk"?Context(actor):new System.Text.Json.Nodes.JsonObject{["memory"]=new System.Text.Json.Nodes.JsonArray()};
                string? reply=command["fixtureReply"]?.GetValue<string>();
                if(reply is null){
                  string run=calls.AgentStart.Invoke(agent,"helper:"+actor+":"+directive,Encode(new{kind="helper-chat",helper=actor,message=text,context}));
                  try{
                    var result=new System.Text.StringBuilder();var wait=System.Diagnostics.Stopwatch.StartNew();
                    while(wait.ElapsedMilliseconds<3000){
                      var poll=Json(calls.AgentPoll.Invoke(run));
                      foreach(var e in poll["events"]!.AsArray())if(e!["kind"]!.ToString()=="delta")result.Append(e["text"]!.GetValue<string>());
                      if(poll["state"]!.ToString()=="completed"){reply=result.ToString();break;}
                      System.Threading.Thread.Sleep(5);
                    }
                  }finally{calls.AgentCloseRun.Invoke(run);}
                }
                if(reply is null)throw new InvalidOperationException("Incomplete conversation not persisted");
                if(action=="shared-talk"){
                  Console.WriteLine("SHARED_REPLY "+Encode(new{nonce=S("nonce"),reply}));Console.Out.Flush();continue;
                }
                string turn=Encode(new{kind="helper-turn",message=text,reply});
                if(turn.Length>2048)throw new InvalidOperationException("Conversation entry exceeds native memory bound");
                calls.HelperRememberScoped.Invoke(helpers,actor,owner,"chat-"+directive,"project",project,turn);
                conversation=reply;conversationHelper=actor;conversationContext=Context(actor);conversationSequence=sequence;
              }else if(action!="refresh")throw new ArgumentException();
            }catch(UnauthorizedAccessException){ok=false;reason="authority refused";}
            catch(ArgumentException){ok=false;reason="invalid operation";}
            catch(InvalidOperationException){ok=false;reason="native state refused";}
            if(action=="shared-talk"){Console.WriteLine("SHARED_REPLY "+Encode(new{nonce=S("nonce"),reply=(string?)null}));Console.Out.Flush();continue;}
            Reply(sequence,ok,reason);
          }
          return 1;
        }finally{if(augmentView!="")calls.AugmentClose.Invoke(augmentView);if(session!="")calls.WorkerTasksClose.Invoke(session);if(agent!="")calls.AgentClose.Invoke(agent);if(helpers!="")calls.HelperClose.Invoke(helpers);}
        """;
}
