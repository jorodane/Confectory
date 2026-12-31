using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Closed local data scope only. Captured native datum edges are authoritative;
// writable roots replace their own edge set on confirmation. Immutable and
// inherited source edges remain conservative blockers. No authored code or
// opaque metadata may enter this scope. Arrays are atomic native data.
internal sealed class ReferenceLifetimeIndex
{
    readonly TypedDataCatalog? typed;
    readonly Dictionary<RevisionTarget,RevisionTarget> mutableRoots=[];
    readonly Dictionary<RevisionTarget,JsonElement> current=[];
    readonly Dictionary<RevisionTarget,HashSet<string>> edges=[];
    readonly Dictionary<string,HashSet<RevisionTarget>> incoming=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,HashSet<string>> displaced=[];
    readonly Dictionary<string,Dictionary<RevisionTarget,long>> previous=new(StringComparer.Ordinal);
    internal IEnumerable<RevisionTarget> Sources(string id)=>incoming.TryGetValue(id,out var rows)?rows:[];
    internal IEnumerable<KeyValuePair<RevisionTarget,long>> Displaced(string id)=>previous.TryGetValue(id,out var rows)?rows:[];
    readonly HashSet<string> retired=new(StringComparer.Ordinal);

    public ReferenceLifetimeIndex(IEnumerable<Element> declarations,TargetProjectObject[] projection,TypedDataCatalog? typed)
    {
        this.typed=typed;
        var mutableFields=new Dictionary<(string Owner,string Field),RevisionTarget>();
        foreach(var owner in projection)
        foreach(var field in owner.Fields.Where(field=>field.Writable))
        {
            var target=new RevisionTarget(owner.Id,field.Name);
            if(typed?.Find(target) is {IsDefault:false} entry)
            {
                var root=typed.RootTarget(target);
                mutableRoots.Add(target,root);current.Add(target,field.Value);
                if(root==target)mutableFields.Add((owner.Id,entry.Field),root);
            }
            else if(field.Type==ReferenceFieldCatalog.Type&&field.ReferenceKind is null)
            {
                // Some inherited field projections also have a read-only
                // direct descriptor; only its writable native root is used.
                if(mutableFields.TryAdd((owner.Id,field.Name),target))
                {mutableRoots.Add(target,target);current.Add(target,field.Value);}
            }
        }
        foreach(var declaration in declarations)
        foreach(var (field,datum) in declaration.Data)
        {
            var target=mutableFields.GetValueOrDefault((declaration.Id,field),new(declaration.Id,"$immutable-datum:"+field));
            Set(target,References(datum));
        }
        // Captured roots may be unset or have only inherited data; the
        // original declaring object's datum owns the incoming edge.
    }
    static HashSet<string> References(SchemaDatum? datum)
    {
        var result=new HashSet<string>(StringComparer.Ordinal);
        void Visit(SchemaDatum value)
        {
            if(value.Reference is { } id)result.Add(id);
            if(value.Items is { } items)foreach(var child in items)Visit(child);
            if(value.Members is { } members)foreach(var child in members.Values)Visit(child);
        }
        if(datum is not null)Visit(datum);
        return result;
    }
    void Set(RevisionTarget target,HashSet<string> next,long revision=0)
    {
        if(displaced.Remove(target,out var older))
            foreach(var destination in older)
            {
                var rows=previous[destination];rows.Remove(target);
                if(rows.Count==0)previous.Remove(destination);
            }
        var prior=edges.GetValueOrDefault(target);
        if(prior is not null)
            foreach(string id in prior)
                if(!next.Contains(id))
                {
                    var live=incoming[id];live.Remove(target);
                    if(live.Count==0)incoming.Remove(id);
                    if(!displaced.TryGetValue(target,out var moved))displaced.Add(target,moved=new(StringComparer.Ordinal));
                    moved.Add(id);
                    if(!previous.TryGetValue(id,out var rows))previous.Add(id,rows=[]);
                    rows[target]=revision;
                }
        foreach(string id in next)
            if(prior?.Contains(id)!=true)
            {
                if(!incoming.TryGetValue(id,out var sources))incoming.Add(id,sources=[]);
                sources.Add(target);
            }
        if(next.Count==0)edges.Remove(target);else edges[target]=next;
    }
    public bool HasIncoming(string id)=>incoming.ContainsKey(id);
    internal bool Tracks(RevisionTarget target)=>mutableRoots.ContainsKey(target)||current.ContainsKey(target);
    public bool Active(string id)=>!retired.Contains(id);
    Dictionary<RevisionTarget,HashSet<string>> Changes(RevisionChange[] changes)
    {
        var proposed=changes.Where(change=>mutableRoots.ContainsKey(change.Target)).ToDictionary(change=>change.Target,change=>change.Value);
        JsonElement Get(RevisionTarget target)=>proposed.TryGetValue(target,out var value)?value:current[target];
        var roots=new Dictionary<RevisionTarget,HashSet<string>>();
        foreach(var target in proposed.Keys.Select(key=>mutableRoots[key]).Distinct())
        {
            var value=typed?.Find(target) is not null?TypedDataCatalog.Native(typed.ProjectTransport(target,Get)):Get(target);
            roots.Add(target,References(value is { } data?SchemaContracts.FromTransport(data,target.ObjectId):null));
        }
        return roots;
    }
    public bool Valid(RevisionChange[] changes,ObjectCreationSpec creation)
    {
        try
        {
            if(creation.IsRetirement(changes[0].Target,changes[0].Value,out var id,out bool present))
                return present?!Active(id):Active(id)&&!HasIncoming(id);
            return Changes(changes).Values.All(references=>references.All(Active));
        }
        catch(Exception error) when(error is JsonException or BuildError or InvalidDataException or InvalidOperationException or KeyNotFoundException or ArgumentException){return false;}
    }
    public void ObserveApplied(RevisionCommit commit,ObjectCreationSpec creation)
    {
        foreach(var (target,refs) in Changes(commit.Changes))Set(target,refs,commit.Revision);
        foreach(var change in commit.Changes)
            if(current.ContainsKey(change.Target))current[change.Target]=change.Value;
        if(creation.IsRetirement(commit.Changes[0].Target,commit.Changes[0].Value,out var id,out bool present))
        {
            if(present?!retired.Remove(id):!retired.Add(id))
                throw new InvalidDataException("Confirmed retirement state mismatch");
        }
    }
}
