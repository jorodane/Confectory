using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// An explicit local function + common implementation + entry import command.
// Exact baseline admission supplies namespace, reservations and caller identity.
// Save validates a small declaration and the exact four-target C# or
// five-target initial native Blueprint receipt; no compilation or source IO.
internal sealed class FunctionCreation
{
    public const string Type="function-create";
    public const string Form="function:new";
    const string Prefix="function:create:";
    const string BlueprintPrefix="function:create-blueprint:";
    const string UnboundPrefix="function:create-unbound:";
    public const string ContractEdit="$contract-edit",ContractEditType="function-contract-edit",ContractReorder="$contract-reorder",ContractReorderType="function-contract-reorder";
    readonly HashSet<string> unbound=new(StringComparer.Ordinal),linked=new(StringComparer.Ordinal),lockTransitions=new(StringComparer.Ordinal);
    const string GraphField="$graph";
    const string ImportPrefix="import:";
    const string Contract="$contract";
    public sealed record Definition(FunctionSignature Signature,string Text,bool Blueprint=false);
    public sealed record NewFunction(string Name,Definition Definition,string Text,bool Unbound=false);
    public string Anchor { get; }
    public bool SupportsBlueprint { get; }
    readonly string projectNamespace,projectDirectory,anchorPath;
    readonly HashSet<string> names,aliases,paths;
    FunctionCreation(string projectNamespace,string projectDirectory,string anchor,string anchorPath,
        IEnumerable<string> names,IEnumerable<string> aliases,IEnumerable<string> paths,bool supportsBlueprint)
    {
        this.projectNamespace=projectNamespace;this.projectDirectory=projectDirectory;
        Anchor=anchor;this.anchorPath=anchorPath;SupportsBlueprint=supportsBlueprint;
        this.names=names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        this.aliases=aliases.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string prefix=string.IsNullOrEmpty(projectDirectory)?"":projectDirectory+"/";
        this.paths=paths.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    public static FunctionCreation? Admit(ReconstructionInputs? inputs)
    {
        // Pair mode has explicit declaration claims, which the shared
        // reservation validator composes with this function receipt.
        // The older sole-schema creation scope is not yet composable.
        if(inputs?.Selection is not {Authored:true,SchemaFields:false} selection||
            selection.ObjectSchema is { } scope&&!ObjectCreationSpec.Integrated(scope)&&!scope.StartsWith(ObjectCreationSpec.PairScope,StringComparison.Ordinal))return null;
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        string prefix=project.Namespace+"::";
        string dir=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string? Local(string? id)=>id is not null&&id.StartsWith(prefix,StringComparison.Ordinal)?id[prefix.Length..]:null;
        string ElementPath(Locator locator)=>DeclarationInventory.OwnedRelative(dir,locator.Path,".celem").Replace('\\','/');
        if(Local(project.Entry) is not { } entry||!project.Elements.TryGetValue(entry,out var featureLocator)||featureLocator.Kind!="function")return null;
        var feature=new Parser(LegacyRead.Decode(inputs.Files[ElementPath(featureLocator)]),"<entry>").ParseElement();
        if(feature.Parent is not null||feature.Provides.Count!=1||!feature.Provides.TryGetValue(feature.Id,out var provided)||
            Local(provided.Id) is not { } impl||!project.Elements.TryGetValue(impl,out var implLocator)||implLocator.Kind!="implementation")return null;
        string anchorPath=ElementPath(implLocator);
        var caller=new Parser(LegacyRead.Decode(inputs.Files[anchorPath]),"<entry-implementation>").ParseElement();
        if(caller.Parent is not null||caller.Function!=feature.Id||caller.Bodies.Count!=1||
            !caller.Bodies.TryGetValue("common",out var body)||body.SourceKind!="csharp"||
            !inputs.AuthoredTargets().Any(target=>target.Target==new RevisionTarget(caller.Id,"body:common")))return null;
        return new(project.Namespace,dir,caller.Id,anchorPath,project.Elements.Keys,caller.Imports.Keys,inputs.Files.Keys,selection.ObjectSchema==ObjectCreationSpec.MultiScope);
    }
    string Qualified(string name)=>projectNamespace+"::"+name;
    string FileName(string name,string suffix)=>"overlay-function-"+name+suffix;
    string Relative(string name,string suffix)=>string.IsNullOrEmpty(projectDirectory)?FileName(name,suffix):projectDirectory+"/"+FileName(name,suffix);
    public RevisionTarget Marker(string name,bool blueprint=false)=>new(Anchor,(blueprint?BlueprintPrefix:Prefix)+name);
    RevisionTarget UnboundMarker(string name)=>new(Anchor,UnboundPrefix+name);
    bool IsUnboundMarker(RevisionTarget target)=>SupportsBlueprint&&target.FieldId.StartsWith(UnboundPrefix,StringComparison.Ordinal);
    bool BlueprintMarker(RevisionTarget target)=>target.FieldId?.StartsWith(BlueprintPrefix,StringComparison.Ordinal)==true;
    public RevisionTarget GraphTarget(string name)=>new(Qualified(name+"_Body"),GraphField);
    public RevisionTarget NodeTarget(string name)=>new(Qualified(name+"_Body"),"node:"+CreatedBlueprint.Node);
    public RevisionTarget SourceTarget(string name,bool blueprint)=>blueprint?NodeTarget(name):BodyTarget(name);
    public string NodePath(string name)=>Relative(name,".node.json");
    public string GraphPath(string name)=>Relative(name,".graph.json");
    bool CanBlueprintName(string? name)=>SupportsBlueprint&&CanName(name)&&
        !paths.Contains(FileName(name!,".graph.json"))&&!paths.Contains(FileName(name!,".node.json"));
    public RevisionTarget ContractTarget(string name)=>new(Qualified(name),Contract);
    public RevisionTarget BodyTarget(string name)=>new(Qualified(name+"_Body"),"body:common");
    public RevisionTarget ImportTarget(string name)=>new(Anchor,ImportPrefix+name);
    public string BodyPath(string name)=>Relative(name,".csbody");
    public string ImplementationPath(string name)=>Relative(name,"-body.celem");
    public string? NameForImplementation(string id)=>NewBody(new(id,"body:common"));
    public bool Exists(string name,Func<RevisionTarget,bool> contains)=>contains(Marker(name))&&contains(ContractTarget(name))&&
        contains(BodyTarget(name))&&contains(ImportTarget(name));
    public bool CanName(string? name)
    {
        if(name is null||!Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)||
            names.Contains(name)||names.Contains(name+"_Body")||aliases.Contains(name))return false;
        // The three file suffixes and restricted names cannot collide
        // with another creation's paths. Original paths stay reserved.
        foreach(string suffix in new[]{".celem","-body.celem",".csbody"})
        {
            if(paths.Contains(FileName(name,suffix)))return false;
        }
        return true;
    }
    public string? MarkerName(RevisionTarget target)
    {
        if(target.ObjectId!=Anchor||target.FieldId is not { } field)return null;
        if(field.StartsWith(Prefix,StringComparison.Ordinal)&&CanName(field[Prefix.Length..]))
            return field[Prefix.Length..];
        if(IsUnboundMarker(target)&&CanName(field[UnboundPrefix.Length..]))return field[UnboundPrefix.Length..];
        if(BlueprintMarker(target)&&CanBlueprintName(field[BlueprintPrefix.Length..]))
            return field[BlueprintPrefix.Length..];
        return null;
    }
    public string? ImportName(RevisionTarget target)=>target.ObjectId==Anchor&&target.FieldId?.StartsWith(ImportPrefix,StringComparison.Ordinal)==true&&
        CanName(target.FieldId[ImportPrefix.Length..])?target.FieldId[ImportPrefix.Length..]:null;
    string? NewContract(RevisionTarget target)=>target.FieldId==Contract&&target.ObjectId.StartsWith(projectNamespace+"::",StringComparison.Ordinal)&&
        CanName(target.ObjectId[(projectNamespace.Length+2)..])?target.ObjectId[(projectNamespace.Length+2)..]:null;
    string? NewImplementation(RevisionTarget target,string field,bool blueprint)=>
        target.FieldId==field&&target.ObjectId.StartsWith(projectNamespace+"::",StringComparison.Ordinal)&&
        target.ObjectId.EndsWith("_Body",StringComparison.Ordinal)&&target.ObjectId.Length>projectNamespace.Length+7&&
        (blueprint?CanBlueprintName(target.ObjectId[(projectNamespace.Length+2)..^5]):CanName(target.ObjectId[(projectNamespace.Length+2)..^5]))
        ?target.ObjectId[(projectNamespace.Length+2)..^5]:null;
    string? NewBody(RevisionTarget target)=>NewImplementation(target,"body:common",false);
    string? NewNode(RevisionTarget target)=>NewImplementation(target,"node:"+CreatedBlueprint.Node,true);
    string? NewGraph(RevisionTarget target)=>NewImplementation(target,GraphField,true);
    static bool Shape(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object&&
        value.EnumerateObject().Select(item=>item.Name).Order(StringComparer.Ordinal).SequenceEqual(keys.Order(StringComparer.Ordinal));
    static bool Primitive(string? type)=>type is "int" or "bool" or "string";
    Func<string,bool>? nominalAllowed;
    public void AttachNominalTypes(Func<string,bool> allowed)=>nominalAllowed=allowed;
    bool Allowed(string? type,bool blueprint)=>Primitive(type)||(!blueprint&&type is not null&&nominalAllowed?.Invoke(type)==true);
    Definition? Read(string id,JsonElement value,bool blueprint=false)
    {
        if(!Shape(value,"parameters","returns","source")||value.GetProperty("source").ValueKind!=JsonValueKind.String||
            value.GetProperty("returns").ValueKind!=JsonValueKind.String||value.GetProperty("parameters").ValueKind!=JsonValueKind.Array||
            value.GetProperty("parameters").GetArrayLength()>4)return null;
        string source=value.GetProperty("source").GetString()!,returns=value.GetProperty("returns").GetString()!;
        if(!AuthoredSourceTarget.Valid(source)||!(returns=="void"||Allowed(returns,blueprint)))return null;
        var args=new List<Parameter>();
        foreach(var arg in value.GetProperty("parameters").EnumerateArray())
        {
            if(!(Shape(arg,"name","type")||Shape(arg,"name","type","mode"))||arg.GetProperty("name").ValueKind!=JsonValueKind.String||
                arg.GetProperty("type").ValueKind!=JsonValueKind.String)return null;
            string name=arg.GetProperty("name").GetString()!,type=arg.GetProperty("type").GetString()!;
            if(!Allowed(type,blueprint)||!Regex.IsMatch(name,@"\A[a-z][A-Za-z0-9_]{0,31}\z",RegexOptions.CultureInvariant)||
                args.Any(item=>item.Name==name))return null;
            string? mode=null;
            if(arg.TryGetProperty("mode",out var role))
            {
                if(!Primitive(type)||role.ValueKind!=JsonValueKind.String||role.GetString() is not ("ref" or "out"))return null;
                mode=role.GetString();
            }
            args.Add(new(type,name,mode));
        }
        // The native parser is authoritative for parameter identifiers,
        // reserved names and the contract grammar. No C# body is compiled.
        var signature=new FunctionSignature(args,returns);
        try
        {
            var parsed=new Parser($"function {id} {signature.Format()} {{ }}","<function-creation>").ParseElement();
            if(parsed.Signature?.Format()!=signature.Format())return null;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException){return null;}
        return new(signature,blueprint&&source.Length==0?CreatedBlueprint.InitialSource(signature):source,blueprint);
    }
    string ImportText(string name,FunctionSignature signature)=>$"import {Qualified(name)} as {name} {signature.Format(false)};";
    public RevisionTarget[] Affected(RevisionTarget target)
    {
        if(IsContractEdit(target))return [new(target.ObjectId,Contract),BodyTarget(target.ObjectId[(projectNamespace.Length+2)..])];
        if(NewBody(target) is { } body&&unbound.Contains(Qualified(body)))return [new(Qualified(body),ContractEdit)];
        if(MarkerName(target) is not { } name)return [];
        return BlueprintMarker(target)?[ContractTarget(name),GraphTarget(name),NodeTarget(name),ImportTarget(name)]:
            IsUnboundMarker(target)?[ContractTarget(name),BodyTarget(name)]:[ContractTarget(name),BodyTarget(name),ImportTarget(name)];
    }
    public bool Overlaps(RevisionTarget left,RevisionTarget right)=>MarkerName(left) is { } name&&MarkerName(right)==name;
    bool Unclaimed(string name,Func<RevisionTarget,bool> contains)=>!contains(Marker(name))&&!contains(Marker(name,true))&&!contains(UnboundMarker(name))&&
        !contains(ContractTarget(name))&&!contains(BodyTarget(name))&&!contains(GraphTarget(name))&&
        !contains(NodeTarget(name))&&!contains(ImportTarget(name));
    public bool Available(RevisionTarget target,RevisionJournal journal)=>MarkerName(target) is not { } name||Unclaimed(name,journal.Contains);
    string FeatureSource(string name,FunctionSignature signature)=>$"function {Qualified(name)} {signature.Format()} {{ provide {Qualified(name)} with {Qualified(name+"_Body")}; }}\n";
    string ImplementationSource(string name,Definition definition)=>
        $"implementation {Qualified(name+"_Body")} for {Qualified(name)} {definition.Signature.Format()} {{ "+
        (definition.Blueprint?$"blueprint common {JsonSerializer.Serialize(FileName(name,".graph.json"))}; }}\n":
            $"body common {JsonSerializer.Serialize(FileName(name,".csbody"))}; }}\n");
    CreatedBlueprint Blueprint(string name,Definition definition)=>CreatedBlueprint.Create(FeatureSource(name,definition.Signature),
        ImplementationSource(name,definition),FileName(name,".node.json"));
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains)
    {
        if(MarkerName(target) is not { } name||!Unclaimed(name,contains)||
            Read(Qualified(name),value,BlueprintMarker(target)) is not { } definition)return null;
        var contract=new RevisionChange(ContractTarget(name),0,JsonSerializer.SerializeToElement(definition.Signature.Format()));
        var source=new RevisionChange(SourceTarget(name,definition.Blueprint),0,JsonSerializer.SerializeToElement(definition.Text));
        var import=new RevisionChange(ImportTarget(name),0,JsonSerializer.SerializeToElement(ImportText(name,definition.Signature)));
        if(IsUnboundMarker(target))return PrimitiveSignature(definition.Signature)?[new(target,0,value),contract,source]:null;
        if(!definition.Blueprint)return [new(target,0,value),contract,source,import];
        try
        {
            var graph=Blueprint(name,definition);
            return [new(target,0,value),contract,new(GraphTarget(name),0,JsonSerializer.SerializeToElement(graph.Graph.ToJsonString())),source,import];
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or InvalidDataException){return null;}
    }
    static bool PrimitiveSignature(FunctionSignature signature)=>signature.Args.All(arg=>arg.Mode is null&&Primitive(arg.Type))&&(Primitive(signature.Return)||signature.Return=="void");
    public bool IsUnbound(string id)=>unbound.Contains(id);
    public bool IsReorder(RevisionTarget target)=>target.FieldId==ContractReorder&&unbound.Contains(target.ObjectId)&&linked.Contains(target.ObjectId);
    public bool IsContractEdit(RevisionTarget target)=>target.FieldId==ContractEdit&&unbound.Contains(target.ObjectId);
    public bool CanEvolve(RevisionTarget target)=>IsContractEdit(target)&&!linked.Contains(target.ObjectId);
    public void ObserveApplied(RevisionCommit commit)
    {
        if(MarkerName(commit.Changes[0].Target) is { } name&&IsUnboundMarker(commit.Changes[0].Target))unbound.Add(Qualified(name));
    }
    public void MarkCalled(string id){if(unbound.Contains(id)&&linked.Add(id))lockTransitions.Add(id);}
    public string[] DrainLocks(){var result=lockTransitions.ToArray();lockTransitions.Clear();return result;}
    FunctionSignature? EditSignature(RevisionTarget target,JsonElement value,bool reorder=false)
    {
        if(!(reorder?IsReorder(target):CanEvolve(target))||value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=16384} text)return null;
        try
        {
            using var doc=JsonDocument.Parse(text);var root=doc.RootElement;
            if(!Shape(root,"parameters","returns"))return null;
            var definition=Read(target.ObjectId,JsonSerializer.SerializeToElement(new{parameters=root.GetProperty("parameters"),returns=root.GetProperty("returns"),source="return;"}));
            return definition is not null&&PrimitiveSignature(definition.Signature)?definition.Signature:null;
        }
        catch(JsonException){return null;}
    }
    public bool ValidEdit(RevisionTarget target,JsonElement value)=>IsContractEdit(target)?EditSignature(target,value) is not null:
        target.FieldId==Contract&&unbound.Contains(target.ObjectId)&&!linked.Contains(target.ObjectId)&&value.ValueKind==JsonValueKind.String&&
        ParseSignature(target.ObjectId,value.GetString()!) is { } signature&&PrimitiveSignature(signature);
    public bool IsEditValue(RevisionTarget target)=>IsContractEdit(target)||target.FieldId==Contract&&unbound.Contains(target.ObjectId);
    public static FunctionSignature? ParseSignature(string id,string text)
    {
        try
        {
            var parsed=new Parser($"function {id} {text} {{ }}","<confirmed-signature>").ParseElement();
            return parsed.Signature is { } signature&&signature.Format()==text?signature:null;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException){return null;}
    }
    public RevisionChange[]? PlanEdit(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(EditSignature(target,value) is not { } signature||get(new(target.ObjectId,Contract)) is not { } old||old.Value.GetString()==signature.Format())return null;
        return [new(target,get(target)?.Version??0,value),new(new(target.ObjectId,Contract),old.Version,JsonSerializer.SerializeToElement(signature.Format()))];
    }
    public FunctionSignature? Reordered(RevisionTarget target,JsonElement value,string oldText)
    {
        if(EditSignature(target,value,reorder:true) is not { } next||ParseSignature(target.ObjectId,oldText) is not { } old||
            next.Return!=old.Return||next.Args.Count!=old.Args.Count||next.Format()==old.Format()||
            !next.Args.OrderBy(arg=>arg.Name,StringComparer.Ordinal).SequenceEqual(old.Args.OrderBy(arg=>arg.Name,StringComparer.Ordinal)))return null;
        return next;
    }
    public string ReorderSource(string id,FunctionSignature signature)=>FeatureSource(id[(projectNamespace.Length+2)..],signature);
    public RevisionTarget BodyOf(string id)=>BodyTarget(id[(projectNamespace.Length+2)..]);
    public RevisionValue ReorderValue(RevisionTarget target,RevisionJournal journal)
    {
        if(journal.Contains(target))return journal.Get(target);
        var signature=ParseSignature(target.ObjectId,journal.Get(new(target.ObjectId,Contract)).Value.GetString()!)!;
        return new(0,JsonSerializer.SerializeToElement(JsonSerializer.Serialize(new{parameters=signature.Args.Select(arg=>new{name=arg.Name,type=arg.Type}),returns=signature.Return})));
    }
    public RevisionValue EditValue(RevisionTarget target,RevisionJournal journal)
    {
        if(journal.Contains(target)&&!linked.Contains(target.ObjectId))return journal.Get(target);
        var signature=ParseSignature(target.ObjectId,journal.Get(new(target.ObjectId,Contract)).Value.GetString()!)!;
        return new(journal.Contains(target)?journal.Get(target).Version:0,JsonSerializer.SerializeToElement(JsonSerializer.Serialize(new{parameters=signature.Args.Select(arg=>new{name=arg.Name,type=arg.Type}),returns=signature.Return})));
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)=>
        IsContractEdit(target)?ValidEdit(target,value):MarkerName(target) is { } name?Read(Qualified(name),value,BlueprintMarker(target)) is not null:
        NewBody(target) is not null||NewNode(target) is not null?value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!):
        (NewContract(target) is not null||ImportName(target) is not null||NewGraph(target) is not null)&&value.ValueKind==JsonValueKind.String;
    public bool ValidBody(RevisionTarget target,JsonElement value)=>(NewBody(target) is not null||NewNode(target) is not null)&&
        value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(IsContractEdit(commit.Changes[0].Target))
        {
            var first=commit.Changes[0];
            return PlanEdit(first.Target,first.Value,key=>state.GetValueOrDefault(key)) is { } exact&&exact.Length==commit.Changes.Length&&
                exact.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        var markers=commit.Changes.Where(change=>MarkerName(change.Target) is not null).ToArray();
        if(markers.Length!=0)
        {
            if(markers is not [var marker]||Plan(marker.Target,marker.Value,state.ContainsKey) is not { } expected)return false;
            return expected.Length==commit.Changes.Length&&expected.Zip(commit.Changes).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        return commit.Changes.All(change=>
            NewContract(change.Target) is null&&ImportName(change.Target) is null&&NewGraph(change.Target) is null&&change.Target.FieldId!=ContractEdit&&
            ValidSourceChange(change,state));
    }
    bool ValidSourceChange(RevisionChange change,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        string? body=NewBody(change.Target),node=NewNode(change.Target);
        if(body is null&&node is null)return true;
        string name=body??node!;
        return ValidBody(change.Target,change.Value)&&state.ContainsKey(change.Target)&&
            (state.ContainsKey(Marker(name,node is not null))&&state.ContainsKey(ImportTarget(name))||node is null&&state.ContainsKey(UnboundMarker(name)))&&state.ContainsKey(ContractTarget(name))&&
            (node is null||state.ContainsKey(GraphTarget(name)));
    }
    public IEnumerable<NewFunction> Created(RevisionJournal journal)=>journal.Targets(Anchor).Where(target=>MarkerName(target) is not null)
        .OrderBy(target=>MarkerName(target),StringComparer.Ordinal).Select(target=>
        {
            string name=MarkerName(target)!;bool blueprint=BlueprintMarker(target);
            var definition=Read(Qualified(name),journal.Get(target).Value,blueprint)!;
            bool isolated=IsUnboundMarker(target);
            if(isolated)definition=definition with{Signature=ParseSignature(Qualified(name),journal.Get(ContractTarget(name)).Value.GetString()!)!};
            return new NewFunction(name,definition,journal.Get(SourceTarget(name,blueprint)).Value.GetString()!,isolated);
        });
    public bool IsBlueprint(string name,RevisionJournal journal)=>journal.Contains(Marker(name,true));
    public TargetProjectObject ContractView(string name,RevisionJournal journal)=>new(Qualified(name),
        [new(Contract,"string",false,journal.Get(ContractTarget(name)).Value),..IsUnbound(Qualified(name))?
            new[]{new TargetProjectField(ContractEdit,ContractEditType,true,EditValue(new(Qualified(name),ContractEdit),journal).Value),new TargetProjectField(ContractReorder,ContractReorderType,true,ReorderValue(new(Qualified(name),ContractReorder),journal).Value)}:[]]);
    public TargetProjectObject BodyView(string name,RevisionJournal journal)=>new(Qualified(name+"_Body"),
        IsBlueprint(name,journal)?[new(GraphField,AuthoredSourceTarget.Type,false,journal.Get(GraphTarget(name)).Value),
            new(NodeTarget(name).FieldId,AuthoredSourceTarget.Type,true,journal.Get(NodeTarget(name)).Value)]:
        [new("body:common",AuthoredSourceTarget.Type,true,journal.Get(BodyTarget(name)).Value)]);
    public TargetProjectField ImportView(string name,RevisionJournal journal)=>new(ImportTarget(name).FieldId,"string",false,journal.Get(ImportTarget(name)).Value);

    internal (string Id,string Source)? ConfirmedCallContract(RevisionCommit commit)
    {
        if(IsContractEdit(commit.Changes[0].Target)||IsReorder(commit.Changes[0].Target))
        {
            var first=commit.Changes[0];var updated=commit.Changes.Single(change=>change.Target==new RevisionTarget(first.Target.ObjectId,Contract));
            string changedName=first.Target.ObjectId[(projectNamespace.Length+2)..];
            return (first.Target.ObjectId,FeatureSource(changedName,ParseSignature(first.Target.ObjectId,updated.Value.GetString()!)!));
        }
        var marker=commit.Changes.FirstOrDefault(change=>MarkerName(change.Target) is not null);
        if(marker is null)return null;
        string name=MarkerName(marker.Target)!;
        var definition=Read(Qualified(name),marker.Value,BlueprintMarker(marker.Target))!;
        return (Qualified(name),FeatureSource(name,definition.Signature));
    }

    internal (ObservedBlueprint Observation,string Path,RevisionTarget ViewTarget)? BlueprintScope(RevisionCommit commit)
    {
        var marker=commit.Changes.FirstOrDefault(change=>BlueprintMarker(change.Target)&&MarkerName(change.Target) is not null);
        if(marker is null)return null;
        string name=MarkerName(marker.Target)!;
        var definition=Read(Qualified(name),marker.Value,true)??throw new InvalidDataException("Invalid Blueprint creation");
        var graph=Blueprint(name,definition);
        // Proof uses a valid neutral source, not the user's authored text;
        // even invalid C# can be saved. Only Build compiles the actual text.
        var observed=new ObservedBlueprint(NodeTarget(name).ObjectId,"",FeatureSource(name,definition.Signature),
            ImplementationSource(name,definition),LegacyRead.Encode(graph.Graph.ToJsonString(),false),
            new(StringComparer.Ordinal){[CreatedBlueprint.Node]=graph.Record(CreatedBlueprint.InitialSource(definition.Signature))});
        return (observed,GraphPath(name),GraphTarget(name));
    }

    public void Materialize(string root,string manifest,NewFunction[] functions,Dictionary<string,byte[]> files)
    {
        if(functions.Length==0)return;
        string dest(string relative)=>Path.GetFullPath(Path.Combine(root,relative));
        string callerPath=dest(anchorPath);
        byte[] callerPrior=files[callerPath],manifestPrior=files[manifest];
        string caller=LegacyRead.Decode(callerPrior),text=LegacyRead.Decode(manifestPrior);
        foreach(var item in functions)
        {
            string name=item.Name,id=Qualified(name),impl=Qualified(name+"_Body");
            var signature=item.Definition.Signature;
            string feature=FeatureSource(name,signature);
            string body=ImplementationSource(name,item.Definition);
            var parsedFeature=new Parser(feature,"<new-function>").ParseElement();
            var parsedBody=new Parser(body,"<new-implementation>").ParseElement();
            if(parsedFeature.Id!=id||parsedFeature.Signature?.Format()!=signature.Format()||parsedFeature.Provides[id].Id!=impl||
                parsedBody.Id!=impl||parsedBody.Function!=id||parsedBody.Signature?.Format()!=signature.Format()||
                parsedBody.Bodies["common"].Path!=FileName(name,item.Definition.Blueprint?".graph.json":".csbody")||
                parsedBody.Bodies["common"].SourceKind!=(item.Definition.Blueprint?"blueprint":"csharp"))
                throw new InvalidDataException("Function creation reconstruction mismatch");
            WriteNew(dest(Relative(name,".celem")),LegacyRead.Encode(feature,false));
            WriteNew(dest(Relative(name,"-body.celem")),LegacyRead.Encode(body,false));
            if(item.Definition.Blueprint)
            {
                var graph=Blueprint(name,item.Definition);
                WriteNew(dest(GraphPath(name)),LegacyRead.Encode(graph.Graph.ToJsonString(),false));
                WriteNew(dest(NodePath(name)),graph.Record(item.Text));
            }
            else WriteNew(dest(BodyPath(name)),LegacyRead.Encode(item.Text,false));
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {name} function {JsonSerializer.Serialize(FileName(name,".celem"))};");
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {name}_Body implementation {JsonSerializer.Serialize(FileName(name,"-body.celem"))};");
            if(!item.Unbound)caller=LegacyDirectDataEdit.InsertStatement(caller,ImportText(name,signature));
        }
        var parsedCaller=new Parser(caller,callerPath).ParseElement();
        if(parsedCaller.Id!=Anchor||functions.Any(item=>item.Unbound?parsedCaller.Imports.ContainsKey(item.Name):!parsedCaller.Imports.TryGetValue(item.Name,out var import)||
            import.Id!=Qualified(item.Name)||!import.Signature.Matches(item.Definition.Signature)))
            throw new InvalidDataException("Function import reconstruction mismatch");
        byte[] editedCaller=LegacyRead.Encode(caller,LegacyRead.HasBom(callerPrior)),editedManifest=LegacyRead.Encode(text,LegacyRead.HasBom(manifestPrior));
        File.WriteAllBytes(callerPath,editedCaller);files[callerPath]=editedCaller;
        File.WriteAllBytes(manifest,editedManifest);files[manifest]=editedManifest;
        void WriteNew(string path,byte[] bytes)
        {
            if(files.ContainsKey(path))throw new InvalidDataException("Function creation path collision");
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
        }
    }
}
