// Separate project-independent native Helper/Agent consumer. Project and
// Worker tools are absent from its admitted source composition.
internal static class NativeGlobalHelperAdapter
{
    internal const string Source="""
        var options=new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        string Encode(object value)=>System.Text.Json.JsonSerializer.Serialize(value,options);
        System.Text.Json.Nodes.JsonNode Json(string text)=>System.Text.Json.Nodes.JsonNode.Parse(text)!;
        string storage=Environment.GetEnvironmentVariable("CONFECTORY_SUPERVISION_DIR")??throw new InvalidOperationException("Private global store required");
        string historyRoot=System.IO.Path.Combine(storage,"history");
        const string owner="local-owner";
        string helpers=calls.HelperOpen.Invoke(System.IO.Path.Combine(storage,"helpers")),agent="";
        string selected="",reply="",historyStatus="";
        System.Text.Json.Nodes.JsonNode? view=null,prepared=null;
        string historyHash="",helperHash="";
        string HelperHash()=>calls.FileStreamSnapshot.Invoke(System.IO.Path.Combine(storage,"helpers","helpers.json"))[2];
        string authorityHash=HelperHash();
        bool Identity(string id)=>id.Length is >0 and <=64&&System.Linq.Enumerable.All(id,c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
        System.Text.Json.Nodes.JsonNode Context(string id,bool common){
          if(!Identity(id))throw new ArgumentException();
          var context=Json(calls.HelperProjectContext.Invoke(helpers,id,owner,"",common));
          if(context["projectId"]?.ToString()!=""||context["membership"]?["kind"]?.ToString()!="global"||
             context["legacyMemoryExcluded"]?.GetValue<bool>()!=true)throw new InvalidOperationException("Global membership required");
          foreach(var entry in context["memory"]!.AsArray())
            if(!common||entry?["scope"]?.ToString()!="common"||entry["projectId"]?.ToString()!="")
              throw new InvalidOperationException("Non-global memory refused");
          return context;
        }
        string HistoryName(string id){if(!Identity(id))throw new ArgumentException();return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id))).ToLowerInvariant()+".json";}
        (System.Text.Json.Nodes.JsonArray Turns,string Hash) History(string id){
          var snapshot=calls.FileStreamSnapshot.Invoke(System.IO.Path.Combine(historyRoot,HistoryName(id)));
          var turns=snapshot[0]=="exists"?Json(snapshot[1]).AsArray():new System.Text.Json.Nodes.JsonArray();
          if(turns.Count>24||turns.ToJsonString().Length>49152)throw new InvalidOperationException("Bounded history required");
          var ids=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
          foreach(var turn in turns){
            if(turn is not System.Text.Json.Nodes.JsonObject item||item.Count!=4||
              item["id"]?.GetValue<string>() is not {Length:32} key||!ids.Add(key)||
              item["message"]?.GetValue<string>() is not {Length:>0 and <=512}||
              item["reply"]?.GetValue<string>() is not {Length:>0 and <=2048}||
              item["common"] is null)throw new InvalidOperationException("Invalid history");
            _=item["common"]!.GetValue<bool>();
          }
          return(turns,snapshot[2]);
        }
        void View(string id,bool common){
          var context=Context(id,common);var history=History(id);
          view=Json(Encode(new{context,history=history.Turns}));selected=id;
        }
        void Reply(int sequence,bool accepted,string reason){
          var roster=Json(calls.HelperCommand.Invoke(helpers,owner,"list","{}")).AsArray();
          if(roster.Count>32||System.Linq.Enumerable.Any(roster,item=>item?["membership"]?["kind"]?.ToString()!="global"))
            throw new InvalidOperationException("Global roster differs");
          Console.WriteLine("SUPERVISION_STATE "+Encode(new{sequence,accepted,reason,helpers=roster,tasks=Array.Empty<object>(),orders=Array.Empty<object>(),
            selected,view,prepared,reply,historyStatus,provider="deterministic-local-mock",projectId=""}));
          Console.Out.Flush();
        }
        try{
          agent=calls.AgentOpen.Invoke("{\"provider\":\"deterministic-test\",\"model\":\"local-mock\"}");
          Reply(0,true,"ready");
          while(Console.ReadLine() is string line){
            var command=Json(line);int sequence=command["sequence"]!.GetValue<int>();
            string S(string name)=>command[name]?.GetValue<string>()??"";
            string action=S("action"),id=S("helper"),text=S("text"),extra=S("extra"),other=S("other");
            bool common=command["common"]?.GetValue<bool>()==true,accepted=true;string reason="accepted";
            try{
              if(action=="close"){
                calls.AgentClose.Invoke(agent);agent="";calls.HelperClose.Invoke(helpers);helpers="";
                Console.WriteLine("SUPERVISION_CLOSED "+sequence);Console.Out.Flush();return 0;
              }
              if(HelperHash()!=authorityHash)throw new InvalidOperationException("Helper store changed; reopen required");
              void Prepare(){
                if(string.IsNullOrWhiteSpace(text)||text.Length>512)throw new ArgumentException();
                var context=Context(id,common);var history=History(id);
                if(history.Turns.Count>=24)throw new InvalidOperationException("History capacity");
                string request=Encode(new{kind="helper-global",helper=id,message=text,context,history=history.Turns});
                if(request.Length>49152)throw new InvalidOperationException("Context capacity");
                prepared=Json(Encode(new{id=Guid.NewGuid().ToString("N"),helper=id,common,request=Json(request)}));
                helperHash=HelperHash();historyHash=history.Hash;reply="";historyStatus="";View(id,common);
              }
              // Ordinary Send covers the bounded private conversation only.
              // Use exactly the same prepared identity and CAS as manual approval.
              if(action=="send"){
                if(common||extra!=""||other!="")throw new UnauthorizedAccessException();
                Prepare();other=prepared!["id"]!.ToString();action="approve";
              }
              if(action=="recruit"){
                if(!Identity(id)||string.IsNullOrWhiteSpace(text)||string.IsNullOrWhiteSpace(extra))throw new ArgumentException();
                var roster=Json(calls.HelperCommand.Invoke(helpers,owner,"list","{}")).AsArray();
                if(roster.Count>=32&&!System.Linq.Enumerable.Any(roster,item=>item?["helper"]?.ToString()==id))throw new InvalidOperationException();
                calls.HelperRecruit.Invoke(helpers,owner,Encode(new{helper=id,owner,personality=text,speciality=extra,membership=new{kind="global",projectId=""}}));
                authorityHash=HelperHash();prepared=null;reply="";historyStatus="";View(id,false);
              }else if(action=="remember-common"){
                _=Context(id,false);if(!Identity(other)||string.IsNullOrWhiteSpace(text))throw new ArgumentException();
                calls.HelperRememberScoped.Invoke(helpers,id,owner,other,"common","",text);
                authorityHash=HelperHash();prepared=null;reply="";historyStatus="";View(id,true);
              }else if(action=="context"){
                prepared=null;reply="";historyStatus="";View(id,common);
              }else if(action=="prepare"){
                Prepare();
              }else if(action=="cancel"){
                if(prepared?["id"]?.ToString()!=other)throw new InvalidOperationException();
                prepared=null;reply="";historyStatus="cancelled";
              }else if(action=="approve"){
                if(prepared?["id"]?.ToString()!=other||prepared["helper"]?.ToString()!=id)throw new InvalidOperationException();
                bool allow=prepared["common"]!.GetValue<bool>();var request=prepared["request"]!;
                var history=History(id);var context=Context(id,allow);
                if(HelperHash()!=helperHash||history.Hash!=historyHash||
                  !System.Text.Json.Nodes.JsonNode.DeepEquals(context,request["context"])||
                  !System.Text.Json.Nodes.JsonNode.DeepEquals(history.Turns,request["history"]))throw new InvalidOperationException("Stale preview");
                string input=request["message"]!.GetValue<string>(),requestText=request.ToJsonString();prepared=null;reply="";historyStatus="pending";
                string run=calls.AgentStart.Invoke(agent,"global:"+other,requestText);
                string? result=null;
                try{
                  var buffer=new System.Text.StringBuilder();var watch=System.Diagnostics.Stopwatch.StartNew();
                  while(watch.ElapsedMilliseconds<3000){
                    var poll=Json(calls.AgentPoll.Invoke(run));foreach(var e in poll["events"]!.AsArray())if(e!["kind"]!.ToString()=="delta")buffer.Append(e["text"]!.GetValue<string>());
                    if(poll["state"]!.ToString()=="completed"){result=buffer.ToString();break;}
                    if(poll["state"]!.ToString() is "error" or "cancelled")break;
                    System.Threading.Thread.Sleep(5);
                  }
                }finally{calls.AgentCloseRun.Invoke(run);}
                if(result is not {Length:>0 and <=2048})throw new InvalidOperationException("No completed reply");
                reply=result;history.Turns.Add(Json(Encode(new{id=other,message=input,reply=result,common=allow})));
                string saved=history.Turns.ToJsonString();
                if(saved.Length>49152)throw new InvalidOperationException("History capacity");
                var status=calls.FileStreamCommit.Invoke(historyRoot,new[]{HistoryName(id)},new[]{historyHash},new[]{saved});
                if(status[0]!="applied"){historyStatus="save-refused";throw new InvalidOperationException("History conflict");}
                historyStatus="saved";View(id,allow);
              }else if(action!="refresh")throw new ArgumentException();
            }catch(UnauthorizedAccessException){accepted=false;reason="authority refused";}
            catch(ArgumentException){accepted=false;reason="invalid operation";}
            catch(InvalidOperationException){accepted=false;reason="native state refused";if(action=="approve")prepared=null;if(historyStatus=="pending")historyStatus="not-saved";}
            Reply(sequence,accepted,reason);
          }
          return 1;
        }finally{if(agent!="")calls.AgentClose.Invoke(agent);if(helpers!="")calls.HelperClose.Invoke(helpers);}
        """;
}
