using Confectory.Core;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed record TargetProjectField(string Name, string Type, bool Writable, JsonElement Value,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? EnumId=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? ReferenceSchema=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? ReferenceKind=null);
internal sealed record TargetProjectObject(string Id, TargetProjectField[] Fields);
internal sealed record TargetProjectBaseline(string Name, string SourceAuthority, TargetProjectObject[] Objects, OverlayCompound? Compound = null, ReconstructionInputs? Reconstruction = null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool ReferenceProjection=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool FunctionReferenceProjection=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool TypedDataProjection=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool SchemaDefaultsProjection=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool CompoundPathProjection=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool FixedTypedCreation=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool ActiveSchemaParents=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool NominalAuthoring=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool OptionalSchemaInheritance=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool DynamicCompoundPaths=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool WritableOptionalInheritance=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool KindAuthoring=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool KindAdditive=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool ContractAuthoring=false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? CreatorHash=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool DurableCollaboration=false)
{
    const int MaxBytes = 4 * 1024 * 1024;

    public static bool Valid(string type, JsonElement value) => type switch
    {
        "long" or "float" or "double" => WideNumeric.Valid(type,value),
        "int" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
        "string" => value.ValueKind == JsonValueKind.String,
        SchemaAddTarget.Type => SchemaAddTarget.Shape(value),
        RigAssetCatalog.RigType or RigAssetCatalog.RenderType or RigAssetCatalog.PartType or RigAssetCatalog.VariantType => RigAssetCatalog.Valid(type,value),
        AuthoredSourceTarget.Type => value.ValueKind == JsonValueKind.String && AuthoredSourceTarget.Valid(value.GetString()!),
        "bool" or OverlayCompound.Type => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        _ => CreatedValue.Array(type)&&CreatedValue.TryArray(type,value,out _)
    };

