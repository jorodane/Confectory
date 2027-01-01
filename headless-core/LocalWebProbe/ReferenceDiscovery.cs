using System.Text.Json.Serialization;

internal sealed partial class TargetCollaborationProbe
{
    // The same authority is used for an object pin, list element, and value
    // editor. A category is a search boundary, never a schema or a grant.
    bool ReferenceVisible(Role role,string id)=>ActiveEntry(role,id)&&!PendingPresence(id)&&
        Describe(role,id).Ownership!="approved-candidate";

    bool Applies(Role role,string id,string information)
    {
        if(!catalog.IsObject(id)||!ActiveEntry(role,information)||!ActiveEntry(role,id))return false;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var work=new Stack<string>();
        work.Push(id);
        while(work.TryPop(out var current))
        {
            if(!seen.Add(current)||!ActiveEntry(role,current)||PendingPresence(current))continue;
            var entry=Describe(role,current);
            if(entry.Ownership=="approved-candidate")continue;
            if(entry.Kind=="schema"&&current==information)return true;
            if(entry.Kind is not ("object" or "schema"))continue;
            if(entry.Parent is {} parent)work.Push(parent);
            if(entry.Kind!="object")continue;
            // Created pairs may not have a source navigation edge. Captured
            // objects can use multiple contracts, including inherited ones.
            if(entry.Schema is {} applied)work.Push(applied);
            foreach(var edge in catalog.Navigation(current,role.Read.Contains))
                if(edge is {RelationKind:"use",Kind:"schema"})work.Push(edge.Id);
        }
        return false;
    }

    // Traverse only visible paths, including both classification and real
    // containment. A use of an unrelated object or a function is not ancestry.
    IEnumerable<string> ReferenceAncestors(Role role,string id)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var work=new Stack<string>();
        work.Push(id);
        while(work.TryPop(out var current))
        {
            if(!seen.Add(current)||!ReferenceVisible(role,current))continue;
            yield return current;
            foreach(var edge in catalog.Navigation(current,role.Read.Contains))
                if(edge.Kind is "object" or "concept" or "category"&&
                    (edge.RelationKind is "extends" or "contained-by" or "editor-folder"||
                     edge.RelationKind is "use" or "used-by"&&edge.Kind is "concept" or "category"))work.Push(edge.Id);
        }
    }

    string[] ReferenceScopes(Role role,IEnumerable<string> ids)=>ids.SelectMany(id=>ReferenceAncestors(role,id).Skip(1))
        .Distinct(StringComparer.Ordinal).Take(512).Order(StringComparer.Ordinal).ToArray();

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ReferenceQuery(string Schema,string? Within=null,string? Query=null,string? Candidate=null,string? After=null);

    object? ReferenceChoices(Role role,ReferenceQuery request)
    {
        if(!integrated||!FullRole(role)||journal.IsUncertain||request.Schema is not {Length:>0 and <=512} schema||
            request.Query is {Length:>128}||request.After is {Length:>512}||request.Candidate is {Length:>512}||
            !ReferenceVisible(role,schema)||Describe(role,schema).Kind!="schema")return null;
        if(request.Within is {} root&&(root.Length>512||!ReferenceVisible(role,root)||
           Describe(role,root).Kind is not ("category" or "concept" or "object")))return null;
        bool Allowed(string id)=>Applies(role,id,schema)&&
            (typedData?.PairTarget(schema)!=true||typedData.PairInstance(schema,id))&&
            (request.Within==null||ReferenceAncestors(role,id).Contains(request.Within));
        if(request.Candidate is {} candidate)return Allowed(candidate)?new{id=candidate}:null;
        var options=new List<object>();
        var query=request.Query?.Trim()??"";
        var matches=new List<string>();
        bool more=false;
        foreach(string id in role.Read.Order(StringComparer.Ordinal))
        {
            if(request.After!=null&&StringComparer.Ordinal.Compare(id,request.After)<=0)continue;
            if(!catalog.IsObject(id)||!ActiveEntry(role,id)||Describe(role,id) is not {Kind:"object"} entry)continue;
            string name=entry.DisplayName??id.Split("::")[^1];
            if(!(id.Contains(query,StringComparison.OrdinalIgnoreCase)||name.Contains(query,StringComparison.OrdinalIgnoreCase))||!Allowed(id))continue;
            if(request.Within==null)matches.Add(id);
            if(options.Count==128){more=true;continue;}
            options.Add(new{id,name});
        }
        return new{revision=journal.Revision,options,more,scopes=ReferenceScopes(role,matches)};
    }

    IResult ReferenceChoices(Session session,ReferenceQuery request)
    {
        if(!FullRole(session.Role)||!session.Role.Write)return Results.StatusCode(403);
        return ReferenceChoices(session.Role,request) is {} result?Results.Json(result):Results.Conflict();
    }
    internal object McpReferenceChoices(ReferenceQuery request)
    {
        lock(gate)return ReferenceChoices(McpRole(),request)??throw new InvalidOperationException("Reference search unavailable");
    }
}
