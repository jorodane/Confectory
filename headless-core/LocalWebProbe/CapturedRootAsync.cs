using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Only an exact, directly owned standalone entry with no captured caller
// or opaque source dependency. Existing native signatures and selected
// leaf body are retained, never inferred from source text.
internal sealed class CapturedRootAsync
{
    public string Feature {get;}
    public string Implementation {get;}
    public string Path {get;}
    public byte[] Original {get;}
    public string Node {get;}
    public string Before {get;}
    public string Current {get;private set;}
    public bool Enabled {get;private set;}=true;
    public bool Changed=>Current!=Before;
    public bool PublicBranches{get;}
    public RevisionTarget? Caller{get;}
    public RevisionTarget Target=>new(Implementation,(PublicBranches?"$root-branches:":"$root-async:")+Node);
    public RevisionTarget[] Affected=>Caller is { } caller?[new(Feature,"$contract"),caller]:[new(Feature,"$contract")];
    public RevisionTarget Body=>new(Implementation,"node:"+Node);
    CapturedRootAsync(string feature,string implementation,string path,byte[] original,string node,string before,RevisionTarget? caller=null)
    {Feature=feature;Implementation=implementation;Path=path;Original=original;Node=node;Before=Current=before;Caller=caller;PublicBranches=caller is not null;}
    public static CapturedRootAsync? Admit(ReconstructionInputs? inputs,ObservedBlueprint observed,ClosedContractProof proof)
    {
        if(inputs?.Selection is not {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope}||!proof.Enabled||observed.BodyTarget!="common"||
            observed.ProvenLocalInheritance||observed.VariantProof||observed.ImportedCalls||observed.ScopedNativeProof||observed.IsPropertyGraph)return null;
        try
        {
            var (manifest,path)=inputs.CatalogManifests().First();
            var feature=new Parser(observed.FeatureSource,"<entry-async-proof>").ParseElement();
            var provider=new Parser(observed.ImplementationSource,"<entry-async-proof>").ParseElement();
            if(manifest.Entry!=feature.Id||!manifest.SupportsStandalone||feature.Parent is not null||BlueprintExecutionBranches.Has(feature)||BlueprintAsync.Has(feature)||
                feature.Values.Count!=0||feature.DescriptionPresent||feature.Signature is not {Args.Count:0,Return:"int"}||
                feature.Provides.Count!=1||feature.Provides.GetValueOrDefault(feature.Id)?.Id!=provider.Id||provider.Id!=observed.Implementation||
                provider.Parent is not null||provider.Imports.Count!=0||provider.Bodies.Count!=1||
                provider.Bodies.GetValueOrDefault("common")?.SourceKind!="blueprint"||
                !proof.ExactRoot(feature.Id,provider.Id,5))return null;
            // Compare the exact parsed native declaration rather than strip
            // metadata or reconstruct unsupported attached declarations.
            if(feature.Fields.Count!=0||feature.Data.Count!=0||feature.Options.Count!=0||feature.Imports.Count!=0||feature.Bodies.Count!=0||
                feature.Contains.Count!=0||feature.Uses.Count!=0||feature.Requires.Count!=0||feature.Includes.Count!=0||feature.Modules.Count!=0||feature.Defaults.Count!=0||
                feature.Tool is not null)return null;
            var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
            if(graph["profile"]?.ToString()!=FeatureBlueprint.SwitchProfile||graph["schema"]?.GetValue<int>()!=1||
                graph["nodes"] is not JsonArray{Count:1} nodes||nodes[0] is not JsonObject node||node["kind"]?.ToString()!="code"||
                node["control"]?.ToString()!="next"||node["signature"]?["args"] is not JsonArray{Count:0}||
                node["signature"]?["return"]?.ToString()!="int"||node["arguments"] is not JsonObject{Count:0}||
                node["implementationContext"] is not null||node["executionEnum"] is not null||node["retainedCode"] is not null||
                node["async"] is not null||graph["locals"] is JsonArray {Count:>0}||
                graph["edges"] is not JsonArray{Count:1} edges||graph["exits"] is not JsonObject{Count:1} exits||
                exits["return"]?["node"]?.ToString()!=node["id"]?.ToString()||edges[0]?["to"]?.ToString()!="exit:return"||
                edges[0]?["port"]?.ToString()!="next")return null;
            string nodeId=node["id"]!.GetValue<string>();
            if(!observed.Sources.TryGetValue(nodeId,out var bytes)||ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"))return null;
            var locator=manifest.Elements.Values.Single(row=>inputs.CatalogDeclaration(path,row).Id==feature.Id);
            string dir=DeclarationInventory.DirectoryPart(path),relative=dir.Length==0?locator.Path:dir+"/"+locator.Path;
            if(!inputs.Files.TryGetValue(relative,out var original)||LegacyRead.Decode(original)!=observed.FeatureSource)return null;
            return new(feature.Id,provider.Id,relative,original,nodeId,observed.FeatureSource);
        }
        catch(Exception e)when(e is JsonException or InvalidDataException or InvalidOperationException or BuildError or ArgumentException or KeyNotFoundException){return null;}
    }
    static string Normalized(string text)=>string.Join("\n",text.Replace("\r\n","\n",StringComparison.Ordinal).Split('\n').Select(line=>line.Trim()).Where(line=>line.Length>0));
    public static CapturedRootAsync? AdmitPublic(ReconstructionInputs? inputs,ObservedBlueprint observed)
    {
        if(inputs?.Selection is not {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope}||observed.BodyTarget!="common"||
            observed.ProvenLocalInheritance||observed.VariantProof||observed.ImportedCalls||observed.ScopedNativeProof||observed.IsPropertyGraph)return null;
        try
        {
            var feature=new Parser(observed.FeatureSource,"<public-root-proof>").ParseElement();
            if(!BlueprintExecutionBranches.Has(feature)||BlueprintAsync.Has(feature)||feature.Parent is not null||
                feature.Values.Count!=1||feature.DescriptionPresent||feature.Signature is not {Args.Count:0,Return:"int"}||
                feature.Provides.Count!=1||feature.Provides.GetValueOrDefault(feature.Id)?.Id!=observed.Implementation||
                feature.Fields.Count!=0||feature.Data.Count!=0||feature.Options.Count!=0||feature.Imports.Count!=0||feature.Bodies.Count!=0||
                feature.Contains.Count!=0||feature.Uses.Count!=0||feature.Requires.Count!=0||feature.Includes.Count!=0||feature.Modules.Count!=0||feature.Defaults.Count!=0||
                feature.Tool is not null)return null;
            var provider=new Parser(observed.ImplementationSource,"<public-root-proof>").ParseElement();
            if(provider.Parent is not null||provider.Imports.Count!=0||provider.Bodies.Count!=1||provider.Id!=observed.Implementation||
                provider.Bodies.GetValueOrDefault("common")?.SourceKind!="blueprint")return null;
            var (manifest,path)=inputs.CatalogManifests().First();
            if(PackPaths.Namespace(feature.Id)!=manifest.Namespace)return null;
            var declarations=inputs.CatalogManifests().SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))).ToArray();
            var consumers=declarations.Where(e=>e.Imports.Values.Any(i=>i.Id==feature.Id)).ToArray();
            if(consumers is not [var consumer]||consumer.Kind!="implementation"||consumer.Parent is not null||consumer.Bodies.Count!=1||
                consumer.Bodies.GetValueOrDefault("common")?.SourceKind!="csharp"||consumer.Signature is not {Args.Count:0,Return:"int"}||
                PackPaths.Namespace(consumer.Id)!=manifest.Namespace||
                consumer.Imports.Values.Count(i=>i.Id==feature.Id)!=1)return null;
            var import=consumer.Imports.Single(row=>row.Value.Id==feature.Id);
            if(import.Value.Scope is not null||!import.Value.Signature.Matches(feature.Signature))return null;
            string alias=import.Key,symbol=Generation.Symbol(feature.Id);
            string expected=$"var provider=(global::Confectory.Contracts.{symbol}.IExecutionInvoke)calls.{alias};\n"+
                "var branch=provider.InvokeExecution(out int value);\n"+
                "Console.WriteLine(\"public-branch=\"+(int)branch+\";data=\"+value);\n"+
                $"Console.WriteLine(\"ordinary=\"+calls.{alias}.Invoke()); return 0;";
            var caller=new RevisionTarget(consumer.Id,"body:common");
            var source=inputs.AuthoredTargets().SingleOrDefault(row=>row.Target==caller&&row.Node is null);
            if(source is null||Normalized(source.Text)!=expected)return null;
            var proof=new ClosedContractProof(inputs,(relative,text)=>relative==source.Path&&Normalized(text)==expected);
            if(!proof.ExactRoot(feature.Id,provider.Id,5))return null;
            var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
            if(graph["profile"]?.ToString()!=FeatureBlueprint.SwitchProfile||graph["schema"]?.GetValue<int>()!=2||
                graph["executionExitMode"]?.GetValue<bool>()!=true||graph["nodes"] is not JsonArray{Count:1} nodes||
                nodes[0] is not JsonObject node||node["kind"]?.ToString()!="code"||node["control"]?.ToString()!="next"||
                node["signature"]?["args"] is not JsonArray{Count:0}||node["signature"]?["return"]?.ToString()!="void"||
                node["arguments"] is not JsonObject{Count:0}||node["implementationContext"] is not null||
                node["executionEnum"] is not null||node["retainedCode"] is not null||node["async"] is not null||
                graph["locals"] is JsonArray{Count:>0}||graph["edges"] is not JsonArray{Count:1}||
                graph["exits"] is not JsonObject{Count:1} exits)return null;
            BlueprintExecutionBranches.ValidateReturnSelections(feature,exits,exits);
            string nodeId=node["id"]!.GetValue<string>();
            if(!observed.Sources.TryGetValue(nodeId,out var bytes)||ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"))return null;
            var locator=manifest.Elements.Values.Single(row=>inputs.CatalogDeclaration(path,row).Id==feature.Id);
            string dir=DeclarationInventory.DirectoryPart(path),relative=dir.Length==0?locator.Path:dir+"/"+locator.Path;
            if(!inputs.Files.TryGetValue(relative,out var original)||LegacyRead.Decode(original)!=observed.FeatureSource)return null;
            return new(feature.Id,provider.Id,relative,original,nodeId,observed.FeatureSource,caller);
        }
        catch(Exception e)when(e is JsonException or InvalidDataException or InvalidOperationException or BuildError or ArgumentException or KeyNotFoundException){return null;}
    }
    public string PublicSource(JsonArray members)
    {
        var feature=new Parser(Before,"<entry-public-candidate>").ParseElement();
        BlueprintExecutionBranches.Set(feature,members);
        var original=new Parser(Before,"<entry-public-original>").ParseElement();
        if(JsonNode.DeepEquals(BlueprintExecutionBranches.Read(original),members))return Before;
        string value=feature.Values[BlueprintExecutionBranches.Metadata].Value.GetString()!;
        return $"function {Feature} {feature.Signature!.Format()} {{ provide {Feature} with {Implementation}; value {BlueprintExecutionBranches.Metadata} = {JsonSerializer.Serialize(value)}; }}";
    }
    public string Source(bool enabled,string completion)
    {
        if(!enabled)return Before;
        var feature=new Parser(Before,"<entry-async-candidate>").ParseElement();
        BlueprintAsync.Set(feature,completion);
        string value=feature.Values[BlueprintAsync.Metadata].Value.GetString()!;
        return $"function {Feature} {feature.Signature!.Format()} {{ provide {Feature} with {Implementation}; value {BlueprintAsync.Metadata} = {JsonSerializer.Serialize(value)}; }}";
    }
    public CapturedInformationReturns.Header? Header()=>Changed?new(Path,Original,LegacyRead.Encode(Current,LegacyRead.HasBom(Original))):null;
    public void Apply(string source)=>Current=source;
    public bool Validate(RevisionCommit commit)
    {
        if(commit.Changes[0].Target==Target)return Enabled;
        if(!Changed)return true;
        return !commit.Changes.Any(c=>(c.Target.ObjectId==Feature||c.Target.ObjectId==Implementation)&&c.Target!=Body||
            BlueprintInsertion.IsCallValue(c.Value)&&c.Value.TryGetProperty("feature",out var id)&&id.ValueKind==JsonValueKind.String&&id.GetString()==Feature);
    }
    public void Observe(RevisionCommit commit)
    {
        if(commit.Changes[0].Target==Target)return;
        foreach(var c in commit.Changes)
        {
            if(c.Target==Body)continue;
            if(c.Target==Caller){Enabled=false;continue;}
            if(c.Target.FieldId.StartsWith("body:",StringComparison.Ordinal)||c.Target.FieldId.StartsWith("node:",StringComparison.Ordinal))
            {
                if(c.Value.ValueKind!=JsonValueKind.String||!ClosedContractProof.LiteralBody(c.Value.GetString()!))Enabled=false;
            }
            else if(c.Target.FieldId.StartsWith('$')||c.Target.FieldId.Contains(':'))Enabled=false;
        }
    }
}
