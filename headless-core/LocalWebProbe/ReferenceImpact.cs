using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// Projection of admitted project declarations and confirmed deltas only.
// The closed-data deletion proof in ReferenceLifetimeIndex stays authoritative.
internal sealed partial class TypedDataCatalog
{
    internal sealed class LinkIndex
    {
        internal sealed record Edge(string Schema,string Destination,long Version,long Revision);
        internal readonly HashSet<string> Schemas=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,HashSet<RevisionTarget>> Declarations=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,HashSet<RevisionTarget>> Current=new(StringComparer.Ordinal),Prior=new(StringComparer.Ordinal);
        internal readonly Dictionary<RevisionTarget,Edge> Live=[],Previous=[];
        readonly Dictionary<RevisionTarget,string> contracts=[];
        readonly HashSet<RevisionTarget> lists=[];

        static void Add(Dictionary<string,HashSet<RevisionTarget>> map,string id,RevisionTarget key)
        {
            if(!map.TryGetValue(id,out var values))map.Add(id,values=[]);
            values.Add(key);
        }
        static void Drop(Dictionary<string,HashSet<RevisionTarget>> map,string id,RevisionTarget key)
        {
            var values=map[id];values.Remove(key);
            if(values.Count==0)map.Remove(id);
        }
        internal void Register(string schema,IReadOnlyDictionary<string,string> fields)
        {
            Schemas.Add(schema);
            foreach(var (name,type) in fields)
                if(CreatedValue.TryNominal(type,out var spec)&&spec.Kind=="reference")
                {
                    var key=new RevisionTarget(schema,name);
                    contracts[key]=spec.Id;
                    if(spec.Cardinality=="multiple")lists.Add(key);
                    Add(Declarations,spec.Id,key);
                }
        }
        internal void Apply(RevisionCommit commit,TypedDataCatalog catalog)
        {
            if(contracts.Count==0)return;
            foreach(var change in commit.Changes)
            {
                var key=change.Target;
                if(!catalog.directInstances.Contains(key.ObjectId)||
                    !contracts.TryGetValue(new(catalog.createdObjects[key.ObjectId],key.FieldId),out var schema))continue;
                if(lists.Contains(new(catalog.createdObjects[key.ObjectId],key.FieldId))){
                    // A creation or grouped commit never supplies a single-field inverse.
                    catalog.previous.Remove(key);
                    if(change.BaseVersion>0&&commit.Changes.Length==1&&catalog.latest.TryGetValue(key,out var oldList))
                        catalog.previous[key]=oldList;
                    catalog.latest[key]=change.Value.Clone();
                    catalog.IndexListValue(key,NativeText(change.Value),commit.Revision);
                    continue;
                }
                if(Previous.Remove(key,out var older))Drop(Prior,older.Destination,key);
                if(Live.Remove(key,out var old))
                {
                    Drop(Current,old.Destination,key);
                    // A prior value is evidence of a move, never authorization to undo.
                    Previous[key]=old with{Revision=commit.Revision};
                    Add(Prior,old.Destination,key);
                }
                if(change.Value.ValueKind!=JsonValueKind.String)continue;
                var value=NativeText(change.Value);
                if(value.ValueKind!=JsonValueKind.Object||!value.TryGetProperty("$ref",out var link)||
                    link.ValueKind!=JsonValueKind.String||link.GetString() is not {} destination||
                    !catalog.directInstances.Contains(destination)||catalog.createdObjects[destination]!=schema)continue;
                Live[key]=new(schema,destination,change.BaseVersion+1,commit.Revision);
                Add(Current,destination,key);
            }
        }
    }
    internal LinkIndex Links {get;}=new();
    internal string? DirectSchema(string id)=>directInstances.Contains(id)&&createdObjects.TryGetValue(id,out var schema)&&
        Links.Schemas.Contains(schema)&&PackPaths.Namespace(id)==registry.Project.Namespace?schema:null;
}

internal sealed partial class ObjectCreationSpec
{
    internal SchemaView? ImpactSchema(string id,RevisionJournal journal)=>
        KeyForId(id) is { } key&&!key.Contains('/')?SchemaViewFor("use:"+key+":_",journal):null;

