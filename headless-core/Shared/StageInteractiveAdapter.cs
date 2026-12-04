// The actual entry implementation for the bounded Stage control surface.
// Both the host validator and native acceptance use the same exact text.
// It calls the original Stage typed contracts on the runtime owner thread;
// only two independent scalar stages, not arbitrary code or runtime handles.
internal static class StageInteractiveAdapter
{
    public static readonly (string Alias,string Function,string Signature)[] Imports=
    [
        ("Create","Create","(string, string) -> string"),("Enter","Enter","(string) -> bool"),
        ("Epoch","Epoch","(string) -> long"),("Write","Write","(string, long, long) -> bool"),
        ("Read","Read","(string) -> long[]"),("Stop","Stop","(string) -> string"),
        ("Close","Close","(string) -> string"),("Snapshot","Snapshot","(string) -> string"),
        ("Transition","Transition","(string, string, string) -> string"),("Advance","Advance","(string, long, double) -> string"),
        ("Subscribe","Subscribe","(string) -> string"),("Poll","Poll","(string, string) -> long[]"),("Unsubscribe","Unsubscribe","(string, string) -> void")
    ];
    public static string ImportStatements()=>string.Join("\n",Imports.Select(row=>
        $"import Confectory.Stage::{row.Function} as {row.Alias} {row.Signature};"));
    public const string Source="""
        var handles=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
        var subscriptions=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
        var polls=new System.Collections.Generic.Dictionary<string,long[]>(StringComparer.Ordinal);
        var steps=new System.Collections.Generic.Dictionary<string,int>(StringComparer.Ordinal);
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        System.Text.Json.Nodes.JsonNode Json(string text)=>System.Text.Json.Nodes.JsonNode.Parse(text)!;
        object State(string slot){
          if(!handles.TryGetValue(slot,out string? handle))return new{slot,status="closed",epoch="0",value=(string?)null,subscribed=false,observedValue=(string?)null,observedRevision=(string?)null,fixedSteps=(int?)null};
          var snap=Json(calls.Snapshot.Invoke(handle));
          return new{slot,status=snap["status"]!.GetValue<string>(),epoch=calls.Epoch.Invoke(handle).ToString(culture),
            value=(string?)calls.Read.Invoke(handle)[0].ToString(culture),
            subscribed=subscriptions.ContainsKey(slot),observedValue=polls.TryGetValue(slot,out var poll)&&poll.Length==2?poll[0].ToString(culture):null,
            observedRevision=poll is {Length:2}?poll[1].ToString(culture):null,fixedSteps=steps.TryGetValue(slot,out int count)?(int?)count:null};
        }
        void Reply(int sequence,bool accepted,string reason){
          Console.WriteLine("STAGE_STATE "+System.Text.Json.JsonSerializer.Serialize(new{sequence,accepted,reason,states=new[]{State("A"),State("B")}}));
          Console.Out.Flush();
        }
        bool CloseSlot(string slot){
          if(!handles.TryGetValue(slot,out string? handle))return true;
          bool ok=Json(calls.Close.Invoke(handle))["accepted"]!.GetValue<bool>();
          if(ok){handles.Remove(slot);subscriptions.Remove(slot);polls.Remove(slot);steps.Remove(slot);}
          return ok;
        }
        try{
          Reply(0,true,"ready");
          while(Console.ReadLine() is string line){
            var command=Json(line);int sequence=command["sequence"]!.GetValue<int>();
            string action=command["action"]!.GetValue<string>(),slot=command["slot"]!.GetValue<string>();
            if(action=="finish"){
              bool closed=CloseSlot("A")&CloseSlot("B");Reply(sequence,closed,closed?"closed":"close refused");
              if(closed)return 0;continue;
            }
            if(slot is not ("A" or "B")){Reply(sequence,false,"unknown slot");continue;}
            bool ok=false;string reason="native operation refused";
            if(action=="create"){
              if(!handles.ContainsKey(slot)){
                long initial=long.Parse(command["value"]!.GetValue<string>(),culture);
                handles.Add(slot,calls.Create.Invoke("local-stage-"+slot,System.Text.Json.JsonSerializer.Serialize(new{initialValue=initial,returnPolicy="preserve"})));
                ok=true;
              }
            }else if(handles.TryGetValue(slot,out string? handle)){
              long epoch=long.Parse(command["epoch"]!.GetValue<string>(),culture);
              if(epoch!=calls.Epoch.Invoke(handle))reason="stale epoch";
              else if(action=="enter")ok=calls.Enter.Invoke(handle);
              else if(action=="write")ok=calls.Write.Invoke(handle,epoch,long.Parse(command["value"]!.GetValue<string>(),culture));
              else if(action=="stop")ok=Json(calls.Stop.Invoke(handle))["accepted"]!.GetValue<bool>();
              else if(action=="close")ok=CloseSlot(slot);
              else if(action is "transition-keep" or "transition-stop"){
                string other=slot=="A"?"B":"A";
                if(handles.TryGetValue(other,out string? target)&&long.Parse(command["otherEpoch"]!.GetValue<string>(),culture)==calls.Epoch.Invoke(target)){
                  if(Json(calls.Snapshot.Invoke(handle))["status"]!.GetValue<string>()=="active"){
                    var result=Json(calls.Transition.Invoke(handle,target,action=="transition-keep"?"keep-prior":"stop-prior"));
                    ok=result["accepted"]!.GetValue<bool>();
                    if(!ok&&result["committed"]?.GetValue<bool>()==true)reason="target active; prior cleanup required";
                  }
                }else reason="stale target epoch";
              }else if(action=="advance"){
                var result=Json(calls.Advance.Invoke(handle,epoch,long.Parse(command["value"]!.GetValue<string>(),culture)/1000.0));
                ok=result["accepted"]!.GetValue<bool>();
                if(ok)steps[slot]=(int)result["timing"]![2]!.GetValue<double>();
              }else if(action=="subscribe"&&!subscriptions.ContainsKey(slot)){
                subscriptions.Add(slot,calls.Subscribe.Invoke(handle));polls.Remove(slot);ok=true;
              }else if(action=="poll"&&subscriptions.TryGetValue(slot,out string? sub)){
                var observation=calls.Poll.Invoke(handle,sub);
                if(observation.Length==2)polls[slot]=observation;
                else if(observation.Length!=0)throw new InvalidOperationException("Unexpected native observer shape");
                ok=true;
              }else if(action=="unsubscribe"&&subscriptions.TryGetValue(slot,out string? token)){
                calls.Unsubscribe.Invoke(handle,token);subscriptions.Remove(slot);polls.Remove(slot);ok=true;
              }
            }
            Reply(sequence,ok,ok?"accepted":reason);
          }
          return 1;
        }finally{CloseSlot("A");CloseSlot("B");}
        """;
}
