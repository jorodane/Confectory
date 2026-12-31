using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintScopeIndex
{
    // A document owns its definitions. No registry export or synthetic global
    // provider. The native ABI still uses one record per action. Materialize
    // changed consumers in the SAME journal frame, including on replay.
    internal const string DocumentType="document-functions";
    internal sealed record DocumentSite(string Node,string Label,RevisionTarget Source);
    internal sealed record DocumentGroup(RevisionTarget Target,FunctionSignature Signature,DocumentSite[] Sites)
    {
        public JsonElement Previous{get;set;}
        public RevisionTarget? FirstCallPresence{get;set;}
        public HashSet<RevisionTarget> Bound{get;}=[];
    }
    readonly Dictionary<RevisionTarget,DocumentGroup> documentGroups=new();
    readonly Dictionary<RevisionTarget,DocumentGroup> documentSources=new();
    readonly Dictionary<string,List<DocumentGroup>> documentOwners=new(StringComparer.Ordinal);
    internal IEnumerable<DocumentGroup> DocumentGroups(string owner)=>documentOwners.TryGetValue(owner,out var list)?list:[];
    internal DocumentGroup? Document(RevisionTarget target)=>documentGroups.GetValueOrDefault(target);
    internal bool BoundDocumentSource(RevisionTarget target)=>documentSources.TryGetValue(target,out var group)&&group.Bound.Contains(target);
    bool DocumentBlocked(RevisionTarget target)=>BoundDocumentSource(target)||
        IsRelocation(target)&&(DocumentGroups(target.ObjectId).Any(g=>g.Bound.Count!=0)||Insertion(target)?.HasDocumentCalls==true);
    void AdmitDocument(Scope scope,ILookup<string,RevisionTarget> targets)
    {
        if(scope is not {ReadOnlyTopology:false,Insertion:not null,Routes:null,Compound:null,Observed:
            {BodyTarget:"common",VariantProof:false,ScopedNativeProof:false,ScopedProviderProof:false,ProvenLocalInheritance:false,IsPropertyGraph:false} observed})return;
        var available=targets[scope.Id].ToHashSet();
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        var sites=new List<(DocumentSite Site,FunctionSignature Signature)>();
        foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>())
        {
            string id=node["id"]!.ToString();
            var source=new RevisionTarget(scope.Id,"node:"+id);
            if(!available.Contains(source)||node["kind"]?.ToString()!="code"||node["control"]?.ToString()!="next"||
                node.Any(p=>p.Key is not ("id" or "kind" or "control" or "intent" or "implementation" or "signature" or "arguments" or "icon"))||
                !observed.Sources.TryGetValue(id,out var record)||ObservedBlueprint.ParseObject(record).ContainsKey("helpers")||
                node["signature"] is not JsonObject {Count:2} sig||sig["args"] is not JsonArray args||args.Count>8||
                args.Any(a=>a is not JsonObject {Count:2}||a["name"] is null||a["type"]?.ToString() is not ("int" or "bool" or "string"))||
                sig["return"]?.ToString() is not ("int" or "bool" or "void" or "string"))continue;
            var signature=new FunctionSignature(args.Select(a=>new Parameter(a!["type"]!.ToString(),a["name"]!.ToString())).ToList(),sig["return"]!.ToString());
            sites.Add((new(id,node["intent"]?.ToString()??"동작",source),signature));
        }
        foreach(var set in sites.GroupBy(item=>JsonData.Digest(item.Signature)))
        {
            if(set.Count()>32)continue;
            var group=new DocumentGroup(new(scope.Id,"$document-functions:"+set.Key),set.First().Signature,set.Select(item=>item.Site).ToArray());
            scope.Insertion.AdmitLocal(group);documentGroups.Add(group.Target,group);
            if(!documentOwners.TryGetValue(scope.Id,out var list))documentOwners.Add(scope.Id,list=[]);
            list.Add(group);
            foreach(var site in group.Sites)documentSources.Add(site.Source,group);
        }
    }
    static readonly JsonElement EmptyDefinitions=JsonSerializer.SerializeToElement(Array.Empty<object>());
    internal RevisionValue DocumentValue(DocumentGroup group,RevisionJournal journal)=>journal.Contains(group.Target)?journal.Get(group.Target):new(0,EmptyDefinitions);
    // Only closed leaves. This rules out direct/indirect calls, free variables,
    // receiver state, async, forwarded storage, helper regions and wrappers.
    static bool ClosedLeaf(string body,FunctionSignature signature)
    {
        if(body.Length>1024||!AuthoredSourceTarget.Valid(body))return false;
        var text=body.Trim();
        if(signature.Return=="void")return text=="return;";
        if(ClosedContractProof.ExplicitReturnBody(body,signature))return true;
        return signature.Return=="int"&&Regex.IsMatch(text,@"\Areturn [a-z][A-Za-z0-9_]*(?:\s*[+*-]\s*(?:[a-z][A-Za-z0-9_]*|[0-9]{1,9}))*;\z",RegexOptions.CultureInvariant)&&
            ClosedContractProof.PreserveParameterBody(body,signature,signature);
    }
    sealed record LocalAction(string Id,string Name,string Body,Dictionary<string,string> Uses);
    static Dictionary<string,LocalAction>? ReadDefinitions(DocumentGroup group,JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>32)return null;
        var records=new Dictionary<string,LocalAction>(StringComparer.Ordinal);
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sites=group.Sites.Select(s=>s.Node).ToHashSet(StringComparer.Ordinal);
        static string? Text(JsonElement row,string key)=>row.TryGetProperty(key,out var raw)&&raw.ValueKind==JsonValueKind.String?raw.GetString():null;
        foreach(var row in value.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||row.EnumerateObject().Count()!=4||
                Text(row,"id") is not { } id||!Guid.TryParseExact(id,"N",out var guid)||guid.ToString("N")!=id||
                Text(row,"name") is not {Length:>0 and <=60} name||name.Trim()!=name||name.Any(char.IsControl)||!names.Add(name)||
                Text(row,"body") is not { } body||!ClosedLeaf(body,group.Signature)||
                !row.TryGetProperty("uses",out var uses)||uses.ValueKind!=JsonValueKind.Array)return null;
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var link in uses.EnumerateArray())
            {
                if(link.ValueKind!=JsonValueKind.Object||link.EnumerateObject().Count()!=2||Text(link,"node") is not { } node||
                    !sites.Remove(node)||Text(link,"original") is not { } original||!ClosedLeaf(original,group.Signature))return null;
                map.Add(node,original);
            }
            if(!records.TryAdd(id,new(id,name,body,map)))return null;
        }
        return records;
    }
    internal RevisionChange[]? DocumentPlan(DocumentGroup group,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        var target=group.Target;
        var old=get(target)??new RevisionValue(0,EmptyDefinitions);
        if(Insertion(target)?.Relocation.Active!=false||ReadDefinitions(group,old.Value) is not { } before||
            ReadDefinitions(group,value) is not { } after||JsonElement.DeepEquals(old.Value,value))return null;
        foreach(var other in DocumentGroups(target.ObjectId).Where(other=>other!=group))
            if(get(other.Target) is { } saved&&ReadDefinitions(other,saved.Value)!.Values.Any(prior=>
                after.ContainsKey(prior.Id)||after.Values.Any(next=>StringComparer.OrdinalIgnoreCase.Equals(next.Name,prior.Name))))return null;
        // One definition per operation. Adding a used definition is promotion:
        // it must retain the exact original body. Removal while in use is only
        // allowed by the recorded inverse of that promotion.
        bool undo=group.Previous.ValueKind==JsonValueKind.Array&&JsonElement.DeepEquals(group.Previous,value);
        var changed=before.Keys.Union(after.Keys).Where(id=>!before.TryGetValue(id,out var a)||!after.TryGetValue(id,out var b)||
            a.Name!=b.Name||a.Body!=b.Body||!a.Uses.SequenceEqual(b.Uses)).ToArray();
        if(changed is not [var key])return null;
        var prev=before.GetValueOrDefault(key);var next=after.GetValueOrDefault(key);
        if(prev is null&&Insertion(target)?.UsesDefinition(key)==true)return null;
        if(next is null&&Insertion(target)?.UsesDefinition(key)==true)return null;
        if(!undo&&(prev is null&&next!.Uses.Values.Any(original=>original!=next.Body)||next is null&&prev!.Uses.Count>0))return null;
        var changes=new List<RevisionChange>{new(target,old.Version,value)};
        foreach(var site in group.Sites)
        {
            var original=prev?.Uses.GetValueOrDefault(site.Node);
            var linked=next?.Uses.GetValueOrDefault(site.Node);
            if(original is null&&linked is null)continue;
            if(get(site.Source) is not { } current||current.Value.ValueKind!=JsonValueKind.String||
                current.Value.GetString()!=(original is null?linked:prev!.Body)||
                original is not null&&linked is not null&&original!=linked)return null;
            string text=linked is null?original!:next!.Body;
            if(original==linked&&text==current.Value.GetString())continue;
            changes.Add(new(site.Source,current.Version,JsonSerializer.SerializeToElement(text)));
        }
        return changes.ToArray();
    }
    internal bool DocumentTouch(RevisionCommit commit,RevisionTarget target)=>documentSources.TryGetValue(target,out var owner)&&commit.Changes[0].Target==owner.Target;
    // This receipt has exactly two targets. It cannot promote other sites,
    // mutate a prior definition or use a declaration from a different scope.
    // The same proof runs on submission and replay, before either write.
    internal RevisionChange[]? FirstCallPlan(RevisionChange call,RevisionChange definitions,Func<RevisionTarget,RevisionValue?> get)
    {
        if(Document(definitions.Target) is not { } group||call.Target.ObjectId!=group.Target.ObjectId||
            Insertion(call.Target) is not { } insertion||insertion.Relocation.Active)return null;
        var current=get(group.Target)??new RevisionValue(0,EmptyDefinitions);
        if(current.Version!=definitions.BaseVersion||ReadDefinitions(group,definitions.Value) is not { } proposed)return null;
        var old=current.Value.EnumerateArray().ToArray();
        if(call.Target==group.FirstCallPresence)
        {
            if(group.Previous.ValueKind!=JsonValueKind.Array||!JsonElement.DeepEquals(group.Previous,definitions.Value)||
                old.Length!=proposed.Count+1||!insertion.ReverseInvocation(call,group.Target,old[^1].GetProperty("id").GetString()!,get))return null;
        }
        else
        {
            if(proposed.Count!=old.Length+1||!old.Select((item,i)=>JsonElement.DeepEquals(item,definitions.Value[i])).All(ok=>ok)||
                DocumentPlan(group,definitions.Value,get) is not [_]||
                !insertion.FreshInvocation(call,definitions,get))return null;
            var added=definitions.Value[old.Length];
            if(added.GetProperty("uses").GetArrayLength()!=0||
                call.Value.GetProperty("feature").GetString()!="$local:"+added.GetProperty("id").GetString())return null;
        }
        return [call,definitions];
    }
    bool ValidateDocument(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var marker=commit.Changes[0];
        if(commit.Changes is [_,var definitions]&&Document(definitions.Target)!=null)
            return commit.WorkerOrigin is null&&FirstCallPlan(marker,definitions,key=>state.GetValueOrDefault(key))!=null;
        if(Document(marker.Target) is not { } group)return !commit.Changes.Any(c=>Document(c.Target)!=null||DocumentBlocked(c.Target));
        return commit.WorkerOrigin is null&&DocumentPlan(group,marker.Value,key=>state.GetValueOrDefault(key)) is { } exact&&
            exact.Length==commit.Changes.Length&&exact.Zip(commit.Changes).All(p=>p.First.Target==p.Second.Target&&
                p.First.BaseVersion==p.Second.BaseVersion&&JsonElement.DeepEquals(p.First.Value,p.Second.Value));
    }
    void ApplyDocument(RevisionCommit commit)
    {
        var marker=commit.Changes[0];
        RevisionTarget? paired=null;
        if(commit.Changes is [_,var definitions]&&Document(definitions.Target)!=null)
        {
            if(Find(marker.Target) is { } slot)paired=new(marker.Target.ObjectId,"cell:presence:"+slot.Key);
            else FindCell(marker.Target)!.Inserted!.Local!.Retired=true;
            marker=definitions;
        }
        if(Document(marker.Target) is not { } group)return;
        group.FirstCallPresence=paired;
        // Never offer a definition-only Redo of the archived call pair.
        // The historical values remain available in the original journal.
        group.Previous=marker!=commit.Changes[0]&&paired is null?default:
            documentValues.GetValueOrDefault(group.Target,EmptyDefinitions);
        documentValues[group.Target]=marker.Value.Clone();
        group.Bound.Clear();
        foreach(var def in ReadDefinitions(group,marker.Value)!.Values)
            foreach(string id in def.Uses.Keys)group.Bound.Add(new(group.Target.ObjectId,"node:"+id));
    }
    readonly Dictionary<RevisionTarget,JsonElement> documentValues=new();
}