    // Check the same marker, fan-out and initial value that a direct Save uses.
    internal string? CheckAddition(SchemaView schema,JsonElement field,RevisionJournal journal,Func<RevisionTarget,bool> writable)
    {
        if(!SchemaAddTarget.Shape(field)||SchemaAddTarget.Read(field).Type is not ("int" or "bool" or "string"))return "invalid_field";
        var key="field:"+schema.Name+":"+SchemaAddTarget.Read(field).Name;
        if(!CanKey(key))return "invalid_field";
        var target=Marker(key);
        if(BlockReason(target,journal) is {} reason)return reason;
        if(!writable(target))return "permission";
        return Plan(target,field,journal) is null?"unsupported_change":null;
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal object McpImpact(string id,bool readOnly,JsonElement? addition,long? revision)
    {
        lock(gate)
        {
            if(addition.HasValue&&(readOnly||revision!=journal.Revision))throw new InvalidOperationException("Current proposal scope required");
            return ProjectImpact(McpRole(),id,addition)??throw new InvalidOperationException("Confirmed direct project schema or instance required");
        }
    }
    // Closed data-only roots are already the unit of the native retirement
    // proof. A repeated array reference is one blocking field, not two edits.
    object LifetimeImpact(Role role,string id,string schema,ReferenceLifetimeIndex lifetime)
    {
        bool Visible(RevisionTarget root)=>ReadableReference(role,root)&&lifetime.Tracks(root);
        string Name(RevisionTarget root)=>typedData?.Find(root)?.Field??root.FieldId;
        var current=lifetime.Sources(id).Where(Visible).Take(65).Select(key=>new{
            source=key.ObjectId,field=Name(key),version=journal.Get(key).Version}).ToArray();
        var prior=lifetime.Displaced(id).Where(row=>journal.OldestHistoryRevision is {} oldest&&row.Value>=oldest&&Visible(row.Key))
            .Take(65).Select(row=>new{source=row.Key.ObjectId,field=Name(row.Key),revision=row.Value}).ToArray();
        return new{id,schema,revision=journal.Revision,current=current.Take(64),history=prior.Take(64),
            declarations=Array.Empty<object>(),signatures=Array.Empty<object>(),schemaGuard="closed",
            more=current.Length>64||prior.Length>64,deletion=lifetime.HasIncoming(id)?"reference_in_use":"check-retirement",
            scope="confirmed data-only roots; retirement requires separate proof; prior links confer no rights"};
    }
    object? ProjectImpact(Role role,string id,JsonElement? addition=null)
    {
        bool Visible(string key)=>VisibleReference(role,key)&&semantic?.TypedTransfer?.Destination(key)==null;
        if(!integrated||!FullRole(role)||!Visible(id)||journal.IsUncertain)return null;
        if(creation==null)return addition==null?ListImpact(role,id):null;
        if(creation.Lifetime is {} lifetime&&addition==null&&creation.SchemaForObject(journal,id) is {} captured&&Visible(captured))
            return LifetimeImpact(role,id,captured,lifetime);
        if(typedData==null)return null;
        var index=typedData.Links;
        bool declaration=index.Schemas.Contains(id);
        string? schema=declaration?id:typedData.DirectSchema(id);
        if(schema==null&&addition==null)return ListImpact(role,id);
        if(schema==null||!Visible(schema)||creation.ImpactSchema(schema,journal) is not {} view||
            !declaration&&creation.SchemaForObject(journal,id)!=schema)return null;
        const int limit=64;
        var current=new List<object>();var history=new List<object>();var declarations=new List<object>();
        var signatures=new List<object>();bool more=false;
        if(!declaration)
        {
            void Read(bool prior)
            {
                var rows=prior?history:current;
                if(!(prior?index.Prior:index.Current).TryGetValue(id,out var keys))return;
                foreach(var key in keys)
                {
                    var edge=(prior?index.Previous:index.Live)[key];
                    if(edge.Schema!=schema||!Visible(key.ObjectId)||!ReadableReference(role,key)||
                       typedData.DirectSchema(key.ObjectId) is not {} owner||!Visible(owner))continue;
                    if(prior&&(journal.OldestHistoryRevision is not {} oldest||edge.Revision<oldest||
                        index.Live.GetValueOrDefault(key)?.Destination==id))continue;
                    if(rows.Count==limit){more=true;break;}
                    rows.Add(new{source=key.ObjectId,field=key.FieldId,version=edge.Version,revision=edge.Revision});
                }
            }
            Read(false);Read(true);
            void ReadLists(bool prior)
            {
                var rows=prior?history:current;
                var live=typedData.IncomingLists.GetValueOrDefault(id);
                if((prior?typedData.PriorLists.GetValueOrDefault(id):live) is not {} sources)return;
                foreach(var (key,edge) in sources){
                    if(!Visible(key.ObjectId)||!ReadableReference(role,key)||!ListField(key)||ListSchema(key)!=schema)continue;
                    if(prior&&(journal.OldestHistoryRevision is not {} oldest||edge.Revision<oldest||
                        live?.GetValueOrDefault(key)?.Positions.SequenceEqual(edge.Positions)==true))continue;
                    if(rows.Count==limit){more=true;break;}
                    rows.Add(new{source=key.ObjectId,field=key.FieldId,version=Version(key),revision=edge.Revision,
                        positions=edge.Positions,indexBase=0,stillLinked=live?.ContainsKey(key)==true});
                }
            }
            ReadLists(false);ReadLists(true);
        }
        if(index.Declarations.TryGetValue(schema,out var uses))
            foreach(var member in uses)
            {
                if(!Visible(member.ObjectId))continue;
                if(declarations.Count==limit){more=true;break;}
                declarations.Add(new{schema=member.ObjectId,field=member.FieldId});
            }
        if(contracts!=null)
            foreach(var port in contracts.SchemaPorts(schema))
            {
                if(!Visible(port.Function))continue;
                if(signatures.Count==limit){more=true;break;}
                signatures.Add(port);
            }
        string? reason=null;
        McpNativePlan? preview=null;
        if(addition is {} field)
        {
            if(!declaration)return null;
            reason=creation.CheckAddition(view,field,journal,t=>MayWrite(new Session("",role),t));
            if(reason==null&&creation.McpFieldTarget(id,field,journal) is {} marker)
                preview=NativeMcpPlan("schema-add",marker,field,role);
        }
        return new{id,schema,revision=journal.Revision,schemaVersion=view.Version,instances=view.Consumers,
            current,history,declarations,signatures,more,
            historyScope="previous link per field in retained history; Undo requires fresh Home validation",
            schemaGuard=view.ReferenceLocked?"reference":contracts?.HasSignatureUse(schema)==true?"signature":
                view.Nominal&&!view.ActiveAdd?"nominal":"check-addition",
            addition=addition.HasValue?new{compatible=reason==null,reason,
                operation=preview==null?null:"workspace_stage_field",
                affected=preview?.Changes[1..^1].Select(c=>c.Target.ObjectId).ToArray(),
                requires="owner approval; one explicit initial value per existing object; future objects require explicit values",
                limit="direct scalar project schema, up to 5 fields after addition and 6 existing objects"}:null,
            deletion="unsupported",scope="confirmed direct project references and ordered lists, authored public signature ports"};
    }
}
