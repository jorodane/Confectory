using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;
using NativeTree=TypedDataCatalog.OwnedTreeAuthoring.NativeMaterialization;

// Explicit Build only. Use the original registered per-property schema
// paths, exact marker, native field/data statements and actual registry.
// No original project path is writable in this operation.
internal static class OwnedTreeMaterializer
{
    static string Local(string id)=>id[(PackPaths.Namespace(id).Length+2)..];
    static string Relative(string id)=>"elements/"+Local(id)+".celem";

    // These are the same native statements used by the original owner
    // editor. The admitted profile excludes unrelated executable clauses.
    static string Format(Element element)
    {
        if(element.Kind is not ("schema" or "object")||element.Parent is not null||element.Modules.Count!=0||element.Includes.Count!=0||
            element.Provides.Count!=0||element.Requires.Count!=0||element.Defaults.Count!=0||element.Contains.Count!=0||
            element.Imports.Count!=0||element.Bodies.Count!=0||element.Options.Count!=0)
            throw new InvalidDataException("Exact native owned declaration profile required");
        string text=$"{element.Kind} {element.Id} {{\n";
        if(element.DescriptionPresent)text+="description "+JsonSerializer.Serialize(element.Description)+";\n";
        foreach(var use in element.Uses)text+=$"use {use.Kind} {use.Id};\n";
        text+=SchemaContracts.FormatDeclarations(element);
        foreach(var datum in element.Values)text+=$"value {datum.Key} = {datum.Value.Value.GetRawText()};\n";
        return text+"}\n";
    }
    static string Merge(string original,Element candidate)=>DeclarationTextMerge.Merge(original,Format(candidate),original,Format);
    public static bool CanRewriteSchema(string original,Element element)
    {
        var empty=new Parser(Format(element),"<owned-schema-proof>").ParseElement();
        empty.Fields.Clear();
        foreach(var key in empty.Values.Keys.Where(key=>key!=OwnedInformationIdentity.Marker).ToArray())empty.Values.Remove(key);
        _=Merge(original,empty);return true;
    }
    public static bool CanRewriteOwner(string original,Element owner,string key,string property)
    {
        var copy=new Parser(Format(owner),"<owned-owner-proof>").ParseElement();
        copy.Uses.RemoveAll(edge=>edge.Kind=="schema"&&edge.Id==property);copy.Data.Remove(key);
        _=Merge(original,copy);return true;
    }
    public static void Materialize(string manifest,Dictionary<string,byte[]> files,NativeTree[] trees)
    {
        if(trees.Length==0)return;
        string root=Path.GetDirectoryName(manifest)!;
        byte[] initial=files[manifest];string project=LegacyRead.Decode(initial);
        var registry=new Parser(project,manifest).ParseManifest();
        foreach(var tree in trees)
        foreach(var schema in tree.Schemas)
        {
            string local=Local(schema.Id),relative=Relative(schema.Id),path=Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar));
            if(PackPaths.Namespace(schema.Id)!=registry.Namespace||
                OwnedInformationIdentity.Read(schema) is not { } address||address.Owner!=tree.Owner)
                throw new InvalidDataException("Owned declaration registration collision");
            if(tree.CapturedSchemas.Contains(schema.Id,StringComparer.Ordinal))
            {
                if(!registry.Elements.TryGetValue(local,out var locator)||locator.Kind!="schema"||locator.Path!=relative||!files.TryGetValue(path,out var bytes))
                    throw new InvalidDataException("Exact captured owned schema registration missing");
                string original=LegacyRead.Decode(bytes);
                var before=new Parser(original,path).ParseElement();
                if(!OwnedInformationIdentity.Matches(before,address.Owner,address.Path))throw new InvalidDataException("Captured owned schema identity differs");
                string edited=Merge(original,schema);
                if(!SameSchema(schema,new Parser(edited,path).ParseElement()))throw new InvalidDataException("Native owned schema edit differs");
                Store(path,LegacyRead.Encode(edited,LegacyRead.HasBom(bytes)));
                continue;
            }
            if(registry.Elements.ContainsKey(local)||files.ContainsKey(path))throw new InvalidDataException("Owned declaration registration collision");
            string text=Format(schema);
            var exact=new Parser(text,path).ParseElement();
            if(!SameSchema(schema,exact))throw new InvalidDataException("Native owned schema reconstruction differs");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            byte[] created=LegacyRead.Encode(text,false);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(created);
            files.Add(path,created);
            project=LegacyDirectDataEdit.InsertStatement(project,$"element {local} schema {JsonSerializer.Serialize(relative)};");
            registry=new Parser(project,manifest).ParseManifest();
        }
        Store(manifest,LegacyRead.Encode(project,LegacyRead.HasBom(initial)));
        foreach(var tree in trees.Where(row=>row.Captured||row.Value is not null))
        {
            if(!registry.Elements.TryGetValue(Local(tree.Owner),out var locator)||locator.Kind!="object")throw new InvalidDataException("Owned owner registration missing");
            string path=Path.GetFullPath(Path.Combine(root,locator.Path));byte[] original=files[path];string text=LegacyRead.Decode(original);
            var before=new Parser(text,path).ParseElement();
            bool attached=before.Uses.Any(edge=>edge.Id==tree.PropertySchema&&edge.Kind=="schema"&&edge.Origin==tree.Owner);
            if(before.Id!=tree.Owner||before.Kind!="object"||before.Parent is not null||
                tree.Captured!=attached||tree.Captured!=before.Data.ContainsKey(tree.Key))
                throw new InvalidDataException("Owned owner field collision or captured attachment missing");
            var wanted=new Parser(Format(before),"<owned-owner>").ParseElement();
            wanted.Uses.RemoveAll(edge=>edge.Kind=="schema"&&edge.Id==tree.PropertySchema);wanted.Data.Remove(tree.Key);
            if(tree.Value is { } value)
            {
                if(attached)wanted.Uses=before.Uses.ToList();
                else wanted.Uses.Add(new(tree.PropertySchema,new(),tree.Owner,"schema"));
                wanted.Data[tree.Key]=SchemaContracts.FromTransport(value,tree.Owner);
            }
            string edited=Merge(text,wanted);
            var after=new Parser(edited,path).ParseElement();
            if(after.Id!=wanted.Id||after.Uses.Count!=wanted.Uses.Count||after.Data.Count!=wanted.Data.Count||
                !wanted.Uses.All(edge=>after.Uses.Any(next=>next.Id==edge.Id&&next.Kind==edge.Kind&&next.Origin==edge.Origin))||
                !wanted.Data.All(row=>after.Data.TryGetValue(row.Key,out var datum)&&LegacyTypedDataEdit.Same(row.Value,datum)))
                throw new InvalidDataException("Owned owner reconstruction differs");
            Store(path,LegacyRead.Encode(edited,LegacyRead.HasBom(original)));
        }
        void Store(string path,byte[] bytes)
        {
            if(!files[path].AsSpan().SequenceEqual(bytes)){File.WriteAllBytes(path,bytes);files[path]=bytes;}
        }
    }
    static bool SameSchema(Element expected,Element actual)=>expected.Id==actual.Id&&actual.Kind=="schema"&&actual.Parent is null&&
        expected.Description==actual.Description&&expected.DescriptionPresent==actual.DescriptionPresent&&
        expected.Values.Count==actual.Values.Count&&expected.Values.All(row=>actual.Values.TryGetValue(row.Key,out var metadata)&&JsonElement.DeepEquals(row.Value.Value,metadata.Value))&&
        OwnedInformationIdentity.Read(expected) is { } address&&OwnedInformationIdentity.Matches(actual,address.Owner,address.Path)&&
        expected.Fields.Count==actual.Fields.Count&&expected.Fields.All(row=>actual.Fields.TryGetValue(row.Key,out var field)&&
            field.Type==row.Value.Type&&field.Kind==row.Value.Kind&&field.Cardinality==row.Value.Cardinality&&field.Origin==actual.Id);
    public static void Verify(Registry registry,NativeTree[] trees)
    {
        foreach(var tree in trees)
        {
            foreach(var schema in tree.Schemas)
            {
                if(!SameSchema(schema,registry.Get(schema.Id,"schema"))||
                    !registry.Project.Elements.TryGetValue(Local(schema.Id),out var locator)||locator.Path!=Relative(schema.Id))
                    throw new InvalidDataException("Reopened owned schema identity or contract differs");
            }
            var owner=registry.Get(tree.Owner,"object");
            if(tree.Value is { } value)
            {
                if(!owner.Uses.Any(edge=>edge.Id==tree.PropertySchema&&edge.Kind=="schema"&&edge.Origin==tree.Owner)||
                    !owner.Data.TryGetValue(tree.Key,out var actual)||actual.Origin!=tree.Owner||
                    !LegacyTypedDataEdit.Same(actual,SchemaContracts.FromTransport(value,tree.Owner)))
                    throw new InvalidDataException("Reopened owned data differs");
                _=SchemaContracts.Validate(registry,owner.Id);
            }
            else if(owner.Uses.Any(edge=>edge.Id==tree.PropertySchema)||owner.Data.ContainsKey(tree.Key))
                throw new InvalidDataException("Retired owned property still attached");
        }
    }
}
