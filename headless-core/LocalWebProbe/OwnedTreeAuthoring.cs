using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class TypedDataCatalog
{
    public OwnedTreeAuthoring? OwnedTrees{get;private set;}
    bool ownedTreesPrepared;
    internal void EnableOwnedTrees(ReconstructionInputs? inputs)
    {
        if(ownedTreesPrepared)return;
        ownedTreesPrepared=true;
        if(inputs?.Selection is {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope})
            OwnedTrees=OwnedTreeAuthoring.Admit(this,inputs);
    }

    // The original owned-nested-v1 schema identities are native
    // declarations. A structural receipt is a bounded exact candidate of
    // those declarations and all changed native data targets, not a
    // separate document or an alternate persistence layer.
    internal sealed class OwnedTreeAuthoring
    {
        public const string Form="$owned-tree-form",FormType="owned-tree-form",MarkerPrefix="$owned-tree:",DataPrefix="$owned-data:",LeafPrefix="$owned-leaf:";
        public sealed record Node(string Kind,string Cardinality,string Type,Dictionary<string,Node>? Fields);
        public sealed record RootView(string Key,long Version,bool Active,Node? Definition,string? Value,bool Undo,string[] Targets);
        sealed record DataEntry(Entry Entry,PathMember? Member);
        sealed record Snapshot(Node Definition,JsonElement Value,DataEntry[] Entries,Dictionary<string,Element> Schemas);
        sealed record Root(string Owner,string Key,long Version,Snapshot? Active,Snapshot? Inverse,bool CanUndo,Dictionary<RevisionTarget,long> UndoBasis,Dictionary<string,Element> Archive);
        sealed record Prepared(Root Next,RevisionChange[] Changes);
        public sealed record NativeMaterialization(string Owner,string Key,string PropertySchema,Element[] Schemas,JsonElement? Value,string[] CapturedSchemas,bool Captured);
        readonly TypedDataCatalog data;
        readonly Registry registry;
        readonly HashSet<string> owners=new(StringComparer.Ordinal);
        readonly Dictionary<string,HashSet<string>> originalFields=new(StringComparer.Ordinal);
        readonly Dictionary<string,string[]> originalSchemas=new(StringComparer.Ordinal);
        readonly HashSet<RevisionTarget> capturedRoots=[],materializedValues=[];
        readonly HashSet<string> capturedSchemaIds=new(StringComparer.Ordinal);
        readonly HashSet<string> protectedDeclarations=new(StringComparer.Ordinal);
        readonly Dictionary<RevisionTarget,Root> roots=[];
        readonly Dictionary<string,HashSet<RevisionTarget>> ownerMarkers=new(StringComparer.Ordinal);
        readonly HashSet<RevisionTarget> activeValues=[],knownValues=[];
        readonly HashSet<string> originalPaths;
        bool structuralProof=true;
        (Guid Id,Prepared Plan)? prepared;
        static readonly Regex KeyPattern=new(@"\A[A-Za-z_][A-Za-z_0-9]{0,63}\z",RegexOptions.CultureInvariant);
        static readonly HashSet<string> PrimitiveTypes=new(["int","long","bool","string","float","double"],StringComparer.Ordinal);
        OwnedTreeAuthoring(TypedDataCatalog data,ReconstructionInputs inputs)
        {
            this.data=data;registry=data.registry;
            originalPaths=inputs.Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        public static OwnedTreeAuthoring? Admit(TypedDataCatalog data,ReconstructionInputs inputs)
        {
            var proof=new ClosedContractProof(inputs);
            if(!proof.Enabled)return null;
            var result=new OwnedTreeAuthoring(data,inputs);
            // Admit only exact owner-specific native schema declarations
            // and their complete direct source closure. Existing unmarked
            // shared/named or opaque ABI types remain on ordinary data edit.
            var declarations=data.capturedIds.Select(id=>data.registry.Get(id)).ToArray();
            var ns=data.registry.Project.Namespace;
            string dir=DeclarationInventory.DirectoryPart(inputs.Selection!.Project);
            foreach(var owner in declarations.Where(e=>e.Kind=="object"&&PackPaths.Namespace(e.Id)==ns&&e.Parent is null&&
                e.Uses.Count is >=1 and <=16&&e.Uses.All(use=>use.Kind=="schema"&&use.Origin==e.Id)&&
                e.Modules.Count==0&&e.Provides.Count==0&&e.Includes.Count==0&&e.Contains.Count==0&&e.Values.Count==0&&e.Options.Count==0))
            {
                if(declarations.Any(other=>other.Id!=owner.Id&&ObjectCreationSpec.References(other,owner.Id)))continue;
                try
                {
                    var sources=owner.Uses.Select(use=>data.registry.Get(use.Id,"schema")).ToArray();
                    var ordinary=new HashSet<string>(StringComparer.Ordinal);
                    var initial=new List<Root>();var seen=new HashSet<string>(StringComparer.Ordinal);
                    if(sources.DistinctBy(schema=>schema.Id).Count()!=sources.Length||sources.Any(schema=>PackPaths.Namespace(schema.Id)!=ns||schema.Parent is not null))continue;
                    bool valid=true;
                    foreach(var schema in sources)
                    {
                        if(!proof.AllowsKnownSchemaUses(schema.Id,1)||declarations.Any(other=>other.Id!=owner.Id&&ObjectCreationSpec.References(other,schema.Id)))
                        {valid=false;break;}
                        if(OwnedInformationIdentity.Read(schema) is { } address&&address.Owner==owner.Id&&
                            address.Path is ["$properties",var key]&&KeyPattern.IsMatch(key)&&schema.Fields.Count==1&&schema.Fields.ContainsKey(key))
                        {
                            var imported=result.CaptureRoot(owner,schema,key,declarations,proof,inputs,dir);
                            if(imported is null||!seen.Add(key)){valid=false;break;}
                            initial.Add(imported);continue;
                        }
                        // Ordinary existing source is never reinterpreted
                        // as owned solely because a child marker exists.
                        if(schema.Values.Count!=0||schema.Fields.Values.Any(field=>field.Kind!="general"||field.Cardinality!="single"||!PrimitiveTypes.Contains(field.Type))||
                            schema.Fields.Keys.Any(key=>!seen.Add(key)))
                        {valid=false;break;}
                        ordinary.UnionWith(schema.Fields.Keys);
                    }
                    if(!valid||owner.Data.Keys.Any(key=>!seen.Contains(key)))continue;
                    result.owners.Add(owner.Id);result.originalFields.Add(owner.Id,ordinary);
                    result.originalSchemas.Add(owner.Id,sources.Select(schema=>schema.Id).ToArray());
                    foreach(var root in initial)
                    {
                        var marker=new RevisionTarget(owner.Id,MarkerPrefix+root.Key);
                        result.roots.Add(marker,root);result.capturedRoots.Add(marker);
                        if(!result.ownerMarkers.TryGetValue(owner.Id,out var markers))result.ownerMarkers.Add(owner.Id,markers=[]);
                        markers.Add(marker);
                        foreach(var entry in root.Active!.Entries)
                        {result.activeValues.Add(entry.Entry.Target);result.knownValues.Add(entry.Entry.Target);}
                        result.capturedSchemaIds.UnionWith(root.Archive.Keys);
                    }
                }
                catch(Exception error)when(error is BuildError or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or JsonException){continue;}
            }
            return result.owners.Count==0?null:result;
        }
        Root? CaptureRoot(Element owner,Element property,string key,Element[] declarations,ClosedContractProof proof,ReconstructionInputs inputs,string dir)
        {
            var defs=new Dictionary<string,Element>(StringComparer.Ordinal);int budget=0;
            bool ExactSchema(Element schema,string[] path,string parent)
            {
                if(defs.Count>=24||!OwnedInformationIdentity.Matches(schema,owner.Id,path)||
                    !registry.Project.Elements.TryGetValue(schema.Id[(registry.Project.Namespace.Length+2)..],out var locator)||
                    locator.Kind!="schema"||locator.Path!=Relative(schema.Id)||
                    !proof.AllowsKnownSchemaUses(schema.Id,1)||
                    declarations.Any(other=>other.Id!=parent&&ObjectCreationSpec.References(other,schema.Id))||
                    schema.Modules.Count!=0||schema.Includes.Count!=0||schema.Uses.Count!=0||schema.Contains.Count!=0||schema.Requires.Count!=0||
                    schema.Defaults.Count!=0||schema.Provides.Count!=0||schema.Data.Count!=0||schema.Imports.Count!=0||schema.Bodies.Count!=0||schema.Options.Count!=0||
                    schema.Values.Any(row=>row.Key!=OwnedInformationIdentity.Marker&&!DisplayField(row.Key,schema.Fields.Keys))||
                    !defs.TryAdd(schema.Id,schema))return false;
                string relative=DeclarationInventory.OwnedRelative(dir,locator.Path,".celem");
                if(!inputs.Files.TryGetValue(relative,out var bytes))return false;
                // Every affected captured clause must be replaceable without
                // destroying inline raw annotations. This proof is run once
                // on admitted bytes; every explicit Build uses the existing
                // native statement merge, preserving outside trivia.
                return OwnedTreeMaterializer.CanRewriteSchema(LegacyRead.Decode(bytes),schema);
            }
            Node? Walk(SchemaField field,string[] path,string parent,int depth)
            {
                if(depth>8||++budget>64||field.Origin!=parent||field.Cardinality is not ("single" or "multiple"))return null;
                if(field.Kind=="general")return PrimitiveTypes.Contains(field.Type)?new("general",field.Cardinality,field.Type,null):null;
                if(field.Kind!="compound"||field.Type!=OwnedInformationIdentity.ChildId(owner.Id,path))return null;
                var child=registry.Get(field.Type,"schema");
                if(!ExactSchema(child,path,parent)||child.Fields.Count is <1 or >16||child.Fields.Keys.Any(name=>!KeyPattern.IsMatch(name)))return null;
                var fields=new Dictionary<string,Node>(StringComparer.Ordinal);
                foreach(var row in child.Fields)
                {
                    if(Walk(row.Value,[..path,row.Key],child.Id,depth+1) is not { } node)return null;
                    fields.Add(row.Key,node);
                }
                return new("owned",field.Cardinality,"",fields);
            }
            if(!ExactSchema(property,["$properties",key],owner.Id)||
                Walk(property.Fields[key],[key],property.Id,0) is not {Kind:"owned"} definition||
                !data.entries.TryGetValue(new(owner.Id,Prefix+key),out var root)||root.RawRoot||root.CanInherit||
                !root.Descriptor.Writable||Native(root.Descriptor.Value) is not { } value||!Complete(definition,value))return null;
            var ownerLocator=registry.Project.Elements[owner.Id[(registry.Project.Namespace.Length+2)..]];
            if(!inputs.Files.TryGetValue(DeclarationInventory.OwnedRelative(dir,ownerLocator.Path,".celem"),out var ownerBytes)||
                !OwnedTreeMaterializer.CanRewriteOwner(LegacyRead.Decode(ownerBytes),owner,key,property.Id))return null;
            var values=new List<DataEntry>{new(root,null)};
            foreach(var target in data.groups.GetValueOrDefault(root.Target)??[])
                values.Add(new(data.entries[target],data.paths[target]));
            if(root.Contract is {Kind:"compound",Cardinality:"single"}&&values.Count<=1)return null;
            return new(owner.Id,key,0,new(definition,value,values.ToArray(),defs),null,false,[],defs);
        }
        static bool DisplayField(string key,IEnumerable<string> fields)=>
            fields.Any(name=>key=="editorFieldIcon_"+name||key=="editorFieldName_"+name);
        public bool HasOwner(string id)=>owners.Contains(id);
        public bool CanStructure(string id)=>structuralProof&&HasOwner(id);
        public static bool Special(RevisionTarget target)=>target.FieldId.StartsWith(MarkerPrefix,StringComparison.Ordinal)||
            target.FieldId.StartsWith(DataPrefix,StringComparison.Ordinal)||target.FieldId.StartsWith(LeafPrefix,StringComparison.Ordinal);
        public string? Marker(RevisionTarget target)
        {
            if(!HasOwner(target.ObjectId)||!target.FieldId.StartsWith(MarkerPrefix,StringComparison.Ordinal))return null;
            string key=target.FieldId[MarkerPrefix.Length..];
            return KeyPattern.IsMatch(key)&&!originalFields[target.ObjectId].Contains(key)?key:null;
        }
        public bool IsValue(RevisionTarget t)=>activeValues.Contains(t);
        public bool IsKnown(RevisionTarget t)=>knownValues.Contains(t);
        public bool IsStructure(RevisionCommit c)=>Marker(c.Changes[0].Target) is not null;
        public bool Handles(RevisionCommit c)=>c.Changes.Any(change=>Special(change.Target)||Materialized(change.Target));
        public bool Materialized(RevisionTarget t)=>materializedValues.Contains(t);
        public bool BlocksPrivateDisplay(RevisionTarget t)=>protectedDeclarations.Contains(t.ObjectId)&&data.ownedDefinitions.PrivateType(t.ObjectId);
        // The baseline object/schema lifecycle indexes do not yet include
        // this new attachment. Never accept an independent structural
        // receipt which would retire, grow/reuse, or otherwise replace its
        // owner/source closure. Unrelated declarations remain editable.
        public bool AllowsIndependent(RevisionCommit commit,ObjectCreationSpec? objects,NativePresentation? presentation)
        {
            if(Handles(commit)||protectedDeclarations.Count==0)return true;
            foreach(var change in commit.Changes)
            {
                if(objects?.MarkerName(change.Target) is { } key&&protectedDeclarations.Contains(objects.SchemaFor(key)))return false;
                if(BlocksPrivateDisplay(change.Target)&&presentation?.Target(change.Target)==true)return false;
                if(protectedDeclarations.Contains(change.Target.ObjectId)&&!data.MixedScalar(change.Target)&&!IsValue(change.Target)&&
                    presentation?.Target(change.Target)!=true&&change.Target.FieldId is not (SemanticDeclarationCreation.Description or SemanticDeclarationCreation.Group))
                    return false;
            }
            return true;
        }

        public bool CanWrite(RevisionTarget t)=>IsValue(t)||CanStructure(t.ObjectId)&&Marker(t) is not null;
        public bool Shape(RevisionTarget target,JsonElement value)
        {
            if(Marker(target) is not null)return value.ValueKind==JsonValueKind.Object&&value.GetRawText().Length<=65536;
            return HasOwner(target.ObjectId)&&(IsKnown(target)||target.FieldId.StartsWith(DataPrefix,StringComparison.Ordinal)||target.FieldId.StartsWith(LeafPrefix,StringComparison.Ordinal))&&
                target.FieldId.Length<=256&&TypedDataCatalog.Shape(value)&&Local(value)&&Text(value) is {Length:>0 and <=MaxText};
        }
        static bool SameShape(SchemaField a,SchemaField b)=>a.Kind==b.Kind&&a.Type==b.Type&&a.Cardinality==b.Cardinality&&a.Origin==b.Origin;
        static string PropertyId(string owner,string key)=>OwnedInformationIdentity.ChildId(owner,["$properties",key]);
        static string Relative(string id)=>"elements/"+id[(PackPaths.Namespace(id).Length+2)..]+".celem";
        static JsonElement J<T>(T value)=>JsonSerializer.SerializeToElement(value,JsonData.Options);
        static bool Exact(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object&&
            value.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(keys.Order(StringComparer.Ordinal));
        static bool ReadNode(JsonElement value,out Node node,int depth,ref int budget)
        {
            node=null!;
            if(depth>8||++budget>64||!Exact(value,"kind","cardinality","type","fields")||
                value.GetProperty("kind").ValueKind!=JsonValueKind.String||value.GetProperty("cardinality").ValueKind!=JsonValueKind.String||
                value.GetProperty("type").ValueKind!=JsonValueKind.String)return false;
            string kind=value.GetProperty("kind").GetString()!,card=value.GetProperty("cardinality").GetString()!,type=value.GetProperty("type").GetString()!;
            if(card is not ("single" or "multiple"))return false;
            var fields=value.GetProperty("fields");
            if(kind=="general")
            {
                if(!PrimitiveTypes.Contains(type)||fields.ValueKind!=JsonValueKind.Null)return false;
                node=new(kind,card,type,null);return true;
            }
            if(kind!="owned"||type!=""||fields.ValueKind!=JsonValueKind.Object)return false;
            var children=new Dictionary<string,Node>(StringComparer.Ordinal);
            foreach(var row in fields.EnumerateObject())
                if(!KeyPattern.IsMatch(row.Name)||!ReadNode(row.Value,out var child,depth+1,ref budget)||!children.TryAdd(row.Name,child))return false;
            if(children.Count is <1 or >16)return false;
            node=new(kind,card,type,children);return true;
        }
        static bool EqualNode(Node first,Node second)=>JsonElement.DeepEquals(J(first),J(second));
        static bool Complete(Node node,JsonElement value)
        {
            if(node.Cardinality=="multiple")return value.ValueKind==JsonValueKind.Array&&value.GetArrayLength()<=64&&
                value.EnumerateArray().All(item=>Complete(node with{Cardinality="single"},item));
            return node.Kind=="owned"?value.ValueKind==JsonValueKind.Object&&
                value.EnumerateObject().Count()==node.Fields!.Count&&node.Fields.All(row=>value.TryGetProperty(row.Key,out var member)&&Complete(row.Value,member)):
                value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False;
        }
        // A structure edit cannot be used to rewrite an unaffected native
        // sibling. Removing/resetting an existing contract requires the
        // explicit native reset intent; arrays have no positional IDs.
        static bool Preserve(Node before,Node after,JsonElement old,JsonElement next,bool reset)
        {
            if(before.Kind!=after.Kind||before.Type!=after.Type||before.Cardinality!=after.Cardinality)return reset;
            if(before.Kind!="owned")return JsonElement.DeepEquals(old,next);
            if(before.Cardinality=="multiple")return EqualNode(before,after)?JsonElement.DeepEquals(old,next):reset;
            return before.Fields!.All(row=>after.Fields!.TryGetValue(row.Key,out var retained)?
                old.TryGetProperty(row.Key,out var a)&&next.TryGetProperty(row.Key,out var b)&&Preserve(row.Value,retained,a,b,reset):reset);
        }
        static Element Schema(string id,string owner,string[] path)
        {
            var schema=new Element{Id=id,Kind="schema",Description=""};
            schema.Values.Add(OwnedInformationIdentity.Marker,new(J(OwnedInformationIdentity.Tag(owner,path)),id,new()));
            return schema;
        }
        static Dictionary<string,Element> Definitions(string owner,string key,Node definition)
        {
            var result=new Dictionary<string,Element>(StringComparer.Ordinal);
            var root=Schema(PropertyId(owner,key),owner,["$properties",key]);result.Add(root.Id,root);
            Field(root,key,definition,[key]);return result;
            void Field(Element container,string name,Node node,string[] path)
            {
                string kind=node.Kind=="owned"?"compound":"general",type=node.Type;
                if(kind=="compound")
                {
                    type=OwnedInformationIdentity.ChildId(owner,path);
                    var child=Schema(type,owner,path);
                    result.Add(type,child);
                    foreach(var row in node.Fields!)Field(child,row.Key,row.Value,[..path,row.Key]);
                }
                container.Fields.Add(name,new(node.Cardinality,kind,type,container.Id,new()));
            }
        }
        // Stage only this bounded tree in the existing captured-byte native
        // registry, verify actual types/data, then restore it on every
        // path. No project file access or compilation takes place.
        Snapshot? PrepareSnapshot(Root? prior,string owner,string key,long version,Node definition,JsonElement value,Snapshot? inverse,Func<RevisionTarget,RevisionValue?> get)
        {
            if(!Complete(definition,value)||value.GetRawText().Length>MaxText)return null;
            var defs=Definitions(owner,key,definition);
            if(defs.Count>24)return null;
            // Names/icons remain associated with the exact retained native
            // member key. Undo reuses the inverse snapshot, not a freshly
            // invented default. New unrelated members inherit no metadata.
            foreach(var schema in defs.Values)
            {
                var old=(inverse??prior?.Active)?.Schemas.GetValueOrDefault(schema.Id);
                if(old is null)continue;
                schema.Description=old.Description;schema.DescriptionPresent=old.DescriptionPresent;
                foreach(var datum in old.Values.Where(row=>DisplayField(row.Key,schema.Fields.Keys)))
                    schema.Values.Add(datum.Key,datum.Value);
            }
            var archive=prior?.Archive??new Dictionary<string,Element>(StringComparer.Ordinal);
            var staged=new List<(Element New,Element? Old)>();
            try
            {
                foreach(var element in defs.Values)
                {
                    if(archive.ContainsKey(element.Id))
                    {
                        var old=registry.Get(element.Id,"schema");
                        if(OwnedInformationIdentity.Read(old) is not { } identity||!OwnedInformationIdentity.Matches(element,identity.Owner,identity.Path))return null;
                        registry.Elements[element.Id]=element;staged.Add((element,old));
                    }
                    else
                    {
                        string local=element.Id[(registry.Project.Namespace.Length+2)..];
                        if(registry.Project.Elements.ContainsKey(local)||originalPaths.Contains(Relative(element.Id)))return null;
                        data.AddSynthetic(element);staged.Add((element,null));
                    }
                }
                registry.BeginReadProjection(_=>{});
                var rootSchema=defs[PropertyId(owner,key)];
                var native=SchemaContracts.FromTransport(value,owner);
                _=SchemaContracts.Validate(registry,rootSchema.Id,new Dictionary<string,SchemaDatum>{{key,native}});
                // The actual native struct generator must accept every
                // active child contract, without invoking the compiler.
                foreach(var schema in defs.Values)_=InformationStructs.Describe(registry,schema.Id);
                var rootContract=rootSchema.Fields[key];string rootPath=key;
                RevisionTarget Choose(string path,SchemaField contract,bool leaf)
                {
                    var current=(inverse??prior?.Active)?.Entries.FirstOrDefault(row=>
                        (row.Member is not null)==leaf&&PathOf(row)==path&&SameShape(row.Entry.Contract,contract));
                    if(current is not null)return current.Entry.Target;
                    var target=new RevisionTarget(owner,(leaf?LeafPrefix:DataPrefix)+path);
                    if(get(target) is not null)target=new(owner,target.FieldId+"@"+version);
                    return target;
                }
                var rootTarget=Choose(rootPath,rootContract,false);
                var envelope=Envelope(true,value.GetRawText());
                var rootEntry=new Entry(rootTarget,key,rootContract,new(rootTarget.FieldId,Type,true,envelope),false,null,null);
                var entries=new List<DataEntry>{new(rootEntry,null)};
                if(rootContract is {Kind:"compound",Cardinality:"single"})
                    foreach(var derived in data.DerivePaths(rootEntry))
                    {
                        string route=key+"/"+string.Join("/",derived.Member.Segments);
                        var target=Choose(route,derived.Entry.Contract,true);
                        var descriptor=derived.Entry.Descriptor with{Name=target.FieldId};
                        entries.Add(new(derived.Entry with{Target=target,Descriptor=descriptor},derived.Member));
                    }
                return new(definition,value.Clone(),entries.ToArray(),defs);
            }
            catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or InvalidDataException or KeyNotFoundException or JsonException){return null;}
            finally
            {
                foreach(var row in staged.AsEnumerable().Reverse())
                    if(row.Old is { } old)registry.Elements[old.Id]=old;else data.RemoveSynthetic(row.New);
                registry.BeginReadProjection(_=>{});
            }
        }
        static string PathOf(DataEntry row)
        {
            if(row.Member is null)return row.Entry.Field;
            string root=row.Member.Root.FieldId;
            string prefix=root.StartsWith(DataPrefix,StringComparison.Ordinal)?DataPrefix:root.StartsWith(Prefix,StringComparison.Ordinal)?Prefix:
                throw new InvalidDataException("Unexpected owned root");
            return root[prefix.Length..].Split('@')[0]+"/"+string.Join("/",row.Member.Segments);
        }
        Snapshot Current(Snapshot active,Func<RevisionTarget,RevisionValue?> get)
        {
            var root=active.Entries[0].Entry.Target;
            var projected=data.ProjectTransport(root,key=>get(key)?.Value??throw new InvalidDataException("Missing confirmed owned value"));
            return active with{Value=Native(projected)??throw new InvalidDataException("Missing explicit owned data")};
        }
        Prepared? Prepare(RevisionTarget marker,JsonElement command,Func<RevisionTarget,RevisionValue?> get)
        {
            if(!structuralProof||Marker(marker) is not { } key||!Shape(marker,command)||!command.TryGetProperty("op",out var op)||op.ValueKind!=JsonValueKind.String)return null;
            roots.TryGetValue(marker,out var prior);
            var old=prior?.Active is { } active?Current(active,get):null;
            long current=get(marker)?.Version??0;
            if(current!=(prior?.Version??0)||current==long.MaxValue)return null;
            long version=current+1;
            Snapshot? next;
            switch(op.GetString())
            {
                case "apply":
                    if(!Exact(command,"op","definition","value","reset")||command.GetProperty("value").ValueKind!=JsonValueKind.String||
                        command.GetProperty("value").GetString() is not {Length:>0 and <=MaxText} text||
                        command.GetProperty("reset").ValueKind is not (JsonValueKind.True or JsonValueKind.False))return null;
                    int count=0;if(!ReadNode(command.GetProperty("definition"),out var definition,0,ref count))return null;
                    var value=DecodeText(text);bool reset=command.GetProperty("reset").GetBoolean();
                    if(old is not null&&(EqualNode(old.Definition,definition)||!Preserve(old.Definition,definition,old.Value,value,reset)))return null;
                    if(old is null&&prior is not null)return null; // restore is explicit Undo
                    next=PrepareSnapshot(prior,marker.ObjectId,key,version,definition,value,null,get);if(next is null)return null;
                    break;
                case "remove":
                    if(!Exact(command,"op","reset")||command.GetProperty("reset").ValueKind!=JsonValueKind.True||old is null)return null;
                    next=null;break;
                case "undo":
                    if(!Exact(command,"op","revision")||!command.GetProperty("revision").TryGetInt64(out long inverseRevision)||inverseRevision!=current||prior is null||!prior.CanUndo||prior.UndoBasis.Any(row=>get(row.Key)?.Version!=row.Value))return null;
                    var inverse=prior.Inverse;
                    next=inverse is null?null:PrepareSnapshot(prior,marker.ObjectId,key,version,inverse.Definition,inverse.Value,inverse,get);
                    if(inverse is not null&&next is null)return null;
                    break;
                default:return null;
            }
            var changes=new List<RevisionChange>{new(marker,current,command)};
            foreach(var item in next?.Entries??[])
            {
                var target=item.Entry.Target;
                changes.Add(new(target,get(target)?.Version??0,item.Entry.Descriptor.Value));
            }
            // Retired targets remain exact archived journal values with
            // their old contract; an inverse advances their versions on
            // explicit reactivation. Never reinterpret a stale draft.
            var archive=new Dictionary<string,Element>(prior?.Archive??new(StringComparer.Ordinal),StringComparer.Ordinal);
            foreach(var row in next?.Schemas??[])archive[row.Key]=row.Value;
            var basis=changes.Skip(1).ToDictionary(row=>row.Target,row=>row.BaseVersion+1);
            return new(new(marker.ObjectId,key,version,next,old,true,basis,archive),changes.ToArray());
        }
        public RevisionChange[]? Plan(RevisionTarget marker,JsonElement command,Func<RevisionTarget,RevisionValue?> get)
        {
            try{return Prepare(marker,command,get)?.Changes;}
            catch(Exception error)when(error is JsonException or BuildError or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException){return null;}
        }
        public RevisionTarget[] Affected(RevisionTarget marker)=>roots.TryGetValue(marker,out var root)?
            (root.Active?.Entries??[]).Concat(root.Inverse?.Entries??[]).Select(row=>row.Entry.Target).Distinct().ToArray():[];
        public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,Func<RevisionCommit,bool>? validateTail=null)
        {
            prepared=null;
            if(!Handles(commit))return true;
            if(commit.WorkerOrigin is not null)return false;
            if(!IsStructure(commit))
                return commit.Changes.All(row=>IsValue(row.Target)&&data.Valid(row.Target,row.Value));
            try
            {
                var first=commit.Changes[0];
                var plan=Prepare(first.Target,first.Value,key=>state.GetValueOrDefault(key));
                if(plan is null||plan.Changes.Length>commit.Changes.Length||
                    !plan.Changes.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value)))return false;
                if(plan.Changes.Length<commit.Changes.Length&&(validateTail is null||
                    !validateTail(commit with{Changes=commit.Changes.Skip(plan.Changes.Length).ToArray()})))return false;
                prepared=(commit.Id,plan);return true;
            }
            catch(Exception error)when(error is JsonException or BuildError or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException){return false;}
        }
        public bool AllowsTouch(RevisionCommit commit,RevisionTarget target)=>IsStructure(commit)&&target.ObjectId==commit.Changes[0].Target.ObjectId&&commit.Changes.Any(row=>row.Target==target);
        // Return true precisely for the already exact-validated structural
        // receipt; ordinary value edits still use TypedDataCatalog.
        public bool ObserveApplied(RevisionCommit commit,bool independentDisplay)
        {
            if(IsStructure(commit))
            {
                if(prepared is not { } p||p.Id!=commit.Id)throw new InvalidDataException("Missing validated owned tree candidate");
                var root=p.Plan.Next;var marker=commit.Changes[0].Target;
                if(roots.TryGetValue(marker,out var old)&&old.Active is { } before)
                {
                    var rootTarget=before.Entries[0].Entry.Target;
                    data.groups.Remove(rootTarget);
                    foreach(var item in before.Entries)
                    {
                        data.paths.Remove(item.Entry.Target);data.entries.Remove(item.Entry.Target);
                        data.byOwner[root.Owner].Remove(item.Entry);data.previous.Remove(item.Entry.Target);
                        activeValues.Remove(item.Entry.Target);materializedValues.Add(item.Entry.Target);
                    }
                }
                // Update only the exact selected owned schema closure.
                var prior=roots.GetValueOrDefault(marker);
                foreach(var schema in root.Archive.Values)
                {
                    if(prior?.Archive.ContainsKey(schema.Id)==true)registry.Elements[schema.Id]=schema;
                    else data.AddSynthetic(schema);
                    var address=OwnedInformationIdentity.Read(schema)!;
                    data.ownedDefinitions.Register(schema.Id,new(address.Owner,address.Path,root.Active?.Schemas.ContainsKey(schema.Id)==true));
                }
                registry.BeginReadProjection(_=>{});
                if(root.Active is { } next)
                {
                    var rootEntry=next.Entries[0].Entry;data.AddEntry(rootEntry);
                    foreach(var leaf in next.Entries.Skip(1))data.AddPaths(rootEntry,[new(leaf.Entry,leaf.Member!)]);
                    foreach(var item in next.Entries)
                    {
                        activeValues.Add(item.Entry.Target);knownValues.Add(item.Entry.Target);materializedValues.Add(item.Entry.Target);
                        data.latest[item.Entry.Target]=item.Entry.Descriptor.Value.Clone();
                    }
                }
                var owner=registry.Get(root.Owner,"object");
                owner.Uses.RemoveAll(edge=>edge.Kind=="schema"&&edge.Id==PropertyId(root.Owner,root.Key));
                if(root.Active is null)owner.Data.Remove(root.Key);
                else
                {
                    owner.Uses.Add(new(PropertyId(root.Owner,root.Key),new(),root.Owner,"schema"));
                    owner.Data[root.Key]=SchemaContracts.FromTransport(root.Active.Value,root.Owner);
                }
                registry.BeginReadProjection(_=>{});
                roots[marker]=root;
                protectedDeclarations.Add(root.Owner);protectedDeclarations.UnionWith(originalSchemas[root.Owner]);
                foreach(string id in root.Archive.Keys)protectedDeclarations.Add(id);
                if(!ownerMarkers.TryGetValue(root.Owner,out var markers))ownerMarkers.Add(root.Owner,markers=[]);
                markers.Add(marker);prepared=null;return true;
            }
            if(!independentDisplay&&commit.Changes.Any(change=>!IsValue(change.Target)&&!data.MixedScalar(change.Target)))structuralProof=false;
            // A direct display edit of an owned native schema must not be
            // destroyed by a later whole-tree contract replacement.
            if(independentDisplay&&commit.Changes.Any(change=>data.ownedDefinitions.PrivateType(change.Target.ObjectId)))structuralProof=false;
            return false;
        }
        IEnumerable<Root> OwnerRoots(string owner)=>(ownerMarkers.GetValueOrDefault(owner)??[]).Select(marker=>roots[marker]);
        public TargetProjectField[] Fields(string owner)=>OwnerRoots(owner).Where(root=>root.Active is not null)
            .SelectMany(root=>root.Active!.Entries.Select(row=>row.Entry.Descriptor)).ToArray();
        public RootView[] Views(string owner,RevisionJournal journal)=>OwnerRoots(owner).Select(root=>
            new RootView(root.Key,root.Version,root.Active is not null,root.Active?.Definition,
                root.Active is null?null:Current(root.Active,key=>journal.Contains(key)?journal.Get(key):null).Value.GetRawText(),
                structuralProof&&root.CanUndo&&root.UndoBasis.All(row=>journal.Get(row.Key).Version==row.Value),
                root.Active?.Entries.Select(row=>row.Entry.Target.FieldId).ToArray()??[])).OrderBy(row=>row.Key,StringComparer.Ordinal).ToArray();
        public string[] ChangedOwners()=>ownerMarkers.Where(row=>row.Value.Any(marker=>roots[marker].Version>0)).Select(row=>row.Key).ToArray();
        public (string Id,bool Active)[] Attachments(string owner)=>OwnerRoots(owner).Select(root=>(PropertyId(owner,root.Key),root.Active is not null)).ToArray();
        public Element[] Schemas(string owner)=>OwnerRoots(owner).SelectMany(root=>root.Archive.Values).ToArray();
        public NativeMaterialization[] Materializations(RevisionJournal journal)=>roots.Where(row=>row.Value.Version>0).Select(row=>
        {
            var root=row.Value;
            return new NativeMaterialization(root.Owner,root.Key,PropertyId(root.Owner,root.Key),root.Archive.Values.ToArray(),
                root.Active is null?null:Current(root.Active,key=>journal.Contains(key)?journal.Get(key):null).Value,
                root.Archive.Keys.Where(capturedSchemaIds.Contains).ToArray(),capturedRoots.Contains(row.Key));
        }).ToArray();
    }
}
