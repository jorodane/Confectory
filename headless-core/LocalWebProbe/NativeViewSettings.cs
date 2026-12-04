using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Virtual version-zero settings retain compatibility with previous baseline
// digests. One existing journal transaction updates the native metadata.
internal sealed class NativeViewSettings
{
    internal const string Field="$view-settings",Type="view-settings";
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static readonly string[] Keys=["editorName","editorWindow","editorMain"];
    readonly Dictionary<string,NativeProjectView.Binding> bindings;
    readonly Dictionary<string,NativeProjectView.Settings> initial,current;
    public NativeViewSettings(NativeProjectView.Binding[] items)
    {
        bindings=items.ToDictionary(item=>item.View.Id,StringComparer.Ordinal);
        initial=items.Where(item=>item.Local&&Keys.All(key=>!item.View.Values.TryGetValue(key,out var val)||val.Value.ValueKind==JsonValueKind.String)&&
            Shape(NativeProjectView.Settings.Read(item.View),item,false))
            .ToDictionary(item=>item.View.Id,item=>NativeProjectView.Settings.Read(item.View),StringComparer.Ordinal);
        current=new(initial,StringComparer.Ordinal);
    }
    public static NativeViewSettings Admit(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection is not { } selection||!ObjectCreationSpec.Integrated(selection.ObjectSchema))return new([]);
        var manifests=inputs.CatalogManifests().ToArray();
        if(!manifests.Any(row=>row.Manifest.Elements.Values.Any(locator=>locator.Kind=="view")))return new([]);
        var declarations=manifests.SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))).ToDictionary(item=>item.Id,StringComparer.Ordinal);
        return new(NativeProjectView.Bindings(manifests[0].Manifest,declarations));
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
    public bool Target(RevisionTarget target)=>target.FieldId==Field&&initial.ContainsKey(target.ObjectId);
    public bool Valid(RevisionTarget target,JsonElement value)
    {
        if(!Target(target)||value.ValueKind!=JsonValueKind.Object||value.GetRawText().Length>2048)return false;
        var properties=value.EnumerateObject().ToArray();
        if(properties.Length!=3||!properties.Select(pair=>pair.Name).ToHashSet(StringComparer.Ordinal).SetEquals(["name","menu","main"])||
            properties.Any(pair=>pair.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)))return false;
        try
        {
            var candidate=value.Deserialize<NativeProjectView.Settings>(Web);
            if(candidate is null||!Shape(candidate,bindings[target.ObjectId],true)||candidate==current[target.ObjectId])return false;
            if(NativeProjectView.Layout(candidate.Main) is not null&&RawViews().Any(view=>view.Id!=target.ObjectId&&view.Opening is not null))return false;
            return true;
        }
        catch(JsonException){return false;}
    }
    public bool ValidateCommit(RevisionCommit commit)=>!commit.Changes.Any(change=>change.Target.FieldId==Field)||
        commit.Changes is [var change]&&Valid(change.Target,change.Value);
    public void ObserveApplied(RevisionCommit commit)
    {
        foreach(var change in commit.Changes.Where(change=>Target(change.Target)))
            current[change.Target.ObjectId]=change.Value.Deserialize<NativeProjectView.Settings>(Web)!;
    }
    IEnumerable<NativeProjectView> RawViews()=>bindings.Values.Select(binding=>NativeProjectView.Describe(binding,current.GetValueOrDefault(binding.View.Id))).OfType<NativeProjectView>();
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
    public IEnumerable<(string Id,TargetProjectField Field)> Fields()=>initial.Select(pair=>(pair.Key,new TargetProjectField(Field,Type,true,Text(pair.Value))));
    public RevisionValue Value(RevisionTarget target,RevisionJournal journal)=>journal.Contains(target)?journal.Get(target):new(0,Text(initial[target.ObjectId]));
    public sealed record Edit(string Id,NativeProjectView.Settings Settings);
    public Edit[] Edits(RevisionJournal journal)=>initial.Where(pair=>journal.Contains(new(pair.Key,Field))).Select(pair=>
        new Edit(pair.Key,journal.Get(new(pair.Key,Field)).Value.Deserialize<NativeProjectView.Settings>(Web)!)).ToArray();
    static readonly Regex Tokens=new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*|[{};=]|[^\s]",RegexOptions.CultureInvariant);
    public static void Materialize(string manifest,Dictionary<string,byte[]> files,Edit[] edits)
    {
        if(edits.Length==0)return;
        var project=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        foreach(var edit in edits)
        {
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
            var after=new Parser(text,path).ParseElement();
            if(after.Id!=originalElement.Id||after.Kind!="view"||after.Parent!=originalElement.Parent||NativeProjectView.Settings.Read(after)!=edit.Settings||
                !after.Uses.Select(edge=>edge.Id).SequenceEqual(originalElement.Uses.Select(edge=>edge.Id)))
                throw new InvalidDataException("Native View metadata reconstruction differs");
            byte[] bytes=LegacyRead.Encode(text,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
        }
    }
}
