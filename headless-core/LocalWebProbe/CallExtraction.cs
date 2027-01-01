using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

// Pure preview from a confirmed composition. The client edits the result as
// an ordinary draft and submits through the normal graph/recipe transaction.
internal sealed partial class FunctionCreation
{
    internal sealed record Extracted(string Id,string Cell,string Name,string Signature,string OwnerSignature,JsonElement Calls);
    internal Extracted? Extract(string owner,string first,string last,string? use,Func<RevisionTarget,bool> visible)
    {
        if(!composed.TryGetValue(owner,out var current)||!LinearCalls(current)||!CanUseFunction(owner,visible)||
           Replacement(owner,current,visible)?.Chain is not {Linear:{} sites} chain)return null;
        var rows=JsonNode.Parse(current.GetRawText())!.AsArray();
        var header=rows[0]!.AsObject();
        if(header.ContainsKey("executionTarget"))return null;
        var layout=header["layout"] as JsonArray;
        var defs=header["localFunctions"] as JsonArray??new JsonArray();
        var inputs=new JsonArray();var args=new JsonObject();var outputs=new JsonArray();
        int begin=sites.ToList().FindIndex(x=>x.Cell==first),end=sites.ToList().FindIndex(x=>x.Cell==last);
        if(begin<0||end<begin||end-begin>=8||use==null&&begin==end)return null;
        var selected=sites.Skip(begin).Take(end-begin+1).ToArray();
        var keys=selected.Select(x=>x.Cell).ToHashSet(StringComparer.Ordinal);
        if(selected.Any(x=>x.Function.OnCompletionOf!=null||x.Function.Id.StartsWith("$local:",StringComparison.Ordinal))||
           sites.Any(s=>s.Function.OnCompletionOf is {} parent&&keys.Contains(parent)))return null;
        // A range must lie wholly inside one arm. The compact row array
        // alone cannot distinguish adjacent siblings or a guard from a step.
        int ordinal=1;
        while(sites.Any(s=>s.Cell=="step_call"+ordinal))ordinal++;
        string cell="step_call"+ordinal;
        bool Splice(JsonArray list){
            for(int i=0;i<list.Count;i++){
                if(list[i] is JsonObject block){
                    foreach(string child in new[]{"children","yes","no"})
                        if(block[child] is JsonArray branch&&Splice(branch))return true;
                }else if(list[i]?.ToString()==first){
                    if(i+selected.Length>list.Count||!selected.Select(x=>x.Cell).SequenceEqual(
                       list.Skip(i).Take(selected.Length).Select(n=>n?.ToString())))return false;
                    foreach(var _ in selected)list.RemoveAt(i);
                    list.Insert(i,cell);return true;
                }
            }
            return false;
        }
        if(layout!=null&&!Splice(layout))return null;
        var metadata=new JsonObject();
        foreach(var k in new[]{"parameters","exports","locals","layout","localFunctions","async"})
            if(header.Remove(k,out var prop))metadata.Add(k,prop);
        var body=new JsonArray();
        static IEnumerable<JsonObject> References(JsonNode? value){
            if(value is JsonObject map){
                if(map["node"]!=null||map["local"]!=null&&map.Count==1||map["input"]!=null&&map.Count==1)yield return map;
                foreach(var (name,v) in map)if(name is not ("constant" or "localFunctions" or "receiverScope"))
                    foreach(var child in References(v))yield return child;
            }else if(value is JsonArray items)
                foreach(var v in items)foreach(var child in References(v))yield return child;
        }
        bool Internal(JsonObject v)=>v["node"] is {} key&&keys.Contains(key.ToString().Split('.')[0]);
        string Unique(string hint){
            var names=inputs.Concat(outputs).Select(x=>x!["name"]!.ToString()).ToHashSet();
            string name=hint;int i=1;
            while(names.Contains(name))name=hint[..Math.Min(hint.Length,27)]+"_"+i++;
            return name;
        }
        foreach(var (key,fn) in selected){
            var row=rows[begin]!.AsObject();rows.RemoveAt(begin);
            if(row["localFunctionId"]!=null)return null;
            body.Add(row);
            var pins=row["arguments"]!.AsObject();
            foreach(var p in fn.Signature.Args.Where(p=>!p.IsOut)){
                var value=pins[p.Name]!;
                var reads=References(value).ToArray();
                if(reads.Any(Internal)){
                    if(!reads.All(Internal))return null;
                    continue;
                }
                // Expose first-call pins, then external dependencies. Keep
                // constants within the rest of the body as implementation.
                if(key!=first&&reads.Length==0)continue;
                string name=Unique(p.Name);
                inputs.Add(new JsonObject{["name"]=name,["type"]=p.Type});
                args[name]=value.DeepClone();
                pins[p.Name]=new JsonObject{["input"]=name};
            }
        }
        var downstream=References(rows).Concat(References(metadata)).Where(Internal).ToArray();
        var redirects=new Dictionary<string,string>{{last,cell}};
        foreach(var (key,fn) in selected){
            void Export(string source,string name,string type){
                if(!downstream.Any(n=>n["node"]!.ToString()==source))return;
                name=Unique(name);
                outputs.Add(new JsonObject{["name"]=name,["type"]=type,["node"]=source});
                redirects.Add(source,cell+"."+name);
            }
            if(key!=last)Export(key,"result",fn.Signature.Return);
            foreach(var pin in fn.Signature.Args.Where(p=>p.IsOut))Export(key+"."+pin.Name,pin.Name,pin.Type);
        }
        if(inputs.Count==0||inputs.Count+outputs.Count>4)return null;
        foreach(var v in downstream){
            if(!redirects.TryGetValue(v["node"]!.ToString(),out string? mapped))return null;
            v["node"]=mapped;
        }
        string id=use??Guid.NewGuid().ToString("N");
        string title="지역 함수";int suffix=1;
        while(defs.Any(d=>d!["name"]!.ToString()==title))title="지역 함수 "+(++suffix);
        var def=new JsonObject{["id"]=id,["name"]=title,["parameters"]=inputs,["calls"]=body,["type"]=selected[^1].Function.Signature.Return};
        if(outputs.Count!=0)def["exports"]=outputs;
        if(chain.Mode!=null)def["frameMode"]=chain.Mode;
        if(SequenceSignature(JsonSerializer.SerializeToElement(def),def["type"]!.ToString(),false) is not {} sig)return null;
        if(use!=null){
            var existing=defs.FirstOrDefault(d=>d!["id"]!.ToString()==use);
            if(existing?["parameters"]==null||existing["frameMode"]?.ToString()!=chain.Mode||
               SequenceSignature(JsonSerializer.SerializeToElement(existing),existing["type"]!.ToString(),false)?.Signature.Format()!=sig.Signature.Format())return null;
            title=existing["name"]!.ToString();
        }else defs.Add(def);
        var call=new JsonObject{["cell"]=cell,["id"]="$local:"+id,["signature"]=sig.Signature.Format(),
            ["arguments"]=args,["localFunctionId"]=id};
        if(chain.Mode!=null)call["frameMode"]=chain.Mode;
        rows.Insert(begin,call);
        if(metadata["localFunctions"]==null)metadata.Add("localFunctions",defs);
        foreach(var (key,v) in metadata)rows[0]![key]=v!.DeepClone();
        return new(id,cell,title,sig.Signature.Format(),widgetFunctions[owner].Signature.Format(),JsonSerializer.SerializeToElement(rows));
    }
}

