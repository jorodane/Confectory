using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// A target graph is the native implementation's independently owned body,
// not a second graph format. Keep its scope and all confirmed source
// receipts after removal so a later presence Undo restores exact values.
internal sealed class TargetGraphSpec
{
    public const string Prefix="blueprint:",Presence="$target-graph-presence",DraftType="target-graph";
    internal sealed record Entry(RevisionTarget Marker,RevisionTarget View,RevisionTarget Node,RevisionTarget Lifecycle,
        ObservedBlueprint Observation,CreatedBlueprint Initial,string ImplementationPath,string GraphPath,string NodePath)
    {
        public string Scope=>View.ObjectId;
        public string Implementation=>Marker.ObjectId;
        public string Variant=>Marker.FieldId[Prefix.Length..];
    }
    internal sealed record Materialized(Entry Entry,string Source);
    readonly FunctionCreation? functions;
    readonly HashSet<string> variants;
    readonly Dictionary<string,Entry> entries=new(StringComparer.Ordinal);
    readonly HashSet<string> inactive=new(StringComparer.Ordinal);
    public TargetGraphSpec(ReconstructionInputs? input,FunctionCreation? functions)
    {this.functions=functions;variants=(input?.ApprovedTargets().Where(v=>v is "windows" or "linux")??[]).ToHashSet(StringComparer.Ordinal);}
    public bool Marker(RevisionTarget t)=>t.FieldId.StartsWith(Prefix,StringComparison.Ordinal)&&variants.Contains(t.FieldId[Prefix.Length..])&&
        functions?.NameForImplementation(t.ObjectId) is { } name&&name.Contains('/');
    public IEnumerable<Entry> Entries=>entries.Values;
    public Entry? ForScope(string id)=>entries.GetValueOrDefault(id);
    public bool ActiveScope(string id)=>!inactive.Contains(id);
    public bool Lifecycle(RevisionTarget target)=>target.FieldId==Presence&&entries.ContainsKey(target.ObjectId);
    public bool ConflictingBody(RevisionTarget target)=>target.FieldId is "body:windows" or "body:linux"&&
        entries.Values.Any(e=>e.Implementation==target.ObjectId&&e.Variant==target.FieldId[5..]);
    public bool MayWrite(RevisionTarget t)=>!ConflictingBody(t)&&(ActiveScope(t.ObjectId)||Lifecycle(t));
    public bool HasVariant(string id,string variant)=>entries.ContainsKey(id+"#blueprint-"+variant);
    public IEnumerable<RevisionTarget> Choices(string id,Func<RevisionTarget,RevisionValue?> get)=>variants.Order(StringComparer.Ordinal).Select(v=>new RevisionTarget(id,Prefix+v)).Where(marker=>Eligible(marker,get));
    public bool Eligible(RevisionTarget marker,Func<RevisionTarget,RevisionValue?> get)=>Marker(marker)&&
        get(marker) is null&&get(new(marker.ObjectId,"body:"+marker.FieldId[Prefix.Length..])) is null&&
        functions!.NameForImplementation(marker.ObjectId) is { } name&&functions.HasConfirmedCommon(name,key=>get(key) is not null)&&
        !functions.IsScopedProvider(functions.ContractTarget(name).ObjectId)&&!functions.IsAdditionalProvider(name);
    public Entry? Prepare(RevisionTarget marker,Func<RevisionTarget,RevisionValue?> get,Func<string,bool> reserved)
    {
        if(!Eligible(marker,get))return null;
        try
        {
            string variant=marker.FieldId[Prefix.Length..];
            if(functions!.TargetGraph(marker.ObjectId,variant,get) is not { } row||reserved(row.GraphPath)||reserved(row.NodePath)||entries.ContainsKey(row.Observation.ScopeId))return null;
            string id=row.Observation.ScopeId;
            return new(marker,new(id,"$graph"),new(id,"node:"+CreatedBlueprint.Node),new(id,Presence),row.Observation,row.Graph,row.ImplementationPath,row.GraphPath,row.NodePath);
        }
        catch(Exception e) when(e is BuildError or InvalidDataException or ArgumentException or InvalidOperationException){return null;}
    }
    public bool Shape(RevisionTarget target,JsonElement value)
    {
        if(Marker(target))return value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
        var parts=target.ObjectId.Split("#blueprint-",StringSplitOptions.None);
        if(parts is not [var owner,var variant]||!Marker(new(owner,Prefix+variant)))return false;
        return target.FieldId==Presence?value.ValueKind is JsonValueKind.True or JsonValueKind.False:
            target.FieldId=="$graph"&&value.ValueKind==JsonValueKind.String||target.FieldId=="node:result"&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    }
    public RevisionChange[]? Plan(Entry entry,JsonElement value)
    {
        if(!Shape(entry.Marker,value))return null;
        string text=value.GetString()!;
        if(text.Length==0)text=CreatedBlueprint.InitialSource(new Parser(entry.Observation.FeatureSource,"<target>").ParseElement().Signature!);
        return [new(entry.Marker,0,value),new(entry.View,0,JsonSerializer.SerializeToElement(entry.Initial.Graph.ToJsonString())),
            new(entry.Node,0,JsonSerializer.SerializeToElement(text)),new(entry.Lifecycle,0,JsonSerializer.SerializeToElement(true))];
    }
    public bool ValidateLifecycle(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var change=commit.Changes[0];
        return commit.Changes.Length==1&&Lifecycle(change.Target)&&state.TryGetValue(change.Target,out var prior)&&
            change.Value.ValueKind is JsonValueKind.True or JsonValueKind.False&&prior.Value.GetBoolean()!=change.Value.GetBoolean();
    }
    public void Apply(Entry entry)=>entries.Add(entry.Scope,entry);
    public void Observe(RevisionCommit commit)
    {
        if(commit.Changes is [var change]&&Lifecycle(change.Target))
        {if(change.Value.GetBoolean())inactive.Remove(change.Target.ObjectId);else inactive.Add(change.Target.ObjectId);}
    }
    public RevisionTarget[] Affected(RevisionTarget target,RevisionJournal journal)
    {
        if(Marker(target))return [new(target.ObjectId,"body:"+target.FieldId[Prefix.Length..]),..functions?.ManagedContractForImplementation(target.ObjectId) is { } contract?new[]{contract}:[]];
        if(target.FieldId is "body:windows" or "body:linux"&&Marker(new(target.ObjectId,Prefix+target.FieldId[5..])))return [new(target.ObjectId,Prefix+target.FieldId[5..]),..functions?.ManagedContractForImplementation(target.ObjectId) is { } bodyContract?new[]{bodyContract}:[]];
        if(!entries.TryGetValue(target.ObjectId,out var entry))return [];
        return Lifecycle(target)?journal.Targets(entry.Scope).Where(t=>t!=target).OrderBy(t=>t.FieldId,StringComparer.Ordinal).ToArray():[entry.Lifecycle];
    }
    public IEnumerable<Materialized> MaterializedEntries(RevisionJournal journal)=>entries.Values.Where(e=>ActiveScope(e.Scope))
        .OrderBy(e=>e.Scope,StringComparer.Ordinal).Select(e=>new Materialized(e,journal.Get(e.Node).Value.GetString()!));
    public static void MaterializeFiles(string root,Materialized[] graphs,Dictionary<string,byte[]> files)
    {
        foreach(var item in graphs)
        {
            var e=item.Entry;
            Write(e.GraphPath,LegacyRead.Encode(e.Initial.Graph.ToJsonString(),false));Write(e.NodePath,e.Initial.Record(item.Source));
        }
        void Write(string relative,byte[] bytes)
        {
            string path=Path.GetFullPath(Path.Combine(root,relative));
            if(files.ContainsKey(path))throw new InvalidDataException("Target graph source identity collision");
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
        }
    }
    public static void MaterializeDeclarations(string root,Materialized[] graphs,Dictionary<string,byte[]> files)
    {
        foreach(var item in graphs)
        {
            var e=item.Entry;string path=Path.GetFullPath(Path.Combine(root,e.ImplementationPath));
            byte[] prior=files[path];string text=LegacyRead.Decode(prior);
            var before=new Parser(text,path).ParseElement();var feature=new Parser(e.Observation.FeatureSource,"<target-contract>").ParseElement();
            if(before.Id!=e.Implementation||before.Function!=feature.Id||!feature.Signature!.Matches(before.Signature)||before.Bodies.ContainsKey(e.Variant))
                throw new InvalidDataException("Target graph implementation contract differs");
            string graphFile=Path.GetFileName(e.GraphPath),edited=LegacyDirectDataEdit.InsertStatement(text,$"blueprint {e.Variant} {JsonSerializer.Serialize(graphFile)};");
            var after=new Parser(edited,path).ParseElement();
            if(after.Id!=before.Id||after.Function!=before.Function||after.Bodies.Count!=before.Bodies.Count+1||
                after.Bodies[e.Variant].Path!=graphFile||after.Bodies[e.Variant].SourceKind!="blueprint"||
                before.Bodies.Any(row=>!after.Bodies.TryGetValue(row.Key,out var retained)||row.Value.Path!=retained.Path||row.Value.SourceKind!=retained.SourceKind))
                throw new InvalidDataException("Target graph declaration reconstruction differs");
            byte[] bytes=LegacyRead.Encode(edited,LegacyRead.HasBom(prior));File.WriteAllBytes(path,bytes);files[path]=bytes;
        }
    }
}
