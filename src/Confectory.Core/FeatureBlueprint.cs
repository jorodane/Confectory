using Confectory.Core;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Confectory.Core;
// Pure compiler input processing: no source-file writes, activation, AI request or runtime invocation.
public static partial class FeatureBlueprint
{
    public const string Profile = "sync-acyclic-v1", Generator = "feature-blueprint-source-v2";
    public static string ContractHash(Element feature)
    {
        var contract = new JsonObject { ["feature"] = feature.Id, ["signature"] = SignatureNode(feature.Signature!) };
        _=BlueprintFunctionCompletion.Read(feature);
        var branches = BlueprintExecutionBranches.Read(feature);
        if (BlueprintExecutionBranches.Has(feature)) contract["executionBranches"] = branches;
        if (BlueprintAsync.Read(feature) is JsonObject asynchronous) contract["async"] = asynchronous;
        return Hash(CanonicalText(contract));
    }
    public static string ImportAlias(string featureId) => "fg_call_" + Hash(featureId)[..24];
    sealed class Refusal(string code, string subject, string? repairFeature = null) : Exception(code)
    {
        public string Code = code, Subject = subject;
        public string? RepairFeature { get; } = repairFeature;
    }

    sealed record Node(string Id, string Kind, string Control, FunctionSignature Signature, JsonObject Definition, JsonObject Arguments, string DefinitionHash, string? Feature);
    static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    static string S(JsonNode? node, string key) => node?[key]?.GetValue<string>() ?? throw new Refusal("GRAPH_FIELD", key);
    static void Need(bool ok, string code, string subject)
    {
        if (!ok)
            throw new Refusal(code, subject);
    }

    static string Id(JsonNode? node, string key)
    {
        string id = S(node, key);
        Need(id.Length <= 128 && Regex.IsMatch(id, @"\A[A-Za-z_][A-Za-z_0-9.-]*\z", RegexOptions.CultureInvariant), "GRAPH_ID", key);
        return id;
    }

