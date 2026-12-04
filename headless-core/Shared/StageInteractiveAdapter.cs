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
        ("Close","Close","(string) -> string"),("Snapshot","Snapshot","(string) -> string")
    ];
    public static string ImportStatements()=>string.Join("\n",Imports.Select(row=>
        $"import Confectory.Stage::{row.Function} as {row.Alias} {row.Signature};"));
    public const string Source="""
        var handles=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        System.Text.Json.Nodes.JsonNode Json(string text)=>System.Text.Json.Nodes.JsonNode.Parse(text)!;
        object State(string slot){
          if(!handles.TryGetValue(slot,out string? handle))return new{slot,status="closed",epoch="0",value=(string?)null};
          var snap=Json(calls.Snapshot.Invoke(handle));
          return new{slot,status=snap["status"]!.GetValue<string>(),epoch=calls.Epoch.Invoke(handle).ToString(culture),
            value=(string?)calls.Read.Invoke(handle)[0].ToString(culture)};
        }
        void Reply(int sequence,bool accepted,string reason){
          Console.WriteLine("STAGE_STATE "+System.Text.Json.JsonSerializer.Serialize(new{sequence,accepted,reason,states=new[]{State("A"),State("B")}}));
          Console.Out.Flush();
        }
        bool CloseSlot(string slot){
          if(!handles.TryGetValue(slot,out string? handle))return true;
          bool ok=Json(calls.Close.Invoke(handle))["accepted"]!.GetValue<bool>();
          if(ok)handles.Remove(slot);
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
            }
            Reply(sequence,ok,ok?"accepted":reason);
          }
          return 1;
        }finally{CloseSlot("A");CloseSlot("B");}
        """;
}
