using System.Text.Json;

// One source-free projection for owner discovery, context menus and local
// task recommendations. An entry is never an edit target or execution grant.
internal sealed partial class TargetCollaborationProbe
{
    static bool PublicKind(string kind)=>kind is "category" or "concept" or "object" or "schema" or "enum" or "module" or "function" or "view";
    bool ActiveEntry(Role role,string id)=>role.Read.Contains(id)&&CatalogContains(id)&&semantic?.Retired(id)!=true&&
        semantic?.TypedTransfer?.Destination(id) is null&&creation?.Lifetime?.Active(id)!=false&&functions?.PrivateSlots?.IsActive(id)!=false;
    bool MenuOwner(Role role)=>homeApproval is not null&&FullRole(role)&&role.Write&&!role.Participant&&role==roles[Tokens["writerA"]];
    NativeContextAction[] ContextFunctions(Role role,string? selected,string[]? selection=null)
    {
        if(!MenuOwner(role)||journal.IsUncertain)return [];
        var menu=catalog.ContextMenu;
        var rows=selected is null?menu.General:menu.For(selected);
        // A stale admitted signature cannot substitute for a newly edited one.
        bool Current(NativeContextAction row)
        {
            if(!ActiveEntry(role,row.Owner)||!ActiveEntry(role,row.Function)||!ActiveEntry(role,row.Provider))return false;
            var feature=Describe(role,row.Function);
            return feature.Ownership!="approved-candidate"&&feature.Kind=="function"&&
                feature.Document is { } doc&&doc.Function==row.Function&&doc.Signature==row.Signature&&
                doc.Inputs.SequenceEqual(row.Inputs)&&doc.ReturnType==row.ReturnType&&(!row.Supported||doc.Provider==row.Provider)&&
                Describe(role,row.Owner) is {Kind:"object",Ownership:not "approved-candidate"}&&
                Describe(role,row.Provider).Ownership!="approved-candidate";
        }
        IEnumerable<ContextReferenceSource> Available(NativeContextAction action)
        {
            foreach(string owner in selection??(selected is null?[]:[selected]))
            foreach(var source in menu.Suppliers.GetValueOrDefault(owner)??[])
            {
                if(!ActiveEntry(role,owner)||!ActiveEntry(role,source.Function)||!ActiveEntry(role,source.Provider)||
                   Describe(role,owner) is not {Kind:"object",Ownership:not "approved-candidate"}||
                   Describe(role,source.Function) is not {Ownership:not "approved-candidate",Document:{ } doc}||
                   doc.Function!=source.Function||doc.Signature!=source.Signature||doc.ReturnType!=source.ReturnType||
                   doc.Provider!=source.Provider||Describe(role,source.Provider).Ownership=="approved-candidate")continue;
                if(action.Contracts!.Any(c=>c.IsReference&&c.ReferenceType==source.ReturnType&&Applies(role,owner,c.Information!)))
                    yield return source;
            }
        }
        return rows.Where(Current).Select(row=>row.WithSources(Available(row))).ToArray();
    }
    internal sealed record ContextDiscoveryRequest(string Id,string[]? SelectedObjects=null);
    IResult ReadContextFunctions(Session session,ContextDiscoveryRequest request)
    {
        if(!MenuOwner(session.Role)||request.Id is not {Length:>0 and <=512} id||!ActiveEntry(session.Role,id)||
            Describe(session.Role,id).Kind!="object")return Results.StatusCode(403);
        var selection=request.SelectedObjects??[id];
        if(selection.Length is <1 or >32||!selection.Contains(id,StringComparer.Ordinal)||
            selection.Distinct(StringComparer.Ordinal).Count()!=selection.Length||
            selection.Any(item=>item is not {Length:>0 and <=512}||!ActiveEntry(session.Role,item)||Describe(session.Role,item).Kind!="object"))
            return Results.StatusCode(403);
        var functions=ContextFunctions(session.Role,id,selection);
        // The individual function document and the context menu share the
        // same selected, read-authorized values as the invocation validator.
        static IEnumerable<string> Inputs(ContextValueContract contract)
        {
            if(contract.IsValueObject)yield return contract.Information!;
            foreach(var member in contract.Members)
                foreach(var nested in Inputs(member.Contract))yield return nested;
        }
        var bindings=functions.SelectMany(fn=>fn.Contracts??[]).SelectMany(Inputs).Distinct(StringComparer.Ordinal)
            .Where(type=>ActiveEntry(session.Role,type))
            .ToDictionary(type=>type,type=>selection.Where(owner=>Applies(session.Role,owner,type)).ToArray(),StringComparer.Ordinal);
        return Results.Json(new{revision=journal.Revision,functions,bindings});
    }
    internal object CaptureEntryPoints(string[] selected,long revision,bool watch=false)
    {
        lock(gate)
        {
            var role=roles[Tokens["writerA"]];
            if(!enrolled||!integrated||!MenuOwner(role)||journal.IsUncertain||journal.Revision!=revision||
                selected.Length is <1 or >8||selected.Distinct(StringComparer.Ordinal).Count()!=selected.Length)
                throw new InvalidOperationException("Current distinct public entry points required");
            bool Visible(string id)=>ActiveEntry(role,id)&&Describe(role,id) is { Ownership:not "approved-candidate" } e&&PublicKind(e.Kind);
            if(selected.Any(id=>id is not {Length:>0 and <=512}||!Visible(id)))
                throw new InvalidOperationException("Select available public semantic entries");
            if(watch)return CaptureDependencies(role,selected,revision);
            object Contract(string id)
            {
                var doc=Describe(role,id).Document??throw new InvalidOperationException("Current public Function contract required");
                return new{doc.Function,doc.Signature,doc.Inputs,doc.ReturnType};
            }
            object Entry(string id)
            {
                var entry=Describe(role,id);
                var links=catalog.Navigation(id,Visible);
                var rows=entry.Kind=="object"?ContextFunctions(role,id):[];
                return new{id,entry.Kind,name=entry.DisplayName??id.Split("::").Last(),
                    links=links.Take(16).ToArray(),moreLinks=links.Length>16,
                    contract=entry.Kind=="function"?Contract(id):null,
                    functions=rows.Take(8).Select(row=>new{contract=Contract(row.Function),row.Supported,row.Contracts,
                        compatibleInputs=row.Contracts?.Select((c,i)=>(c,i)).Where(pair=>pair.c.IsValueObject&&Applies(role,id,pair.c.Information!)||
                            pair.c.IsReference&&row.Sources?.Any(s=>s.Owner==id&&s.ReturnType==pair.c.ReferenceType)==true)
                            .Select(pair=>row.Inputs[pair.i].Name).ToArray()??[]}).ToArray(),moreFunctions=rows.Length>8};
            }
            var result=new{revision,entries=selected.Select(Entry).ToArray()};
            if(JsonSerializer.SerializeToUtf8Bytes(result).Length>8192)
                throw new InvalidOperationException("Choose fewer public entry points");
            return result;
        }
    }
}
