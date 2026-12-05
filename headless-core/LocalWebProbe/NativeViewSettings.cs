using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Virtual version-zero settings retain compatibility with previous baseline
// digests. One existing journal transaction updates the native metadata.
internal sealed class NativeViewSettings
{
    internal const string Field="$view-settings",Type="view-settings",TargetField="$view-target",Presence="$view-presence",Form="view:new",CreateType="view-create";
    const string Prefix="view:create:",Claim="$declaration";
    readonly string? ns;
    readonly HashSet<string> names=new(StringComparer.OrdinalIgnoreCase),paths=new(StringComparer.OrdinalIgnoreCase),activeObjects=new(StringComparer.Ordinal),knownObjects=new(StringComparer.Ordinal),created=new(StringComparer.Ordinal),retired=new(StringComparer.Ordinal);
    readonly Dictionary<string,Element> templates=new(StringComparer.Ordinal);
    readonly ClosedContractProof closure;
    readonly HashSet<string> importedRetirable=new(StringComparer.Ordinal);
    public string? Anchor{get;}
    internal sealed record Creation(string Target,string? Template,string? Name,string? Menu,string? Main);
    static string FileName(string name)=>"overlay-view-"+name+".celem";
    public string Id(string name)=>ns+"::"+name;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static readonly string[] Keys=["editorName","editorWindow","editorMain"];
    readonly Dictionary<string,NativeProjectView.Binding> bindings;
    readonly Dictionary<string,NativeProjectView.Settings> initial,current;
    public NativeViewSettings(NativeProjectView.Binding[] items,Manifest? project=null,IReadOnlyDictionary<string,Element>? declarations=null,ReconstructionInputs? inputs=null)
    {
        closure=new(inputs);
        if(project is not null&&declarations is not null&&inputs?.Selection is { } selection&&ObjectCreationSpec.Integrated(selection.ObjectSchema))
        {
            ns=project.Namespace;names.UnionWith(project.Elements.Keys);
            string dir=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');string prefix=dir.Length==0?"":dir+"/";
            paths.UnionWith(inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).Select(path=>path[prefix.Length..].Split('/')[0]));
            activeObjects.UnionWith(declarations.Values.Where(item=>item.Kind=="object"&&PackPaths.Namespace(item.Id)==ns).Select(item=>item.Id));
            knownObjects.UnionWith(activeObjects);
            // A freshly initialized project has an entry implementation but
            // no baseline objects. Keep a stable admitted command anchor
            // instead of selecting a newly created object (which can later
            // be retired). Existing projects retain their original anchor,
            // preserving the identity of their accepted creation records.
            Anchor=declarations.Values.Count(item=>item.Kind=="view")<=32
                ?activeObjects.Order(StringComparer.Ordinal).FirstOrDefault()??FunctionCreation.Admit(inputs)?.Anchor:null;
            foreach(var template in declarations.Values.Where(item=>NativeProjectView.Inert(item)&&item.Parent is null&&item.Uses.Count==0&&
                project.Dependencies.ContainsKey(PackPaths.Namespace(item.Id))))templates.Add(template.Id,template);
        }
        bindings=items.ToDictionary(item=>item.View.Id,StringComparer.Ordinal);
        initial=items.Where(item=>item.Local&&Keys.All(key=>!item.View.Values.TryGetValue(key,out var val)||val.Value.ValueKind==JsonValueKind.String)&&
            Shape(NativeProjectView.Settings.Read(item.View),item,false))
            .ToDictionary(item=>item.View.Id,item=>NativeProjectView.Settings.Read(item.View),StringComparer.Ordinal);
        current=new(initial,StringComparer.Ordinal);
        // Imported removal requires a positive closed source proof, not
        // merely the absence of a generated function. Block opaque metadata,
        // every native inbound edge and any extra qualified source occurrence.
        if(project is not null&&declarations is not null&&inputs is not null&&closure.Enabled&&
            declarations.Values.All(item=>item.Values.All(row=>
                (NativeProjectView.Inert(item)&&Keys.Contains(row.Key,StringComparer.Ordinal)||
                item.Kind is "concept" or "category"&&row.Key is "editorBrowserGroup" or "editorFolder")&&row.Value.Value.ValueKind==JsonValueKind.String)))
        {
            var manifests=inputs.CatalogManifests().Select(row=>row.Manifest).ToArray();
            foreach(var id in initial.Keys)
                if(closure.AllowsOwned(id)&&!manifests.Any(m=>m.Entry==id||m.Always.Any(edge=>edge.Id==id)||m.Targets.Values.Any(edge=>edge.Id==id))&&
                    !declarations.Values.Any(item=>ObjectCreationSpec.References(item,id))&&
                    bindings[id].View.Options.Count==0)
                    importedRetirable.Add(id);
        }
    }
    public static NativeViewSettings Admit(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection is not { } selection||!ObjectCreationSpec.Integrated(selection.ObjectSchema))return new([]);
        var manifests=inputs.CatalogManifests().ToArray();

        var declarations=manifests.SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))).ToDictionary(item=>item.Id,StringComparer.Ordinal);
        return new(NativeProjectView.Bindings(manifests[0].Manifest,declarations),manifests[0].Manifest,declarations,inputs);
    }
    static bool Shape(NativeProjectView.Settings value,NativeProjectView.Binding binding,bool requireTitle)
    {
        bool Layout(string? text)=>text is null or ""||NativeProjectView.Layout(text) is not null;
        if(value.Name is { } name&&(string.IsNullOrWhiteSpace(name)||name.Length>160)||!Layout(value.Menu)||!Layout(value.Main))return false;
        if(requireTitle&&(NativeProjectView.Layout(value.Menu??(binding.Template is null?null:NativeProjectView.Text(binding.Template,"editorWindow"))) is not null||NativeProjectView.Layout(value.Main) is not null))
            return (value.Name??(binding.Template is null?null:NativeProjectView.Text(binding.Template,"editorName"))) is {Length:>0 and <=160} title&&!string.IsNullOrWhiteSpace(title);
        return true;
    }
    static JsonElement Text(NativeProjectView.Settings value)=>JsonSerializer.SerializeToElement(value,Web);
    public bool Target(RevisionTarget target)=>initial.ContainsKey(target.ObjectId)&&
        (target.FieldId is Field or TargetField||target.FieldId==Presence&&HasPresence(target.ObjectId));
    public bool Present(string id)=>!retired.Contains(id);
    public string[] ActiveBindingsFor(string id)=>bindings.Values.Where(binding=>Present(binding.View.Id)&&binding.Target==id).Select(binding=>binding.View.Id).ToArray();
    public bool HasActiveBinding(string id)=>bindings.Values.Any(binding=>Present(binding.View.Id)&&binding.Target==id);
    public string? TemplateId(string id)=>bindings.GetValueOrDefault(id)?.Template?.Id;
    public string? BoundTarget(string id)=>bindings.GetValueOrDefault(id)?.Target;
    public bool Created(string id)=>created.Contains(id);
    bool HasPresence(string id)=>created.Contains(id)||importedRetirable.Contains(id);
    public bool CanEdit(RevisionTarget target)=>Target(target)&&(target.FieldId==Presence?HasPresence(target.ObjectId)&&(!Present(target.ObjectId)||
        (created.Contains(target.ObjectId)?closure.Allows(target.ObjectId):closure.AllowsOwned(target.ObjectId))):Present(target.ObjectId));
    public bool Eligible(string id)=>activeObjects.Contains(id);
    public string[] Choices(Func<string,bool> visible)=>activeObjects.Where(visible).Order(StringComparer.Ordinal).ToArray();
    public string[] Templates(Func<string,bool> visible)=>templates.Keys.Where(visible).Order(StringComparer.Ordinal).ToArray();
    bool CanName(string name)=>ns is not null&&Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&!names.Contains(name)&&!paths.Contains(FileName(name))&&!created.Contains(Id(name));
    public string? Marker(RevisionTarget target)=>Anchor is not null&&target.ObjectId==Anchor&&target.FieldId.StartsWith(Prefix,StringComparison.Ordinal)&&CanName(target.FieldId[Prefix.Length..])?target.FieldId[Prefix.Length..]:null;
    public RevisionTarget[] Claims(RevisionTarget target)=>Marker(target) is { } name?[new(Id(name),Claim)]:[];
    public RevisionTarget[] Affected(RevisionTarget target)=>target.FieldId==Presence&&Target(target)?[new(target.ObjectId,Field),new(target.ObjectId,TargetField)]:[];
    static bool Exact(JsonElement value,string[] keys)
    {
        if(value.ValueKind!=JsonValueKind.Object||value.GetRawText().Length>4096)return false;
        var properties=value.EnumerateObject().ToArray();
        return properties.Length==keys.Length&&properties.Select(pair=>pair.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys)&&properties.All(pair=>pair.Value.ValueKind is JsonValueKind.String or JsonValueKind.Null);
    }
    static NativeProjectView.Settings Settings(Creation value)=>new(value.Name,value.Menu,value.Main);
    static string Source(string id,Creation value)
    {
        string source="view "+id+(value.Template is null?"":" extends "+value.Template)+" { use object "+value.Target+";";
        foreach(var (key,text) in new[]{(Keys[0],value.Name),(Keys[1],value.Menu),(Keys[2],value.Main)})if(text is not null)source+=" value "+key+" = "+JsonSerializer.Serialize(text)+";";
        return source+" }\n";
    }
    Creation? ReadCreation(string id,JsonElement value)
    {
        if(!Exact(value,["target","template","name","menu","main"]))return null;
        try
        {
            var next=value.Deserialize<Creation>(Web);
            if(next is null||next.Target is null||!activeObjects.Contains(next.Target)||next.Template is not null&&!templates.ContainsKey(next.Template))return null;
            var element=new Parser(Source(id,next),"<new-view>").ParseElement();
            var binding=new NativeProjectView.Binding(element,next.Template is null?null:templates[next.Template],next.Target,true);
            return Shape(Settings(next),binding,true)&&OpeningAvailable(id,next.Main)?next:null;
        }catch(Exception error) when(error is BuildError or JsonException or ArgumentException){return null;}
    }
    bool OpeningAvailable(string id,string? main)=>NativeProjectView.Layout(main) is null||!RawViews().Any(view=>view.Id!=id&&view.Opening is not null);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains)
    {
        if(Marker(target) is not { } name||bindings.Count>=32||ReadCreation(Id(name),value) is null||contains(target)||contains(new(Id(name),Claim))||contains(new(Id(name),"$contract")))return null;
        return [new(target,0,value),new(new(Id(name),Claim),0,JsonSerializer.SerializeToElement("view:declaration"))];
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)
    {
        if(Marker(target) is { } name)return ReadCreation(Id(name),value) is not null;
        if(target.FieldId==Claim&&ns is not null&&target.ObjectId.StartsWith(ns+"::",StringComparison.Ordinal)&&CanName(target.ObjectId[(ns.Length+2)..]))
            return value.ValueKind==JsonValueKind.String&&value.GetString()=="view:declaration";
        return Valid(target,value);
    }
    public bool IsCreation(RevisionCommit commit)=>Marker(commit.Changes[0].Target) is not null;
    public bool Valid(RevisionTarget target,JsonElement value)
    {
        if(!CanEdit(target))return false;
        if(target.FieldId==TargetField)return value.ValueKind==JsonValueKind.String&&value.GetString() is { } id&&activeObjects.Contains(id)&&id!=bindings[target.ObjectId].Target;
        if(target.FieldId==Presence)return value.ValueKind is JsonValueKind.True or JsonValueKind.False&&value.GetBoolean()!=Present(target.ObjectId)&&
            (!value.GetBoolean()||activeObjects.Contains(bindings[target.ObjectId].Target)&&OpeningAvailable(target.ObjectId,current[target.ObjectId].Main));
        if(!Exact(value,["name","menu","main"]))return false;
        try
        {
            var candidate=value.Deserialize<NativeProjectView.Settings>(Web);
            return candidate is not null&&Shape(candidate,bindings[target.ObjectId],true)&&candidate!=current[target.ObjectId]&&OpeningAvailable(target.ObjectId,candidate.Main);
        }catch(JsonException){return false;}
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,ObjectCreationSpec? objects=null)
    {
        if(commit.Changes.Any(change=>change.Target.FieldId==SemanticDeclarationCreation.Presence&&
            change.Value.ValueKind==JsonValueKind.False&&HasActiveBinding(change.Target.ObjectId)))return false;
        if(objects is not null&&commit.Changes.Any(change=>objects.IsRetirement(change.Target,change.Value,out var id,out bool present)&&!present&&bindings.Values.Any(binding=>Present(binding.View.Id)&&binding.Target==id)))return false;
        if(IsCreation(commit))return Plan(commit.Changes[0].Target,commit.Changes[0].Value,state.ContainsKey) is { } expected&&expected.Length==commit.Changes.Length&&
            expected.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        if(commit.Changes.Any(change=>change.Target.FieldId.StartsWith(Prefix,StringComparison.Ordinal)||change.Target.FieldId==Claim&&change.Value.ValueKind==JsonValueKind.String&&change.Value.GetString()=="view:declaration"))return false;
        return !commit.Changes.Any(change=>change.Target.FieldId is Field or TargetField or Presence)||commit.Changes is [var change]&&Valid(change.Target,change.Value);
    }
    public void ObserveApplied(RevisionCommit commit,ObjectCreationSpec? objects=null)
    {
        if(Marker(commit.Changes[0].Target) is { } name)
        {
            string id=Id(name);var definition=ReadCreation(id,commit.Changes[0].Value)!;
            var element=new Parser(Source(id,definition),"<confirmed-view>").ParseElement();
            bindings.Add(id,new(element,definition.Template is null?null:templates[definition.Template],definition.Target,true));
            initial.Add(id,Settings(definition));current.Add(id,Settings(definition));created.Add(id);
        }
        foreach(var change in commit.Changes)
        {
            if(Target(change.Target))
            {
                if(change.Target.FieldId==Field)current[change.Target.ObjectId]=change.Value.Deserialize<NativeProjectView.Settings>(Web)!;
                else if(change.Target.FieldId==TargetField)bindings[change.Target.ObjectId]=bindings[change.Target.ObjectId] with{Target=change.Value.GetString()!};
                else if(change.Value.GetBoolean())retired.Remove(change.Target.ObjectId);else retired.Add(change.Target.ObjectId);
            }
            if(change.Target.FieldId==SemanticDeclarationCreation.Presence&&knownObjects.Contains(change.Target.ObjectId)&&
                change.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {if(change.Value.GetBoolean())activeObjects.Add(change.Target.ObjectId);else activeObjects.Remove(change.Target.ObjectId);}
            if(objects?.IsRetirement(change.Target,change.Value,out var id,out bool present)==true&&knownObjects.Contains(id))
            {if(present)activeObjects.Add(id);else activeObjects.Remove(id);}
        }
        if(ns is not null&&objects?.MarkerName(commit.Changes[0].Target) is { } key&&!objects.IsField(key)&&!objects.IsPresence(key))
        {
            var objectId=objects.Id(key);knownObjects.Add(objectId);activeObjects.Add(objectId);
        }
        closure.Observe(commit,_=>null);
    }
    IEnumerable<NativeProjectView> RawViews()=>bindings.Values.Where(binding=>Present(binding.View.Id)).Select(binding=>NativeProjectView.Describe(binding,current.GetValueOrDefault(binding.View.Id))).OfType<NativeProjectView>();
    public NativeProjectView[] Views(Func<string,bool> visible)
    {
        var views=RawViews().ToArray();
        if(views.Count(view=>view.Opening is not null)!=1)views=views.Select(view=>view with{Opening=null}).ToArray();
        return views.Where(view=>visible(view.Id)&&visible(view.Target)&&(view.Template is null||visible(view.Template))).ToArray();
    }
    public string? Title(string id)
    {
        if(!bindings.TryGetValue(id,out var binding))return null;
        string? title=current.TryGetValue(id,out var settings)?settings.Name??(binding.Template is null?null:NativeProjectView.Text(binding.Template,"editorName")):
            binding.View.Values.ContainsKey("editorName")?NativeProjectView.Text(binding.View,"editorName"):binding.Template is null?null:NativeProjectView.Text(binding.Template,"editorName");
        return title is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(title)?title:null;
    }
    public IEnumerable<(string Id,TargetProjectField Field)> Fields()
    {
        foreach(var pair in initial)
        {
            yield return (pair.Key,new(Field,Type,true,Text(pair.Value)));
            var binding=bindings[pair.Key];yield return (pair.Key,new(TargetField,"string",true,JsonSerializer.SerializeToElement(binding.View.Uses.Single().Id)));
            if(HasPresence(pair.Key))yield return (pair.Key,new(Presence,"bool",true,JsonSerializer.SerializeToElement(true)));
        }
    }
    public RevisionValue Value(RevisionTarget target,RevisionJournal journal)=>journal.Contains(target)?journal.Get(target):new(0,target.FieldId==Field?Text(initial[target.ObjectId]):
        JsonSerializer.SerializeToElement(target.FieldId==Presence?(object)true:bindings[target.ObjectId].View.Uses.Single().Id));
    public sealed record Edit(string Id,NativeProjectView.Settings Settings,string Target,string? Template,bool Created,bool Present);
    public Edit[] Edits(RevisionJournal journal)
    {
        // Replay reads only the durable receipts. Existing settings remain compatible.
        foreach(var commit in journal.Targets(Anchor??"").Where(target=>target.FieldId.StartsWith(Prefix,StringComparison.Ordinal)))
        {
            string id=Id(commit.FieldId[Prefix.Length..]);if(created.Contains(id))continue;
            var definition=journal.Get(commit).Value.Deserialize<Creation>(Web)!;
            var element=new Parser(Source(id,definition),"<reconstruct-view>").ParseElement();
            bindings.Add(id,new(element,definition.Template is null?null:templates[definition.Template],definition.Target,true));
            initial.Add(id,Settings(definition));created.Add(id);
        }
        return initial.Where(pair=>created.Contains(pair.Key)||journal.Contains(new(pair.Key,Field))||journal.Contains(new(pair.Key,TargetField))||journal.Contains(new(pair.Key,Presence))).Select(pair=>
            new Edit(pair.Key,journal.Contains(new(pair.Key,Field))?journal.Get(new(pair.Key,Field)).Value.Deserialize<NativeProjectView.Settings>(Web)!:pair.Value,
                journal.Contains(new(pair.Key,TargetField))?journal.Get(new(pair.Key,TargetField)).Value.GetString()!:bindings[pair.Key].Target,
                bindings[pair.Key].Template?.Id,created.Contains(pair.Key),!journal.Contains(new(pair.Key,Presence))||journal.Get(new(pair.Key,Presence)).Value.GetBoolean())).ToArray();
    }
    static readonly Regex Tokens=new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*|[{};=]|[^\s]",RegexOptions.CultureInvariant);
    public static void Materialize(string manifest,Dictionary<string,byte[]> files,Edit[] edits)
    {
        if(edits.Length==0)return;
        var retired=edits.Where(edit=>!edit.Created&&!edit.Present).Select(edit=>edit.Id).ToArray();
        if(retired.Length>0)OverlayBuild.RemoveImportedObjects(manifest,files,retired,view:true);
        var project=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        foreach(var edit in edits.Where(edit=>edit.Present))
        {
            if(edit.Created)
            {
                if(!edit.Present)continue;
                string name=edit.Id.Split("::")[1],file=FileName(name),destination=Path.Combine(Path.GetDirectoryName(manifest)!,file);
                if(project.Elements.ContainsKey(name)||files.ContainsKey(destination))throw new InvalidDataException("Native View registration collision");
                string source=Source(edit.Id,new(edit.Target,edit.Template,edit.Settings.Name,edit.Settings.Menu,edit.Settings.Main));
                _=new Parser(source,destination).ParseElement();var createdBytes=LegacyRead.Encode(source,false);
                using(var stream=new FileStream(destination,FileMode.CreateNew,FileAccess.Write))stream.Write(createdBytes);
                files.Add(destination,createdBytes);var prior=files[manifest];
                var textManifest=LegacyDirectDataEdit.InsertStatement(LegacyRead.Decode(prior),$"element {name} view {JsonSerializer.Serialize(file)};");
                files[manifest]=LegacyRead.Encode(textManifest,LegacyRead.HasBom(prior));File.WriteAllBytes(manifest,files[manifest]);
                project=new Parser(textManifest,manifest).ParseManifest();continue;
            }
            if(PackPaths.Namespace(edit.Id)!=project.Namespace||!project.Elements.TryGetValue(edit.Id.Split("::")[1],out var locator)||locator.Kind!="view")
                throw new InvalidDataException("Native View metadata owner differs");
            string path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,locator.Path));byte[] original=files[path];string text=LegacyRead.Decode(original);
            var originalElement=new Parser(text,path).ParseElement();
            foreach(var (key,value) in new[]{(Keys[0],edit.Settings.Name),(Keys[1],edit.Settings.Menu),(Keys[2],edit.Settings.Main)})
            {
                var before=new Parser(text,path).ParseElement();
                if(!before.Values.TryGetValue(key,out var old))
                {if(value is not null)text=LegacyDirectDataEdit.InsertStatement(text,$"value {key} = {JsonSerializer.Serialize(value)};");continue;}
                if(old.Value.GetString()==value)continue;
                var tokens=Tokens.Matches(text).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).ToArray();
                int index=Array.FindIndex(tokens,token=>token.Index==LegacyScalarEdit.Offset(text,old.Loc));
                if(index<0||index+4>=tokens.Length||tokens[index].Value!="value"||tokens[index+1].Value!=key||tokens[index+2].Value!="="||
                    tokens[index+4].Value!=";"||JsonSerializer.Deserialize<string>(tokens[index+3].Value)!=old.Value.GetString())
                    throw new InvalidDataException("Exact native View metadata statement not proven");
                if(value is not null)text=text[..tokens[index+3].Index]+JsonSerializer.Serialize(value)+text[(tokens[index+3].Index+tokens[index+3].Length)..];
                else for(int i=index+4;i>=index;i--)text=text.Remove(tokens[i].Index,tokens[i].Length);
            }
            if(originalElement.Uses.Single().Id!=edit.Target)
            {
                var before=new Parser(text,path).ParseElement();var use=before.Uses.Single();
                var tokens=Tokens.Matches(text).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).ToArray();
                int index=Array.FindIndex(tokens,token=>token.Index==LegacyScalarEdit.Offset(text,use.Loc));
                if(index<0||tokens[index].Value!="use"||tokens[index+1].Value!="object")throw new InvalidDataException("Exact View object edge required");
                int end=index+2;while(end<tokens.Length&&tokens[end].Value!=";")end++;
                if(end>=tokens.Length||string.Concat(tokens[(index+2)..end].Select(token=>token.Value))!=use.Id)throw new InvalidDataException("View object identity differs");
                for(int at=end-1;at>=index+2;at--)text=text.Remove(tokens[at].Index,tokens[at].Length);
                text=text.Insert(tokens[index+2].Index,edit.Target);
            }
            var after=new Parser(text,path).ParseElement();
            if(after.Id!=originalElement.Id||after.Kind!="view"||after.Parent!=originalElement.Parent||NativeProjectView.Settings.Read(after)!=edit.Settings||
                after.Uses is not [var bound]||bound.Id!=edit.Target||bound.Kind!="object")
                throw new InvalidDataException("Native View metadata reconstruction differs");
            byte[] bytes=LegacyRead.Encode(text,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
        }
    }
}
