using System.Text.Json.Nodes;
using Confectory.Core;

// Coalesce only the read-only guards over one exact supplied draft snapshot.
// No result survives this request: every guard still executes, and any
// intermediate physical materialization is left to the original caller.
internal static class InformationGuardBatch
{
 internal static JsonObject Execute(JsonObject request, Func<Element,string> formatElement, Func<Manifest,string> formatManifest)
 {
  string action=request["action"]!.GetValue<string>();
  if(request["units"] is not JsonObject || request["project"] is not JsonValue || request["namespace"] is not JsonValue)
   throw new ArgumentException("Exact project guard snapshot required");
  if(action=="prepare"){
   if(request["declaration"] is not JsonObject)throw new ArgumentException("Explicit declaration required");
  }else if(request["selected"] is not JsonArray)throw new ArgumentException("Exact selected guards required");
  // The same read-only request object is passed sequentially. No guard mutates
  // its input; private candidate documents are cloned by their existing code.
  request["action"]=action=="prepare"?"prepare":"validate";
  JsonObject Property()=>InformationFunctionPropertyGuards.Execute(request);
  JsonObject Type()=>FunctionNativeTypes.Guards(request,formatManifest);
  JsonObject Body()=>InformationFunctionBodyGuards.Execute(request,formatElement,formatManifest);
  bool Observations(bool noReads=false){
   // Only a snapshot with no host materialization may combine the sequence.
   if(BlueprintPropertyObservations.Query(request)["checks"]!.AsArray().Count!=0)return false;
   var project=request["project"]!.DeepClone();request.Remove("project");
   try{
    request["action"]="headers";if(Body()["ids"]!.AsArray().Count!=0)return false;
    request["action"]="graphs";if(Body()["ids"]!.AsArray().Count!=0)return false;
   }finally{request["project"]=project;request["action"]="validate";}
   var body=Body();return !noReads||body["reads"] is JsonArray{Count:0};
  }
  // A reusable transaction proof is only issued for the explicit ordinary
  // two-unit scalar receipt. These guards cannot enter native/assignment,
  // property graph or registered type read paths for this exact shape.
  bool PureScalarSnapshot(){
   if(request["selected"] is not JsonArray{Count:2} selected)return false;
   var ids=selected.Select(id=>id!.ToString()).ToHashSet(StringComparer.Ordinal);var units=request["units"]!.AsObject();
   string manifest=request["namespace"]!.ToString()+"::ProjectManifest";
   if(ids.Count!=2||!ids.Contains(manifest)||units[manifest]?["kind"]?.ToString()!="project")return false;
   string owner=ids.Single(id=>id!=manifest);
   // A previously confirmed clean peer may retain an ordinary scalar
   // receipt. It is still part of the exact supplied snapshot and has no
   // native/assignment/property read scope, even if it mentions the manifest.
   bool ScalarReceipt(string id,JsonNode? unit){
    if(unit is not JsonObject||unit["kind"]?.ToString()!="object"||unit["slotSaveReceipt"] is not JsonObject receipt||receipt.Count!=8||
       receipt.Any(p=>p.Key is not ("version" or "owner" or "uiSurface" or "declaration" or "priorOwner" or "intents" or "sources" or "readGuards")))return false;
    return receipt["version"]?.GetValue<int>()==3&&receipt["owner"]?.ToString()==id&&receipt["priorOwner"] is null&&receipt["intents"] is JsonArray{Count:0}&&receipt["readGuards"] is JsonObject{Count:0}&&
       receipt["sources"] is JsonObject{Count:2} sources&&sources[id]?["kind"]?.ToString()=="object"&&sources[manifest]?["kind"]?.ToString()=="project"&&
       receipt["declaration"] is JsonObject declaration&&declaration.Count==3&&declaration["id"]?.ToString()==id&&declaration["hash"] is JsonValue&&declaration["changes"] is JsonArray{Count:1} changes&&changes[0] is JsonObject change&&change.Count==4&&change["type"]?.ToString()=="data"&&change["path"] is JsonArray{Count:1}&&change["valueJson"] is JsonValue&&change["contract"] is JsonObject{Count:3} contract&&contract["kind"]?.ToString()=="general"&&contract["cardinality"]?.ToString()=="single"&&contract["type"]?.ToString() is ("string" or "long");
   }
   if(!ScalarReceipt(owner,units[owner]))return false;
   foreach(var row in units){var value=row.Value!;if(value["kind"]?.ToString() is "blueprint" or "blueprint-node"||value["asyncTransition"] is not null||value["cellRemovalPending"] is not null||value["propertyObservations"] is not null)return false;
    if(!ids.Contains(row.Key)&&!JsonNode.DeepEquals(value["draft"],value["original"]))return false;
    if(row.Key!=owner&&value["slotSaveReceipt"] is not null&&(value["atomicEditGroup"] is not null||!ScalarReceipt(row.Key,value)))return false;
    if(value["atomicEditGroup"] is JsonArray group&&(!ids.Contains(row.Key)||group.Count!=2||!ids.SetEquals(group.Select(id=>id!.ToString()))))return false;
   }
   return true;
  }
  switch(action){
   case "selection":{
    var property=Property();var type=Type();
    var result=new JsonObject{["complete"]=true};
    // Caller explicitly requests this for a clean direct data-only selection.
    // Neither selection guard may contribute physical reads; observations
    // must also complete without intermediate host reads. Old tools simply
    // omit the optional observationsComplete field.
    if(request["combineObservations"]?.GetValue<bool>()==true&&property["reads"] is JsonArray{Count:0}&&type["reads"] is JsonArray{Count:0})
     result["observationsComplete"]=Observations(noReads:true);
    if(result["observationsComplete"]?.GetValue<bool>()==true&&request["allowTransactionReuse"]?.GetValue<bool>()==true&&PureScalarSnapshot())result["pureDataSnapshot"]=true;
    return result;
   }
   case "final":{
    var reads=new JsonArray();foreach(var result in new[]{Type(),Property(),Body()})foreach(var read in result["reads"]!.AsArray())reads.Add(read!.DeepClone());
    return new(){["reads"]=reads};
   }
   case "observations":return new(){["complete"]=Observations()};
   case "prepare":{
    var body=Body();
    if(body["required"]?.GetValue<bool>()==true||body["contexts"] is not null||body["reads"] is JsonArray bodyReads&&bodyReads.Count!=0)return new(){["complete"]=false};
    var property=Property();if(property["reads"]!.AsArray().Count!=0)return new(){["complete"]=false};
    var types=Type();if(types["reads"]!.AsArray().Count!=0)return new(){["complete"]=false};
    return new(){["complete"]=true,["body"]=body,["property"]=property,["types"]=types};
   }
   default:throw new ArgumentException("Unknown read-only guard batch");
  }
 }
}
