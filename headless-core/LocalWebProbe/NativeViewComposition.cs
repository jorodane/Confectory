using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native containment, not a second widget definition or arbitrary code ABI.
// An acyclic tree of active native Views is projected. Created
// declarations use the exact same composition and ownership model.
internal sealed class NativeViewComposition
{
    internal const string Field="$view-composition",ModuleField="$view-composition-module",ControlModule="Confectory.BaseUI::Controls";
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal sealed record Definition(string Name,string Layout,string[] Children,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Main=null);
    internal sealed record Creation(string Name,string Layout,string[] Children,string? Module,string? Main=null)
    {
        public Definition Definition=>new(Name,Layout,Children,Main);
    }
    sealed record Entry(Element Source,Definition Initial,string? Bundle,bool Created=false);
    readonly Dictionary<string,string?> modules=new(StringComparer.Ordinal);
    readonly Dictionary<string,Entry> roots=new(StringComparer.Ordinal);
    readonly Dictionary<string,Definition> current=new(StringComparer.Ordinal),previous=new(StringComparer.Ordinal);
    readonly Dictionary<string,string?> currentModules=new(StringComparer.Ordinal);
    readonly HashSet<string> leaves,retired=new(StringComparer.Ordinal);
    readonly HashSet<string> importedRetirable=new(StringComparer.Ordinal);
    readonly ClosedContractProof closure;
    readonly Func<string,bool> present,leafOpeningElsewhere;
    public NativeViewComposition(Manifest? project,IReadOnlyDictionary<string,Element>? declarations,ReconstructionInputs? inputs,
        IEnumerable<string> leafIds,Func<string,bool> present,Func<string,bool> leafOpeningElsewhere)
    {
        this.leafOpeningElsewhere=leafOpeningElsewhere;
        leaves=leafIds.ToHashSet(StringComparer.Ordinal);this.present=present;closure=new(inputs);
        if(project is null||declarations is null||inputs is null)return;
        // Only exact registered immutable native role contracts; compile
        // and actual renderer approval remain separate from authoring.
        foreach(var module in declarations.Values.Where(e=>e.Kind=="module"&&project.Dependencies.ContainsKey(PackPaths.Namespace(e.Id))))
        {
            if(module.Id==ControlModule)
            {
                if(inputs.Files.TryGetValue(module.Loc.File,out var bytes)&&NativeElementViewBundle.MatchesControlModule(bytes))modules.Add(module.Id,null);
            }
            else if(NativeElementViewBundle.ModuleContract(inputs,module.Id,out var bundle))modules.Add(module.Id,bundle);
        }
        var candidates=declarations.Values.Where(e=>PackPaths.Namespace(e.Id)==project.Namespace&&e.Kind=="view").ToList();
        for(bool advanced=true;advanced&&roots.Count<16;)
        {
        advanced=false;
        foreach(var e in candidates.ToArray())
        {
            if(e.Parent is not null||e.Options.Count!=0||e.Uses.Count!=0||e.Contains.Count is <1 or >8||
                e.Contains.Any(edge=>edge.Kind!="view"||!leaves.Contains(edge.Id)&&!roots.ContainsKey(edge.Id))||e.Modules.Count>1||
                e.Includes.Count!=0||e.Requires.Count!=0||e.Defaults.Count!=0||e.Imports.Count!=0||
                e.Bodies.Count!=0||e.Fields.Count!=0||e.Data.Count!=0||e.Tool is not null||e.Signature is not null||
                e.Values.Keys.Any(key=>key is not ("editorName" or "editorWindow" or "editorMain"))||
                e.Values.Any(pair=>pair.Value.Value.ValueKind!=JsonValueKind.String))continue;
            string? bundle=null;
            if(e.Modules is [var role])
            {
                if(!modules.TryGetValue(role.Id,out bundle))continue;
            }
            // An explicit scoped binding outranks Function self-provision
            // in Planner. Preserve it only for the exact immutable pair
            // proved by ModuleContract, never infer it from a role alone.
            if(e.Provides.Count!=0&&(e.Modules is not [var selected]||selected.Id==ControlModule||
                e.Provides.Count!=2||!declarations[selected.Id].Defaults.All(pair=>
                    e.Provides.TryGetValue(pair.Key,out var provider)&&provider.Id==pair.Value.Id)))continue;
            var definition=new Definition(NativeProjectView.Text(e,"editorName")??"",NativeProjectView.Text(e,"editorWindow")??"",e.Contains.Select(edge=>edge.Id).ToArray(),NativeProjectView.Text(e,"editorMain"));
            if(!Shape(e.Id,definition))continue;
            if(roots.Count>=16)break;
            roots.Add(e.Id,new(e,definition,bundle));current.Add(e.Id,definition);currentModules.Add(e.Id,e.Modules.SingleOrDefault()?.Id);
            candidates.Remove(e);advanced=true;
            if(e.Provides.Count==0&&closure.AllowsOwned(e.Id)&&!project.Always.Any(edge=>edge.Id==e.Id)&&!project.Targets.Values.Any(edge=>edge.Id==e.Id)&&project.Entry!=e.Id&&
                !declarations.Values.Any(item=>ObjectCreationSpec.References(item,e.Id)))importedRetirable.Add(e.Id);
        }
        }
    }
    // Native composition graph is acyclic and bounded. A shared leaf may
    // occur via several branches; each occurrence consumes the display budget.
    bool Shape(string id,Definition value)=>value.Name is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(value.Name)&&
        value.Layout is "base-ui-stack" or "base-ui-grid"&&value.Main is null or "" or "base-ui-stack" or "base-ui-grid"&&value.Children is {Length:>=1 and <=8}&&
        value.Children.Distinct(StringComparer.Ordinal).Count()==value.Children.Length&&
        Usable(id,id,value)&&current.Keys.Where(parent=>parent!=id&&Present(parent)&&Contains(parent,id)).All(parent=>Usable(parent,id,value));
    bool Contains(string parent,string child)=>current.TryGetValue(parent,out var def)&&Present(parent)&&def.Children.Any(next=>next==child||Contains(next,child));
    bool Usable(string id,string? replacement=null,Definition? definition=null)
    {
        var path=new HashSet<string>(StringComparer.Ordinal);int budget=32;
        bool Walk(string child,int depth)
        {
            if(child is null||depth>4||--budget<0||!path.Add(child))return false;
            var entry=child==replacement?definition:current.GetValueOrDefault(child);
            bool ok=entry is not null?!retired.Contains(child)&&entry.Children.All(next=>Walk(next,depth+1)):leaves.Contains(child)&&present(child);
            path.Remove(child);return ok;
        }
        return Walk(id,0);
    }
    // Admission can observe an ambiguous legacy assignment. Views() then
    // falls back to Universal. New writes and restorations enforce uniqueness.
    internal int OpeningCount(string? except=null)=>current.Count(row=>row.Key!=except&&Present(row.Key)&&NativeProjectView.Layout(row.Value.Main) is not null);
    bool OpeningAvailable(string id,Definition definition)=>NativeProjectView.Layout(definition.Main) is null||
        OpeningCount(id)==0&&!leafOpeningElsewhere(id);
    static bool ExactKeys(JsonElement value,params string[] required)
    {
        var keys=value.EnumerateObject().Select(p=>p.Name).ToArray();
        return keys.Distinct(StringComparer.Ordinal).Count()==keys.Length&&required.All(keys.Contains)&&
            keys.All(k=>k=="main"||required.Contains(k,StringComparer.Ordinal));
    }
    public void RegisterLeaf(string id)=>leaves.Add(id);
    public bool HasPresence(string id)=>roots.TryGetValue(id,out var root)&&(root.Created||importedRetirable.Contains(id));
    public bool Present(string id)=>!retired.Contains(id);
    public bool IsRoot(string id)=>roots.ContainsKey(id);
    public bool CanEdit(RevisionTarget target)=>Target(target)&&
        (target.FieldId!=ModuleField||roots[target.ObjectId].Source.Provides.Count==0)&&
        (target.FieldId==NativeViewSettings.Presence?
        HasPresence(target.ObjectId)&&(!Present(target.ObjectId)||((roots[target.ObjectId].Created?closure.Allows(target.ObjectId):closure.AllowsOwned(target.ObjectId))&&!InUse(target.ObjectId))):Present(target.ObjectId));
    public RevisionTarget[] Affected(RevisionTarget target)=>target.FieldId==NativeViewSettings.Presence&&Target(target)?
        [new(target.ObjectId,Field),new(target.ObjectId,ModuleField)]:[];
    internal string[] ModuleChoices(Func<string,bool> visible)=>modules.Keys.Where(visible).Order(StringComparer.Ordinal).ToArray();
    internal int Count=>roots.Count;
    internal string? Module(string id)=>currentModules.GetValueOrDefault(id);
    internal static string Source(string id,Definition definition,string? module,Element? before=null)
    {
        string text=$"view {id} {{\n";
        if(before?.DescriptionPresent==true)text+=" description "+JsonSerializer.Serialize(before.Description)+";\n";
        if(module is not null)text+=" module "+module+";\n";
        if(before is not null)foreach(var (function,provider) in before.Provides)
            text+=" provide "+function+" with "+provider.Id+";\n";
        foreach(string child in definition.Children)text+=" contain view "+child+";\n";
        text+=" value editorName = "+JsonSerializer.Serialize(definition.Name)+";\n value editorWindow = "+JsonSerializer.Serialize(definition.Layout)+";\n";
        if(definition.Main is { } main)text+=" value editorMain = "+JsonSerializer.Serialize(main)+";\n";
        return text+"}\n";
    }
    internal Creation? ReadCreation(string id,JsonElement value)
    {
        if(roots.Count>=16||value.ValueKind!=JsonValueKind.Object||value.GetRawText().Length>4096||
            !ExactKeys(value,"children","layout","module","name"))return null;
        try
        {
            var candidate=value.Deserialize<Creation>(Web);
            if(candidate is null||!Shape(id,candidate.Definition)||!OpeningAvailable(id,candidate.Definition)||candidate.Children.Contains(id,StringComparer.Ordinal)||candidate.Module is not null&&!modules.ContainsKey(candidate.Module))return null;
            var parsed=new Parser(Source(id,candidate.Definition,candidate.Module),"<new-native-composition>").ParseElement();
            return parsed.Id==id&&parsed.Kind=="view"&&parsed.Contains.Select(edge=>edge.Id).SequenceEqual(candidate.Children)&&parsed.Modules.SingleOrDefault()?.Id==candidate.Module?candidate:null;
        }
        catch(Exception error) when(error is BuildError or JsonException or ArgumentException or InvalidOperationException){return null;}
    }
    internal void Create(string id,Creation value)
    {
        var parsed=new Parser(Source(id,value.Definition,value.Module),"<confirmed-native-composition>").ParseElement();
        roots.Add(id,new(parsed,value.Definition,value.Module is { } module?modules[module]:null,true));current.Add(id,value.Definition);currentModules.Add(id,value.Module);
    }
    public bool Target(RevisionTarget target)=>roots.ContainsKey(target.ObjectId)&&
        (target.FieldId is Field or ModuleField||target.FieldId==NativeViewSettings.Presence&&HasPresence(target.ObjectId));
    public bool InUse(string id)=>current.Any(row=>Present(row.Key)&&row.Value.Children.Contains(id,StringComparer.Ordinal));
    // The prior implementation admitted only flat imported roots with
    // initially rendered leaves. Retain its historical replay boundary.
    public bool InUseByPriorFlat(string id)=>roots.Any(row=>!row.Value.Created&&row.Value.Initial.Children.All(leaves.Contains)&&
        Present(row.Key)&&current[row.Key].Children.Contains(id,StringComparer.Ordinal));
    public bool InUseByCreated(string id)
    {
        return roots.Any(row=>row.Value.Created&&Contains(row.Key,id));
    }
    public string? Title(string id)=>current.GetValueOrDefault(id)?.Name;
    public string[]? Children(string id)=>Present(id)?current.GetValueOrDefault(id)?.Children:roots.ContainsKey(id)?[]:null;
    public string? Previous(string id)=>previous.TryGetValue(id,out var prior)?Text(prior):null;
    static string Text(Definition definition)=>JsonSerializer.Serialize(definition,Web);
    Definition? Read(string id,JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=4096} text)return null;
        try
        {
            using var doc=JsonDocument.Parse(text);
            if(doc.RootElement.ValueKind!=JsonValueKind.Object||!ExactKeys(doc.RootElement,"children","layout","name"))return null;
            var def=doc.RootElement.Deserialize<Definition>(Web);return def is not null&&Shape(id,def)?def:null;
        }catch(JsonException){return null;}
    }
    public bool Valid(RevisionTarget target,JsonElement value)
    {
        if(!CanEdit(target))return false;
        string id=target.ObjectId;
        if(target.FieldId==ModuleField)return value.ValueKind==JsonValueKind.String&&value.GetString() is { } module&&
            (module==""||modules.ContainsKey(module))&&module!=(Module(id)??"");
        if(target.FieldId==NativeViewSettings.Presence)
        {
            if(value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||value.GetBoolean()==Present(id))return false;
            // Restoring a retired root requires the current retained child
            // declarations to still be active and valid; temporarily evaluate
            // the candidate, without changing confirmed state.
            return !value.GetBoolean()||OpeningAvailable(id,current[id])&&current[id].Children.All(child=>Usable(child));
        }
        return Read(id,value) is { } def&&OpeningAvailable(id,def)&&Text(def)!=Text(current[id]);
    }
    public void Observe(RevisionCommit commit)
    {
        foreach(var change in commit.Changes.Where(change=>Target(change.Target)))
        {
            string id=change.Target.ObjectId;
            if(change.Target.FieldId==ModuleField)currentModules[id]=change.Value.GetString() is {Length:>0} module?module:null;
            else if(change.Target.FieldId==NativeViewSettings.Presence){if(change.Value.GetBoolean())retired.Remove(id);else retired.Add(id);}
            else{previous[id]=current[id];current[id]=Read(id,change.Value)!;}
        }
        closure.Observe(commit,_=>null);
    }
    public IEnumerable<(string Id,TargetProjectField Field)> Fields()
    {
        foreach(var row in roots)
        {
            yield return (row.Key,new(Field,"view-composition",true,JsonSerializer.SerializeToElement(Text(row.Value.Initial))));
            yield return (row.Key,new(ModuleField,"string",true,JsonSerializer.SerializeToElement(row.Value.Source.Modules.SingleOrDefault()?.Id??"")));
            if(HasPresence(row.Key))yield return (row.Key,new(NativeViewSettings.Presence,"bool",true,JsonSerializer.SerializeToElement(true)));
        }
    }
    public RevisionValue Value(RevisionTarget target,RevisionJournal journal)=>journal.Contains(target)?journal.Get(target):new(0,JsonSerializer.SerializeToElement(
        target.FieldId==NativeViewSettings.Presence?(object)true:target.FieldId==ModuleField?roots[target.ObjectId].Source.Modules.SingleOrDefault()?.Id??"":Text(roots[target.ObjectId].Initial)));
    public IEnumerable<NativeProjectView> Views(IReadOnlyDictionary<string,NativeProjectView> leafViews)
    {
        foreach(var (id,def) in current)
            if(Usable(id))
                yield return new(id,def.Name,"",def.Layout,NativeProjectView.Layout(def.Main),null,def.Children,Module(id),Module(id) is { } module?modules[module]:null);
    }
    public NativeViewSettings.Edit[] Edits(RevisionJournal journal)=>roots.Where(row=>row.Value.Created||
        journal.Contains(new(row.Key,Field))||journal.Contains(new(row.Key,ModuleField))||journal.Contains(new(row.Key,NativeViewSettings.Presence))).Select(row=>
        new NativeViewSettings.Edit(row.Key,new(null,null,null),"",null,row.Value.Created,Present(row.Key),current[row.Key],Module(row.Key))).ToArray();
    public static void Materialize(string path,Dictionary<string,byte[]> files,NativeViewSettings.Edit edit)
    {
        var before=new Parser(LegacyRead.Decode(files[path]),path).ParseElement();
        var def=edit.Composition!;
        if(before.Kind!="view"||before.Id!=edit.Id||before.Uses.Count!=0||
            before.Provides.Count>0&&before.Modules.SingleOrDefault()?.Id!=edit.CompositionModule||
            before.Contains.Any(edge=>edge.Kind!="view")||before.Modules.Count>1||before.Parent is not null||
            before.Values.Keys.Any(key=>key is not ("editorName" or "editorWindow" or "editorMain")))throw new InvalidDataException("Native composition owner differs");
        string text=Source(before.Id,def,edit.CompositionModule,before);
        var after=new Parser(text,path).ParseElement();
        if(after.Id!=before.Id||after.Modules.SingleOrDefault()?.Id!=edit.CompositionModule||
            after.Provides.Count!=before.Provides.Count||before.Provides.Any(pair=>!after.Provides.TryGetValue(pair.Key,out var provider)||provider.Id!=pair.Value.Id)||
            !after.Contains.Select(r=>r.Id).SequenceEqual(def.Children)||after.Description!=before.Description||
            NativeProjectView.Text(after,"editorName")!=def.Name||NativeProjectView.Text(after,"editorWindow")!=def.Layout||
            NativeProjectView.Text(after,"editorMain")!=def.Main)throw new InvalidDataException("Native composition reconstruction differs");
        files[path]=LegacyRead.Encode(text,LegacyRead.HasBom(files[path]));File.WriteAllBytes(path,files[path]);
    }
}
