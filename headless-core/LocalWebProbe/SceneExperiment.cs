using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Host-selected, data-only experiment placement and logical input plan.
// No asserted game behavior, browser path, code or journal edits.
internal static class SceneExperiment
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Settings([property:JsonRequired]string[] Objects,[property:JsonRequired]string[] Fields,
        [property:JsonRequired]string XField,[property:JsonRequired]string YField,
        [property:JsonRequired]double MinX,[property:JsonRequired]double MaxX,[property:JsonRequired]double MinY,[property:JsonRequired]double MaxY,
        [property:JsonRequired]string[] Keys,bool CollectDependencies=false);
    internal sealed record Field(string Name,string Type,JsonElement Value);
    internal sealed record Object(string Id,Field[] Fields);
    internal sealed record Catalog(string Basis,long Revision,Settings Settings,Object[] Objects);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Case([property:JsonRequired]string ObjectId,[property:JsonRequired]Dictionary<string,JsonElement> Values);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Input([property:JsonRequired]int Tick,[property:JsonRequired]string Key);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Plan([property:JsonRequired]int SchemaVersion,[property:JsonRequired]string Basis,[property:JsonRequired]long Revision,
        [property:JsonRequired]Case A,[property:JsonRequired]Case B,[property:JsonRequired]int Ticks,[property:JsonRequired]Input[] Inputs,string[]? OmittedRoots=null);
    static bool Token(string? value)=>value is {Length:>0 and <=128}&&!value.Any(char.IsControl);
    static bool List(string[]? values,int max)=>values is {Length:>0}&&values.Length<=max&&values.All(Token)&&values.Distinct(StringComparer.Ordinal).Count()==values.Length;
    static bool Numeric(string type)=>type is "int" or "long" or "float" or "double";
    internal static bool Supported(string type)=>Numeric(type)||type is "bool" or "string";
    internal static void ValidateSettings(Settings settings)
    {
        if(!List(settings.Objects,16)||!List(settings.Fields,16)||!List(settings.Keys,32)||settings.Keys.Any(k=>k.Length>64)||
            settings.XField==settings.YField||!settings.Fields.Contains(settings.XField,StringComparer.Ordinal)||!settings.Fields.Contains(settings.YField,StringComparer.Ordinal)||
            !double.IsFinite(settings.MinX)||!double.IsFinite(settings.MaxX)||!double.IsFinite(settings.MinY)||!double.IsFinite(settings.MaxY)||
            settings.MinX>=settings.MaxX||settings.MinY>=settings.MaxY||new[]{settings.MinX,settings.MaxX,settings.MinY,settings.MaxY}.Any(v=>Math.Abs(v)>1e6))
            throw new InvalidDataException("Bounded host-selected scene fields, coordinates and logical input keys required");
    }
    internal static Catalog Describe(string authority,long revision,Settings settings,Object[] objects)
    {
        ValidateSettings(settings);
        if(objects.Length!=settings.Objects.Length||!objects.Select(o=>o.Id).SequenceEqual(settings.Objects,StringComparer.Ordinal))
            throw new InvalidDataException("Exact admitted scene objects required");
        foreach(var obj in objects)
        {
            if(!obj.Fields.Select(f=>f.Name).SequenceEqual(settings.Fields,StringComparer.Ordinal)||obj.Fields.Any(f=>!Supported(f.Type)||!TargetProjectBaseline.Valid(f.Type,f.Value))||
                !Numeric(obj.Fields.Single(f=>f.Name==settings.XField).Type)||!Numeric(obj.Fields.Single(f=>f.Name==settings.YField).Type))
                throw new InvalidDataException("Exact admitted primitive scene fields required");
        }
        return new(JsonData.Digest(new{authority,revision,settings,objects}),revision,settings,objects);
    }
    internal static double Coordinate(JsonElement value)=>value.ValueKind==JsonValueKind.Number?value.GetDouble():
        double.Parse(value.GetString()!,NumberStyles.Float,CultureInfo.InvariantCulture);
    internal static Plan Normalize(Catalog catalog,Plan plan)
    {
        if(plan.SchemaVersion!=1||plan.Basis!=catalog.Basis||plan.Revision!=catalog.Revision||plan.Ticks is <20 or >1000||
            plan.A is null||plan.B is null||plan.Inputs is null||plan.Inputs.Length>64||
            JsonSerializer.SerializeToUtf8Bytes(plan).Length>32768)
            throw new InvalidDataException("Exact current bounded scene experiment plan required");
        Case Check(Case instance)
        {
            var obj=catalog.Objects.SingleOrDefault(o=>o.Id==instance.ObjectId)??throw new InvalidDataException("Scene object is not admitted");
            if(instance.Values is null||instance.Values.Count!=obj.Fields.Length||
                obj.Fields.Any(f=>!instance.Values.TryGetValue(f.Name,out var value)||!TargetProjectBaseline.Valid(f.Type,value)||
                    f.Type=="string"&&value.GetString()!.Length>1024))
                throw new InvalidDataException("Exact typed scene field values required");
            var x=Coordinate(instance.Values[catalog.Settings.XField]);var y=Coordinate(instance.Values[catalog.Settings.YField]);
            if(!double.IsFinite(x)||!double.IsFinite(y)||x<catalog.Settings.MinX||x>catalog.Settings.MaxX||y<catalog.Settings.MinY||y>catalog.Settings.MaxY)
                throw new InvalidDataException("Scene placement outside approved bounds");
            return new(instance.ObjectId,obj.Fields.ToDictionary(f=>f.Name,f=>instance.Values[f.Name].Clone(),StringComparer.Ordinal));
        }
        if(plan.Inputs.Any(i=>i is null||i.Tick<1||i.Tick>plan.Ticks||!catalog.Settings.Keys.Contains(i.Key,StringComparer.Ordinal))||
            plan.Inputs.Select(i=>(i.Tick,i.Key)).Distinct().Count()!=plan.Inputs.Length||
            !plan.Inputs.Select(i=>i.Tick).SequenceEqual(plan.Inputs.Select(i=>i.Tick).Order()))
            throw new InvalidDataException("Bounded ordered shared logical input sequence required");
        var a=Check(plan.A);var b=Check(plan.B);
        var omitted=catalog.Settings.CollectDependencies?catalog.Settings.Objects.Where(id=>id!=a.ObjectId&&id!=b.ObjectId).Order(StringComparer.Ordinal).ToArray():[];
        if(plan.OmittedRoots is not null&&!plan.OmittedRoots.SequenceEqual(omitted,StringComparer.Ordinal))
            throw new InvalidDataException("Exact host-selected scene dependency roots required");
        return plan with{A=a,B=b,Inputs=plan.Inputs.ToArray(),OmittedRoots=omitted};
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Request([property:JsonRequired]Plan Plan,ManagedResourceLedger.ExportCopy? Resources=null,Cache? Reuse=null);
    internal sealed record ArtifactFile(string Name,int Size,string Sha256);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Cache([property:JsonRequired]string Root,[property:JsonRequired]string SnapshotDigest,
        [property:JsonRequired]string Target,[property:JsonRequired]string SelectionDigest,[property:JsonRequired]string ArtifactId,
        [property:JsonRequired]ArtifactFile[] Files,[property:JsonRequired]string[] IncludedPacks);
    static ArtifactFile[] Inventory(IReadOnlyDictionary<string,byte[]> files)=>files.OrderBy(x=>x.Key,StringComparer.Ordinal)
        .Select(x=>new ArtifactFile(x.Key,x.Value.Length,JsonData.HashBytes(x.Value))).ToArray();
    internal static string RootDigest(Plan plan)=>JsonData.Digest(plan.OmittedRoots??[]);
    static string ArtifactId(string snapshot,string target,string selection,ArtifactFile[] files,string[] packs)=>JsonData.Digest(new {snapshot,target,selection,files,packs});
    static string CacheRoot(string root)
    {
        string full=Path.GetFullPath(root),parent=Path.GetDirectoryName(full)!,name=Path.GetFileName(parent),snapshot=Path.GetDirectoryName(parent)!;
        bool Token(string value,string prefix)=>value.StartsWith(prefix,StringComparison.Ordinal)&&value.Length==prefix.Length+32&&
            value[prefix.Length..].All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
        // A Home child runs with its own snapshot as TMP/TEMP/TMPDIR.
        // Only sibling Home snapshots in that same private parent qualify.
        string ambient=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        string approvedParent=Token(Path.GetFileName(ambient),"confectory-home-snapshot-")?Path.GetDirectoryName(ambient)!:ambient;
        if(full!=root||Path.GetFileName(root)!="scene-artifact"||!Token(name,"confectory-reconstruction-")||
            !Token(Path.GetFileName(snapshot),"confectory-home-snapshot-")||Path.GetDirectoryName(snapshot)!=approvedParent||PackPaths.Resolve(full)!=full)
            throw new InvalidDataException("Exact private scene artifact root required");
        return full;
    }
    internal static Cache Capture(string root,string snapshot,string target,Plan plan,System.Text.Json.Nodes.JsonObject report)
    {
        return CaptureNative(root,snapshot,target,RootDigest(plan),report,true);
    }
    internal static Cache CaptureNative(string root,string snapshot,string target,string selection,System.Text.Json.Nodes.JsonObject report,bool scene=false,bool development=false)
    {
        var files=LocalRuntimePackage.NativeFiles(root,report,target,development);
        var rows=Inventory(files);
        var packs=report["includedPacks"]!.AsArray().Select(p=>p!.GetValue<string>()).ToArray();
        // A private sibling keeps the launch cache out of the user's
        // build tree. It is never part of an export or a mutable report.
        string parent=scene?root:Path.Combine(Path.GetDirectoryName(root)!,"confectory-reconstruction-"+Guid.NewGuid().ToString("N"));
        using var pinned=scene?null:TargetJournalDirectory.Open(parent,true);
        var cache=new Cache(Path.Combine(parent,"scene-artifact"),snapshot,target,selection,ArtifactId(snapshot,target,selection,rows,packs),rows,packs);
        LocalEditorPackage.Publish(cache.Root,files,target=="linux");
        _=Read(cache,snapshot,target);
        return cache;
    }
    internal static Dictionary<string,byte[]> Read(Cache cache,string snapshot,string target)
    {
        string root=CacheRoot(cache.Root);
        if(cache.SnapshotDigest!=snapshot||cache.Target!=target||cache.Files is not {Length:>0 and <=128}||
            cache.IncludedPacks is null||cache.ArtifactId!=ArtifactId(snapshot,target,cache.SelectionDigest,cache.Files,cache.IncludedPacks))
            throw new InvalidDataException("Exact approved scene artifact basis differs");
        var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);long total=0;
        foreach(var row in cache.Files)
        {
            if(row is null||!DeclarationInventory.WindowsComponent(row.Name)||!LocalRuntimePackage.NativeFileName(row.Name,target=="linux")||
                row.Size is <0 or >32*1024*1024||(total+=row.Size)>128*1024*1024)
                throw new InvalidDataException("Scene artifact file scope differs");
            string path=Path.Combine(root,row.Name);
            if(PackPaths.Resolve(path)!=path||new FileInfo(path).Length!=row.Size)
                throw new InvalidDataException("Scene artifact file identity differs");
            byte[] bytes=File.ReadAllBytes(path);
            if(bytes.Length!=row.Size||JsonData.HashBytes(bytes)!=row.Sha256||!files.TryAdd(row.Name,bytes))
                throw new InvalidDataException("Scene artifact bytes differ");
        }
        if(!Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal).SetEquals(cache.Files.Select(r=>r.Name)))
            throw new InvalidDataException("Scene artifact inventory differs");
        return files;
    }
    internal static System.Text.Json.Nodes.JsonObject Restore(string root,Cache cache,string snapshot,string target)
    {
        var files=Read(cache,snapshot,target);
        string output=Path.Combine(root,"scene-runtime");
        LocalEditorPackage.Publish(output,files,target=="linux");
        return new System.Text.Json.Nodes.JsonObject
        {
            ["mode"]="final",["target"]=target,["output"]=output,["publicCatalog"]=Path.Combine(output,"public-linkage.json"),
            ["includedPacks"]=JsonSerializer.SerializeToNode(cache.IncludedPacks),
            ["run"]=JsonSerializer.SerializeToNode(target=="linux"?new[]{Path.Combine(output,"run")}:new[]{Processes.DotNet(),Path.Combine(output,"Confectory.App.dll")}),
            ["sceneArtifactReused"]=true
        };
    }

    internal static void Attach(string root,System.Text.Json.Nodes.JsonObject report,Plan plan)
    {
        string output=Path.GetFullPath(report["output"]!.GetValue<string>()),relative=Path.GetRelativePath(root,output);
        if(Path.IsPathRooted(relative)||relative==".."||relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)||
            PackPaths.Resolve(output)!=output||report["mode"]?.GetValue<string>()!="final")
            throw new InvalidDataException("Exact private native output required");
        string path=Path.Combine(output,"experiment-plan.json");byte[] bytes=Bytes(plan);
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(bytes);file.Flush(true);}
        if(!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))throw new IOException("Detached scene experiment plan differs");
    }
    internal static byte[] Bytes(Plan plan)=>JsonSerializer.SerializeToUtf8Bytes(plan,new JsonSerializerOptions(JsonSerializerDefaults.Web));
}