    static JsonNode? Canonical(JsonNode? node) => node is JsonObject obj ? new JsonObject(obj.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new KeyValuePair<string, JsonNode?>(p.Key, Canonical(p.Value)))) : node is JsonArray array ? new JsonArray(array.Select(Canonical).ToArray()) : node?.DeepClone();
    static string CanonicalText(JsonNode? node) => Canonical(node)?.ToJsonString() ?? "null";
    public static JsonObject SignatureDocument(FunctionSignature signature) => new()
    {
        ["args"] = new JsonArray(signature.Args.Select(p => { var row=new JsonObject { ["type"] = p.Type, ["name"] = p.Name }; if(p.Mode is not null)row["mode"]=p.Mode; return (JsonNode)row; }).ToArray()),
        ["return"] = signature.Return
    };
    static JsonObject SignatureNode(FunctionSignature signature) => SignatureDocument(signature);
    static string SignatureText(FunctionSignature signature, bool names) => signature.Format(names);
    static FunctionSignature Signature(JsonNode value)
    {
        var args = value["args"]!.AsArray();
        var signature = new FunctionSignature(args.Select(p => new Parameter(S(p, "type"), S(p, "name"), p?["mode"]?.GetValue<string>())).ToList(), S(value, "return"));
        Need(signature.Args.All(p => p.Mode is null or "out" or "ref"), "GRAPH_PARAMETER_MODE", "signature");
        var parsed = new Parser("function Blueprint.Validation::Node " + SignatureText(signature, true) + " {}", "<node-contract>").ParseElement();
        Need(parsed.Signature is not null, "NODE_CONTRACT", "signature");
        return parsed.Signature!;
    }

    public static JsonObject Execute(JsonObject request) => Execute(request, out _);

    internal static JsonObject Execute(JsonObject request, out string? repairFeature)
    {
        repairFeature = null;
        try
        {
            Need(!request.ContainsKey("sourcePath")&&!request.ContainsKey("sourceOwner")&&!request.ContainsKey("privateChildren")&&!request.ContainsKey("executionForward"),"GRAPH_REQUEST_FIELD","private compiler context");
            if(SupportsPrivateGraphs(request["graph"]?["profile"]?.ToString()))BlueprintTree.Nodes(request["graph"]!.AsObject()).ToArray();
            return Process(request);
        }
        catch (BuildError error)
        {
            return Invalid(error.Diagnostic.Code, error.Diagnostic.Message);
        }
        catch (Exception error)when (error is ArgumentException or InvalidOperationException or NullReferenceException or JsonException or FormatException or OverflowException)
        {
            return Invalid("GRAPH_SHAPE", error.Message);
        }
        catch (Refusal error)
        {
            repairFeature = error.RepairFeature;
            return new()
            {
                ["state"] = "invalid",
                ["diagnostics"] = new JsonArray(new JsonObject { ["code"] = error.Code, ["subject"] = error.Subject }),
                ["sourceWritten"] = false,
                ["executed"] = false
            };
        }
    }

    static JsonObject Invalid(string code, string subject) => new()
    {
        ["state"] = "invalid",
        ["diagnostics"] = new JsonArray(new JsonObject { ["code"] = code, ["subject"] = subject }),
        ["sourceWritten"] = false,
        ["executed"] = false
    };
    static JsonObject ProcessCore(JsonObject request, List<(string Id, string Text)>? methodMembers,
        List<(string Id, string Text)>? childMethodMembers)
    {
        string operation = S(request, "operation");
        bool inspectStalePostCalls = operation == "featureBlueprintNodes" && request["inspectStalePostCalls"]?.GetValue<bool>() == true;
        Need(operation is "featureBlueprintDescribe" or "featureBlueprintAssemble" or "featureBlueprintNodes" or "featureBlueprintNodeProbe", "GRAPH_OPERATION", operation);
        var feature = new Parser(S(request, "featureSource"), "<feature-contract>").ParseElement();
        Need(feature.Kind == "function" && feature.Signature is not null, "GRAPH_FEATURE_CONTRACT", feature.Id);
        if(request["sourcePath"] is null && request["implementationContext"] is JsonObject rootContext && SupportsPrivateGraphs(request["graph"]?["profile"]?.ToString()) && PrivateContext(request["graph"]!.AsObject()))Need(rootContext["feature"]?.ToString()==feature.Id,"GRAPH_IMPLEMENTATION_CONTEXT_CONTRACT",feature.Id);
        _ = BlueprintOutputSnapshot.Read(feature);
        var contract = SignatureNode(feature.Signature!);
        string contractHash = ContractHash(feature);
        var graph = request["graph"]!.AsObject();
        var executionForward=request["executionForward"] as JsonObject;
        bool privateNative=executionForward?["native"]?.GetValue<bool>()==true;
        string? executionSource=executionForward is null||privateNative?null:Id(executionForward,"source");
        if(executionForward is not null)Need(request["sourcePath"] is not null&&SupportsSwitches(S(graph,"profile"))&&(privateNative||feature.Signature!.Return=="void"),"GRAPH_EXECUTION_FORWARD_PROFILE",feature.Id);
        var publicBranches = BlueprintExecutionBranches.Read(feature);
        bool publicExecution = BlueprintExecutionBranches.Has(feature);
        bool asyncFeature = BlueprintAsync.Read(feature) is not null;
        bool cooperative=BlueprintAsync.Cooperative(feature);
        // A frame chain may await another explicitly frame-safe contract.
        // Opaque synchronous imports and captured contexts stay forbidden.
        bool frameFunction=BlueprintAsync.Frame(feature)!=null;
        if(frameFunction)
            Need(!BlueprintExecutionBranches.Has(feature)&&graph["nodes"] is JsonArray frameNodes&&
                frameNodes.Any(n=>n?["async"]?.GetValue<bool>()==true||n?["kind"]?.ToString()=="call")&&
                frameNodes.All(n=>(n?["kind"]?.ToString() is "code" or "call" or "export"||
                    n?["kind"]?.ToString()=="set"&&n["outputLocal"]==null)&&n!["contextBoundary"]==null&&n["imports"]==null&&
                    n["signature"]?["args"] is JsonArray args&&args.All(p=>p?["name"]?.ToString()!=BlueprintAsync.Token)),
                "GRAPH_FRAME_PROVIDER",feature.Id);
        Need(asyncFeature == (S(graph,"profile") == BlueprintAsync.Profile), "GRAPH_ASYNC_PROFILE", feature.Id);
        Need(!publicExecution || request["sourcePath"] is null && executionForward is null && SupportsSwitches(S(graph,"profile")), "GRAPH_PUBLIC_EXECUTION_CONTEXT", feature.Id);
        var exitEnum = publicExecution ? BlueprintExecutionBranches.Enum(feature) : executionForward?["enum"];
        bool executionExitMode=graph["executionExitMode"]?.GetValue<bool>()==true;
        Need(!publicExecution || executionExitMode, "GRAPH_PUBLIC_EXECUTION_EXITS", feature.Id);
        Need(!privateNative || executionExitMode,"GRAPH_PRIVATE_COMPLETION_EXITS",feature.Id);
        Need(!graph.ContainsKey("executionExitMode")||executionExitMode&&(executionSource is not null||publicExecution||privateNative),"GRAPH_EXECUTION_EXIT_CONTEXT",feature.Id);
        var dataExits=graph["exits"]!.DeepClone().AsObject();
        var executionExits=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var pair in graph["exits"]!.AsObject()){
            if(!executionExitMode){Need(pair.Value is not JsonObject value||!value.ContainsKey("executionBranch"),"GRAPH_EXECUTION_EXIT_CONTEXT",pair.Key);continue;}
            Need(pair.Value is JsonObject choice&&choice.Count==((publicExecution||privateNative)&&feature.Signature!.Return!="void"?2:1)&&choice.ContainsKey("executionBranch")&&choice.All(p=>p.Key=="executionBranch"||(publicExecution||privateNative)&&feature.Signature!.Return!="void"&&p.Key=="value"),"GRAPH_EXECUTION_EXIT_SELECTION",pair.Key);
            string branch=pair.Value!["executionBranch"]?.GetValue<string>()??"";
            var member=EnumContract(exitEnum!)["members"]!.AsArray().SingleOrDefault(m=>S(m,"id")==branch);
            Need(member is not null,"GRAPH_EXECUTION_EXIT_BRANCH",pair.Key);
            executionExits.Add(pair.Key,member!["value"]!.GetValue<int>());
            dataExits[pair.Key]=pair.Value!["value"]?.DeepClone();
        }

        Need(graph["schema"]?.GetValue<int>() == (executionExitMode?2:1), "GRAPH_SCHEMA", "schema");
        string profile=S(graph,"profile");bool switchFlow=SupportsSwitches(profile),properties=SupportsProperties(profile),nested=SupportsPrivateGraphs(profile),aliasLocals=nested||profile==AliasLocalsProfile,externalRefs=SupportsExternalRefs(profile),refProfile=externalRefs||profile==RefNodesProfile,localProfile=profile==LocalsProfile||refProfile,multiOutput=profile==MultiOutputProfile||localProfile, implicitEnd=profile==ImplicitProfile||multiOutput;string generator=asyncFeature?BlueprintAsync.Generator:profile==PropertyRefProfile?PropertyRefGenerator:profile==PropertySetProfile?PropertySetGenerator:switchFlow?SwitchGenerator:profile==MethodsProfile?MethodsGenerator:properties?PropertyGenerator:nested?NestedGenerator:aliasLocals?AliasLocalsGenerator:externalRefs?ExternalRefsGenerator:refProfile?RefNodesGenerator:localProfile?LocalsGenerator:multiOutput?MultiOutputGenerator:implicitEnd?ImplicitGenerator:Generator;
        Need(profile==Profile||implicitEnd,"GRAPH_PROFILE_UNSUPPORTED",profile);
        Need(properties||!HasObjectSignature(feature.Signature!),"GRAPH_OBJECT_PROFILE",feature.Id);
        Need(externalRefs||!feature.Signature!.Args.Any(p=>p.IsRef),"GRAPH_REF_FEATURE_UNSUPPORTED",feature.Id);
        Need(multiOutput || !feature.Signature!.Args.Any(p=>p.IsOut), "GRAPH_PARAMETER_MODE_PROFILE", profile);
        Need(S(graph, "feature") == feature.Id, "GRAPH_FEATURE_MISMATCH", "feature");
        Need(S(graph, "contractHash") == contractHash, "GRAPH_CONTRACT_STALE", feature.Id);
        var canonicalImports = new HashSet<string>(StringComparer.Ordinal);
        var imports = new Dictionary<string, (Element Element, string Alias, string Hash, string SourceHash)>(StringComparer.Ordinal);
        (Element Element, string Alias, string Hash, string SourceHash) Import(string id, bool canonical = true)
        {
            if (canonical) canonicalImports.Add(id);
            if (imports.TryGetValue(id, out var known))
                return known;
            string source = id == feature.Id ? S(request, "featureSource") : request["featureContracts"]?[id]?.GetValue<string>() ?? throw new Refusal("GRAPH_CALLEE_MISSING", id);
            var element = new Parser(source, "<called-feature>").ParseElement();
            Need(element.Id == id && element.Kind == "function" && element.Signature is not null, "GRAPH_CALLEE_CONTRACT", id);
            _ = BlueprintOutputSnapshot.Read(element);
            string hash = ContractHash(element);
            var result = (element, ImportAlias(id), hash, Hash(source));
            imports.Add(id, result);
            return result;
        }

        if(multiOutput)Need(feature.Signature!.Args.Count<=64&&graph["nodes"]!.AsArray().Count<=256,"GRAPH_MULTI_OUTPUT_BUDGET",feature.Id);
        var locals=ReadLocals(graph,localProfile,aliasLocals);
        Need(properties||!locals.Values.Any(local=>IsObjectType(S(local,"type"))),"GRAPH_OBJECT_PROFILE","locals");
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (var item in graph["nodes"]!.AsArray())
        {
            var value = item!.AsObject();
            string id = Id(value, "id"), kind = S(value, "kind"), control = S(value, "control"), intent = S(value, "intent");
            Need(!nodes.ContainsKey(id), "GRAPH_DUPLICATE_NODE", id);
            _ = DisplayName(value);
            _ = Icon(value);
            Need(kind is "code" or "call" || nested && kind=="graph" || properties && kind=="property" || SupportsPropertySets(profile) && kind=="property-set" || profile==PropertyRefProfile && kind=="property-ref" || implicitEnd && kind=="export" || localProfile && kind=="set", "GRAPH_NODE_KIND", id);
            Need(control is "next" or "branch" || switchFlow && control=="switch", "GRAPH_CONTROL", id);
            Need(!string.IsNullOrWhiteSpace(intent), "NODE_INTENT", id);
            var signature = Signature(value["signature"]!);
            Need(properties||!HasObjectSignature(signature),"GRAPH_OBJECT_PROFILE",id);
            Need(refProfile || !signature.Args.Any(p=>p.IsRef),"GRAPH_REF_PROFILE",id);
            Need(multiOutput || !signature.Args.Any(p=>p.IsOut), "GRAPH_PARAMETER_MODE_PROFILE", id);
            Need(value["implementationContext"] is JsonObject || kind=="graph"&&PrivateContext(value["graph"]!.AsObject()) || !signature.Args.Any(p => (p.Name.StartsWith("__fg_", StringComparison.Ordinal) || p.Name.StartsWith("fg_call_", StringComparison.Ordinal))), "NODE_RESERVED_NAME", id);
            Need(control != "branch" || signature.Return == "bool", "GRAPH_BRANCH_TYPE", id);
            if(kind=="export")Need(signature.Args.Count==1&&signature.Args[0].Mode is null&&signature.Args[0].Name=="value"&&FeatureOutputs(feature.Signature!).Any(p=>p.Name==S(value,"output")&&p.Type==signature.Args[0].Type)&&control=="next"&&signature.Return=="void","GRAPH_OUTPUT_CONTRACT",id);
            if(kind=="set"){
                // A synchronous Boolean return can be consumed as the branch
                // decision at its store, without re-evaluating the producer.
                // The original void store has no new value or outgoing port.
                Need(signature.Args.Count==1&&signature.Args[0].Mode is null&&signature.Args[0].Name=="value"&&
                    locals.TryGetValue(S(value,"local"),out var storage)&&S(storage,"type")==signature.Args[0].Type&&
                    (signature.Return=="void"&&control=="next"||
                     profile==NestedProfile&&control=="branch"&&signature.Return=="bool"&&
                     signature.Args[0].Type=="bool"&&storage["source"]==null&&!value.ContainsKey("outputLocal")),
                    "GRAPH_LOCAL_CONTRACT",id);
            }
            Need(kind=="set"||!value.ContainsKey("outputLocal"),"GRAPH_SET_OUTPUT_KIND",id);
            if(kind=="set"&&value.ContainsKey("outputLocal"))Need(locals.TryGetValue(S(value,"outputLocal"),out var stored)&&stored["source"] is null&&S(stored,"type")==signature.Args[0].Type,"GRAPH_SET_OUTPUT_CONTRACT",id);
            var references = new JsonObject();
            string? called = null;
            if (kind == "call")
            {
                called = S(value, "feature");
                var imported = Import(called);
                if(frameFunction)
                    Need(BlueprintAsync.AcceptsFrameImport(BlueprintAsync.Frame(feature)!,imported.Element)&&control=="next"&&
                        !BlueprintExecutionBranches.Has(imported.Element)&&!value.ContainsKey("postCall"),
                        "GRAPH_FRAME_IMPORT",id);
                Need(signature.Matches(imported.Element.Signature) || inspectStalePostCalls && value.ContainsKey("postCall"), "GRAPH_CALLEE_SIGNATURE", id);
                references[called] = imported.Hash;
            }
            bool executionCall = value.ContainsKey("publicExecution");
            // Read-only authoring can show a caller whose callee's async contract
            // changed. Assembly/Describe remain strict; mutation must explicitly
            // bind the exact old/new contracts in the async transition candidate.
            bool inspectAsync = operation == "featureBlueprintNodes" && request["inspectStaleAsyncCalls"]?.GetValue<bool>() == true;

            Need(!executionCall || kind == "call" && control == "switch" && !value.ContainsKey("postCall") && (value["publicExecution"]?.ToString() == Import(called!).Hash || inspectAsync) && BlueprintExecutionBranches.Has(Import(called!).Element) && JsonNode.DeepEquals(value["executionEnum"], BlueprintExecutionBranches.Enum(Import(called!).Element)), "GRAPH_PUBLIC_EXECUTION_CALL", id);
            if (value.ContainsKey("postCall")) {
                Need(kind == "call" && (control == "next" || control == "switch" && switchFlow) && SupportsMethods(profile), "GRAPH_POST_CALL_PROFILE", id);
                var after = value["postCall"] as JsonObject;
                Need(after is not null && after.All(p => p.Key is "contractHash" or "source" or "helpers" or "mode" or "returnMapping" or "originalExecution") && after["contractHash"] is JsonValue && after["source"] is JsonValue && (!after.ContainsKey("helpers") || after["helpers"] is JsonValue), "GRAPH_POST_CALL_SHAPE", id);
                var callee = Import(called!).Element;
                string snapshot = BlueprintCallWrapper.ContractHash(callee, after!["originalExecution"] is not null);
                if (after["contractHash"]!.ToString() != snapshot && !inspectStalePostCalls)
                {
                    // The editor already supports explicit remapping for this root, synchronous rename.
                    var rename = operation == "featureBlueprintAssemble" && request["sourcePath"] is null &&
                        profile == SwitchProfile && control == "switch" && !executionExitMode
                        ? BlueprintCallWrapper.InputRename(callee, signature, after) : null;
                    bool bound = rename?["before"]?.GetValue<string>() is string input &&
                        value["arguments"] is JsonObject arguments && arguments[input] is not null;
                    throw new Refusal("GRAPH_PUBLIC_OUTPUT_CONTRACT_STALE", id, bound ? feature.Id : null);
                }
                Need(control == "switch" ? after["mode"]?.ToString() == "execution-enum" : !after.ContainsKey("mode") && !after.ContainsKey("returnMapping") && !after.ContainsKey("originalExecution"), "GRAPH_POST_CALL_MODE", id);
                if (control == "switch") _ = BlueprintCallWrapper.Editor(Import(called!).Element, value["executionEnum"]!.AsObject(), after, inspectStalePostCalls);
                else _ = BlueprintCallAfter.Prepare(Import(called!).Element, inspectStalePostCalls ? null : after["contractHash"]!.GetValue<string>(), after["source"]!.GetValue<string>(), after.ContainsKey("helpers") ? after["helpers"]!.GetValue<string>() : "");
            }

            foreach (var imported in value["imports"]?.AsArray() ?? new JsonArray())
            {
                string target = imported!.GetValue<string>();
                references[target] = Import(target).Hash;
            }

            var definition = new JsonObject
            {
                ["id"] = id,
                ["kind"] = kind,
                ["control"] = control,
                ["intent"] = intent,
                ["signature"] = SignatureNode(signature),
                ["calledFeature"] = called,
                ["featureContracts"] = references
            };
            bool asyncNode = kind == "call" ? BlueprintAsync.Has(Import(called!).Element) : value["async"]?.GetValue<bool>() == true;
            Need(!value.ContainsKey("async") || kind is "code" or "graph" && value["async"] is JsonValue asyncValue && asyncValue.TryGetValue<bool>(out _), "GRAPH_ASYNC_NODE_KIND", id);
            if(value.ContainsKey("asyncRepeat")) {
                // A zero-input void leaf has no last value to synthesize for zero trips.
                Need(asyncFeature && asyncNode && kind=="code" && control=="next" &&
                    signature.Args.Count==0 && signature.Return=="void" &&
                    value["asyncRepeat"] is JsonObject repeat && repeat.Count==2 &&
                    repeat["count"] is JsonValue times && times.TryGetValue<int>(out int trips) && trips is >=0 and <=255 &&
                    repeat["intervalMilliseconds"] is JsonValue gap && gap.TryGetValue<int>(out int interval) && interval>=0,
                    "GRAPH_ASYNC_REPEAT_CONTRACT",id);
                definition["asyncRepeat"]=value["asyncRepeat"]!.DeepClone();
            }
            if(value.ContainsKey("waitMilliseconds")) {
                Need(asyncFeature && asyncNode && kind=="code" && control=="next" &&
                    signature.Args.Count==0 && signature.Return=="void" &&
                    value["waitMilliseconds"] is JsonValue delay && delay.TryGetValue<int>(out var ms) && ms>0,
                    "GRAPH_ASYNC_WAIT_CONTRACT",id);
                definition["waitMilliseconds"]=value["waitMilliseconds"]!.DeepClone();
            }
            if(asyncNode) {
                Need(kind is "code" or "call" or "graph" && control is "next" or "switch" && signature.Args.All(p=>p.Mode is null or "out") && !value.ContainsKey("postCall") && !value.ContainsKey("implementationContext") && (kind!="graph" || !PrivateContext(value["graph"]!.AsObject())), "GRAPH_ASYNC_NODE_CONTRACT", id);
                definition["async"] = true;
            }
            if(value.ContainsKey(BlueprintCompletionAdapter.Metadata)){_=BlueprintCompletionAdapter.Read(value);definition[BlueprintCompletionAdapter.Metadata]=value[BlueprintCompletionAdapter.Metadata]!.DeepClone();}
            if(value.ContainsKey(BlueprintCompletionBranch.Metadata)) {
                BlueprintCompletionBranch.Validate(value,asyncNode);
                definition[BlueprintCompletionBranch.Metadata]=value[BlueprintCompletionBranch.Metadata]!.DeepClone();
            }
            if(executionCall&&!asyncNode&&BlueprintFunctionCompletion.Read(Import(called!).Element) is not null)definition[BlueprintCompletionBranch.Metadata]=BlueprintFunctionCompletion.NodeMarker(Import(called!).Element);
            if (executionCall) { definition["publicExecution"] = value["publicExecution"]!.DeepClone(); definition["publicExecutionBranches"] = BlueprintExecutionBranches.Read(Import(called!).Element); }
            if (value.ContainsKey("postCall")) definition["postCall"] = value["postCall"]!.DeepClone();
            if(nested&&(request["sourcePath"] is not null||kind=="graph"))definition["ownerPath"]=S(request,"sourceOwner")+"/"+(request["sourcePath"]?.ToString()??"");
            Need(!value.ContainsKey("executionSource")||kind=="graph"&&control=="switch","GRAPH_EXECUTION_FORWARD_KIND",id);
            if(kind=="graph"){
                if(control=="switch"&&!BlueprintPrivateCompletion.OwnsResults(value))definition["executionSource"]=Id(value,"executionSource");
                var childRequest=PrivateRequest(request,value,signature);
                var child=Process(childRequest,childMethodMembers);request["privateChildren"]![id]=child;
                if(child["usesImplementationContext"]?.GetValue<bool>()==true)definition["contextBoundary"]=true;
                definition["graph"]=SemanticGraph(value["graph"]!.AsObject());
                foreach(var imported in child["imports"]?.AsArray()??new JsonArray())references[S(imported,"feature")]=Import(S(imported,"feature"),imported!["binding"]?.ToString()!="implementation-context").Hash;
            }
            Need(switchFlow||!value.ContainsKey("branchOwner")&&!value.ContainsKey("executionEnum"),"GRAPH_SWITCH_PROFILE",id);
            if(value.ContainsKey("branchOwner"))definition["branchOwner"]=Id(value,"branchOwner");
            if(control=="switch"){
                Need(((kind is "code" or "graph")&&(signature.Return=="void"||kind=="code"&&value.ContainsKey(BlueprintCompletionAdapter.Metadata)||BlueprintPrivateCompletion.OwnsResults(value))||kind=="call"&&(executionCall||value["postCall"]?["mode"]?.ToString()=="execution-enum"))&&!value.ContainsKey("implementationContext"),"GRAPH_SWITCH_CONTRACT",id);
                definition["executionEnum"]=EnumContract(value["executionEnum"]??throw new Refusal("GRAPH_ENUM_REQUIRED",id));
            }else Need(!value.ContainsKey("executionEnum"),"GRAPH_ENUM_CONTROL",id);
            if(executionSource==id){
                Need((kind is "code" or "graph")&&control=="switch"&&CanonicalText(SignatureNode(signature))==CanonicalText(contract)&&CanonicalText(definition["executionEnum"])==CanonicalText(EnumContract(executionForward!["enum"]!)),"GRAPH_EXECUTION_FORWARD_CONTRACT",id);
                definition["executionForwarded"]=true;
            }
            if(IsPropertyNode(kind)){
                bool writing=kind=="property-set",referencing=kind=="property-ref";
                Need(signature.Args.Count==(writing?2:1)&&signature.Args[0].Type=="object"&&signature.Args[0].Name=="target"&&signature.Args.All(p=>p.Mode is null)&&(writing?signature.Return=="void"&&control=="next"&&signature.Args[1].Name=="value":signature.Return!="void"&&(!referencing||control=="next")),"PROPERTY_SIGNATURE",id);
                try{
                    var property=PropertyContract(request,value);Need((writing?signature.Args[1].Type:signature.Return)==S(property,"clrType"),"PROPERTY_SIGNATURE_STALE",id);
                    definition["property"]=property;
                    string accessor=referencing?PropertyRefAccessor:writing?PropertySetter:PropertyReader;var imported=Import(accessor);
                    var args=new List<Parameter>{new("object","target"),new("string","owner"),new("string","field"),new("string","contractHash")};if(writing)args.Add(new("object","value"));
                    Need(imported.Element.Signature!.Matches(new FunctionSignature(args,writing?"void":"object")),referencing?"PROPERTY_REF_ACCESSOR_CONTRACT":writing?"PROPERTY_SETTER_CONTRACT":"PROPERTY_READER_CONTRACT",id);references[accessor]=imported.Hash;
                }catch(Refusal error)when(operation is "featureBlueprintNodes" or "featureBlueprintNodeProbe"){
                    definition["propertyError"]=error.Code;definition["propertySubject"]=error.Subject;
                }
            }
            if(kind=="export")definition["output"]=S(value,"output");
            if(kind=="set"){definition["local"]=S(value,"local");if(value.ContainsKey("outputLocal"))definition["outputLocal"]=S(value,"outputLocal");}
            if (value["implementationContext"] is JsonObject context)
            {
                var actualContext = request["implementationContext"] as JsonObject;
                Need(implicitEnd && kind == "code" && actualContext is not null && context["implementation"]?.ToString() == actualContext["implementation"]?.ToString() && context["feature"]?.ToString() == actualContext["feature"]?.ToString() && (multiOutput || JsonNode.DeepEquals(context["signature"], actualContext["signature"])) && context["imports"]!.AsObject().All(p => actualContext["imports"]!.AsObject().ContainsKey(p.Key) && JsonNode.DeepEquals(p.Value, actualContext["imports"]![p.Key])), "GRAPH_IMPLEMENTATION_CONTEXT_STALE", id);
                Need(context["feature"]?.ToString() == (request["sourcePath"] is null ? feature.Id : actualContext!["feature"]?.ToString()) && CanonicalText(context["signature"]) == CanonicalText(SignatureNode(signature)) && (request["sourcePath"] is null || signature.Matches(feature.Signature)), "GRAPH_IMPLEMENTATION_CONTEXT_CONTRACT", id);
                Need(!nodes.Values.Any(HasContext), "GRAPH_IMPLEMENTATION_CONTEXT_DUPLICATE", id);
                foreach (var binding in actualContext!["imports"]!.AsObject()) references[S(binding.Value, "feature")] = Import(S(binding.Value, "feature"), false).Hash;
                var boundContext=actualContext!.DeepClone().AsObject();
                if(multiOutput&&!JsonNode.DeepEquals(context["signature"],actualContext["signature"])){
                    boundContext["interfaceSignature"]=actualContext["signature"]!.DeepClone();
                    boundContext["signature"]=context["signature"]!.DeepClone();
                }
                definition["implementationContext"] = boundContext;
                if (value["sourceIdentity"] is JsonValue sourceIdentity)
                {
                    string identity = sourceIdentity.GetValue<string>();
                    Need(identity.Length is > 0 and <= 4096 && !identity.Any(c => c is '\r' or '\n' or '\0'), "GRAPH_SOURCE_IDENTITY", id);
                    definition["sourceIdentity"] = identity;
                }
            }
            if(value.ContainsKey("repeatBlock")){
                Need(kind=="set" && control=="next" && (profile==NestedProfile && !asyncFeature || frameFunction) &&
                    value["repeatBlock"] is JsonObject,"GRAPH_REPEAT_BLOCK",id);
                definition["repeatBlock"]=value["repeatBlock"]!.DeepClone();
            }
            if(value.ContainsKey("iteration")){
                Need(kind=="call" && control=="next" && localProfile && !asyncFeature && !asyncNode &&
                    !value.ContainsKey("postCall") && !value.ContainsKey("forwardCallerStorage") &&
                    signature.Return is "int" or "bool" or "string" &&
                    signature.Args.All(a=>a.Mode==null && a.Type is "int" or "bool" or "string") &&
                    value["iteration"] is JsonObject,"GRAPH_ITERATION_CALL",id);
                definition["iteration"]=value["iteration"]!.DeepClone();
            }
            bool forwarding=value.ContainsKey("forwardCallerStorage");
            if(forwarding){Need(externalRefs&&value["forwardCallerStorage"]?.GetValue<bool>()==true&&kind is "code" or "call" or "graph","GRAPH_CALLER_STORAGE_PROFILE",id);definition["forwardCallerStorage"]=true;}
            if(externalRefs&&(forwarding||value["implementationContext"] is JsonObject&&(signature.Args.Any(p=>p.Mode is "ref" or "out")||feature.Signature!.Args.Any(p=>p.Mode is "ref" or "out")))){
                Need(signature.Matches(feature.Signature),"GRAPH_CALLER_STORAGE_CONTRACT",id);
                var arguments=value["arguments"] as JsonObject;
                Need(arguments is not null&&arguments.Count==signature.Args.Count(p=>!p.IsOut)&&signature.Args.Select((p,index)=>(p,index)).Where(x=>!x.p.IsOut).All(x=>arguments[x.p.Name] is JsonObject binding&&binding.Count==1&&binding["input"]?.ToString()==feature.Signature!.Args[x.index].Name),"GRAPH_CALLER_STORAGE_BINDING",id);
            }
            nodes.Add(id, new(id, kind, control, signature, definition, value["arguments"]?.AsObject() ?? new JsonObject(), Hash(CanonicalText(definition)), called));
        }

        // The async entry may call the unchanged instance Invoke; private/static frames cannot borrow that context.
        Need(!asyncFeature || feature.Signature!.Args.All(p=>p.Mode is null or "out") && nodes.Values.All(n=>(!HasContext(n)||request["sourcePath"] is null&&n.Control=="next"&&n.Signature.Matches(feature.Signature)&&n.Signature.Args.All(p=>p.Mode is null or "out")) && n.Definition["forwardCallerStorage"]?.GetValue<bool>()!=true), "GRAPH_ASYNC_CONTEXT", feature.Id);
        var outputCells=nodes.Values.Where(n=>n.Kind=="set"&&n.Definition["outputLocal"] is not null).Select(n=>S(n.Definition,"outputLocal")).ToArray();
        Need(outputCells.Distinct(StringComparer.Ordinal).Count()==outputCells.Length,"GRAPH_SET_OUTPUT_OWNER",feature.Id);
        if(executionSource is not null)Need(nodes.ContainsKey(executionSource),"GRAPH_EXECUTION_FORWARD_SOURCE",executionSource);
        ValidateAliasLocals(locals,feature,nodes);
        foreach(var node in nodes.Values.Where(n=>n.Kind is "property-set" or "property-ref"))CheckPropertyInputBindings(node,feature.Signature!,nodes,locals);
        bool ForwardCaller(Node node)=>externalRefs&&!asyncFeature&&(node.Definition["forwardCallerStorage"]?.GetValue<bool>()==true||HasContext(node)&&node.Signature.Args.Any(p=>p.Mode is "ref" or "out"));
        string CallerOut(Node node,string name)=>feature.Signature!.Args[node.Signature.Args.FindIndex(p=>p.Name==name)].Name;
        var forwardedOutputs=nodes.Values.Where(ForwardCaller).ToDictionary(n=>n.Id,n=>n.Signature.Args.Where(p=>p.IsOut).Select(p=>CallerOut(n,p.Name)).ToArray(),StringComparer.Ordinal);

        if(operation=="featureBlueprintNodeProbe"&&S(request,"node").Contains('/')){
            string first=S(request,"node").Split('/')[0];Need(nodes.ContainsKey(first)&&nodes[first].Kind=="graph","NODE_CODE_REQUIRED",S(request,"node"));
            return request["privateChildren"]![first]!.DeepClone().AsObject();
        }
        if (operation == "featureBlueprintNodeProbe")
        {
            string id = S(request, "node");
            Need(nodes.TryGetValue(id, out var selected) && selected.Kind == "code", "NODE_CODE_REQUIRED", id);
            var node = selected!;
            var record = request["implementations"]?[RecordKey(request,id)];
            Need(record?["schema"]?.GetValue<int>() == 1 && record["node"]?.ToString() == id && record["definitionHash"]?.ToString() == node.DefinitionHash, "NODE_IMPLEMENTATION_STALE", id);
            string source = HasContext(node) ? S(record,"source") : S(record, "source").Replace("\r\n", "\n"), helper = Helpers(record, profile, node);
            string marker = "node:" + feature.Id + "/" + id + "@" + NodeCodeHash(node,source,helper);
            var used = node.Definition["featureContracts"]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal).ToArray();
            string code = "#pragma warning disable CS8321\nstatic " + node.Signature.Return + " __fg_probe_" + Hash(id)[..24] + "(" + string.Join(",", node.Signature.Args.Select(p => p.Declaration()).Concat(used.Select(f => Generation.Interface(f) + " " + Import(f).Alias))) + ") {\n#pragma warning restore CS8321\n#line 1 " + JsonSerializer.Serialize(marker) + "\n" + source + "\n#line default\n}\n";
            marker = ContextMarker(node,marker);
            string members = HasContext(node) ? ContextMember(node, source, marker) : "";
            if (HasContext(node)) code = "throw new global::System.InvalidOperationException(\"Independent context probe must never execute\");";
            if(AsyncNode(node)) {
                members = AsyncMethodsMember(MethodClass(request,id),node,string.Join(",",used.Select(f=>Generation.ImportInterface(Import(f).Element)+" "+Import(f).Alias)),string.Join(",",used.Select(f=>Import(f).Alias)),source,helper,marker,cooperative);
                code = "throw new global::System.InvalidOperationException(\"Independent async probe must never execute\");";
            }
            else if(SupportsMethods(profile) && !HasContext(node)) {
                string declarations = string.Join(",", node.Signature.Args.Select(p=>p.Declaration()).Concat(used.Select(f=>Generation.Interface(f)+" "+Import(f).Alias)));
                members = MethodsMember(MethodClass(request,id),node,declarations,source,helper,marker);
                code = "throw new global::System.InvalidOperationException(\"Independent static method probe must never execute\");";
            }
            string graphHash = Hash(CanonicalText(SemanticGraph(graph)));
            return new JsonObject
            {
                ["state"] = "node-source-assembled", ["mode"] = "independent-node", ["profile"] = profile, ["generator"] = generator, ["feature"] = feature.Id,
                ["node"] = id, ["definitionHash"] = node.DefinitionHash, ["body"] = code, ["members"] = members, ["explicitEntry"] = HasContext(node), ["entrySignature"] = contract.DeepClone(), ["bodyHash"] = Hash(code+members),
                ["nodes"] = new JsonArray(new JsonObject { ["id"] = id, ["definitionHash"] = node.DefinitionHash, ["definition"] = node.Definition.DeepClone(), ["status"] = "available", ["compilationEligible"] = true, ["includedInSource"] = true, ["compilerValidated"] = false }),
                ["sourceMap"] = new JsonArray(new JsonObject { ["node"] = id, ["definitionHash"] = node.DefinitionHash, ["marker"] = marker }),
                ["nodeSources"] = new JsonArray(new JsonObject { ["id"] = id, ["source"] = source, ["helpers"] = helper, ["marker"] = marker, ["preserveImplementationContext"] = HasContext(node) }),
                ["graphMap"] = new JsonObject { ["marker"] = "graph:" + feature.Id + "@" + graphHash, ["jsonPointer"] = "/nodes/" + graph["nodes"]!.AsArray().IndexOf(graph["nodes"]!.AsArray().Single(n => n!["id"]!.ToString() == id)), ["topologyHash"] = graphHash },
                ["imports"] = new JsonArray(used.Select(f => (JsonNode)new JsonObject { ["feature"] = f, ["alias"] = Import(f).Alias, ["contractHash"] = Import(f,false).Hash, ["binding"] = HasContext(node) ? "implementation-context" : "canonical" }).ToArray()),
                ["sourceWritten"] = false, ["compiled"] = false, ["executed"] = false
            };
        }

        if(switchFlow){
            var rawEdges=new Dictionary<(string,string),string>();
            foreach(var edge in graph["edges"]!.AsArray()){
                string from=S(edge,"from"),port=S(edge,"port"),to=S(edge,"to");
                Need(nodes.ContainsKey(from),"GRAPH_EDGE_SOURCE",from);
                Need(nodes.ContainsKey(to)||to.StartsWith("return:",StringComparison.Ordinal)||to.StartsWith("exit:",StringComparison.Ordinal)&&graph["exits"]!.AsObject().ContainsKey(to[5..]),"GRAPH_TARGET",to);
                Need(rawEdges.TryAdd((from,port),to),"GRAPH_DUPLICATE_PORT",from+"/"+port);
            }
            SwitchFlow(nodes,rawEdges);
            string start=S(graph,"entry");
            Need(!start.StartsWith("return:",StringComparison.Ordinal),"GRAPH_BRANCH_ENTRY",start);
            if(nodes.TryGetValue(start,out var first))Need(Owner(first).Length==0,"GRAPH_BRANCH_ENTRY",start);
        }
        if (operation == "featureBlueprintNodes")
        {
            var versions = new JsonObject(imports.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new KeyValuePair<string, JsonNode?>(p.Key, JsonValue.Create(p.Value.Hash))));
            versions[feature.Id] = contractHash;
            var definitions = new JsonObject
            {
                ["state"] = "node-definitions", ["feature"] = feature.Id, ["profile"] = profile, ["contractHash"] = contractHash, ["publicExecutionBranches"] = publicBranches.DeepClone(), ["signature"] = contract.DeepClone(),
                ["nodes"] = new JsonArray(nodes.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (JsonNode)new JsonObject { ["id"] = p.Key, ["definitionHash"] = p.Value.DefinitionHash, ["definition"] = p.Value.Definition.DeepClone(), ["outputs"] = NodeOutputDocument(p.Value), ["currentCallSignature"] = p.Value.Kind == "call" ? SignatureDocument(Import(p.Value.Feature!).Element.Signature!) : null, ["callAbiSourceHash"] = p.Value.Kind == "call" ? Import(p.Value.Feature!).SourceHash : null, ["postCallStale"] = p.Value.Definition["postCall"] is not null && (p.Value.Definition["postCall"]!["contractHash"]!.ToString() != BlueprintCallWrapper.ContractHash(Import(p.Value.Feature!).Element,p.Value.Definition["postCall"]?["originalExecution"] is not null) || p.Value.Definition["postCall"]?["originalExecution"] is not null && p.Value.Definition["postCall"]!["originalExecution"]!.ToString()!=Import(p.Value.Feature!).Hash), ["postCallSignatureMatches"] = p.Value.Kind != "call" || p.Value.Signature.Args.Select(a => (a.Name,a.Type,a.Mode)).SequenceEqual(Import(p.Value.Feature!).Element.Signature!.Args.Select(a => (a.Name,a.Type,a.Mode))) && p.Value.Signature.Return == Import(p.Value.Feature!).Element.Signature!.Return, ["postCallEditor"] = p.Value.Definition["publicExecution"] is not null ? null : p.Value.Kind == "call" && p.Value.Control == "switch" ? BlueprintCallWrapper.Editor(Import(p.Value.Feature!).Element,p.Value.Definition["executionEnum"]!.AsObject(),p.Value.Definition["postCall"] as JsonObject,inspectStalePostCalls) : p.Value.Kind == "call" ? BlueprintCallAfter.Prepare(Import(p.Value.Feature!).Element, inspectStalePostCalls ? null : p.Value.Definition["postCall"]?["contractHash"]?.ToString(), p.Value.Definition["postCall"]?["source"]?.GetValue<string>(), p.Value.Definition["postCall"]?["helpers"]?.GetValue<string>()??"") : null, ["wrapperEditor"] = p.Value.Kind == "call" && (p.Value.Control == "next" || p.Value.Definition["publicExecution"] is not null) && p.Value.Definition["postCall"] is null ? BlueprintCallWrapper.Default(Import(p.Value.Feature!).Element) : null }).ToArray()),
                ["locals"] = LocalDocument(locals), ["outputs"] = OutputDocument(feature.Signature!), ["contractVersions"] = versions,
                ["imports"] = new JsonArray(imports.OrderBy(i => i.Key, StringComparer.Ordinal).Select(i => (JsonNode)new JsonObject { ["feature"] = i.Key, ["alias"] = i.Value.Alias, ["contractHash"] = i.Value.Hash, ["binding"] = canonicalImports.Contains(i.Key) ? "canonical" : "implementation-context", ["signature"] = SignatureNode(i.Value.Element.Signature!) }).ToArray()),
                ["independentNodeCompilation"] = true, ["sourceWritten"] = false, ["compiled"] = false, ["executed"] = false
            };
            if (inspectStalePostCalls)
            {
                var renames = new JsonObject();
                foreach (var node in nodes.Values)
                    if (node.Kind == "call" && node.Control == "switch" && node.Definition["postCall"] is JsonObject postCall &&
                        BlueprintCallWrapper.InputRename(Import(node.Feature!).Element, node.Signature, postCall) is JsonObject rename)
                        renames[node.Id] = rename;
                if (renames.Count > 0) definitions["callInputRenames"] = renames;
            }
            return definitions;
        }

        string entry = S(graph, "entry");
        var exits = graph["exits"]!.AsObject();
        var edges = new Dictionary<(string, string), string>();
        bool Exit(string target) => target.StartsWith("exit:", StringComparison.Ordinal) && exits.ContainsKey(target[5..]);
        void Target(string target) => Need(nodes.ContainsKey(target) || Exit(target) || switchFlow && target.StartsWith("return:",StringComparison.Ordinal), "GRAPH_TARGET", target);
        bool Terminal(string target)=>implicitEnd&&target.StartsWith("end:",StringComparison.Ordinal);
        bool emptyEntry=implicitEnd&&entry.Length==0;
        if(emptyEntry)entry="end:$entry";else Target(entry);
        foreach (var edge in graph["edges"]!.AsArray())
        {
            string from = S(edge, "from"), port = S(edge, "port"), to = S(edge, "to");
            Need(nodes.ContainsKey(from), "GRAPH_EDGE_SOURCE", from);
            Target(to);
            Need(edges.TryAdd((from, port), to), "GRAPH_DUPLICATE_PORT", from + "/" + port);
        }

        var switchRouting=switchFlow?SwitchFlow(nodes,edges):(new Dictionary<string,string>(StringComparer.Ordinal),new JsonArray(),new Dictionary<(string,string),(string,string)>());
        // For a frame call with a completion wire every successful return
        // traverses that wire. Faults and cancellation leave the Task. Do not
        // add a fictitious bypass for definite assignment at the continuation.
        if(frameFunction)
            foreach(var node in nodes.Values)
                if(node.Kind=="call"&&node.Control=="next"&&edges.ContainsKey((node.Id,"completion")))
                    edges.Remove((node.Id,"unmatched"));
        var continuations=switchRouting.Item1;var branchReturns=switchRouting.Item2;
        if(switchFlow&&nodes.TryGetValue(entry,out var firstNode))Need(Owner(firstNode).Length==0,"GRAPH_BRANCH_ENTRY",entry);
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var stack = new HashSet<string>(StringComparer.Ordinal);
        var order = new List<string>();
        void Visit(string id)
        {
            if (Exit(id) || Terminal(id) || reachable.Contains(id))
                return;
            Need(stack.Add(id), "GRAPH_CYCLE_PROFILE_UNSUPPORTED", id);
            if(implicitEnd&&!switchFlow){string[] expected=nodes[id].Control=="branch"?["true","false"]:["next"];Need(edges.Keys.Where(k=>k.Item1==id).All(k=>expected.Contains(k.Item2)),"GRAPH_PORTS",id);foreach(string port in expected)edges.TryAdd((id,port),"end:"+id+"/"+port);}
            foreach (var target in edges.Where(p => p.Key.Item1 == id).OrderBy(p => p.Key.Item2, StringComparer.Ordinal))
                Visit(target.Value);
            stack.Remove(id);
            reachable.Add(id);
            order.Add(id);
        }

        Visit(entry);
        var pendingAsyncCallers = new JsonArray();
        foreach (var node in nodes.Values.Where(n => reachable.Contains(n.Id)))
        {
            if(!asyncFeature && AsyncNode(node)) {
                // A transition candidate may retain a sync caller as an explicit
                // error while validating the rest of its shape. Assembly stays
                // strict, and ordinary editor Describe does not opt into this.
                Need(operation=="featureBlueprintDescribe" && request["inspectPendingAsyncCaller"]?.GetValue<bool>()==true, "GRAPH_ASYNC_CALLER_REQUIRED", node.Id);
                pendingAsyncCallers.Add(node.Id);
            }
            string[] ports = FlowOwner(node) ? edges.Keys.Where(k=>k.Item1==node.Id).Select(k=>k.Item2).ToArray() : node.Control == "branch" ? ["true", "false"] : ["next"];
            Need(edges.Keys.Where(k => k.Item1 == node.Id).Select(k => k.Item2).Order().SequenceEqual(ports.Order()), "GRAPH_PORTS", node.Id);
        }

        order.Reverse();
        var predecessors = order.ToDictionary(id => id, id => edges.Where(e => e.Value == id && reachable.Contains(e.Key.Item1)).Select(e => e.Key.Item1).ToArray(), StringComparer.Ordinal);
        var dominators = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string id in order)
        {
            var before = predecessors[id];
            var own = before.Length == 0 ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(dominators[before[0]], StringComparer.Ordinal);
            foreach (string p in before.Skip(1))
                own.IntersectWith(dominators[p]);
            own.Add(id);
            dominators[id] = own;
        }
        if(executionExitMode&&!publicExecution){
            Need(!Terminal(entry)&&executionExits.Count>0,"GRAPH_EXECUTION_EXIT_INCOMPLETE",feature.Id);
            foreach(var end in edges.Where(e=>reachable.Contains(e.Key.Item1)))Need(!Terminal(end.Value),"GRAPH_EXECUTION_EXIT_INCOMPLETE",end.Key.Item1+"/"+end.Key.Item2);
            foreach(string end in executionExits.Keys)Need(entry=="exit:"+end||edges.Any(e=>reachable.Contains(e.Key.Item1)&&e.Value=="exit:"+end),"GRAPH_EXECUTION_EXIT_DISCONNECTED",end);
            var retainedCompletions=(executionForward?["completionIds"] as JsonArray??new JsonArray()).Select(x=>x!.ToString()).ToHashSet(StringComparer.Ordinal);
            var declaredExecution=EnumContract(exitEnum!);foreach(var member in declaredExecution["members"]!.AsArray().Where(m=>S(m,"id")!=S(declaredExecution,"primary")&&!retainedCompletions.Contains(S(m,"id"))))Need(graph["exits"]!.AsObject().Any(e=>e.Value!["executionBranch"]!.ToString()==S(member,"id")),"GRAPH_EXECUTION_EXIT_COVERAGE",S(member,"id"));
        }
        else if(executionSource is not null){
            Need(reachable.Contains(executionSource),"GRAPH_EXECUTION_FORWARD_DOMINANCE",executionSource);
            foreach(var end in edges.Where(e=>reachable.Contains(e.Key.Item1)&&(Exit(e.Value)||Terminal(e.Value))))
                Need(dominators[end.Key.Item1].Contains(executionSource),"GRAPH_EXECUTION_FORWARD_DOMINANCE",end.Key.Item1+"/"+end.Key.Item2);
        }

        var sourceMaps = new JsonArray();
        var manifestNodes = new JsonArray();
        var bodies = new Dictionary<string, string>(StringComparer.Ordinal);
        var helpers = new Dictionary<string, string>(StringComparer.Ordinal);
        var missing = new List<string>();
        var definitionOrder = order.Concat(nodes.Keys.Where(id => !reachable.Contains(id)).Order(StringComparer.Ordinal)).ToArray();
        foreach (string id in definitionOrder)
        {
            var node = nodes[id];
            JsonNode? record = request["implementations"]?[RecordKey(request,id)];
            string? body = node.Kind=="property-ref" ? null : IsPropertyNode(node.Kind) ? PropertyBody(node) : node.Kind == "graph" ? request["privateChildren"]![id]?["body"]?.GetValue<string>() : node.Kind == "call" ? null : record?["source"]?.GetValue<string>();
            string helper = node.Kind == "code" ? Helpers(record, profile, node) : "";
            helpers[id] = helper;
            string? codeHash = body is null ? null : node.Kind == "graph" ? request["privateChildren"]![id]!["bodyHash"]!.GetValue<string>() : NodeCodeHash(node, body, helper);
            string status = node.Kind=="property-ref" ? "property-reference" : node.Kind=="property-set" ? "property-write" : node.Kind=="property" ? "property-read" : node.Kind=="graph" ? (request["privateChildren"]![id]?["state"]?.ToString() is "source-ready" or "source-assembled" ? "private-graph" : "missing") : node.Kind == "export" ? "output-assignment" : node.Kind == "set" ? "local-assignment" : node.Kind == "call" ? "feature-reference" : body is null ? "missing" : record?["definitionHash"]?.ToString() != node.DefinitionHash ? "stale" : "available";
            manifestNodes.Add(new JsonObject { ["id"] = id, ["definitionHash"] = node.DefinitionHash, ["definition"] = node.Definition.DeepClone(), ["implementationHash"] = codeHash, ["status"] = status, ["reachable"] = reachable.Contains(id), ["compilationEligible"] = status is "available" or "feature-reference" or "output-assignment" or "local-assignment" or "private-graph" or "property-read" or "property-write" or "property-reference", ["includedInSource"] = false, ["compilerValidated"] = false });
            if (status is "missing" or "stale")
            { if (reachable.Contains(id)) missing.Add(id); }
            else if (body is not null)
            {
                bodies[id] = HasContext(node) ? body : body.Replace("\r\n", "\n");
            }
        }

        var sortedEdges = new JsonArray(edges.OrderBy(e => e.Key.Item1, StringComparer.Ordinal).ThenBy(e => e.Key.Item2, StringComparer.Ordinal).Select(e => (JsonNode)new JsonObject { ["from"] = e.Key.Item1, ["port"] = e.Key.Item2, ["to"] = e.Value }).ToArray());
        var topology=new JsonObject { ["entry"] = entry, ["edges"] = sortedEdges, ["exits"] = exits.DeepClone(), ["arguments"] = new JsonObject(nodes.OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => new KeyValuePair<string, JsonNode?>(n.Key, n.Value.Arguments.DeepClone()))) };if(localProfile)topology["locals"]=LocalDocument(locals);
        var blocks=nodes.Values.Where(n=>n.Definition["repeatBlock"]!=null).OrderBy(n=>n.Id,StringComparer.Ordinal).ToArray();
        if(blocks.Length!=0)
            topology["repeatBlocks"]=new JsonObject(blocks.Select(n=>new KeyValuePair<string,JsonNode?>(n.Id,n.Definition["repeatBlock"]!.DeepClone())));
        var iterations=nodes.Values.Where(n=>n.Definition["iteration"]!=null).ToArray();
        if(iterations.Length!=0)
            topology["iterations"]=new JsonObject(iterations.Select(n=>new KeyValuePair<string,JsonNode?>(n.Id,n.Definition["iteration"]!.DeepClone())));
        string topologyHash = Hash(CanonicalText(topology));
        var reply = new JsonObject
        {
            ["state"] = missing.Count > 0 ? "needs-implementation" : "source-ready",
            ["feature"] = feature.Id,
            ["signature"] = contract.DeepClone(),
            ["profile"] = profile,
            ["generator"] = generator,
            ["contractHash"] = contractHash,
            ["topologyHash"] = topologyHash,
            ["nodes"] = manifestNodes,
            ["locals"] = LocalDocument(locals),
            ["disconnected"] = new JsonArray(nodes.Keys.Where(id => !reachable.Contains(id)).Order(StringComparer.Ordinal).Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()),
            ["sourceWritten"] = false,
            ["compiled"] = false,
            ["executed"] = false
        };
        IEnumerable<string> NodeImports(Node node) => ((JsonObject)node.Definition["featureContracts"]!).Select(p => p.Key).Where(id=>node.Kind!="graph"||request["privateChildren"]![node.Id]!["imports"]!.AsArray().Any(import=>import!["feature"]!.ToString()==id&&import["binding"]?.ToString()!="implementation-context")).Order(StringComparer.Ordinal);
        string ImportParameter(string feature) => Import(feature).Alias;
        string prefix="__fg_";if(nested)prefix+="p"+Hash(feature.Id+"/"+request["sourcePath"])[..16]+"_";if(multiOutput)while(feature.Signature!.Args.Any(p=>p.Name.StartsWith(prefix,StringComparison.Ordinal)))prefix="_"+prefix;
        string Symbol(string id) => prefix + Hash(id)[..32];
        string Cell(string id)=>Symbol(id)+"_field_cell";
        string Value(string id,string result="return") => nodes[id].Kind=="set"&&result=="stored"&&nodes[id].Definition["outputLocal"] is JsonValue storedLocal?LocalValue(storedLocal.GetValue<string>()):nodes[id].Kind=="property-ref"?Cell(id)+".Value":Symbol(id) + (result=="return"?"_value":"_out_"+Hash(result)[..16]);
        string Assigned(string name)=>prefix+"assigned_"+Hash(name)[..16];
        string ExecutionValue(string id)=>WrappedReturn(nodes[id])?Symbol(id)+"_branch":Value(id);
        string FeatureValue(string name)=>name=="return"?prefix+"output_return":name;
        string Label(string target) => Exit(target)||Terminal(target) ? prefix+"exit_" + Hash(target)[..32] : Symbol(target) + "_run";
        string Literal(JsonNode? value,string type)=>ConstantLiteral(value,type);
        string LocalValue(string id)=>prefix+"local_"+Hash(id)[..24];
        var finiteExpressionTypes=new HashSet<string>(StringComparer.Ordinal);
        var promotedExpressionTypes=new HashSet<(string From,string To)>();
        bool NumericPromotion(string from,string to)=>from is "int" or "long"&&to is "float" or "double";
        string Promote(string value,string from,string to){promotedExpressionTypes.Add((from,to));return prefix+"promote_"+from+"_"+to+"("+value+")";}
        // A block repeats a closed part of the original DAG. Only its seeded
        // store leaves the region. The graph itself never accepts back-edges.
        string? currentCell=null;
        var membership=new Dictionary<string,string>(StringComparer.Ordinal);
        var innerSlots=new Dictionary<string,string>(StringComparer.Ordinal);
        var itemPins=new Dictionary<string,(string Type,string Expression)>(StringComparer.Ordinal);
        var blockStart=new Dictionary<string,string>(StringComparer.Ordinal);
        var blockEnd=new Dictionary<string,string>(StringComparer.Ordinal);
        var blockStorage=new StringBuilder();
        var parents=new Dictionary<string,string?>(StringComparer.Ordinal);
        var carries=new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
        var publishedBy=new Dictionary<string,string>(StringComparer.Ordinal);
        var seedOwners=new Dictionary<string,string>(StringComparer.Ordinal);
        string Previous(string loop,string seed)=>Symbol(loop)+"_previous_"+LocalValue(seed);
        bool Inside(string owner){
            for(string? at=currentCell==null?null:membership.GetValueOrDefault(currentCell);at!=null;at=parents[at])
                if(at==owner)return true;
            return false;
        }
        string Binding(JsonNode? data, string type, HashSet<string> available, string subject,int depth=0,bool exact=false)
        {
            Need(depth<=12,"GRAPH_EXPRESSION_BUDGET",subject);
            var binding = data?.AsObject() ?? throw new Refusal("GRAPH_VALUE", subject);
            Need(binding.Count == 1 || binding.Count==2&&binding.ContainsKey("constant")&&binding.ContainsKey("type") || multiOutput && binding.Count == 2 && binding.ContainsKey("node") && binding.ContainsKey("output"), "GRAPH_VALUE", subject);
            if(binding.ContainsKey("blockItem")){
                string owner=S(binding,"blockItem");
                Need(Inside(owner)&&itemPins.ContainsKey(owner)&&itemPins[owner].Type==type,"GRAPH_REPEAT_ITEM_SCOPE",subject);
                return itemPins[owner].Expression;
            }
            if(binding.ContainsKey("constant")&&binding.ContainsKey("type")){
                string from=S(binding,"type");Need(from is "int" or "long" or "float" or "double","GRAPH_CONSTANT_TYPE",subject);string literal=Literal(binding["constant"],from);if(from==type)return literal;Need(!exact&&NumericPromotion(from,type),"GRAPH_NUMERIC_PROMOTION",subject);
                var datum=JsonSerializer.SerializeToElement(binding["constant"]);long original=datum.GetInt64();bool preserves=false;try{preserves=type=="float"?checked((long)(float)original)==original:checked((long)(double)original)==original;}catch(OverflowException){}Need(preserves,"GRAPH_NUMERIC_PRECISION",subject);return Promote(literal,from,type);
            }
            if(binding["binary"] is JsonObject binary){
                string op=S(binary,"operator"),valueType=binary["type"]?.GetValue<string>()??type;var operands=binary["operands"] as JsonArray;
                Need((binary.Count==2||binary.Count==3&&binary.ContainsKey("type"))&&binary.All(p=>p.Key is "operator" or "operands" or "type")&&operands?.Count==2,"GRAPH_EXPRESSION_SHAPE",subject);
                Need(valueType==type||!exact&&NumericPromotion(valueType,type),"GRAPH_EXPRESSION_TYPE",subject);
                Need(valueType is "int" or "long" or "float" or "double" ? op is "+" or "-" or "*" or "/" or "%" : valueType=="string" ? op=="+" : valueType=="bool"&&op is "AND" or "OR" or "XOR","GRAPH_EXPRESSION_OPERATOR",subject);
                if(op is "/" or "%" && operands![1] is JsonObject divisor && divisor["constant"] is JsonValue constant){var number=JsonSerializer.SerializeToElement(constant);if(number.ValueKind==JsonValueKind.Number)Need(number.GetDouble()!=0,"GRAPH_EXPRESSION_ZERO",subject);}
                string left=Binding(operands![0],valueType,available,subject+"/0",depth+1),right=Binding(operands[1],valueType,available,subject+"/1",depth+1);
                string result="("+left+") "+(op=="AND"?"&":op=="OR"?"|":op=="XOR"?"^":op)+" ("+right+")";
                if(valueType is "int" or "long")result="checked("+result+")";
                else if(valueType is "float" or "double"){finiteExpressionTypes.Add(valueType);result=prefix+"finite_"+valueType+"("+result+")";}
                else result="("+result+")";
                return valueType==type?result:Promote(result,valueType,type);
            }
            if (binding.ContainsKey("input"))
            {
                string name = S(binding, "input");
                var parameter = feature.Signature!.Args.SingleOrDefault(p => p.Name == name && !p.IsOut);
                Need(parameter is not null&&(parameter.Type==type||!exact&&NumericPromotion(parameter.Type,type)), "GRAPH_INPUT_TYPE", subject);
                return parameter!.Type==type?name:Promote(name,parameter.Type,type);
            }

            if (binding.ContainsKey("node"))
            {
                string source = S(binding, "node");
                string result=multiOutput&&binding.ContainsKey("output")?S(binding,"output"):"return";
                Need(!membership.TryGetValue(source,out var owner)||Inside(owner),"GRAPH_REPEAT_VALUE_ESCAPE",subject);
                Need(available.Contains(source)&&!(nodes[source].Definition["iteration"] is JsonObject repeated&&repeated["carry"]==null),"GRAPH_VALUE_UNAVAILABLE",subject);var output=NodeOutputs(nodes[source]).SingleOrDefault(p=>p.Name==result);Need(output is not null&&(output.Type==type||!exact&&NumericPromotion(output.Type,type)), "GRAPH_VALUE_UNAVAILABLE", subject);
                return output!.Type==type?Value(source,result):Promote(Value(source,result),output.Type,type);
            }

            if(binding.ContainsKey("local")){string id=S(binding,"local");
                Need(!innerSlots.TryGetValue(id,out var owner)||Inside(owner),"GRAPH_REPEAT_LOCAL_ESCAPE",subject);
                if(publishedBy.TryGetValue(id,out var publisher))
                    Need(!Inside(publisher)&&available.Contains(publisher),"GRAPH_REPEAT_UNPUBLISHED",subject);
                if(seedOwners.TryGetValue(id,out var loop)&&Inside(loop)){
                    var values=carries[loop];
                    Need(S(locals[id],"type")==type,"GRAPH_REPEAT_SEED",subject);
                    return values.Count==1?LocalValue(values[id]):Previous(loop,id);
                }
                Need(localProfile&&locals.ContainsKey(id),"GRAPH_LOCAL_TYPE",subject);var local=locals[id];string from=S(local,"type");Need(from==type||!exact&&NumericPromotion(from,type),"GRAPH_LOCAL_TYPE",subject);string value=local["source"] is JsonObject source?Binding(source,from,available,subject+"/alias:"+id,exact:true):LocalValue(id);return from==type?value:Promote(value,from,type);}
            if (binding.ContainsKey("constant"))
                return Literal(binding["constant"], type);
            throw new Refusal("GRAPH_VALUE", subject);
        }

        // Reverse topological order visits enclosing exits first. Every
        // child region must lie wholly inside one previously validated region.
        var orderedBlocks=order.AsEnumerable().Reverse().Select(id=>nodes[id]).Where(n=>n.Definition["repeatBlock"]!=null).ToArray();
        Need(orderedBlocks.Length==blocks.Length,"GRAPH_REPEAT_BLOCK_PATH","unreachable");
        // A repeat item or a scoped local can also occur on either side of
        // an input expression. Index only real operands (never literal data).
        // Binding still proves the shape, type and ownership of each leaf.
        static IEnumerable<JsonObject> OperandLeaves(JsonNode? value,int depth=0){
            if(value is not JsonObject arg||depth>12)yield break;
            if(arg["binary"] is JsonObject op&&op["operands"] is JsonArray {Count:2} pair){
                foreach(var child in pair)
                    foreach(var leaf in OperandLeaves(child,depth+1))yield return leaf;
            }else yield return arg;
        }
        var repeatReads=new Dictionary<string,JsonObject[]>(StringComparer.Ordinal);
        JsonObject[] Reads(string cell){
            if(!repeatReads.TryGetValue(cell,out var result))
                repeatReads[cell]=result=nodes[cell].Arguments.SelectMany(a=>OperandLeaves(a.Value)).ToArray();
            return result;
        }
        foreach(var end in orderedBlocks){
            var spec=end.Definition["repeatBlock"]!;
            string start=S(spec,"start"),seed=S(spec,"seed"),result=S(end.Definition,"local");
            bool array=spec["items"]!=null;
            var parent=membership.GetValueOrDefault(end.Id);
            parents.Add(end.Id,parent);
            // A frame provider explicitly owns the task. Its closed code/set
            // region cannot import a synchronous function across an await.
            bool paced=spec.AsObject().ContainsKey("intervalMilliseconds");
            Need(!paced||frameFunction&&spec["intervalMilliseconds"] is JsonObject {Count:1} gap&&
                (gap["input"] is JsonValue||gap["constant"] is JsonValue fixedGap&&fixedGap.TryGetValue<int>(out int delay)&&delay>=0),
                "GRAPH_REPEAT_INTERVAL",end.Id);
            Need(spec.AsObject().Count==(array?4:3)+(spec["carries"]==null?0:1)+(paced?1:0)&&
                spec[array?"items":"count"] is JsonObject&&reachable.Contains(start)&&start!=end.Id&&
                dominators[end.Id].Contains(start)&&locals.All(l=>l.Value["source"]==null)&&
                !blockStart.ContainsKey(start),"GRAPH_REPEAT_BLOCK_SHAPE",end.Id);
            blockStart.Add(start,"");
            var accumulator=carries[end.Id]=new(StringComparer.Ordinal);
            void Pair(string input,string output){
                Need(locals.ContainsKey(input)&&locals.ContainsKey(output)&&input!=output&&
                    locals[input]["type"]!.ToString()==locals[output]["type"]!.ToString()&&
                    locals[output]["type"]!.ToString() is "int" or "bool" or "string"&&
                    !publishedBy.ContainsKey(input)&&!seedOwners.ContainsKey(output)&&
                    accumulator.TryAdd(input,output)&&seedOwners.TryAdd(input,end.Id)&&publishedBy.TryAdd(output,end.Id),
                    "GRAPH_REPEAT_PAIR",end.Id);
                var enter=nodes.Values.Where(n=>n.Definition["local"]?.ToString()==input).ToArray();
                var leave=nodes.Values.Where(n=>n.Definition["local"]?.ToString()==output).ToArray();
                Need(enter.Length==1&&leave.Length==1&&enter[0].Id!=start&&dominators[start].Contains(enter[0].Id)&&
                    membership.GetValueOrDefault(enter[0].Id)==parent&&dominators[end.Id].Contains(leave[0].Id)&&
                    dominators[leave[0].Id].Contains(start),"GRAPH_REPEAT_PAIR_SCOPE",end.Id);
            }
            Pair(seed,result);
            if(spec["carries"]!=null){
                Need(spec["carries"] is JsonArray {Count:>0},"GRAPH_REPEAT_PAIR",end.Id);
                foreach(var pair in spec["carries"]!.AsArray()){
                    Need(pair is JsonObject {Count:2},"GRAPH_REPEAT_PAIR",end.Id);
                    Pair(S(pair!,"seed"),S(pair!,"local"));
                }
            }
            var pending=new Stack<string>();pending.Push(start);
            var region=new HashSet<string>(StringComparer.Ordinal);
            while(pending.TryPop(out var id)){
                if(!region.Add(id))continue;
                Need(id!=parent&&reachable.Contains(id)&&dominators[id].Contains(start)&&
                    membership.GetValueOrDefault(id)==parent,"GRAPH_REPEAT_BLOCK_PATH",id);
                membership[id]=end.Id;
                var cell=nodes[id];
                Need((cell.Kind is "call" or "set" || frameFunction&&cell.Kind=="code") && cell.Control is "next" or "branch" &&
                    cell.Definition["outputLocal"]==null&&cell.Signature.Args.All(a=>a.Mode==null||a.IsOut),"GRAPH_REPEAT_BODY",id);
                if(id==end.Id)continue;
                // Traverse the completion branch too. Its resolved return
                // must stay inside this iteration and reach the same store.
                if(AsyncNode(cell)&&edges.TryGetValue((id,"completion"),out var onDone))
                    pending.Push(onDone);
                if(cell.Control=="branch"){pending.Push(edges[(id,"true")]);pending.Push(edges[(id,"false")]);}
                else pending.Push(FlowOwner(cell)?continuations[id]:edges[(id,"next")]);
            }
            Need(region.Contains(end.Id)&&region.Any(k=>Reads(k).Any(a=>a["blockItem"]?.ToString()==end.Id)||
                nodes[k].Definition["repeatBlock"]?["count"]?["blockItem"]?.ToString()==end.Id||
                nodes[k].Definition["iteration"]?["count"]?["blockItem"]?.ToString()==end.Id)&&
                accumulator.Keys.All(slot=>region.Any(k=>Reads(k).Any(a=>a["local"]?.ToString()==slot)||
                    nodes[k].Definition["iteration"]?["count"]?["local"]?.ToString()==slot||
                    k!=end.Id&&nodes[k].Definition["repeatBlock"]?["count"]?["local"]?.ToString()==slot)),
                "GRAPH_REPEAT_ITEM_REQUIRED",end.Id);
        }
        var assignedBefore=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        if(blocks.Length!=0){
            foreach(var (id,loop) in membership){
                if(nodes[id].Kind!="set")continue;
                string slot=S(nodes[id].Definition,"local");
                string? owner=loop;
                if(publishedBy.TryGetValue(slot,out var by)){
                    Need(by==loop,"GRAPH_REPEAT_PAIR_SCOPE",id);
                    owner=parents[loop];
                }
                if(owner!=null)Need(innerSlots.TryAdd(slot,owner)||innerSlots[slot]==owner,"GRAPH_REPEAT_STORE",id);
            }
            // A branch-local store must be reached on every path of this
            // iteration. Never read the previous iteration's temporary.
            var assigned=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            foreach(var id in order){
                var prior=predecessors[id];
                var set=prior.Length==0?new HashSet<string>(StringComparer.Ordinal):new(assigned[prior[0]]);
                foreach(var p in prior.Skip(1))set.IntersectWith(assigned[p]);
                if(blockStart.ContainsKey(id))assignedBefore.Add(id,new(set));
                var cell=nodes[id];
                if(cell.Definition["iteration"]?["count"]?["local"]?.ToString() is {} countSlot&&innerSlots.ContainsKey(countSlot))
                    Need(set.Contains(countSlot),"GRAPH_REPEAT_UNASSIGNED",id);
                foreach(var arg in Reads(id)){
                    if(arg["local"]?.ToString() is {} read&&innerSlots.ContainsKey(read))
                        Need(set.Contains(read),"GRAPH_REPEAT_UNASSIGNED",id);
                }
                if(cell.Kind=="set"){
                    var slot=S(cell.Definition,"local");
                    Need(publishedBy.ContainsKey(slot)||!innerSlots.TryGetValue(slot,out var owner)||membership.GetValueOrDefault(id)==owner,"GRAPH_REPEAT_STORE",id);
                    set.Add(slot);
                }
                assigned[id]=set;
            }
        }
        // A nested graph can otherwise multiply tiny legal bounds into
        // an unbounded frame stall. Preserve the old flat editing envelope
        // (256 nodes x 255 trips), charging only paths actually entered.
        bool nestedRepeat=parents.Values.Any(p=>p!=null)||membership.Keys.Any(id=>nodes[id].Definition["iteration"]!=null);
        string budget=prefix+"repeat_budget";
        if(nestedRepeat)blockStorage.AppendLine("int "+budget+" = 256 * 255;");
        string Charge(string n)=>"if (("+budget+" -= "+n+") < 0) throw new global::System.InvalidOperationException(\"GRAPH_NESTED_ITERATION_LIMIT\");";
        var timingInputs=new HashSet<string>(StringComparer.Ordinal);
        foreach(var end in orderedBlocks){
            currentCell=parents[end.Id];
            var spec=end.Definition["repeatBlock"]!;
            string start=S(spec,"start"),seed=S(spec,"seed"),result=S(end.Definition,"local");
            bool array=spec["items"]!=null;
            var source=spec[array?"items":"count"]!.AsObject();
            string type=array?S(spec,"itemType"):"int";
            Need(type is "int" or "string" or "bool" &&
                (source.Count==1&&(array?source.First().Key is "input" or "constant":source.First().Key is "input" or "node" or "constant" or "local" or "blockItem")||
                 !array&&source.Count==2&&source.ContainsKey("node")&&source.ContainsKey("output")),
                "GRAPH_REPEAT_SOURCE",start);
            var before=new HashSet<string>(dominators[start]);before.Remove(start);
            if(source["local"]?.ToString() is {} bound)Need(assignedBefore[start].Contains(bound),"GRAPH_REPEAT_SOURCE",start);
            if(source.ContainsKey("constant")){
                if(array)Need(source["constant"] is JsonArray a&&a.Count<=128&&
                    (type!="string"||a.All(v=>v?.ToString().Length<=4096)),"GRAPH_ITERATION_LIMIT",start);
                else Need(JsonSerializer.SerializeToElement(source["constant"]).TryGetInt32(out var count)&&count is >=0 and <=255,"GRAPH_ITERATION_LIMIT",start);
            }
            var from=Binding(source,array?type+"[]":"int",before,start+"/origin",exact:true);
            string name=Symbol(end.Id)+"_block_",i=name+"index",n=name+"length",items=name+"items",body=name+"body";
            var setup=new StringBuilder();
            blockStorage.AppendLine("int "+i+", "+n+";");
            if(array){
                blockStorage.AppendLine(type+"[] "+items+";");
                setup.AppendLine(items+" = "+from+";");
                setup.AppendLine("if ("+items+" is null || "+items+".Length > 128) throw new global::System.ArgumentException(\"GRAPH_ITERATION_LIMIT\");");
                setup.AppendLine(items+" = ("+type+"[])"+items+".Clone();");
                if(type=="string")setup.AppendLine("foreach(var "+name+"text in "+items+") if("+name+"text is null || "+name+"text.Length>4096) throw new global::System.ArgumentException(\"GRAPH_ITERATION_ITEM\");");
            }
            setup.AppendLine(n+" = "+(array?items+".Length":from)+";");
            if(!array)setup.AppendLine("if ("+n+" < 0 || "+n+" > 255) throw new global::System.ArgumentOutOfRangeException(\"count\");");
            string? interval=null;
            if(spec["intervalMilliseconds"] is JsonObject gap){
                if(gap["input"] is JsonValue named)timingInputs.Add(named.GetValue<string>());
                interval=name+"interval";
                blockStorage.AppendLine("int "+interval+";");
                setup.AppendLine(interval+" = "+Binding(gap,"int",before,start+"/interval",exact:true)+";");
                setup.AppendLine("if ("+interval+" < 0) throw new global::System.ArgumentOutOfRangeException(\"intervalMilliseconds\");");
            }
            if(nestedRepeat)setup.AppendLine(Charge(n));
            foreach(var pair in carries[end.Id])
                setup.AppendLine(LocalValue(pair.Value)+" = "+LocalValue(pair.Key)+";");
            setup.AppendLine(i+" = 0; if ("+n+"==0) goto "+Label(edges[(end.Id,"next")])+";");
            setup.Append(body+":");
            if(cooperative)setup.AppendLine(BlueprintAsync.Token+".ThrowIfCancellationRequested();");
            if(carries[end.Id].Count>1){
                // All reads in this trip observe the same previous tuple,
                // even when the exit stores are written in another order.
                foreach(var pair in carries[end.Id]){
                    var previous=Previous(end.Id,pair.Key);
                    blockStorage.AppendLine(S(locals[pair.Key],"type")+" "+previous+";");
                    setup.AppendLine(previous+" = "+LocalValue(pair.Value)+";");
                }
            }
            blockStart[start]=setup.ToString();
            // No timer before the first trip, on the empty path, or
            // after the last trip. Cancellation interrupts the actual delay.
            blockEnd[end.Id]=interval==null?"if (++"+i+" < "+n+") goto "+body+";":
                "if (++"+i+" < "+n+") { if ("+interval+">0) await global::System.Threading.Tasks.Task.Delay("+interval+
                (cooperative?", "+BlueprintAsync.Token:"")+"); goto "+body+"; }";
            itemPins[end.Id]=(type,array?items+"["+i+"]":i);
        }
        if(frameFunction){
            var published=BlueprintAsync.Read(feature)!["intervalInputs"] as JsonArray;
            Need(timingInputs.SetEquals(published?.Select(n=>n!.ToString())??Enumerable.Empty<string>()),
                "GRAPH_REPEAT_PUBLIC_INTERVAL",feature.Id);
        }
        // A structured iteration has one exit, never an execution back-edge.
        // The local item is only legal on the repeated call. A result exists
        // even on the empty path only if an explicit seed supplies its type.
        var loopCode=new Dictionary<string,string>(StringComparer.Ordinal);
        void Iteration(Node node,JsonObject spec,HashSet<string> available){
            var id=node.Id;
            bool array=spec.ContainsKey("items");
            var key=array?"items":"count";
            Need(spec.All(p=>p.Key==key||p.Key=="carry"||array&&p.Key=="itemType")&&spec[key] is JsonObject,
                 "GRAPH_ITERATION_SHAPE",id);
            string type=array?S(spec,"itemType"):"int";
            Need(type is "int" or "string" or "bool","GRAPH_ITERATION_TYPE",id);
            var origin=spec[key]!.AsObject();
            Need(origin.Count==1&&origin.First().Key is "input" or "node" or "local" or "constant" or "blockItem"||
                origin.Count==2&&origin.ContainsKey("node")&&origin.ContainsKey("output"),"GRAPH_ITERATION_SOURCE",id);
            if(origin.ContainsKey("constant")){
                if(array)Need(origin["constant"] is JsonArray a&&a.Count<=128&&
                    (type!="string"||a.All(v=>v?.ToString().Length<=4096)),"GRAPH_ITERATION_LIMIT",id);
                else Need(JsonSerializer.SerializeToElement(origin["constant"]).TryGetInt32(out int count)&&count is >=0 and <=255,"GRAPH_ITERATION_LIMIT",id);
            }
            string from=Binding(origin,array?type+"[]":"int",available,id+"/"+key,exact:true);
            string? carry=spec.ContainsKey("carry")?S(spec,"carry"):null;
            Need(carry==null||node.Signature.Args.Any(p=>p.Name==carry&&p.Type==node.Signature.Return),"GRAPH_ITERATION_SEED",id);
            string prefix=Symbol(id)+"_iteration_",i=prefix+"index",items=prefix+"items",n=prefix+"length";
            var lines=new StringBuilder();
            if(array){
                lines.AppendLine("var "+items+" = "+from+";");
                lines.AppendLine("if ("+items+" is null || "+items+".Length > 128) throw new global::System.ArgumentException(\"GRAPH_ITERATION_LIMIT\");");
                lines.AppendLine(items+" = ("+type+"[])"+items+".Clone();");
                if(type=="string")lines.AppendLine("foreach (var "+prefix+"text in "+items+") if ("+prefix+"text is null || "+prefix+"text.Length > 4096) throw new global::System.ArgumentException(\"GRAPH_ITERATION_ITEM\");");
            }
            lines.AppendLine("int "+n+" = "+(array?items+".Length":from)+";");
            if(!array)lines.AppendLine("if ("+n+" < 0 || "+n+" > 255) throw new global::System.ArgumentOutOfRangeException(\"count\");");
            var args=new List<string>();
            bool itemUsed=false;
            foreach(var p in node.Signature.Args){
                var pin=node.Arguments[p.Name]!.AsObject();
                if(pin.ContainsKey(array?"item":"index")){
                    Need(pin.Count==1&&p.Type==type&&p.Name!=carry&&S(pin,array?"item":"index")==id,"GRAPH_ITERATION_SCOPE",id);
                    args.Add(array?items+"["+i+"]":i);itemUsed=true;
                }else{
                    var v=Binding(pin,p.Type,available,id+"/"+p.Name,exact:true);
                    if(p.Name==carry){lines.AppendLine(Value(id)+" = "+v+";");args.Add(Value(id));}
                    else args.Add(v);
                }
            }
            // Older profiles reject the mandatory new binding rather than
            // silently executing a single call on an unknown metadata field.
            Need(itemUsed,"GRAPH_ITERATION_ITEM",id);
            args.AddRange(NodeImports(node).Select(f=>(request["sourcePath"] is null?"calls.":"")+Import(f).Alias));
            if(nestedRepeat)lines.AppendLine(Charge(n));
            lines.AppendLine("for (int "+i+" = 0; "+i+" < "+n+"; "+i+"++) {");
            lines.AppendLine((carry!=null?Value(id)+" = ":"")+Symbol(id)+"("+string.Join(",",args)+");");
            lines.AppendLine("}");
            loopCode.Add(id,lines.ToString());
        }

        string ArgumentBinding(Parameter parameter,JsonNode? value,HashSet<string> available,string subject)
        {
            string expression=Binding(value,parameter.Type,available,subject,exact:parameter.IsRef);if(!parameter.IsRef)return expression;
            var binding=value!.AsObject();Need(refProfile&&!binding.ContainsKey("constant")&&(binding.ContainsKey("input")||binding.ContainsKey("local")||binding.ContainsKey("node")),"GRAPH_REF_STORAGE",subject);return "ref "+expression;
        }

        foreach (string id in order)
        {
            var node = nodes[id];
            currentCell=id;
            var available = new HashSet<string>(dominators[id], StringComparer.Ordinal);
            available.Remove(id);
            Need(node.Arguments.Count == node.Signature.Args.Count(p=>!p.IsOut) && node.Signature.Args.Where(p=>!p.IsOut).All(p => node.Arguments.ContainsKey(p.Name)), "GRAPH_ARGUMENTS", id);
            if(node.Definition["iteration"] is JsonObject iteration)Iteration(node,iteration,available);
            else foreach (var p in node.Signature.Args.Where(p=>!p.IsOut))
                ArgumentBinding(p,node.Arguments[p.Name],available,id+"/"+p.Name);
            if(node.Kind=="set"&&locals[S(node.Definition,"local")]["source"] is JsonObject source)Binding(source,S(locals[S(node.Definition,"local")],"type"),available,id+"/target");
        }

        currentCell=null;
        foreach (var exit in exits)
        {
            string target = "exit:" + exit.Key;
            var incoming = edges.Where(e => e.Value == target && reachable.Contains(e.Key.Item1)).Select(e => e.Key.Item1).ToArray();
            if (incoming.Length == 0 && entry != target)
                continue;
            var available = incoming.Length == 0 ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(dominators[incoming[0]], StringComparer.Ordinal);
            foreach (string p in incoming.Skip(1))
                available.IntersectWith(dominators[p]);
            if (feature.Signature!.Return != "void"&&(!implicitEnd||dataExits[exit.Key] is not null))
                Binding(dataExits[exit.Key], feature.Signature.Return, available, target);
        }

        if(implicitEnd){var flow=switchFlow?DescribeSwitchTerminations(entry,feature,nodes,edges,order,predecessors,dataExits,forwardedOutputs,switchRouting.Item3):multiOutput?DescribeMultiTerminations(entry,feature,nodes,edges,order,predecessors,exits,externalRefs?forwardedOutputs:null):DescribeImplicitTerminations(entry,feature,nodes,edges,order,predecessors,exits);reply["outputs"]=OutputDocument(feature.Signature!);reply["terminations"]=flow.Ends;reply["warnings"]=flow.Warnings;reply["unassignedReturnPolicy"]="csharp-type-default";}
        if(switchFlow){reply["branchReturns"]=branchReturns;reply["continuations"]=new JsonObject(continuations.Select(p=>new KeyValuePair<string,JsonNode?>(p.Key,JsonValue.Create(p.Value))));reply["executionModel"]="sequential-switch-continuation";}
        reply["contractVersions"] = new JsonObject(imports.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new KeyValuePair<string, JsonNode?>(p.Key, JsonValue.Create(p.Value.Hash))));
        reply["contractVersions"]![feature.Id] = contractHash;
        reply["imports"] = new JsonArray(imports.OrderBy(i => i.Key, StringComparer.Ordinal).Select(i => (JsonNode)new JsonObject { ["feature"] = i.Key, ["alias"] = i.Value.Alias, ["contractHash"] = i.Value.Hash, ["binding"] = canonicalImports.Contains(i.Key) ? "canonical" : "implementation-context", ["signature"] = SignatureNode(i.Value.Element.Signature!) }).ToArray());
        if(pendingAsyncCallers.Count>0)reply["pendingAsyncCallers"]=pendingAsyncCallers;
        if (operation == "featureBlueprintDescribe" || missing.Count > 0)
            return reply;
        var output = new StringBuilder();
        var membersOutput = new StringBuilder();
        foreach(string type in finiteExpressionTypes.OrderBy(t=>t,StringComparer.Ordinal))output.AppendLine("static "+type+" "+prefix+"finite_"+type+"("+type+" value) => global::System."+(type=="float"?"Single":"Double")+".IsFinite(value) ? value : throw new global::System.ArithmeticException(\"Non-finite Blueprint expression\");");
        foreach(var pair in promotedExpressionTypes.OrderBy(p=>p.From,StringComparer.Ordinal).ThenBy(p=>p.To,StringComparer.Ordinal))output.AppendLine("static "+pair.To+" "+prefix+"promote_"+pair.From+"_"+pair.To+"("+pair.From+" value) { "+pair.To+" result = value; if (checked((long)result) != (long)value) throw new global::System.ArithmeticException(\"Blueprint integer promotion loses precision\"); return result; }");
        if(localProfile)output.AppendLine("#pragma warning disable CS0219");
        if(implicitEnd&&feature.Signature!.Return!="void")output.AppendLine(feature.Signature.Return+" "+FeatureValue("return")+" = default("+feature.Signature.Return+")!;"+(localProfile?"":"\n_ = "+FeatureValue("return")+";"));
        if(multiOutput)foreach(var parameter in feature.Signature!.Args.Where(p=>p.IsOut)){
            // Definite-assignment marker only: SkipInit does not write caller storage.
            // A missing graph out gets its default at termination, after all alias-visible work.
            if(asyncFeature)output.AppendLine(parameter.Type+" "+parameter.Name+" = default!;");
            else if(externalRefs)output.AppendLine("global::System.Runtime.CompilerServices.Unsafe.SkipInit(out "+parameter.Name+");\nbool "+Assigned(parameter.Name)+" = false;");
            else output.AppendLine(parameter.Name+" = default("+parameter.Type+")!;");
        }
        foreach(var local in locals.Where(p=>p.Value["source"] is null))output.AppendLine(S(local.Value,"type")+" "+LocalValue(local.Key)+" = "+Literal(local.Value["initial"]!["constant"],S(local.Value,"type"))+";");
        if(localProfile)output.AppendLine("#pragma warning restore CS0219");
        foreach (string id in order.Where(id=>(nodes[id].Kind!="set"||nodes[id].Control=="branch")&&
            !(nodes[id].Definition["iteration"] is JsonObject loop&&loop["carry"]==null)))foreach(var result in NodeOutputs(nodes[id]))
            output.AppendLine(nodes[id].Kind=="property-ref"?FieldCellType(nodes[id])+" "+Cell(id)+";":result.Type + " " + Value(id,result.Name) + ";");
        if(switchFlow)foreach(string id in order.Where(id=>nodes[id].Control=="switch"))output.AppendLine("int "+ExecutionValue(id)+";");
        foreach(string id in order.Where(id=>AsyncNode(nodes[id])&&edges.ContainsKey((id,"completion"))))output.AppendLine("bool "+Symbol(id)+"_completing = false;");
        foreach (string id in definitionOrder.Where(id => bodies.ContainsKey(id) || nodes[id].Kind == "call"))
        {
            var node = nodes[id];
            if (HasContext(node))
            {
                string contextMarker = ContextMarker(node,"node:" + feature.Id + "/" + id + "@" + manifestNodes.Single(n => n!["id"]!.ToString() == id)!["implementationHash"]!.ToString());
                membersOutput.Append(ContextMember(node, bodies[id], contextMarker));
                sourceMaps.Add(new JsonObject { ["node"] = id, ["definitionHash"] = node.DefinitionHash, ["marker"] = contextMarker });
                manifestNodes.Single(n => n!["id"]!.ToString() == id)!["includedInSource"] = true;
                continue;
            }
            if(AsyncNode(node)) {
                if(node.Kind=="code") {
                    string asyncMarker="node:"+feature.Id+"/"+id+"@"+manifestNodes.Single(n=>n!["id"]!.ToString()==id)!["implementationHash"]!.ToString();
                    membersOutput.Append(AsyncMethodsMember(MethodClass(request,id),node,string.Join(",",NodeImports(node).Select(f=>(asyncFeature?Generation.ImportInterface(Import(f).Element):Generation.Interface(f))+" "+ImportParameter(f))),string.Join(",",NodeImports(node).Select(ImportParameter)),bodies[id],helpers[id],asyncMarker,cooperative));
                    sourceMaps.Add(new JsonObject{["node"]=id,["definitionHash"]=node.DefinitionHash,["marker"]=asyncMarker});
                }
                else if(node.Kind=="graph") {
                    membersOutput.Append(AsyncPrivateMember(MethodClass(request,id),node,string.Join(",",NodeImports(node).Select(f=>Generation.ImportInterface(Import(f).Element)+" "+ImportParameter(f))),bodies[id]));
                    sourceMaps.Add(new JsonObject{["node"]=id,["definitionHash"]=node.DefinitionHash,["marker"]="graph:"+feature.Id+"/"+id});
                }
                manifestNodes.Single(n=>n!["id"]!.ToString()==id)!["includedInSource"]=true;
                continue;
            }
            if(CompletionAdapter(node)) {
                string type=MethodClass(request,id),adapterMarker="node:"+feature.Id+"/"+id+"@"+manifestNodes.Single(n=>n!["id"]!.ToString()==id)!["implementationHash"]!.ToString();
                string adapterImports=string.Join(",",NodeImports(node).Select(f=>(asyncFeature?Generation.ImportInterface(Import(f).Element):Generation.Interface(f))+" "+ImportParameter(f)));
                membersOutput.Append(MethodsMember(type,node,string.Join(",",node.Signature.Args.Select(p=>p.Declaration()).Concat(adapterImports.Length==0?Array.Empty<string>():new[]{adapterImports})),bodies[id],helpers[id],adapterMarker));
                membersOutput.Append(CompletionSelector(type+"_completion",node,adapterMarker));
                if(!reachable.Contains(id))output.AppendLine("#pragma warning disable CS8321");
                output.Append(CompletionSyncMember(type,node,adapterImports,string.Join(",",NodeImports(node).Select(ImportParameter)),Symbol(id)));
                if(!reachable.Contains(id))output.AppendLine("#pragma warning restore CS8321");
                sourceMaps.Add(new JsonObject{["node"]=id,["definitionHash"]=node.DefinitionHash,["marker"]=adapterMarker});manifestNodes.Single(n=>n!["id"]!.ToString()==id)!["includedInSource"]=true;continue;
            }
            // A prepared independent node is checked without calling it or allocating a delegate.
            // Suppress only the generated local function declaration's unused warning.
            if (!reachable.Contains(id)) output.AppendLine("#pragma warning disable CS8321");
            output.AppendLine((node.Definition["contextBoundary"]?.GetValue<bool>()==true?"":"static ") + ExecutionType(node) + " " + Symbol(id) + "(" + string.Join(",", node.Signature.Args.Select(p => p.Declaration()).Concat(WrappedReturn(node) ? new[] { "out " + node.Signature.Return + " "+WrappedCapture(node) } : Array.Empty<string>()).Concat(NodeImports(node).Select(f => (asyncFeature?Generation.ImportInterface(Import(f).Element):Generation.Interface(f)) + " " + ImportParameter(f)))) + ") {");
            if (!reachable.Contains(id)) output.AppendLine("#pragma warning restore CS8321");
            string marker = "node:" + feature.Id + "/" + id + "@" + manifestNodes.Single(n => n!["id"]!.ToString() == id)![node.Kind == "call" ? "definitionHash" : "implementationHash"]!.ToString();
            output.AppendLine("#line 1 " + JsonSerializer.Serialize(marker));
            if (node.Kind == "call" && node.Definition["postCall"] is JsonObject postCall) {
                string type = MethodClass(request, id) + "_after";
                membersOutput.Append(node.Control == "switch" ? BlueprintCallWrapper.Member(Import(node.Feature!).Element, postCall, node.Definition["executionEnum"]!.AsObject(), type, Generation.Interface(node.Feature!), marker) : BlueprintCallAfter.Member(Import(node.Feature!).Element, postCall, type, Generation.Interface(node.Feature!), marker));
                output.AppendLine((ExecutionType(node) == "void" ? "" : "return ") + (node.Control == "switch" ? "(int)" : "") + type + ".Execute(" + ImportParameter(node.Feature!) + (node.Signature.Args.Count > 0 ? ", " : "") + string.Join(", ", node.Signature.Args.Select(p => (p.Mode is "out" or "ref" ? p.Mode + " " : "") + p.Name)) + (WrappedReturn(node) ? ", out __fg_wrapped_return" : "") + ");");
            }
            else if (node.Kind == "call" && node.Definition["publicExecution"] is not null)
                output.AppendLine("return (int)((" + BlueprintExecutionBranches.Interface(node.Feature!) + ")" + ImportParameter(node.Feature!) + ").InvokeExecution(" + string.Join(",", node.Signature.Args.Select(p => (p.Mode is "out" or "ref" ? p.Mode + " " : "") + p.Name).Concat(WrappedReturn(node)?new[]{"out __fg_wrapped_return"}:Array.Empty<string>())) + ");");
            else if (node.Kind == "call")
                output.AppendLine((node.Signature.Return == "void" ? "" : "return ") + ImportParameter(node.Feature!) + ".Invoke(" + string.Join(",", node.Signature.Args.Select(p => (p.Mode is "out" or "ref"?p.Mode+" ":"")+p.Name)) + ");");
            else if (node.Kind == "code" && SupportsMethods(profile)) {
                string type=MethodClass(request,id);
                string member=MethodsMember(type,node,string.Join(",",node.Signature.Args.Select(p=>p.Declaration()).Concat(NodeImports(node).Select(f=>(asyncFeature?Generation.ImportInterface(Import(f).Element):Generation.Interface(f))+" "+ImportParameter(f)))),bodies[id],helpers[id],marker);
                membersOutput.Append(member);
                methodMembers?.Add((RecordKey(request,id),member));
                output.AppendLine((ExecutionType(node)=="void"?"":"return ")+(node.Control=="switch"?"(int)":"")+type+".Execute("+string.Join(",",node.Signature.Args.Select(p=>(p.Mode is "ref" or "out"?p.Mode+" ":"")+p.Name).Concat(NodeImports(node).Select(ImportParameter)))+");");
            }
            else
                output.AppendLine(bodies[id]);
            output.AppendLine("#line default\n}");
            sourceMaps.Add(new JsonObject { ["node"] = id, ["definitionHash"] = node.DefinitionHash, ["marker"] = marker });
            manifestNodes.Single(n => n!["id"]!.ToString() == id)!["includedInSource"] = true;
        }

        output.AppendLine("#line 1 " + JsonSerializer.Serialize("graph:" + feature.Id + "@" + topologyHash));
        string Jump(string from,string port,string target) {
            var returning=branchReturns.FirstOrDefault(row=>row!["from"]!.ToString()==from&&row["port"]!.ToString()==port);
            var owners=returning?["owners"] as JsonArray ?? new JsonArray(returning?["owner"]?.DeepClone());
            string route="";foreach(var owner in owners.Where(o=>o is not null).Select(o=>o!.ToString()).Where(o=>nodes.TryGetValue(o,out var n)&&AsyncNode(n)&&edges.ContainsKey((o,"completion"))))route+="if ("+Symbol(owner)+"_completing) { "+Symbol(owner)+"_completing = false; goto "+Label("async-dispatch:"+owner)+"; } ";
            return route+"goto "+Label(target)+";";
        }
        if(cooperative)output.AppendLine(BlueprintAsync.Token+".ThrowIfCancellationRequested();");
        output.Append(blockStorage);
        output.AppendLine("goto " + Label(entry) + ";");
        foreach (string id in order)
        {
            var node = nodes[id];
            currentCell=id;
            var available = new HashSet<string>(dominators[id], StringComparer.Ordinal);
            available.Remove(id);
            Need(node.Arguments.Count == node.Signature.Args.Count(p=>!p.IsOut) && node.Signature.Args.Where(p=>!p.IsOut).All(p => node.Arguments.ContainsKey(p.Name)), "GRAPH_ARGUMENTS", id);
            if(blockStart.TryGetValue(id,out var setup))output.AppendLine(Label(id)+": "+setup+" {");
            else output.AppendLine(Label(id) + ": {");
            if(node.Kind=="property-ref"){
                output.AppendLine(Cell(id)+" = "+FieldCellAccess(node,Binding(node.Arguments["target"],"object",available,id+"/target"),(request["sourcePath"] is null?"calls.":"")+Import(PropertyRefAccessor).Alias)+";");
                manifestNodes.Single(n=>n!["id"]!.ToString()==id)!["includedInSource"]=true;
            }
            else if(node.Kind=="set"){
                string local=S(node.Definition,"local"),target=locals[local]["source"] is JsonObject source?Binding(source,S(locals[local],"type"),available,id+"/target"):LocalValue(local),value=Binding(node.Arguments["value"],S(locals[local],"type"),available,id+"/value");
                if(node.Control=="branch")output.AppendLine(Value(id)+" = "+target+" = "+value+";");
                else if(node.Definition["outputLocal"] is JsonValue stored){string temporary=Symbol(id)+"_set_value";output.AppendLine(S(locals[local],"type")+" "+temporary+" = "+value+";\n"+target+" = "+temporary+";\n"+LocalValue(stored.GetValue<string>())+" = "+temporary+";");}else output.AppendLine(target+" = "+value+";");
                manifestNodes.Single(n=>n!["id"]!.ToString()==id)!["includedInSource"]=true;
            }
            else if(node.Kind=="export"){
                string exported=S(node.Definition,"output"),outputType=FeatureOutputs(feature.Signature!).Single(p=>p.Name==exported).Type;
                output.AppendLine(FeatureValue(exported)+" = "+Binding(node.Arguments["value"],outputType,available,id+"/value")+";");
                if(externalRefs&&!asyncFeature&&exported!="return")output.AppendLine(Assigned(exported)+" = true;");
                sourceMaps.Add(new JsonObject{["node"]=id,["definitionHash"]=node.DefinitionHash,["marker"]="graph:"+feature.Id+"@"+topologyHash});manifestNodes.Single(n=>n!["id"]!.ToString()==id)!["includedInSource"]=true;
            }
            else if(AsyncNode(node)) {
                string args=string.Join(",",node.Signature.Args.Where(p=>!p.IsOut).Select(p=>ArgumentBinding(p,node.Arguments[p.Name],available,id+"/"+p.Name)));
                if(cooperative)args=BlueprintAsync.WithArgument(BlueprintAsync.Token,args);
                string cancellation=cooperative?", "+BlueprintAsync.Token:"";
                string receiver=node.Kind=="call"?(request["sourcePath"] is null?"calls.":"")+Import(node.Feature!).Alias:"";
                if(node.Kind=="call"&&cooperative)
                    receiver="(("+BlueprintAsync.CancelInterface(node.Feature!)+")"+receiver+")";
                string call=node.Kind=="call" ? receiver+".InvokeAsync("+args+")" : MethodClass(request,id)+".InvokeAsync("+string.Join(",",new[]{args,string.Join(",",NodeImports(node).Select(f=>(request["sourcePath"] is null?"calls.":"")+Import(f).Alias))}.Where(s=>s.Length>0))+")";
                string result=Symbol(id)+"_awaited";
                if(node.Definition["waitMilliseconds"] is JsonValue delay)
                    output.AppendLine("await global::System.Threading.Tasks.Task.Delay("+delay.GetValue<int>().ToString(global::System.Globalization.CultureInfo.InvariantCulture)+cancellation+");");
                if(node.Definition["asyncRepeat"] is JsonObject repeated){
                    string counter=Symbol(id)+"_trip";
                    output.AppendLine("for(int "+counter+"=0; "+counter+"<"+repeated["count"]!.ToJsonString()+"; ++"+counter+") {");
                    if(repeated["intervalMilliseconds"]!.GetValue<int>()>0)
                        output.AppendLine("if("+counter+"!=0) await global::System.Threading.Tasks.Task.Delay("+repeated["intervalMilliseconds"]!.ToJsonString()+cancellation+");");
                    if(cooperative)output.AppendLine(BlueprintAsync.Token+".ThrowIfCancellationRequested();");
                    output.AppendLine("await "+call+"; }");
                }else output.AppendLine("var "+result+" = await "+call+";");
                foreach(var parameter in node.Signature.Args.Where(p=>p.IsOut))output.AppendLine(Value(id,parameter.Name)+" = "+result+"."+parameter.Name+";");
                if(node.Signature.Return!="void")output.AppendLine(Value(id)+" = "+result+"."+BlueprintAsync.ReturnName(node.Signature)+";");
                if(node.Control=="switch")output.AppendLine(ExecutionValue(id)+" = (int)"+result+"."+BlueprintAsync.BranchName(node.Signature)+";");
                if(cooperative&&membership.ContainsKey(id))output.AppendLine(BlueprintAsync.Token+".ThrowIfCancellationRequested();");
                if(edges.TryGetValue((id,"completion"),out string? completion))output.AppendLine(Symbol(id)+"_completing = true; "+Jump(id,"completion",completion));
                if(edges.ContainsKey((id,"completion")))output.AppendLine("}\n"+Label("async-dispatch:"+id)+": {");
            }
            else if(loopCode.TryGetValue(id,out var repeatSource))output.Append(repeatSource);
            else output.AppendLine((ExecutionType(node) == "void" ? "" : ExecutionValue(id) + " = ") + (HasContext(node) ? "this.Invoke" : Symbol(id)) + "(" + string.Join(",", node.Signature.Args.Select(p => p.IsOut?"out "+(ForwardCaller(node)?CallerOut(node,p.Name):Value(id,p.Name)):ArgumentBinding(p,node.Arguments[p.Name],available,id+"/"+p.Name)).Concat(WrappedReturn(node) ? new[] { "out " + Value(id) } : Array.Empty<string>()).Concat(HasContext(node) ? Array.Empty<string>() : NodeImports(node).Select(f => (request["sourcePath"] is null ? "calls." : "") + Import(f).Alias))) + ");");
            // Task results own their output locals; match original native out names by signature position.
            if(asyncFeature&&HasContext(node))foreach(var item in node.Signature.Args.Select((p,index)=>(p,index)).Where(x=>x.p.IsOut))output.AppendLine(feature.Signature!.Args[item.index].Name+" = "+Value(id,item.p.Name)+";");
            if(blockEnd.TryGetValue(id,out var advance))output.AppendLine(advance);
            if(ForwardCaller(node))foreach(var parameter in node.Signature.Args.Where(p=>p.IsOut))output.AppendLine(Value(id,parameter.Name)+" = "+CallerOut(node,parameter.Name)+";\n"+Assigned(CallerOut(node,parameter.Name))+" = true;");
            if(node.Control=="switch"){
                output.AppendLine("switch ("+ExecutionValue(id)+") {");
                foreach(var member in node.Definition["executionEnum"]!["members"]!.AsArray())if(edges.TryGetValue((id,"case:"+S(member,"id")),out string? target))output.AppendLine("case "+member!["value"]!.ToJsonString()+": "+Jump(id,"case:"+S(member,"id"),target));
                output.AppendLine("default: "+Jump(id,edges.ContainsKey((id,"default"))?"default":"unmatched",edges.TryGetValue((id,"default"),out string? fallback)?fallback:continuations[id])+"\n}");
            }
            else if (node.Control == "branch")
                output.AppendLine("if (" + Value(id) + ") { " + Jump(id,"true",edges[(id,"true")]) + " } else { " + Jump(id,"false",edges[(id,"false")]) + " }");
            else
                output.AppendLine(Jump(id,"next",FlowOwner(node)?continuations[id]:edges[(id,"next")]));
            output.AppendLine("}");
        }

        string CompleteOuts()=>externalRefs&&!asyncFeature?string.Join(" ",feature.Signature!.Args.Where(p=>p.IsOut).Select(p=>"if (!"+Assigned(p.Name)+") "+p.Name+" = default("+p.Type+")!; ")):"";
        currentCell=null;
        foreach (var exit in exits.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            string target = "exit:" + exit.Key;
            var incoming = edges.Where(e => e.Value == target && reachable.Contains(e.Key.Item1)).Select(e => e.Key.Item1).ToArray();
            if (incoming.Length == 0 && entry != target)
                continue;
            var available = incoming.Length == 0 ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(dominators[incoming[0]], StringComparer.Ordinal);
            foreach (string p in incoming.Skip(1))
                available.IntersectWith(dominators[p]);
            if(asyncFeature) {
                string native=feature.Signature!.Return=="void"?"":dataExits[exit.Key] is null?FeatureValue("return"):Binding(dataExits[exit.Key],feature.Signature.Return,available,target);
                output.AppendLine(Label(target)+": { return "+AsyncResultExpression(feature,executionExitMode?executionExits[exit.Key].ToString(System.Globalization.CultureInfo.InvariantCulture):executionSource is not null?ExecutionValue(executionSource):"0",native,p=>p.Name,request["sourcePath"] is not null)+"; }");
                continue;
            }
            output.AppendLine(Label(target) + ": { "+CompleteOuts()+((publicExecution||privateNative)&&feature.Signature!.Return!="void"?BlueprintExecutionBranches.CaptureName(feature.Signature)+" = "+(dataExits[exit.Key] is null?FeatureValue("return"):Binding(dataExits[exit.Key],feature.Signature.Return,available,target))+"; ":"")+"return" + (executionExitMode?" "+executionExits[exit.Key].ToString(System.Globalization.CultureInfo.InvariantCulture):executionSource is not null?" "+ExecutionValue(executionSource):feature.Signature!.Return == "void" ? "" : " " + (implicitEnd&&exit.Value is null?FeatureValue("return"):Binding(exit.Value, feature.Signature.Return, available, target))) + "; }");
        }

        if(implicitEnd)foreach(string target in edges.Where(edge=>reachable.Contains(edge.Key.Item1)).Select(edge=>edge.Value).Append(entry).Where(Terminal).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)){
            if(asyncFeature){output.AppendLine(Label(target)+": { return "+AsyncResultExpression(feature,executionSource is not null?ExecutionValue(executionSource):"0",feature.Signature!.Return=="void"?"":FeatureValue("return"),p=>p.Name,request["sourcePath"] is not null)+"; }");continue;}
            output.AppendLine(Label(target)+": { "+CompleteOuts()+((publicExecution||privateNative)&&feature.Signature!.Return!="void"?BlueprintExecutionBranches.CaptureName(feature.Signature)+" = "+FeatureValue("return")+"; ":"")+"return"+(publicExecution?" 0":executionSource is not null?" "+ExecutionValue(executionSource):feature.Signature!.Return=="void"?"":" "+FeatureValue("return"))+"; }");}
        output.AppendLine("#line default");
        reply["state"] = "source-assembled";
        reply["body"] = output.ToString().Replace("\r\n", "\n");
        reply["members"] = membersOutput.ToString();
        reply["explicitEntry"] = multiOutput || nodes.Values.Any(HasContext);
        reply["entrySignature"] = contract.DeepClone();
        if (publicExecution) reply["publicExecutionBranches"] = publicBranches.DeepClone();
        reply["bodyHash"] = Hash(reply["body"]!.ToString()+membersOutput);
        reply["sourceMap"] = sourceMaps;
        reply["graphMap"] = new JsonObject { ["marker"] = "graph:" + feature.Id + "@" + topologyHash, ["jsonPointer"] = "/edges", ["topologyHash"] = topologyHash };
        reply["nodeSources"] = new JsonArray(bodies.Where(p => nodes[p.Key].Kind == "code").OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (JsonNode)new JsonObject { ["id"] = p.Key, ["source"] = p.Value, ["helpers"] = helpers[p.Key], ["preserveImplementationContext"] = HasContext(nodes[p.Key]), ["marker"] = sourceMaps.Single(n => n!["node"]!.ToString() == p.Key)!["marker"]!.DeepClone() }).ToArray());
        foreach(var pair in nodes.Where(p=>CompletionAdapter(p.Value)))reply["nodeSources"]!.AsArray().Add(new JsonObject{["id"]=pair.Key+"/completion",["source"]=pair.Value.Definition[BlueprintCompletionAdapter.Metadata]!["source"]!.DeepClone(),["helpers"]="",["marker"]=sourceMaps.Single(n=>n!["node"]!.ToString()==pair.Key)!["marker"]!.ToString()+"/completion"});
        reply["imports"] = new JsonArray(imports.OrderBy(i => i.Key, StringComparer.Ordinal).Select(i => (JsonNode)new JsonObject { ["feature"] = i.Key, ["alias"] = i.Value.Alias, ["contractHash"] = i.Value.Hash, ["binding"] = canonicalImports.Contains(i.Key) ? "canonical" : "implementation-context", ["signature"] = SignatureNode(i.Value.Element.Signature!) }).ToArray());
        return reply;
    }
}
