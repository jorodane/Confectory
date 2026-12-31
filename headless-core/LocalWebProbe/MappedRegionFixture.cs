using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

// Only the disposable NativeAcceptance emitter calls this builder.
internal static partial class DeclaredBlueprintFixture
{
    internal static Dictionary<string,string> MappedRegion(bool timed)
    {
        const string ns="Integrated.LiveReference::";
        string name=timed?"Integrated.App::Start":ns+"Evaluate",body=name+"Body";
        string info=InformationStructs.Type(ns+"ForeignSchema"),handle=InformationReferences.Type(ns+"ForeignSchema");
        var inputs=timed?new List<Parameter>{new("int","amount")}:
            [new(info,"recordValue"),new(handle,"actor"),new(handle+"[]","team"),new("int[]","totals")];
        var signature=new FunctionSignature(timed?[]:inputs,"int");
        var metadata=timed?"value blueprintAsync = "+JsonSerializer.Serialize(JsonSerializer.Serialize(new{schema=1,completion="completion"}))+";":"";
        string feature=$"function {name} {signature.Format()} {{ {metadata} provide {name} with {body}; }}";
        string impl=$"implementation {body} for {name} {signature.Format()} {{ blueprint common \"mapped.graph.json\"; }}";
        var nodes=new JsonArray();var edges=new JsonArray();var sources=new Dictionary<string,string>();
        var graph=new JsonObject{["schema"]=1,["profile"]=timed?"async-acyclic-switch-v1":"sync-acyclic-implicit-out-v1",
            ["entry"]="first",["nodes"]=nodes,["edges"]=edges,["exits"]=new JsonObject{["return"]=new JsonObject{["node"]="check"}}};
        JsonObject Port(string node,string? output=null){
            var pin=new JsonObject{["node"]=node};if(output!=null)pin["output"]=output;return pin;
        }
        var relay=timed?new FunctionSignature([..inputs,new("int","side","out")],"int"):
            new FunctionSignature([..inputs,new(handle,"who","out"),new(handle+"[]","members","out"),new("int[]","items","out")],info);
        JsonObject Args(string? previous,int seed=0)=>timed?new JsonObject{["amount"]=previous==null?new JsonObject{["constant"]=seed}:Port(previous)}:
            previous==null?new JsonObject(inputs.Select(p=>new KeyValuePair<string,JsonNode?>(p.Name,new JsonObject{["input"]=p.Name}))):
            new JsonObject{["recordValue"]=Port(previous),["actor"]=Port(previous,"who"),["team"]=Port(previous,"members"),["totals"]=Port(previous,"items")};
        void Add(string id,FunctionSignature contract,JsonObject args,string code,string next,bool wait=false,string? owner=null){
            var node=new JsonObject{["id"]=id,["control"]="next",["kind"]="code",["intent"]="Process "+id,["arguments"]=args,
                ["signature"]=FeatureBlueprint.SignatureDocument(contract),["implementation"]=id+".node.json"};
            if(wait)node["async"]=true;
            if(owner!=null)node["branchOwner"]=owner;
            nodes.Add(node);sources.Add(id,code);
            edges.Add(new JsonObject{["from"]=id,["port"]="next",["to"]=next});
        }
        const string sync="who=actor;members=team;items=totals;recordValue.health+=totals[0];return recordValue;";
        Add("first",relay,Args(null,2),timed?"await global::System.Threading.Tasks.Task.Delay(2);side=amount*10;return amount+1;":sync,"second",timed);
        if(timed){
            Add("done",new([new("int","result")],"void"),new JsonObject{["result"]=Port("first","side")},
                "Console.WriteLine(\"done=\"+result);return;","return:first",owner:"first");
            edges.Add(new JsonObject{["from"]="first",["port"]="completion",["to"]="done"});
        }
        Add("second",relay,Args("first"),timed?"side=amount;return amount+2;":sync,"old");
        Add("old",relay,Args(null,7),timed?"side=amount;return amount;":sync,"check");
        if(timed)Add("check",new([new("int","result"),new("int","extra")],"int"),
            new JsonObject{["result"]=Port("old"),["extra"]=Port("old","side")},"Console.WriteLine(\"value=\"+result+\"/\"+extra);return 0;","exit:return");
        else Add("check",signature,Args("old"),"if(!actor.IsBound||!ReferenceEquals(actor.Target,team[0].Target))throw new Exception();return recordValue.health+totals[1];","exit:return");
        return RootFiles(name,feature,impl,"mapped.graph.json",timed?"start.celem":"evaluate.celem",timed?"start-body.celem":"evaluate-body.celem",graph,sources);
    }
}