internal sealed partial class TargetCollaborationProbe
{
    object? PreviewExtract(Session author,string owner,string first,string last,string? use,long revision){
        var target=new RevisionTarget(owner,FunctionCreation.Rewire);
        if(revision!=journal.Revision||functions==null||journal.IsUncertain||!MayWrite(author,target)||
            !CanReceive(author.Role,target)||!WidgetOwner(author.Role)||author.Role.Participant)return null;
        bool Visible(RevisionTarget t)=>McpTargetVisible(author.Role,t);
        if(functions.Extract(owner,first,last,use,Visible) is not {} plan)return null;
        var signature=plan.OwnerSignature;
        var command=JsonSerializer.SerializeToElement(new{revision,signature,calls=plan.Calls});
        if(PlanChain(author,target,command)==null)return null;
        return new{revision,signature,function=owner,plan.Id,plan.Cell,plan.Name,contract=plan.Signature,calls=plan.Calls};
    }
    IResult CompositionView(Session author,IQueryCollection query){
        if(query["extract"].FirstOrDefault() is not {} owner)return ChainEditor(author,query["body"].FirstOrDefault());
        return long.TryParse(query["revision"],out long revision)&&
            PreviewExtract(author,owner,query["first"].ToString(),query["last"].ToString(),query["use"].FirstOrDefault(),revision) is {} plan?
            Results.Json(plan):Results.Conflict(new{error="같은 실행 경로의 연속 호출과 입력·출력 이름 및 형식을 확인하세요. 입출력은 합계 4개까지입니다. 확정 버전이 바뀌면 다시 여세요."});
    }
}
