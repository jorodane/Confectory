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

    public JsonObject Contracts(JsonObject graph)
    {
        var contracts=new JsonObject();
        if(NativePropertyImports is { } native)
        {
            foreach(var (id,source) in native.OrderBy(pair=>pair.Key,StringComparer.Ordinal))contracts[id]=source;
            return contracts;
        }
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
        string source=ImplementationSource;
        var implementation=new Parser(source,"<observed-implementation>").ParseElement();
        foreach(var (id,contract) in Contracts(graph))
        {
            var feature=new Parser(contract!.GetValue<string>(),"<admitted-call>").ParseElement();
            string alias=FeatureBlueprint.ImportAlias(id);
            if(implementation.Imports.TryGetValue(alias,out var prior))
            {
                if(prior.Id!=id||prior.Scope is not null||!prior.Signature.Matches(feature.Signature))
                    throw new InvalidDataException("Conflicting canonical Blueprint import");
                continue;
            }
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
            ["bodyTarget"] = "common", ["implementations"] = records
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
    public bool SerialEditable()
    {
        if(Cell.Length!=0)return false;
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
            feature.Parent is not null || implementation.Parent is not null ||
            feature.Signature is null || !feature.Signature.Matches(implementation.Signature) ||
            feature.Provides.Count != 1 || !feature.Provides.TryGetValue(feature.Id, out var provided) ||
            provided.Id != Implementation || (!IsPropertyGraph&&implementation.Imports.Count != 0) ||
            implementation.Tool is not null || implementation.Bodies.Count != 1 ||
            !implementation.Bodies.TryGetValue("common", out var body) || body.SourceKind != "blueprint")
            throw new InvalidDataException("Direct single-function common Blueprint required");

        var graph = ParseObject(GraphBytes);
        bool plain=Cell.Length==0;
        string? profile=graph["profile"]?.ToString();
        bool property=PropertyProfile(profile);
        bool nativeRoot=SerialProfile(profile)||profile is FeatureBlueprint.SwitchProfile or BlueprintAsync.Profile||property;
        if(property!=IsPropertyGraph||property&&(!plain||NativePropertyImports is null))
            throw new InvalidDataException("Exact native property declaration proof required");
        if ((!plain&&profile!=FeatureBlueprint.NestedProfile||plain&&!nativeRoot) ||
            graph["feature"]?.ToString() != feature.Id ||
            graph["contractHash"]?.ToString() != FeatureBlueprint.ContractHash(feature) ||
            !plain&&(!BlueprintCellRemoval.Options(graph).Contains(Cell, StringComparer.Ordinal) ||
            graph["nodes"]!.AsArray().Single(node => node?["id"]?.ToString() == Cell)?["kind"]?.ToString() != "graph"))
            throw new InvalidDataException("Selected owned Blueprint profile/contract or removable compound is unsupported");

        var entries = BlueprintTree.Nodes(graph).ToArray();
        if (entries.Any(entry => property?entry.Node["kind"]?.ToString() is not ("code" or "graph" or "call" or "property" or "property-set" or "property-ref" or "set" or "export"):
            plain?entry.Node["kind"]?.ToString() is not ("code" or "export" or "set"):entry.Node["kind"]?.ToString() is not ("code" or "graph")) ||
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
                ["graph"] = view.DeepClone(), ["featureContracts"] = property?Contracts(view):new JsonObject(),
                ["propertyContracts"]=NativePropertyContracts?.DeepClone(),
                ["implementationContext"] = FeatureBlueprint.ImplementationContext(implementation),
                ["bodyTarget"] = "common"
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
                if (record.Count != 4 || record["schema"]?.GetValue<int>() != 1 ||
                    record["node"]?.ToString() != entry.Node["id"]?.ToString() ||
                    record["source"] is not JsonValue source || !source.TryGetValue<string>(out _) ||
                    definition is null || record["definitionHash"] is not JsonValue hash ||
                    !hash.TryGetValue<string>(out var digest) || digest != definition["definitionHash"]?.ToString())
                    throw new InvalidDataException("Stale or unsupported Blueprint node record");
            }
        }
    }
}
