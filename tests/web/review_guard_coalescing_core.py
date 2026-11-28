"""Compile actual ValidateReviewSelection; exact draft basis and old-tool fallback."""
import os,sys,tempfile,subprocess
from pathlib import Path
repo=Path(sys.argv[1]).resolve()
with tempfile.TemporaryDirectory(prefix="cf-review-guard-coalescing-") as folder:
    root=Path(folder)
    (root/"probe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>')
    source=r'''
using System.Text.Json.Nodes;
class Calls {
 public Func<string,string[],string[]> Changes=null!;
 public Func<string,string,string[]> CreationGroup=null!,CreationOwners=(h,id)=>Array.Empty<string>(),Read=(h,id)=>throw new Exception("unexpected read");
 public Func<string,string,string> Metadata=null!;
 public Func<string,string[]> Snapshot=path=>throw new Exception("unexpected physical read");
}
class Program {
 static void Review(string handle,string[] selected,Calls calls){ BODY }
 static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
 static void Main(){
  foreach(string mode in new[]{"exact","old-tool","not-complete","changed-units","changed-identity","dirty-peer","blueprint","mixed-selection","transaction","transaction-change","transaction-wrong-thread","transaction-wrong-state","transaction-old-tool"}){
   string h=Guid.NewGuid().ToString("N"),key="Confectory.EditWorkspace."+h,root=Path.GetTempPath(),owner="Owned::Owner",manifest="Owned::ProjectManifest",peer="Owned::Peer";
   var selected=mode=="mixed-selection"?new[]{owner,manifest,peer}:new[]{owner,manifest};
   JsonObject Unit(string kind,string path,string text)=>new(){["kind"]=kind,["path"]=path,["baseline"]="baseline",["draft"]=text,["original"]=text,["revision"]=1L};
   var units=new JsonObject{[owner]=Unit("object","Owner.celem","old"),[manifest]=Unit("project","project.cpack","manifest"),[peer]=Unit("object","Peer.celem","peer")};
   units[owner]!["draft"]="new";units[owner]!["atomicEditGroup"]=new JsonArray(owner,manifest);
   units[manifest]!["atomicEditGroup"]=new JsonArray(owner,manifest);
   units[owner]!["slotSaveReceipt"]=new JsonObject{["declaration"]=new JsonObject{["changes"]=new JsonArray(new JsonObject{["type"]="data",["path"]=new JsonArray("Count"),["contract"]=new JsonObject{["kind"]="general",["cardinality"]="single",["type"]="long"},["valueJson"]="1"})},["readGuards"]=new JsonObject()};
   if(mode=="dirty-peer")units[peer]!["draft"]="unsaved";
   if(mode=="blueprint")units["Owned::Body/body:common"]=Unit("blueprint","graph.json","{}");
   var state=new JsonObject{["project"]=Path.Combine(root,"project.cpack"),["root"]=root,["namespace"]="Owned",["units"]=units};AppDomain.CurrentDomain.SetData(key,state);
   string memoKey="Confectory.EditWorkspace.ConfirmGuards."+h;var memo=new JsonObject{["selected"]=new JsonArray(selected.Select(id=>JsonValue.Create(id)).ToArray())};
   bool transaction=mode.StartsWith("transaction",StringComparison.Ordinal);
   if(transaction)AppDomain.CurrentDomain.SetData(memoKey,(Environment.CurrentManagedThreadId+(mode=="transaction-wrong-thread"?1:0),mode=="transaction-wrong-state"?state.DeepClone().AsObject():state,memo));
   int selection=0,observations=0,groups=0,regular=0;bool offered=false;
   var calls=new Calls{Changes=(handle,ids)=>new[]{owner,"Owner.celem","baseline","new"},CreationGroup=(handle,id)=>{
     groups++;if(mode=="changed-units")units[peer]!["revision"]=2L;if(mode=="changed-identity")state["project"]=Path.Combine(root,"other.cpack");return new[]{owner,manifest};
    },Metadata=(op,input)=>{
     var request=JsonNode.Parse(input)!;Check(op=="informationGuardBatch"||mode=="mixed-selection","unexpected metadata "+op);
     if(op!="informationGuardBatch"){regular++;return op=="blueprintPropertyObservations"?"{\"checks\":[]}":request["action"]?.ToString() is "headers" or "graphs"?"{\"ids\":[]}":"{}";}
     if(request["action"]?.ToString()=="selection"){
      selection++;offered=request["combineObservations"]?.GetValue<bool>()==true;
      if(transaction&&request["allowTransactionReuse"]?.GetValue<bool>()==true&&mode!="transaction-old-tool")return "{\"complete\":true,\"observationsComplete\":true,\"pureDataSnapshot\":true}";
      return mode=="old-tool"?"{\"complete\":true}":mode=="not-complete"?"{\"complete\":true,\"observationsComplete\":false}":"{\"complete\":true,\"observationsComplete\":true}";
     }
     Check(request["action"]?.ToString()=="observations","unexpected guard action");observations++;return "{\"complete\":true}";
    }};
   try{Review(h,selected,calls);Check(groups>=2,"group checks must still run");
    if(transaction){
     if(mode=="transaction-change")units[peer]!["revision"]=2L;
     Review(h,selected,calls);Check(groups>=4,"all repeated host group checks must still run");
     Check(selection==(mode=="transaction"?1:2),"exact transaction proof gate");Check(observations==0,"combined observations must remain covered");
     AppDomain.CurrentDomain.SetData(memoKey,null);Review(h,selected,calls);Check(selection==(mode=="transaction"?2:3),"reuse must not survive scope removal");
     Console.WriteLine("PASS "+mode);continue;
    }
    if(mode=="mixed-selection")Check(selection==0&&observations==0&&regular>0,"mixed selection must retain ordinary guard path");
    else{Check(selection==1,"selection missing");Check(offered==(mode is not ("dirty-peer" or "blueprint")),"wrong offer gate");Check(observations==(mode=="exact"?0:1),"wrong observation fallback");}
    Console.WriteLine("PASS "+mode);
   }finally{AppDomain.CurrentDomain.SetData(memoKey,null);AppDomain.CurrentDomain.SetData(key,null);}
  }
 }
}
'''.replace('BODY',(repo/'packs/edit-workspace/ValidateReviewSelection.csbody').read_text())
    (root/'Program.cs').write_text(source)
    subprocess.run([os.environ['CONFECTORY_DOTNET'],'run','--project',str(root/'probe.csproj'),'-c','Release'],check=True)
