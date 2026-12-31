using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// A complete copied native graph is one declaration and immutable native
// topology, with independently editable, versioned owned code records.
// Every leaf is re-homed and re-stamped by the native definition operation.
internal static class NativeProviderGraphCopy
{
    internal sealed record Donor(string Feature,FunctionSignature Signature,string Id,ObservedBlueprint Observed,string Path)
    {
        public string Target=>Observed.BodyTarget;
        public RevisionTarget[] Basis=>[new(Observed.ScopeId,"$graph"),..Observed.Sources.Keys.Order(StringComparer.Ordinal)
            .Select(key=>new RevisionTarget(Observed.ScopeId,"node:"+key))];
        public long Version(Func<RevisionTarget,RevisionValue?> get)
        {
            long version=0;
            foreach(var key in Basis)
            {
                if(get(key) is not { } found)return 0;
                version=checked(version+found.Version);
            }
            return version;
        }
    }
    internal sealed record Record(RevisionTarget Target,string Path,string Key,byte[] Template)
    {
        public byte[] Write(string text)=>DirectNodeSave.ReplaceSource(Template,text);
    }
    internal sealed record Snapshot(ObservedBlueprint Observation,string Path,RevisionTarget View,Record[] Records)
    {
        public RevisionTarget[] Targets=>[View,..Records.Select(row=>row.Target)];
    }
    internal static Snapshot SingleMethod(ObservedBlueprint observation,string graphPath,string recordPath)
    {
        var key=CreatedBlueprint.Node;
        return new(observation,graphPath,new(observation.ScopeId,"$graph"),
            [new(new(observation.ScopeId,"node:"+key),recordPath,key,observation.Sources[key])]);
    }

    internal static Snapshot Create(Donor donor,string implementationSource,string path,Func<string,string> recordLeaf,bool batch=false)
    {
        var original=donor.Observed;
        if(original.Sources.Values.Any(bytes=>ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers")))
            throw new InvalidDataException("Native helper graph copying requires exact helper region correspondence");
        var implementation=new Parser(implementationSource,"<private-graph-copy>").ParseElement();
        var originalImplementation=new Parser(original.ImplementationSource,"<copy-source>").ParseElement();
        var context=FeatureBlueprint.ImplementationContext(implementation);
        var priorContext=FeatureBlueprint.ImplementationContext(originalImplementation);
        var graph=ObservedBlueprint.ParseObject(original.GraphBytes);
        var nodes=BlueprintTree.Nodes(graph).ToArray();
        if(nodes.Length is <1 or >32||original.Sources.Count is <1 or >16||
            nodes.Any(entry=>entry.Node["kind"]?.ToString() is not ("code" or "graph" or "call" or "export" or "set")))
            throw new InvalidDataException("Bounded native graph copy required");
        foreach(var entry in nodes)
        {
            var node=entry.Node;
            if(node["implementationContext"] is { } supplied)
            {
                if(!JsonNode.DeepEquals(supplied,priorContext))throw new InvalidDataException("Unproved copied method context");
                node["implementationContext"]=context.DeepClone();
            }
            if(node["kind"]?.ToString()=="code")node["implementation"]=recordLeaf(entry.Key);
        }
        graph["copySource"]=new JsonObject{["implementation"]=donor.Id,["target"]=donor.Target,
            ["bodyOrigin"]=original.Implementation,["sourceKind"]="blueprint"};
        var contracts=original.Contracts(graph);
        var defs=FeatureBlueprint.Execute(new JsonObject{
            ["operation"]="featureBlueprintNodes",["featureSource"]=original.FeatureSource,
            ["graph"]=graph.DeepClone(),["featureContracts"]=contracts,
            ["implementationContext"]=context.DeepClone(),["bodyTarget"]=donor.Target});
        if(defs["state"]?.ToString()!="node-definitions"||defs["nodes"] is not JsonArray root)
            throw new InvalidDataException("Native copied nodes not admitted");
        var definitions=root.Concat(defs["nestedNodes"]?.AsArray()??new JsonArray()).ToDictionary(node=>node!["id"]!.GetValue<string>(),StringComparer.Ordinal);
        var sources=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var records=new List<Record>();string directory=DeclarationInventory.DirectoryPart(path);
        string scope=batch&&donor.Target!="common"?implementation.Id+"#blueprint-"+donor.Target:implementation.Id;
        foreach(var (key,bytes) in original.Sources.OrderBy(row=>row.Key,StringComparer.Ordinal))
        {
            var record=ObservedBlueprint.ParseObject(bytes);
            record["definitionHash"]=definitions[key]!["definitionHash"]!.DeepClone();
            byte[] newBytes=LegacyRead.Encode(record.ToJsonString(),false);
            sources.Add(key,newBytes);
            string leaf=recordLeaf(key);
            records.Add(new(new(scope,"node:"+key),directory.Length==0?leaf:directory+"/"+leaf,key,newBytes));
        }
        var observation=new ObservedBlueprint(implementation.Id,"",original.FeatureSource,implementationSource,
            LegacyRead.Encode(graph.ToJsonString(),false),sources)
        {
            ScopedProviderProof=true,ScopedBatchProof=batch,ScopedCopyDonor=donor.Id,ScopedCopyOrigin=original.Implementation,
            ScopedCopySourceKind="blueprint",ImportedCalls=original.ImportedCalls,CallContracts=original.CallContracts,
            BodyTarget=donor.Target
        };
        observation.Verify();
        return new(observation,path,new(observation.ScopeId,"$graph"),records.ToArray());
    }
}
