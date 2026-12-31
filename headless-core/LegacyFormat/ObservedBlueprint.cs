using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// Detached, direct project-owned synchronous Blueprint. This is declaration
// and node-record validation only; it never assembles or executes authored code.
internal sealed record ObservedBlueprint(string Implementation, string Cell,
    string FeatureSource, string ImplementationSource, byte[] GraphBytes,
    Dictionary<string, byte[]> Sources)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string,string>? ReceiverBindings { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ProvenLocalInheritance { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ScopedProviderProof { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ScopedNativeProof { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ScopedBatchProof { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string ScopedCopySourceKind { get; init; }="csharp";
    [System.Text.Json.Serialization.JsonIgnore]
    public Dictionary<string,string>? ScopedContextContracts { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ScopedCopyDonor { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ScopedCopyOrigin { get; init; }
    // Detached admission of independently owned target graph variants.
    // Scope identity is separate from the native declaration identity.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool VariantProof { get; init; }
    // Only a newly journal-authored target variant with an exact common
    // implementation can participate in the native shared import union.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SharedVariant { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string BodyTarget { get; init; }="common";
    [System.Text.Json.Serialization.JsonIgnore]
    public string ScopeId => (BodyTarget=="common"||(ScopedProviderProof||ScopedNativeProof)&&!ScopedBatchProof)?Implementation:Implementation+"#blueprint-"+BodyTarget;
    // Runtime-only catalog derived from the approved baseline and validated
    // function creation receipts. It never changes the stored baseline format.
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string,string>? CallContracts { get; init; }
    // Derived anew from the exact captured native declarations at admission
    // and restart. These describe types, never runtime instances or values.
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string,string>? NativePropertyImports { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public JsonObject? NativePropertyContracts { get; init; }
    public static bool SupportedPropertyField(JsonNode field)=>
        field["supported"]?.GetValue<bool>()==true&&field["clrType"] is JsonValue&&
        field["cardinality"]?.ToString() is "single" or "multiple"&&
        (field["kind"]?.ToString()=="general"&&field["type"]?.ToString() is "int" or "long" or "bool" or "string"||
         field["kind"]?.ToString()=="compound"&&field["nativeStruct"] is JsonObject||
         field["kind"]?.ToString()=="enum"&&field["nativeEnum"] is JsonObject nativeEnum&&
            nativeEnum["profile"]?.ToString()==InformationEnums.Profile&&
            field["clrType"]?.ToString()==nativeEnum["clrType"]?.ToString()+(field["cardinality"]?.ToString()=="multiple"?"[]":"")||
         field["kind"]?.ToString()=="reference"&&field["clrType"]?.ToString() is "object" or "object[]");
    JsonObject? FieldContract(JsonObject node)
    {
        if(node["propertyOwner"]?.GetValue<string>() is not { } owner||NativePropertyContracts?[owner]?["fields"] is not JsonArray fields)return null;
        return fields.OfType<JsonObject>().SingleOrDefault(field=>field["name"]?.ToString()==node["field"]?.ToString()&&field["hash"]?.ToString()==node["fieldContractHash"]?.ToString());
    }
    // The native CLR object handle still requires the actual runtime
    // owner check. In the editor additionally reject definitely wrong
    // schema identities on typed live-reference-to-property connections.
    public bool PropertySourceCompatible(JsonObject source,JsonObject destination,string port)
    {
        var from=FieldContract(source);
        if(from?["kind"]?.ToString()!="reference"||!FeatureBlueprint.IsPropertyNode(destination["kind"]?.ToString()))return true;
        string schema=from["type"]!.GetValue<string>();
        if(port=="target")
            return from["cardinality"]?.ToString()=="single"&&
                NativePropertyContracts?[destination["propertyOwner"]!.GetValue<string>()]?["schemas"] is JsonArray available&&
                available.Any(id=>id?.ToString()==schema);
        var to=FieldContract(destination);
        return port=="value"&&to?["kind"]?.ToString()=="reference"&&to["type"]?.ToString()==schema&&
            to["cardinality"]?.ToString()==from["cardinality"]?.ToString();
    }
    public static bool PropertyProfile(string? profile)=>profile is FeatureBlueprint.PropertyProfile or FeatureBlueprint.PropertySetProfile or FeatureBlueprint.PropertyRefProfile;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsPropertyGraph=>NativePropertyContracts is not null;

    [System.Text.Json.Serialization.JsonIgnore]
    public string? LiveReader {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LiveSetter {get;init;}

    public JsonObject Contracts(JsonObject graph)
    {
        var contracts=new JsonObject();
        if(ScopedContextContracts is { } exact)
        {
            foreach(var (id,source) in exact.OrderBy(row=>row.Key,StringComparer.Ordinal))contracts[id]=source;
            return contracts;
        }
        if(NativePropertyImports is { } native)
        {
            foreach(var (id,source) in native.OrderBy(pair=>pair.Key,StringComparer.Ordinal))contracts[id]=source;
            return contracts;
        }
        if(LiveReader!=null&&!VariantProof&&BlueprintTree.Nodes(graph).Any(entry=>
            entry.Node["kind"]?.ToString()=="code"&&entry.Node["imports"] is JsonArray {Count:1} imports&&
            imports[0]?.ToString()==FeatureBlueprint.PropertyReader))
            contracts[FeatureBlueprint.PropertyReader]=LiveReader;
        if(LiveSetter!=null&&!VariantProof&&BlueprintTree.Nodes(graph).Any(entry=>
            entry.Node["kind"]?.ToString()=="code"&&entry.Node["imports"] is JsonArray {Count:1} imports&&
            imports[0]?.ToString()==FeatureBlueprint.PropertySetter))
            contracts[FeatureBlueprint.PropertySetter]=LiveSetter;
        foreach(string id in BlueprintTree.Nodes(graph).Where(entry=>entry.Node["kind"]?.ToString()=="call")
            .Select(entry=>entry.Node["feature"]!.GetValue<string>()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if(CallContracts is null||!CallContracts.TryGetValue(id,out var source))
                throw new InvalidDataException("Unknown admitted Blueprint call contract");
            contracts[id]=source;
        }
        return contracts;
    }

    // Builder requires the canonical typed imports in the physical implementation
    // declaration. Derive them exclusively from the visible confirmed native graph.
    public string ImplementationWithCalls(JsonObject graph)
    {
        if(VariantProof&&!SharedVariant&&BlueprintTree.Nodes(graph).Any(entry=>entry.Node["kind"]?.ToString()=="call"))
            throw new InvalidDataException("Target graph call imports require shared contract migration");
        string source=ImplementationSource;
        // Whole-method context owns its exact authored aliases. Do not
        // synthesize canonical graph-call aliases or remap native scopes.
        if(ScopedContextContracts is not null)return source;
        var implementation=new Parser(source,"<observed-implementation>").ParseElement();
        foreach(var (id,contract) in Contracts(graph))
        {
            var feature=new Parser(contract!.GetValue<string>(),"<admitted-call>").ParseElement();
            string alias=FeatureBlueprint.ImportAlias(id);
            if(implementation.Imports.TryGetValue(alias,out var prior))
            {
                if(prior.Id!=id||prior.Scope!=ReceiverBindings?.GetValueOrDefault(id)||!prior.Signature.Matches(feature.Signature))
                    throw new InvalidDataException("Conflicting canonical Blueprint import");
                continue;
            }
            if(ReceiverBindings?.ContainsKey(id)==true)throw new InvalidDataException("Missing approved receiver import");
            if(IsPropertyGraph)throw new InvalidDataException("Native property import must already be declared");
            source=LegacyDirectDataEdit.InsertStatement(source,$"import {id} as {alias} {feature.Signature!.Format(false)};");
        }
        return source;
    }

    internal static JsonObject ParseObject(byte[] bytes)
    {
        using var doc = JsonDocument.Parse(bytes);
        void Unique(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate Blueprint JSON property");
                    Unique(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (var item in element.EnumerateArray()) Unique(item);
        }
        Unique(doc.RootElement);
        return JsonNode.Parse(bytes)?.AsObject() ?? throw new InvalidDataException("Blueprint object required");
    }

    public (string BodyHash, string[] Nodes) Lower(JsonObject graph)
    {
        var result=Assemble(graph);
        return (result["bodyHash"]!.GetValue<string>(),BlueprintTree.Nodes(graph).Where(item=>item.Node["kind"]?.ToString()=="code").Select(item=>item.Key).ToArray());
    }

    // Pure native lowering: no compiler, execution, DLL, or authored writes.
    internal JsonObject Assemble(JsonObject graph)
    {
        var implementation = new Parser(ImplementationWithCalls(graph), "<observed-implementation>").ParseElement();
        var records = new JsonObject();
        var nodes = BlueprintTree.Nodes(graph).Where(item => item.Node["kind"]?.ToString() == "code").ToArray();
        foreach (var item in nodes) records[item.Key] = ParseObject(Sources[item.Key]);
        var result = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintAssemble", ["featureSource"] = FeatureSource,
            ["graph"] = graph.DeepClone(), ["featureContracts"] = Contracts(graph),
            ["propertyContracts"]=NativePropertyContracts?.DeepClone(),
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"] = BodyTarget, ["implementations"] = records
        });
        if (result["state"]?.ToString() != "source-assembled")
            throw new InvalidDataException("Selected Blueprint could not be lowered");
        return result;
    }

    // Root topology editing is intentionally narrower than native
    // admission. Nonserial native switch/async graphs retain their exact
    // topology and can expose only the captured owned code bodies.
    static bool SerialProfile(string? profile)=>profile is FeatureBlueprint.Profile or FeatureBlueprint.ImplicitProfile or FeatureBlueprint.MultiOutputProfile
        or FeatureBlueprint.LocalsProfile or FeatureBlueprint.RefNodesProfile or FeatureBlueprint.ExternalRefsProfile
        or FeatureBlueprint.AliasLocalsProfile or FeatureBlueprint.NestedProfile;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ImportedCalls { get; init; }
    public bool SerialEditable()
    {
        if(Cell.Length!=0||ImportedCalls||ScopedNativeProof||ScopedProviderProof)return false;
        var graph=ParseObject(GraphBytes);
        var entries=BlueprintTree.Nodes(graph).ToArray();
        if(!SerialProfile(graph["profile"]?.ToString())||entries.Any(entry=>entry.Node["control"]?.ToString()!="next")||
            graph["exits"] is not JsonObject {Count:1} exits||!exits.ContainsKey("return")||
            graph["edges"]!.AsArray().Count!=entries.Length||
            graph["edges"]!.AsArray().Any(edge=>edge?["port"]?.ToString()!="next"))return false;
        var next=graph["edges"]!.AsArray().ToDictionary(edge=>edge!["from"]!.GetValue<string>(),edge=>edge!["to"]!.GetValue<string>(),StringComparer.Ordinal);
        var visited=new HashSet<string>(StringComparer.Ordinal);
        string current=graph["entry"]!.GetValue<string>();
        while(next.TryGetValue(current,out var successor)&&visited.Add(current))current=successor;
        return current=="exit:return"&&visited.Count==entries.Length;
    }

    public void Verify()
    {
        var feature = new Parser(FeatureSource, "<observed-feature>").ParseElement();
        var implementation = new Parser(ImplementationSource, "<observed-implementation>").ParseElement();
        if (feature.Kind != "function" || implementation.Kind != "implementation" ||
            implementation.Id != Implementation || implementation.Function != feature.Id ||
            feature.Signature is null || !feature.Signature.Matches(implementation.Signature) ||
            (ScopedProviderProof||ScopedNativeProof?
                feature.Provides.Count!=0||feature.Parent is not null||implementation.Parent is not null||
                (!ScopedBatchProof?implementation.Bodies.Count!=1:implementation.Bodies.Count is <2 or >4||
                    !implementation.Bodies.ContainsKey("common")||implementation.Bodies.Keys.Any(key=>key is not ("common" or "portable" or "windows" or "linux")))||
                VariantProof||ProvenLocalInheritance||IsPropertyGraph:
                feature.Provides.Count != 1 || !feature.Provides.TryGetValue(feature.Id, out var provided) ||
                (!ProvenLocalInheritance&&(feature.Parent is not null||implementation.Parent is not null||provided.Id!=Implementation||!VariantProof&&implementation.Bodies.Count!=1))) ||
            (VariantProof&&(ProvenLocalInheritance||IsPropertyGraph||Cell.Length!=0||implementation.Bodies.Keys.Any(key=>key is not ("common" or "portable" or "windows" or "linux"))||
                !implementation.Bodies.ContainsKey("common")))||
            (!VariantProof&&!ScopedProviderProof&&!ScopedNativeProof&&BodyTarget!="common")||
            ((ScopedProviderProof||ScopedNativeProof)&&BodyTarget is not ("common" or "portable" or "windows" or "linux"))||
            (ProvenLocalInheritance&&(IsPropertyGraph||implementation.Bodies.Any(pair=>pair.Key!="common"&&pair.Value.SourceKind!="csharp"))) ||
            (!IsPropertyGraph&&!ImportedCalls&&ScopedContextContracts is null&&implementation.Imports.Count != 0) || implementation.Tool is not null ||
            !implementation.Bodies.TryGetValue(BodyTarget, out var body) || body.SourceKind != "blueprint"||body.Origin!=Implementation)
            throw new InvalidDataException("Direct single-function common Blueprint required");

        var graph = ParseObject(GraphBytes);
        if(ScopedProviderProof&&(graph["copySource"] is not JsonObject provenance||provenance["target"]?.ToString()!=BodyTarget||
            provenance["sourceKind"]?.ToString()!=ScopedCopySourceKind||ScopedCopyDonor is null||ScopedCopyOrigin is null||provenance["implementation"]?.ToString()!=ScopedCopyDonor||provenance["bodyOrigin"]?.ToString()!=ScopedCopyOrigin||
            provenance["implementation"]?.ToString()==Implementation||
            (ScopedCopySourceKind=="csharp"&&(graph["nodes"] is not JsonArray {Count:1} copyNodes||
                copyNodes[0]?["implementationContext"] is not JsonObject context||
                !JsonNode.DeepEquals(context,FeatureBlueprint.ImplementationContext(implementation))))||
            ScopedCopySourceKind is not ("csharp" or "blueprint")))
            throw new InvalidDataException("Exact scoped implementation copy context required");
        if(ScopedContextContracts is { } exact&&(!ScopedProviderProof||ScopedCopySourceKind!="csharp"||ImportedCalls||
            implementation.Imports.Count==0||!implementation.Imports.Values.Select(import=>import.Id).ToHashSet(StringComparer.Ordinal).SetEquals(exact.Keys)||
            implementation.Imports.Values.Any(import=>import.Scope is not null||!exact.TryGetValue(import.Id,out var source)||
                new Parser(source,"<same-module-method-import>").ParseElement() is not {Kind:"function"} called||called.Id!=import.Id||!import.Signature.Matches(called.Signature))))
            throw new InvalidDataException("Exact owned method import contracts required");
        if(ScopedNativeProof&&graph["copySource"] is not null)throw new InvalidDataException("Captured scoped donor must be a native original graph");
        bool scopedGraph=ScopedNativeProof||ScopedProviderProof&&ScopedCopySourceKind=="blueprint";
        if(scopedGraph&&BlueprintTree.Nodes(graph).Any(entry=>entry.Node["implementationContext"] is { } context&&
            !JsonNode.DeepEquals(context,FeatureBlueprint.ImplementationContext(implementation))))
            throw new InvalidDataException("Exact owned graph method context required");
        bool plain=Cell.Length==0;
        string? profile=graph["profile"]?.ToString();
        bool property=PropertyProfile(profile);
        // Exact captured scoped serial method profile, for the existing
        // native After forwarding adapter. Do not admit arbitrary context
        // bodies or stored opaque wrappers through root topology editing.
        bool scopedMethods=scopedGraph&&plain&&profile==FeatureBlueprint.MethodsProfile&&
            graph["locals"] is not JsonArray {Count:>0}&&BlueprintTree.Nodes(graph).All(entry=>
                entry.Node["control"]?.ToString()=="next"&&entry.Node["implementationContext"] is null&&entry.Node["postCall"] is null);
        bool capturedMethods=ImportedCalls&&!scopedGraph&&plain&&profile==FeatureBlueprint.MethodsProfile&&
            graph["locals"] is not JsonArray {Count:>0}&&BlueprintTree.Nodes(graph).All(entry=>
                entry.Node["control"]?.ToString()=="next"&&entry.Node["kind"]?.ToString() is "code" or "call"&&
                entry.Node["implementationContext"] is null&&entry.Node["async"] is null&&
                (entry.Node["postCall"] is null||entry.Node["kind"]?.ToString()=="call"&&entry.Node["postCall"] is JsonObject after&&
                    after.Select(row=>row.Key).Order(StringComparer.Ordinal).SequenceEqual(new[]{"contractHash","helpers","source"})));
        bool nativeRoot=SerialProfile(profile)||scopedMethods||capturedMethods||profile is FeatureBlueprint.SwitchProfile or BlueprintAsync.Profile||property;
        if(property!=IsPropertyGraph||property&&(!plain||NativePropertyImports is null))
            throw new InvalidDataException("Exact native property declaration proof required");
        if ((!plain&&profile!=FeatureBlueprint.NestedProfile||plain&&!nativeRoot) ||
            graph["feature"]?.ToString() != feature.Id ||
            graph["contractHash"]?.ToString() != FeatureBlueprint.ContractHash(feature) ||
            !plain&&(!BlueprintCellRemoval.Options(graph).Contains(Cell, StringComparer.Ordinal) ||
            graph["nodes"]!.AsArray().Single(node => node?["id"]?.ToString() == Cell)?["kind"]?.ToString() != "graph"))
            throw new InvalidDataException("Selected owned Blueprint profile/contract or removable compound is unsupported");

        var entries = BlueprintTree.Nodes(graph).ToArray();
        if(ImportedCalls)
        {
            // Imported calls have no editable slot/binding lifecycle in
            // this profile. Admit only a common flat native serial graph
            // with the exact already declared typed import closure.
            var calls=Contracts(graph);
            if(!plain||!SerialProfile(profile)&&!scopedMethods&&!capturedMethods||entries.Any(entry=>entry.Node["control"]?.ToString()!="next")||
                calls.Count==0||implementation.Imports.Count!=calls.Count||
                calls.Any(pair=>!implementation.Imports.TryGetValue(FeatureBlueprint.ImportAlias(pair.Key),out var import)||
                    import.Id!=pair.Key||import.Scope is not null||!import.Signature.Matches(new Parser(pair.Value!.GetValue<string>(),"<captured-callee>").ParseElement().Signature)))
                throw new InvalidDataException("Exact captured native call imports required");
        }
        if (entries.Any(entry => property?entry.Node["kind"]?.ToString() is not ("code" or "graph" or "call" or "property" or "property-set" or "property-ref" or "set" or "export"):
            plain?entry.Node["kind"]?.ToString() is not ("code" or "export" or "set")&&!(ImportedCalls&&entry.Node["kind"]?.ToString()=="call")&&!((scopedGraph||profile==FeatureBlueprint.SwitchProfile&&!ImportedCalls)&&entry.Node["kind"]?.ToString()=="graph"):entry.Node["kind"]?.ToString() is not ("code" or "graph")) ||
            entries.Count(entry => entry.Node["kind"]?.ToString() == "code") != Sources.Count)
            throw new InvalidDataException("Only authored code leaves and serial compounds supported");
        if(property)
        {
            foreach(var entry in entries.Where(entry=>FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString())))
            {
                string path=entry.Key.Contains('/')?entry.Key[..entry.Key.LastIndexOf('/')]:string.Empty;
                var local=BlueprintTree.Select(graph,path);
                foreach(var (port,binding) in entry.Node["arguments"]!.AsObject())
                    if(binding?["node"]?.GetValue<string>() is { } sourceId&&
                        local["nodes"]!.AsArray().OfType<JsonObject>().SingleOrDefault(source=>source["id"]?.ToString()==sourceId) is { } source&&
                        FeatureBlueprint.IsPropertyNode(source["kind"]?.ToString())&&!PropertySourceCompatible(source,entry.Node,port))
                        throw new InvalidDataException("Native live property reference schema is incompatible");
            }
        }
        Check(graph);
        if(plain)_=Lower(graph);
        else Check(BlueprintCellRemoval.Remove(graph, Cell));

        void Check(JsonObject view)
        {
            var definitions = FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"] = "featureBlueprintNodes", ["featureSource"] = FeatureSource,
                ["graph"] = view.DeepClone(), ["featureContracts"] = property||ImportedCalls||ScopedContextContracts is not null?Contracts(view):new JsonObject(),
                ["propertyContracts"]=NativePropertyContracts?.DeepClone(),
                ["implementationContext"] = FeatureBlueprint.ImplementationContext(implementation),
                ["bodyTarget"] = BodyTarget
            });
            if (definitions["state"]?.ToString() != "node-definitions")
                throw new InvalidDataException("Unsupported Blueprint node definitions");
            var nodes = definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]?.AsArray() ?? new JsonArray());
            foreach (var entry in BlueprintTree.Nodes(view).Where(item => item.Node["kind"]?.ToString() == "code"))
            {
                if (!Sources.TryGetValue(entry.Key, out var bytes))
                    throw new InvalidDataException("Missing retained Blueprint node");
                var record = ParseObject(bytes);
                var definition = nodes.SingleOrDefault(node => node?["id"]?.ToString() == entry.Key);
                // Admit an explicit native helper region only on a direct
                // synchronous leaf within the already supported switch profile.
                // No new node record format or raw declaration editing.
                bool helpers = record.ContainsKey("helpers");
                if (helpers && (!plain || profile != FeatureBlueprint.SwitchProfile ||
                    entry.Node["control"]?.ToString() != "next" || entry.Node["implementationContext"] is not null ||
                    entry.Key.Contains('/') || record["helpers"] is not JsonValue helper || !helper.TryGetValue<string>(out _)))
                    throw new InvalidDataException("Unsupported native helper region");
                _ = DirectNodeSave.RegionLiteral(bytes, "source", helpers);
                if (record.Count != (helpers ? 5 : 4) || record["schema"]?.GetValue<int>() != 1 ||
                    record["node"]?.ToString() != entry.Node["id"]?.ToString() ||
                    record["source"] is not JsonValue source || !source.TryGetValue<string>(out _) ||
                    definition is null || record["definitionHash"] is not JsonValue hash ||
                    !hash.TryGetValue<string>(out var digest) || digest != definition["definitionHash"]?.ToString())
                    throw new InvalidDataException("Stale or unsupported Blueprint node record");
            }
        }
    }
}
