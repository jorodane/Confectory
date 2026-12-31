using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRouteEditor
{
    // Edit one existing, declared public return's branch identity while
    // preserving the exact native ordinary return binding. No change to
    // the function declaration/public ABI or caller declarations here.
    const string PublicReturnPrefix="$public-return:";
    readonly Dictionary<RevisionTarget,Route> publicReturns=new();
    readonly Dictionary<string,string> publicBranchLabels=new(StringComparer.Ordinal);
    Element? publicReturnFunction;
    void AdmitPublicReturns(JsonObject graph)
    {
        if(graph["profile"]?.ToString()!=FeatureBlueprint.SwitchProfile||graph["executionExitMode"]?.GetValue<bool>()!=true||
            graph["exits"] is not JsonObject exits||exits.Count is <1 or >16)return;
        var feature=new Parser(observed.FeatureSource,"<confirmed-public-return>").ParseElement();
        if(!BlueprintExecutionBranches.Has(feature)||BlueprintAsync.Has(feature)||feature.Parent is not null)return;
        var branches=BlueprintExecutionBranches.Read(feature);
        if(branches.Count is <1 or >16)return;
        var labels=branches.ToDictionary(row=>row!["id"]!.GetValue<string>(),row=>row!["name"]!.GetValue<string>(),StringComparer.Ordinal);
        labels.Add("none","분기 없음");
        var choices=labels.Keys.Order(StringComparer.Ordinal).ToArray();
        BlueprintExecutionBranches.ValidateReturnSelections(feature,exits,exits);
        publicReturnFunction=feature;
        foreach(var (id,label) in labels)publicBranchLabels.Add(id,label);
        foreach(var (exit,value) in exits)
        {
            var target=new RevisionTarget(observed.ScopeId,PublicReturnPrefix+exit);
            publicReturns.Add(target,new(target,exit,"public-return",value!["executionBranch"]!.GetValue<string>(),choices));
        }
    }
    bool IsPublicReturn(RevisionTarget target)=>publicReturns.ContainsKey(target);
    public IReadOnlyDictionary<string,string>? PublicReturnLabels(RevisionTarget target)=>IsPublicReturn(target)?publicBranchLabels:null;
    string PublicReturnValue(Route route)=>current["exits"]![route.From]!["executionBranch"]!.GetValue<string>();
    JsonObject? PublicReturnCandidate(Route route,string selected,JsonObject graph,Dictionary<string,byte[]> sources)
    {
        if(publicReturnFunction is null||!route.Choices.Contains(selected,StringComparer.Ordinal)||
            graph["exits"] is not JsonObject exits||exits[route.From] is not JsonObject exit)return null;
        var before=exits.DeepClone().AsObject();
        exit["executionBranch"]=selected;
        BlueprintExecutionBranches.ValidateReturnSelections(publicReturnFunction,before,exits);
        _=(observed with{Sources=sources}).Lower(graph);
        return graph;
    }
}