    public static byte[] Import(string sourceRoot, string project, string store, bool compound = false, string? implementation = null, string? cell = null, bool reconstruction = false, bool approved = false, string? approval = null, bool authored = false, bool compoundChildren = false, bool schemaFields = false, bool dynamicFields = false, string? objectSchema = null,string? managedPacks=null,bool managedAuthoring=false)
    {
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceRoot));
        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(store));
        static bool Contains(string root, string path)
        {
            string relative = Path.GetRelativePath(root, path);
            return !Path.IsPathRooted(relative) && relative.Split(Path.DirectorySeparatorChar)[0] != "..";
        }
        if (Contains(source, destination) || Contains(destination, source))
            throw new IOException("Project source and overlay store must be disjoint");

        if ((approved || reconstruction) && (!Contains(source, Path.GetFullPath(project)) ||
            (!approved && Path.GetFullPath(project) != Path.Combine(source, ReconstructionInputs.ProjectFile)) ||
            Contains(source, Path.GetFullPath(Path.GetTempPath()))))
            throw new IOException("Approved root project and disjoint temporary build location required");

        byte[] bytes = OperatingSystem.IsLinux() ? ImportLinux(source, project, implementation, cell, reconstruction, approved, approval, authored, compoundChildren, schemaFields, dynamicFields, objectSchema,managedPacks,managedAuthoring) :
            OperatingSystem.IsWindows() ? ImportWindows(source, project, destination, implementation, cell, reconstruction, approved, approval, authored, compoundChildren, schemaFields, dynamicFields, objectSchema,managedPacks,managedAuthoring) :
            throw new PlatformNotSupportedException();
        if (!compound) return bytes;
        var baseline = JsonSerializer.Deserialize<TargetProjectBaseline>(bytes)!;
        if (baseline.Objects.Any(item => item.Id == OverlayCompound.Id))
            throw new InvalidDataException("Reserved compound fixture identity already registered");
        var fixture = OverlayCompound.Create();
        bytes = JsonSerializer.SerializeToUtf8Bytes(baseline with
        {
            Compound = fixture,
            Objects = [.. baseline.Objects, fixture.Descriptor()]
        });
        if (bytes.Length > MaxBytes) throw new IOException("Overlay baseline exceeds byte limit");
        return bytes;
    }

    internal static byte[] EnrollCreator(byte[] bytes,string hash,bool closedDataOnly=false)
    {
        if(hash.Length!=64||hash.Any(c=>c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("Exact creator enrollment required");
        var baseline=JsonSerializer.Deserialize<TargetProjectBaseline>(bytes)??throw new InvalidDataException("Baseline required");
        // Enrollment is still immutable and follows the host's exact
        // approved admission. Closed data-only collaboration is a
        // separate explicit opt-in, not permission to admit authored code
        // or infer the stricter proof from an arbitrary stored project.
        if(baseline.CreatorHash is not null||baseline.Reconstruction?.Selection is not { } selection||
            (closedDataOnly?selection.Authored||selection.ObjectSchema!=ObjectCreationSpec.DataScope:
                !selection.Authored||!ObjectCreationSpec.Integrated(selection.ObjectSchema)))
            throw new InvalidDataException("New exact approved integrated baseline required");
        var enrolled=JsonSerializer.SerializeToUtf8Bytes(baseline with{CreatorHash=hash,DurableCollaboration=true});
        if(enrolled.Length>MaxBytes)throw new IOException("Enrolled baseline exceeds byte limit");
        return enrolled;
    }

    static string ProjectRelative(string root, string project) => Path.GetRelativePath(root, Path.GetFullPath(project)).Replace(Path.DirectorySeparatorChar, '/');

    [SupportedOSPlatform("linux")]
    static byte[] ImportLinux(string source, string project, string? implementation, string? cell, bool reconstruction, bool approved, string? approval, bool authored, bool compoundChildren, bool schemaFields, bool dynamicFields, string? objectSchema,string? managedPacks,bool managedAuthoring)
    {
        ReconstructionInputs? inputs = null;
        DeclarationInventory Admit(Func<string, byte[]> observe)
        {
            var admitted = approved
                ? ReconstructionInputs.AdmitApproved(ProjectRelative(source, project), implementation, cell, observe, approval, authored, compoundChildren, schemaFields, dynamicFields, objectSchema,managedPacks,managedAuthoring)
                : ReconstructionInputs.Admit(observe);
            inputs = admitted.Inputs;
            return admitted.Inventory;
        }
        using var imported = new ReadOnlyProjectImport(source, project, inspection: true, implementation, cell,
            reconstruction || approved ? Admit : null);
        return Project(imported.Name, imported.Namespace, imported.SourceAuthority,
            imported.ObjectIds.Select(id => imported.ReadObject(id)!).ToArray(), imported.VerifyCurrent, imported.Blueprint, inputs);
    }

    [SupportedOSPlatform("windows")]
    static byte[] ImportWindows(string source, string project, string destination, string? implementation, string? cell, bool reconstruction, bool approved, string? approval, bool authored, bool compoundChildren, bool schemaFields, bool dynamicFields, string? objectSchema,string? managedPacks,bool managedAuthoring)
    {
        using var files = new WindowsProjectSource(source, destination);
        ReconstructionInputs? inputs = null;
        DeclarationInventory inventory;
        if (reconstruction || approved)
        {
            var admitted = approved
                ? ReconstructionInputs.AdmitApproved(ProjectRelative(source, project), implementation, cell, files.Observe, approval, authored, compoundChildren, schemaFields, dynamicFields, objectSchema,managedPacks,managedAuthoring)
                : ReconstructionInputs.Admit(files.Observe);
            inventory = admitted.Inventory;
            inputs = admitted.Inputs;
        }
        else inventory = DeclarationInventory.Read(source, project, files.Observe, implementation, cell);
        files.VerifyCurrent();
        var loaded = LegacyLoadedProject.OpenObserved(Path.GetFullPath(project), files.ReadObserved);
        if (reconstruction || approved) loaded.ValidateForBuild();
        var objects = inventory.ProjectObjects(loaded);
        foreach (string schema in inventory.SchemaIds) _ = loaded.ReadSchema(schema);
        return Project(inventory.Name, loaded.Namespace, files.Authority(inventory.ProjectFile),
            objects.Values.ToArray(), files.VerifyCurrent, inventory.Blueprint, inputs);
    }

    static byte[] Project(string name, string projectNamespace, string authority, LoadedObject[] objects, Action verify, ObservedBlueprint? blueprint, ReconstructionInputs? reconstruction)
    {
        var parents = objects.Select(item => item.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var nominal=reconstruction?.Selection is not null?reconstruction.NominalTypes():null;
        var references=ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema)?reconstruction!.ReferenceFields(includeFunction:true):null;
        var typed=ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema)&&objects.Any(item=>
            item.Parent is not null||item.Fields.Any(field=>field.Cardinality=="multiple"||field.Kind=="compound"||!field.HasValue))?reconstruction!.TypedData():null;
        if(typed is null&&ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema)&&
            reconstruction!.Files.Any(pair=>pair.Key.EndsWith(".celem",StringComparison.OrdinalIgnoreCase)&&
                pair.Value.AsSpan().IndexOf("editorInformationDefaults"u8)>=0))typed=reconstruction.TypedData();
        var creation=reconstruction?.ObjectCreation();
        bool nominalAuthoring=ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema)&&creation is {Pair:true,RemovalProof:false};
        if(typed is null&&nominalAuthoring)typed=reconstruction!.TypedData();
        typed?.EnableDefaults();
        typed?.EnablePaths();
        var managed=ManagedPackScope.Admit(reconstruction);
        var projection = objects.Select(item =>
        {
            bool ownedLeaf = item.Id.StartsWith(projectNamespace + "::", StringComparison.Ordinal) && !parents.Contains(item.Id) &&
                (!ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema)||item.Parent is null);
            var scalar = item.Fields
                .Where(field => field is { Kind: "general", Cardinality: "single", HasValue: true } &&
                    field.Scalar is { } value && !WideNumeric.Type(field.Type)&&Valid(field.Type, value))
                .Select(field => new TargetProjectField(field.Name, field.Type,
                    (ownedLeaf && field.DatumOrigin == item.Id && AdmissibleEdit(field.Type, field.Scalar!.Value))||managed?.Writable(new(item.Id,field.Name))==true,
                    field.Scalar!.Value))
                .ToArray();
            var wide=item.Fields.Where(field=>field is {Kind:"general",Cardinality:"single",HasValue:true}&&WideNumeric.Type(field.Type)&&
                field.Scalar is { } value&&WideNumeric.Transport(field.Type,value) is not null)
                .Select(field=>new TargetProjectField(field.Name,field.Type,
                    ownedLeaf&&field.DatumOrigin==item.Id&&ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema),
                    WideNumeric.Transport(field.Type,field.Scalar!.Value)!.Value));
            var enums=item.Fields.Where(field=>field is {Kind:"enum",Cardinality:"single",HasValue:true}&&
                field.Scalar is { } value&&nominal?.Find(field.Type)?.Contains(value)==true)
                .Select(field=>new TargetProjectField(field.Name,"enum",
                    ownedLeaf&&field.DatumOrigin==item.Id&&nominal!.Writable(new(item.Id,field.Name),field.Type,field.Scalar!.Value),
                    field.Scalar!.Value,field.Type));
            return new TargetProjectObject(item.Id, [..scalar,..wide,..enums,..references?.Fields(item.Id)??[],..typed?.Fields(item.Id)??[]]);
        }).ToArray();
        foreach(var row in reconstruction?.RigAssets()?.Fields()??[])
        {
            int index=Array.FindIndex(projection,item=>item.Id==row.Target.ObjectId);
            if(index<0||projection[index].Fields.Any(field=>field.Name==row.Target.FieldId))throw new InvalidDataException("Native document target collision");
            projection[index]=projection[index] with{Fields=[..projection[index].Fields,row.Field]};
        }
        OverlayCompound? graph = blueprint is null ? null : OverlayCompound.FromProject(blueprint);
        var graphs=reconstruction?.Selection?.ObjectSchema==ObjectCreationSpec.MultiScope
            ? reconstruction.EditableBlueprints().Select(row=>OverlayCompound.FromProject(row.Blueprint)).ToArray()
            : graph is null?[]:new[]{graph};
        var graphIds=graphs.Select(item=>item.ObjectId).ToHashSet(StringComparer.Ordinal);
        foreach(var scope in graphs)
        {
            if (projection.Any(item => item.Id == scope.ObjectId)) throw new InvalidDataException("Blueprint identity conflict");
            var descriptor=scope.Descriptor();
            if(managed?.Owns(scope.ObjectId)==true&&reconstruction?.Selection?.ManagedTopology!=true||scope.Imported?.IsPropertyGraph==true&&PackPaths.Namespace(scope.ObjectId)!=projectNamespace)descriptor=descriptor with{Fields=descriptor.Fields.Select(field=>field with{Writable=false}).ToArray()};
            projection = [.. projection, descriptor];
        }
        foreach (var group in (reconstruction?.AuthoredTargets() ?? []).GroupBy(target => target.Target.ObjectId))
        {
            var fields = group.Select(target => target.Descriptor()).ToArray();
            int index = Array.FindIndex(projection, item => item.Id == group.Key);
            if (index < 0) projection = [.. projection, new TargetProjectObject(group.Key, fields)];
            else if (graphIds.Contains(group.Key))
                projection[index] = projection[index] with { Fields = [.. projection[index].Fields, .. fields] };
            else throw new InvalidDataException("Authored implementation identity conflict");
        }
        foreach (var target in reconstruction?.SchemaAddTargets() ?? [])
        {
            int index = Array.FindIndex(projection, item => item.Id == target.Owner);
            if (index < 0 || projection[index].Fields.Any(field => field.Name == target.Target.FieldId))
                throw new InvalidDataException("Schema addition target identity conflict");
            projection[index] = projection[index] with { Fields = [.. projection[index].Fields, target.Descriptor(reconstruction?.Selection?.DynamicFields == true)] };
        }
        bool fixedTypedCreation=false;
        if (creation is not null)
        {
            if(typed is not null)
            {
                if(nominalAuthoring){creation.EnableNominal(typed);creation.EnableDynamicPaths();}
                else creation.EnableFixed(typed);
                fixedTypedCreation=creation.HasFixed;
            }
            creation.ValidateImportedProjection(projection);
            int index = Array.FindIndex(projection, item => item.Id == creation.Anchor);
            if (index < 0 || projection[index].Fields.Any(field => field.Name == ObjectCreationSpec.Form))
                throw new InvalidDataException("Object creation anchor mismatch");
            projection[index] = projection[index] with { Fields = [.. projection[index].Fields, creation.Descriptor()] };
        }
        if(typed?.HasDefaults==true)projection=[..projection,..typed.DefaultObjects()];
        managed?.VerifyProjection(projection);
        verify();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new TargetProjectBaseline(name, authority, projection, graph, reconstruction,references?.HasFields==true,references?.HasFunctionFields==true,typed?.HasFields==true,typed?.HasDefaults==true,typed?.HasPaths==true,fixedTypedCreation,ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema),nominalAuthoring,ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema),nominalAuthoring,ObjectCreationSpec.Integrated(reconstruction?.Selection?.ObjectSchema),nominalAuthoring,nominalAuthoring,nominalAuthoring));
        if (bytes.Length > MaxBytes) throw new IOException("Overlay baseline exceeds byte limit");
        return bytes;
    }

    internal sealed record GraphScope(OverlayCompound Compound,string? Path);
    internal GraphScope[] Graphs()
    {
        if(Reconstruction?.Selection?.ObjectSchema==ObjectCreationSpec.MultiScope)
        {
            var graphs=Reconstruction.EditableBlueprints().Select(row=>new GraphScope(OverlayCompound.FromProject(row.Blueprint),row.Path)).ToArray();
            var first=graphs.FirstOrDefault()?.Compound;
            // Keep the legacy first-graph member for the original bootstrap
            // contract, but verify it against the authoritative captured inputs.
            if(!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(first),JsonSerializer.SerializeToElement(Compound)))
                throw new InvalidDataException("First Blueprint scope does not match approved project");
            return graphs;
        }
        if(Reconstruction is { } captured)
        {
            string? implementation=captured.Selection is null?ReconstructionInputs.Implementation:captured.Selection.Implementation;
            string? cell=captured.Selection is null?ReconstructionInputs.Cell:captured.Selection.Cell;
            string? path=captured.Selection is null?"graph.json":captured.Selection.GraphPath;
            if(implementation is null)
            {
                if(Compound is not null)throw new InvalidDataException("Unexpected reconstruction graph");
                return [];
            }
            if(Compound?.Imported is not { } imported||Compound.ObjectId!=implementation||Compound.TargetCell!=cell||
                path is null||!captured.Files.TryGetValue(path,out var bytes)||!imported.GraphBytes.AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("Reconstruction graph is not bound to the approved source");
            return [new(Compound,path)];
        }
        return Compound is null?[]:[new(Compound,null)];
    }

    public static bool AdmissibleEdit(string type, JsonElement value) =>
        Valid(type, value) && (type != "string" || value.GetString()!.Length <= 1024);

    public TypedDataCatalog? TypedData()
    {
        var catalog=TypedDataProjection||NominalAuthoring?Reconstruction?.TypedData():null;
        if(SchemaDefaultsProjection)catalog?.EnableDefaults();
        if(CompoundPathProjection)catalog?.EnablePaths();
        catalog?.AdmitMixedScalars(Objects);
        catalog?.EnableOwnedTrees(Reconstruction);
        if(CompoundPathProjection&&catalog?.HasAdmittedPaths!=true)throw new InvalidDataException("Approved compound paths required");
        if(SchemaDefaultsProjection&&catalog?.HasDefaults!=true)throw new InvalidDataException("Approved schema defaults required");
        return catalog;
    }
    public ObjectCreationSpec? ObjectCreation()
    {
        var creation=Reconstruction?.ObjectCreation();
        if(FixedTypedCreation||NominalAuthoring)
        {
            if(creation is null||TypedData() is not { } catalog)throw new InvalidDataException("Captured typed creation required");
            if(NominalAuthoring){creation.EnableNominal(catalog);if(DynamicCompoundPaths)creation.EnableDynamicPaths();}
            else creation.EnableFixed(catalog);
            if(NominalAuthoring&&!creation.NominalAuthoring)throw new InvalidDataException("Captured nominal authoring proof missing");
            if(FixedTypedCreation&&!creation.HasFixed)throw new InvalidDataException("Fixed typed creation proof missing");
        }
        if(Reconstruction?.Selection is {Authored:false,ObjectSchema:ObjectCreationSpec.DataScope})
        {
            if(creation is null)throw new InvalidDataException("Missing closed lifetime proof");
            creation.EnableReferenceLifetime(Reconstruction,Objects,TypedData());
        }
        return creation;
    }
    public ReferenceFieldCatalog? ReferenceFields()=>ReferenceProjection?Reconstruction?.ReferenceFields(FunctionReferenceProjection):null;
    public static bool AdmissibleEdit(TargetProjectField field,JsonElement value,NominalTypeCatalog? nominal,RevisionTarget target,ReferenceFieldCatalog? references,WidgetLayouts? widgets=null)=>
        field.Type=="string"&&widgets?.IOTrack(target)==true?widgets.CaptionBudget(value):
        field.Type==ReferenceFieldCatalog.Type?field.ReferenceSchema is not null&&references?.Valid(target,value,widgets)==true:
        field.EnumId is { } id?field.Type=="enum"&&nominal?.Valid(id,value)==true:AdmissibleEdit(field.Type,value);

    public static (TargetProjectBaseline Baseline, string SchemaIdentity, Action Verify) Open(
        TargetJournalDirectory directory, byte[]? imported) => Open(directory,imported,out _);
    public static (TargetProjectBaseline Baseline, string SchemaIdentity, Action Verify) Open(
        TargetJournalDirectory directory,byte[]? imported,out byte[] bytes)
    {
        var captured=directory.OpenBaseline(imported);
        bytes=captured.Bytes;var verify=captured.Verify;
        if (imported is not null && !bytes.AsSpan().SequenceEqual(imported))
            throw new IOException("Overlay baseline verification failed");
        var baseline = JsonSerializer.Deserialize<TargetProjectBaseline>(bytes) ??
            throw new InvalidDataException("Missing overlay baseline");
        if(baseline.CreatorHash is { } creator&&(creator.Length!=64||creator.Any(c=>c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
            throw new InvalidDataException("Invalid immutable creator enrollment");
        if(baseline.DurableCollaboration&&baseline.CreatorHash is null)throw new InvalidDataException("Collaboration requires creator enrollment");
        baseline.Reconstruction?.VerifySources();
        var managed=ManagedPackScope.Admit(baseline.Reconstruction);
        managed?.VerifyProjection(baseline.Objects);
        RigAssetCatalog.VerifyProjection(baseline.Reconstruction?.RigAssets(),baseline.Objects);
        if(baseline.Reconstruction?.Selection is not null)baseline.Reconstruction.NominalTypes().VerifyProjection(baseline.Objects);
        else if(baseline.Objects.Any(item=>item.Fields.Any(field=>field.Type=="enum"||field.EnumId is not null)))
            throw new InvalidDataException("Enum projection requires approved captured contracts");
        if(baseline.FunctionReferenceProjection&&!baseline.ReferenceProjection)
            throw new InvalidDataException("Function references require admitted reference projection");
        if(baseline.ReferenceProjection)
        {
            var references=baseline.ReferenceFields();
            if(references is null||!references.HasFields||references.HasFunctionFields!=baseline.FunctionReferenceProjection)throw new InvalidDataException("Approved reference projection required");
            references.VerifyProjection(baseline.Objects);
        }
        else if(baseline.Objects.Any(item=>item.Fields.Any(f=>f.Type==ReferenceFieldCatalog.Type||f.ReferenceSchema is not null||f.ReferenceKind is not null)))
            throw new InvalidDataException("Reference projection requires an admitted reference catalog");
        if(baseline.TypedDataProjection)
        {
            var typed=baseline.TypedData();
            if(typed is null||!typed.HasFields)throw new InvalidDataException("Approved typed data projection required");
            typed.VerifyProjection(baseline.Objects);
        }
        else if(baseline.Objects.Any(item=>item.Fields.Any(field=>field.Type==TypedDataCatalog.Type||field.Name.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal))))
            throw new InvalidDataException("Typed data projection requires admitted contract");
        var graphs=baseline.Graphs();
        var graphIds=graphs.Select(row=>row.Compound.ObjectId).ToHashSet(StringComparer.Ordinal);
        if(graphIds.Count!=graphs.Length)throw new InvalidDataException("Duplicate Blueprint scope");
        foreach(var scope in graphs)
        {
            var compound=scope.Compound;
            compound.Verify();
            var descriptor = baseline.Objects.Single(item => item.Id == compound.ObjectId);
            var fields = descriptor.Fields.Where(field => field.Type != AuthoredSourceTarget.Type).ToArray();
            if (fields is not [var field] || field.Name != compound.TargetCell ||
                (compound.Plain?field.Type!="string"||field.Writable||field.Value.ValueKind!=JsonValueKind.String||field.Value.GetString()!="native":
                field.Type != OverlayCompound.Type || field.Writable==(managed?.Owns(compound.ObjectId)==true&&baseline.Reconstruction?.Selection?.ManagedTopology!=true) || field.Value.ValueKind != JsonValueKind.True))
                throw new InvalidDataException("Compound baseline descriptor mismatch");
        }
        if(baseline.Objects.Any(item=>!graphIds.Contains(item.Id)&&item.Fields.Any(field=>field.Type==OverlayCompound.Type)))
            throw new InvalidDataException("Missing compound baseline");
        var expected = (baseline.Reconstruction?.AuthoredTargets() ?? []).ToDictionary(target => target.Target);
        var actual = baseline.Objects.SelectMany(item => item.Fields.Where(field => field.Type == AuthoredSourceTarget.Type)
            .Select(field => (Target: new RevisionTarget(item.Id, field.Name), Field: field))).ToDictionary(pair => pair.Target, pair => pair.Field);
        if (expected.Count != actual.Count || expected.Any(pair => !actual.TryGetValue(pair.Key, out var field) ||
            !field.Writable || field.Value.ValueKind != JsonValueKind.String || field.Value.GetString() != pair.Value.Text))
            throw new InvalidDataException("Authored source descriptors do not match approved targets");
        var schemas = (baseline.Reconstruction?.SchemaAddTargets() ?? []).ToDictionary(target => target.Target);
        string schemaType = baseline.Reconstruction?.Selection?.DynamicFields == true ? SchemaAddTarget.CreateType : SchemaAddTarget.Type;
        var schemaFields = baseline.Objects.SelectMany(item => item.Fields.Where(field => field.Type is SchemaAddTarget.Type or SchemaAddTarget.CreateType)
            .Select(field => (Target: new RevisionTarget(item.Id, field.Name), Field: field))).ToDictionary(pair => pair.Target, pair => pair.Field);
        if (schemas.Count != schemaFields.Count || schemas.Any(pair => !schemaFields.TryGetValue(pair.Key, out var field) ||
            !field.Writable || field.Type != schemaType || field.Value.ValueKind != JsonValueKind.Null))
            throw new InvalidDataException("Schema addition descriptors do not match approved targets");
        var creation = baseline.ObjectCreation();
        creation?.ValidateImportedProjection(baseline.Objects);
        var forms = baseline.Objects.SelectMany(item => item.Fields.Where(field => field.Type == ObjectCreationSpec.Type)
            .Select(field => (item.Id, Field: field))).ToArray();
        if (creation is null ? forms.Length != 0 : forms is not [var form] || form.Id != creation.Anchor ||
            form.Field.Name != ObjectCreationSpec.Form || !form.Field.Writable ||
            !JsonElement.DeepEquals(form.Field.Value, creation.Descriptor().Value))
            throw new InvalidDataException("Object creation descriptor mismatch");
        return (baseline, "project-overlay-v1/" + Convert.ToHexString(SHA256.HashData(bytes)), verify);
    }
}
