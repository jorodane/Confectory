using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// An explicit local function + common implementation + entry import command.
// Exact baseline admission supplies namespace, reservations and caller identity.
// Save only validates the small declaration and appends the four targets.
internal sealed class FunctionCreation
{
    public const string Type="function-create";
    public const string Form="function:new";
    const string Prefix="function:create:";
    const string ImportPrefix="import:";
    const string Contract="$contract";
    public sealed record Definition(FunctionSignature Signature,string Text);
    public sealed record NewFunction(string Name,Definition Definition,string Text);
    public string Anchor { get; }
    readonly string projectNamespace,projectDirectory,anchorPath;
    readonly HashSet<string> names,aliases,paths;
    FunctionCreation(string projectNamespace,string projectDirectory,string anchor,string anchorPath,
        IEnumerable<string> names,IEnumerable<string> aliases,IEnumerable<string> paths)
    {
        this.projectNamespace=projectNamespace;this.projectDirectory=projectDirectory;
        Anchor=anchor;this.anchorPath=anchorPath;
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
        return new(project.Namespace,dir,caller.Id,anchorPath,project.Elements.Keys,caller.Imports.Keys,inputs.Files.Keys);
    }
    string Qualified(string name)=>projectNamespace+"::"+name;
    string FileName(string name,string suffix)=>"overlay-function-"+name+suffix;
    string Relative(string name,string suffix)=>string.IsNullOrEmpty(projectDirectory)?FileName(name,suffix):projectDirectory+"/"+FileName(name,suffix);
    public RevisionTarget Marker(string name)=>new(Anchor,Prefix+name);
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
    public string? MarkerName(RevisionTarget target)=>target.ObjectId==Anchor&&target.FieldId?.StartsWith(Prefix,StringComparison.Ordinal)==true&&
        CanName(target.FieldId[Prefix.Length..])?target.FieldId[Prefix.Length..]:null;
    public string? ImportName(RevisionTarget target)=>target.ObjectId==Anchor&&target.FieldId?.StartsWith(ImportPrefix,StringComparison.Ordinal)==true&&
        CanName(target.FieldId[ImportPrefix.Length..])?target.FieldId[ImportPrefix.Length..]:null;
    string? NewContract(RevisionTarget target)=>target.FieldId==Contract&&target.ObjectId.StartsWith(projectNamespace+"::",StringComparison.Ordinal)&&
        CanName(target.ObjectId[(projectNamespace.Length+2)..])?target.ObjectId[(projectNamespace.Length+2)..]:null;
    string? NewBody(RevisionTarget target)=>target.FieldId=="body:common"&&target.ObjectId.StartsWith(projectNamespace+"::",StringComparison.Ordinal)&&
        target.ObjectId.EndsWith("_Body",StringComparison.Ordinal)&&target.ObjectId.Length>projectNamespace.Length+7&&
        CanName(target.ObjectId[(projectNamespace.Length+2)..^5])?target.ObjectId[(projectNamespace.Length+2)..^5]:null;
    static bool Shape(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object&&
        value.EnumerateObject().Select(item=>item.Name).Order(StringComparer.Ordinal).SequenceEqual(keys.Order(StringComparer.Ordinal));
    static bool Primitive(string? type)=>type is "int" or "bool" or "string";
    static Definition? Read(string id,JsonElement value)
    {
        if(!Shape(value,"parameters","returns","source")||value.GetProperty("source").ValueKind!=JsonValueKind.String||
            value.GetProperty("returns").ValueKind!=JsonValueKind.String||value.GetProperty("parameters").ValueKind!=JsonValueKind.Array||
            value.GetProperty("parameters").GetArrayLength()>4)return null;
        string source=value.GetProperty("source").GetString()!,returns=value.GetProperty("returns").GetString()!;
        if(!AuthoredSourceTarget.Valid(source)||!(returns=="void"||Primitive(returns)))return null;
        var args=new List<Parameter>();
        foreach(var arg in value.GetProperty("parameters").EnumerateArray())
        {
            if(!Shape(arg,"name","type")||arg.GetProperty("name").ValueKind!=JsonValueKind.String||
                arg.GetProperty("type").ValueKind!=JsonValueKind.String)return null;
            string name=arg.GetProperty("name").GetString()!,type=arg.GetProperty("type").GetString()!;
            if(!Primitive(type)||!Regex.IsMatch(name,@"\A[a-z][A-Za-z0-9_]{0,31}\z",RegexOptions.CultureInvariant)||
                args.Any(item=>item.Name==name))return null;
            args.Add(new(type,name));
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
        return new(signature,source);
    }
    string ImportText(string name,FunctionSignature signature)=>$"import {Qualified(name)} as {name} {signature.Format(false)};";
    public RevisionTarget[] Affected(string name)=>[ContractTarget(name),BodyTarget(name),ImportTarget(name)];
    public bool Available(RevisionTarget target,RevisionJournal journal)=>MarkerName(target) is not { } name||
        !journal.Contains(target)&&Affected(name).All(key=>!journal.Contains(key));
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains)
    {
        if(MarkerName(target) is not { } name||contains(target)||Affected(name).Any(contains)||Read(Qualified(name),value) is not { } definition)return null;
        return [new(target,0,value),new(ContractTarget(name),0,JsonSerializer.SerializeToElement(definition.Signature.Format())),
            new(BodyTarget(name),0,JsonSerializer.SerializeToElement(definition.Text)),
            new(ImportTarget(name),0,JsonSerializer.SerializeToElement(ImportText(name,definition.Signature)))];
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)=>
        MarkerName(target) is { } name?Read(Qualified(name),value) is not null:
        NewBody(target) is not null?value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!):
        (NewContract(target) is not null||ImportName(target) is not null)&&value.ValueKind==JsonValueKind.String;
    public bool ValidBody(RevisionTarget target,JsonElement value)=>NewBody(target) is not null&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var markers=commit.Changes.Where(change=>MarkerName(change.Target) is not null).ToArray();
        if(markers.Length!=0)
        {
            if(markers is not [var marker]||Plan(marker.Target,marker.Value,state.ContainsKey) is not { } expected)return false;
            return expected.Length==commit.Changes.Length&&expected.Zip(commit.Changes).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        return commit.Changes.All(change=>
            NewContract(change.Target) is null&&ImportName(change.Target) is null&&
            (NewBody(change.Target) is not { } name||ValidBody(change.Target,change.Value)&&state.ContainsKey(change.Target)&&
                state.ContainsKey(Marker(name))&&state.ContainsKey(ContractTarget(name))&&state.ContainsKey(ImportTarget(name))));
    }
    public IEnumerable<NewFunction> Created(RevisionJournal journal)=>journal.Targets(Anchor).Select(MarkerName).OfType<string>()
        .Order(StringComparer.Ordinal).Select(name=>new NewFunction(name,Read(Qualified(name),journal.Get(Marker(name)).Value)!,
            journal.Get(BodyTarget(name)).Value.GetString()!));
    public TargetProjectObject ContractView(string name,RevisionJournal journal)=>new(Qualified(name),
        [new(Contract,"string",false,journal.Get(ContractTarget(name)).Value)]);
    public TargetProjectObject BodyView(string name,RevisionJournal journal)=>new(Qualified(name+"_Body"),
        [new("body:common",AuthoredSourceTarget.Type,true,journal.Get(BodyTarget(name)).Value)]);
    public TargetProjectField ImportView(string name,RevisionJournal journal)=>new(ImportTarget(name).FieldId,"string",false,journal.Get(ImportTarget(name)).Value);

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
            string feature=$"function {id} {signature.Format()} {{ provide {id} with {impl}; }}\n";
            string body=$"implementation {impl} for {id} {signature.Format()} {{ body common {JsonSerializer.Serialize(FileName(name,".csbody"))}; }}\n";
            var parsedFeature=new Parser(feature,"<new-function>").ParseElement();
            var parsedBody=new Parser(body,"<new-implementation>").ParseElement();
            if(parsedFeature.Id!=id||parsedFeature.Signature?.Format()!=signature.Format()||parsedFeature.Provides[id].Id!=impl||
                parsedBody.Id!=impl||parsedBody.Function!=id||parsedBody.Signature?.Format()!=signature.Format()||
                parsedBody.Bodies["common"].Path!=FileName(name,".csbody"))
                throw new InvalidDataException("Function creation reconstruction mismatch");
            WriteNew(dest(Relative(name,".celem")),LegacyRead.Encode(feature,false));
            WriteNew(dest(Relative(name,"-body.celem")),LegacyRead.Encode(body,false));
            WriteNew(dest(BodyPath(name)),LegacyRead.Encode(item.Text,false));
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {name} function {JsonSerializer.Serialize(FileName(name,".celem"))};");
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {name}_Body implementation {JsonSerializer.Serialize(FileName(name,"-body.celem"))};");
            caller=LegacyDirectDataEdit.InsertStatement(caller,ImportText(name,signature));
        }
        var parsedCaller=new Parser(caller,callerPath).ParseElement();
        if(parsedCaller.Id!=Anchor||functions.Any(item=>!parsedCaller.Imports.TryGetValue(item.Name,out var import)||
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
