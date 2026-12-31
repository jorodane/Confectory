using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintInsertion
{
    // Local calls own no extra registry symbol or editable source. Lower a
    // typed code node with the document's confirmed body at snapshot time.
    internal sealed record DocumentCall(RevisionTarget Group,string Id,JsonObject Node,string ProofBody)
    {
        // A reversed insertion remains in the native archive, with its
        // original proof source, but cannot be restored as a dangling call.
        internal bool Retired {get;set;}
        internal string Body(JsonElement definitions)=>Retired?ProofBody:definitions.EnumerateArray()
            .Single(d=>d.GetProperty("id").GetString()==Id).GetProperty("body").GetString()!;
    }
    readonly List<BlueprintScopeIndex.DocumentGroup> documentSignatures=[];
    internal void AdmitLocal(BlueprintScopeIndex.DocumentGroup group)=>documentSignatures.Add(group);
    internal bool UsesDefinition(string id)=>active.Any(slot=>slot.Local?.Id==id);
    internal bool HasDocumentCalls=>active.Any(slot=>slot.Local!=null);
    internal static bool LocalValue(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&
        value.TryGetProperty("kind",out var kind)&&kind.ValueKind==JsonValueKind.String&&kind.GetString()=="local-call";
    static bool LocalShape(JsonElement value)=>LocalValue(value)&&ExactKeys(value,"kind","feature","arguments","signature")&&
        value.GetProperty("feature").ValueKind==JsonValueKind.String&&value.GetProperty("feature").GetString() is {Length:39} key&&
        key.StartsWith("$local:",StringComparison.Ordinal)&&Guid.TryParseExact(key[7..],"N",out _)&&
        value.GetProperty("arguments").ValueKind==JsonValueKind.Object&&value.GetProperty("signature").ValueKind==JsonValueKind.String;

    internal bool CanSelectLocal(JsonElement value,RevisionJournal journal,Func<RevisionTarget,bool> permit)
    {
        if(!LocalShape(value))return false;
        var id=value.GetProperty("feature").GetString()![7..];
        return documentSignatures.Any(group=>permit(group.Target)&&journal.Contains(group.Target)&&
            journal.Get(group.Target).Value.EnumerateArray().Any(def=>def.GetProperty("id").GetString()==id));
    }

    Slot? ResolveLocal(Slot slot,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!LocalShape(value)||slot.IsCall||slot.IsCompound||slot.IsKindValue||slot.IsSet||Relocation.Active)return null;
        var id=value.GetProperty("feature").GetString()![7..];
        var args=value.GetProperty("arguments");
        foreach(var group in documentSignatures)
        {
            if(get(group.Target) is not { } saved||value.GetProperty("signature").GetString()!=saved.Version.ToString(System.Globalization.CultureInfo.InvariantCulture))continue;
            var definition=saved.Value.EnumerateArray().FirstOrDefault(d=>d.GetProperty("id").GetString()==id);
            if(definition.ValueKind!=JsonValueKind.Object)continue;
            if(slot.Local is { } linked)
            {
                // Pin edits live in their own records. Rebinding must not rewrite
                // them, even if their current values differ from the insertion.
                if(linked.Group!=group.Target||linked.Id==id||get(slot.Target) is not { } marker||
                    !JsonElement.DeepEquals(marker.Value.GetProperty("arguments"),args))return null;
                return slot with {Local=linked with {Id=id,ProofBody=definition.GetProperty("body").GetString()!}};
            }
            var signature=group.Signature;
            if(!ExactKeys(args,signature.Args.Select(p=>p.Name).ToArray()))return null;
            foreach(var arg in signature.Args)
            {
                var v=args.GetProperty(arg.Name);
                if(ConstantValid(arg.Type,v)||slot.Parent.Length==0&&LocalValueValid(arg.Type,v))continue;
                if(slot.Parent.Length==0&&ExactKeys(v,"input")&&v.GetProperty("input").ValueKind==JsonValueKind.String&&
                    CallerInputs().Any(p=>p.Name==v.GetProperty("input").GetString()&&p.Type==arg.Type))continue;
                if(ReadOutputKey(v) is not { } output||!PotentialOutputs(slot).Any(p=>p.Type==arg.Type&&p.Name==output))return null;
            }
            var node=CodeNode(slot.Name,slot.File);
            node["intent"]="Document local call";
            node["signature"]=FeatureBlueprint.SignatureDocument(signature);
            node["arguments"]=JsonNode.Parse(args.GetRawText());
            var variant=slot with {Local=new(group.Target,id,node,definition.GetProperty("body").GetString()!)};
            try
            {
                var graph=expanded.DeepClone().AsObject();Insert(graph,variant);
                var definitions=NativeDefinitions(graph);
                if(definitions["state"]?.ToString()!="node-definitions")return null;
                var hash=Definitions(definitions).Single(n=>n?["id"]?.ToString()==slot.Key)!["definitionHash"]!.GetValue<string>();
                variant=variant with {Hash=hash};
                VerifyGraph(graph,active.Append(variant));
                _=Verifier(active.Append(variant)).Lower(ProjectView(graph,true,get,active.Append(variant)));
                return variant;
            }
            catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
        }
        return null;
    }

    internal bool FreshInvocation(RevisionChange call,RevisionChange definitions,Func<RevisionTarget,RevisionValue?> get)
    {
        if(call.BaseVersion!=0||get(call.Target)!=null||!slots.TryGetValue(call.Target,out var slot)||
            !Available(call.Target,get)||!LocalShape(call.Value))return false;
        RevisionValue? Candidate(RevisionTarget key)=>key==definitions.Target?
            new(definitions.BaseVersion+1,definitions.Value):get(key);
        return ResolveLocal(slot,call.Value,Candidate)?.Local?.Group==definitions.Target;
    }
    internal bool ReverseInvocation(RevisionChange change,RevisionTarget group,string id,Func<RevisionTarget,RevisionValue?> get)
    {
        if(change.BaseVersion!=0||change.Value.ValueKind!=JsonValueKind.False||get(change.Target)!=null||
            !cells.TryGetValue(change.Target,out var cell)||cell.Inserted is not {Local:{ } call} slot||
            call.Id!=id||call.Group!=group||call.Retired||get(slot.Target)?.Version!=1||
            active.Count(s=>s.Local?.Id==id)!=1||OwnBindings(slot).Any(b=>get(b.Target)!=null)||
            !Available(change.Target,get)||!Present(cell,get))return false;
        return VerifyPresenceChange(change,get);
    }

    (Guid Commit,Slot Slot,string Prior)? pendingDocumentLink;
    JsonElement priorResult,currentResult;
    void ObserveDocumentCall(RevisionCommit commit)
    {
        foreach(var change in commit.Changes)
            if(change.Target.ObjectId==observed.ScopeId&&change.Target.FieldId=="$return-binding"&&bindings.TryGetValue(change.Target,out var output))
            {
                priorResult=currentResult.ValueKind==JsonValueKind.Undefined?output.Initial:currentResult;
                currentResult=change.Value.Clone();
            }
        if(pendingDocumentLink is not { } pending||pending.Commit!=commit.Id)return;
        var slot=pending.Slot;
        slots[slot.Target]=slot;
        active[active.FindIndex(s=>s.Target==slot.Target)]=slot;
        ordered[ordered.FindIndex(s=>s.Target==slot.Target)]=slot;
        var cell=cells[PresenceTarget(slot)] with {Inserted=slot};
        cells[cell.Presence]=cell;cellsBySource[cell.Source]=cell;
        priorFeature[slot.Target]=pending.Prior;
        pendingDocumentLink=null;
    }

    // Only reverse an exact, still-current return pin. Other consumers
    // must be explicitly rewired before removal. Lower the final graph
    // before accepting either change (also during journal replay).
    RevisionChange[]? RemoveLocalResult(Cell cell,RevisionChange presence,Func<RevisionTarget,RevisionValue?> get)
    {
        var result=new RevisionTarget(observed.ScopeId,"$return-binding");
        if(cell.Inserted?.Local is null||presence.Value.ValueKind!=JsonValueKind.False||
           !Present(cell,get)||presence.BaseVersion!=(get(cell.Presence)?.Version??0)||
           get(result) is not { } current||!JsonElement.DeepEquals(current.Value,currentResult)||
           ReadOutputKey(current.Value)!=cell.Name||priorResult.ValueKind!=JsonValueKind.Object||
           !bindings.TryGetValue(result,out var binding)||!BindingValid(binding,priorResult)||
           !PotentialDependents(cell).Contains(result)||!Available(cell.Presence,get))return null;
        RevisionValue? Restored(RevisionTarget key)=>key==result?new(current.Version+1,priorResult):get(key);
        if(!VerifyPresenceChange(presence,Restored))return null;
        return [presence,new(result,current.Version,priorResult)];
    }
}
