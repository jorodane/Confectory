using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// The provider never stages these changes. An owner may attach their own
// draft for the direct output of the assigned leaf. Both journal readers
// derive this relation from the admitted contract and confirmed graph.
internal sealed class NodeReviewContracts(BlueprintScopeIndex graphs)
{
    internal const string Binding="$return-binding";
    internal sealed record Support(RevisionTarget Target,RevisionValue Before,string Type,string Label,JsonElement? Required);
    internal static bool Shape(RevisionTarget[] keys)=>keys.Length is 2 or 3&&
        keys[0].FieldId.StartsWith("node:",StringComparison.Ordinal)&&
        (keys.Length==2?keys[1].FieldId is NativePresentation.ReturnLabel or Binding:
            keys[1].FieldId==Binding&&keys[2].FieldId==NativePresentation.ReturnLabel);

    internal Support[] Resolve(RevisionTarget target,Func<RevisionTarget,RevisionValue?> get,NativePresentation presentation)
    {
        if(!target.FieldId.StartsWith("node:",StringComparison.Ordinal)||target.FieldId.Contains('/')||
            graphs.FindScope(target.ObjectId) is not {Created:false,ReadOnlyTopology:false,
                Observed:{BodyTarget:"common",VariantProof:false,ProvenLocalInheritance:false,ScopedNativeProof:false,
                    ScopedProviderProof:false,IsPropertyGraph:false} observed,Insertion:{Relocation.Active:false} insertion}||
            observed.Implementation!=target.ObjectId||!observed.Sources.ContainsKey(target.FieldId[5..]))return [];
        string key=target.FieldId[5..];
        var graph=insertion.PresentationGraph(get);
        if(graph["exits"] is not JsonObject {Count:1} exits||exits["return"] is not JsonObject output||
            graph["nodes"]?.AsArray().OfType<JsonObject>().SingleOrDefault(n=>n["id"]?.ToString()==key) is not { } leaf||
            leaf["kind"]?.ToString()!="code"||leaf["signature"]?["return"]?.ToString()!="int"||
            leaf["signature"]?["args"] is not JsonArray {Count:0})return [];
        var feature=new Parser(observed.FeatureSource,"<assigned-function>").ParseElement();
        var impl=new Parser(observed.ImplementationSource,"<assigned-implementation>").ParseElement();
        if(feature.Kind!="function"||feature.Parent is not null||impl.Parent is not null||
            impl.Id!=observed.Implementation||impl.Function!=feature.Id||feature.Signature?.Return!="int"||
            feature.Signature.Args.Any()||feature.Provides.Count!=1||!feature.Provides.TryGetValue(feature.Id,out var provider)||
            provider.Id!=impl.Id||graph["feature"]?.ToString()!=feature.Id||
            graph["contractHash"]?.ToString()!=FeatureBlueprint.ContractHash(feature))return [];
        var support=new List<Support>();
        var required=new JsonObject{["node"]=key};
        if(!JsonNode.DeepEquals(output,required))
        {
            // No silent replacement of another producer, local or input.
            if(output.Count!=1||!output.ContainsKey("constant")||
                insertion.FindBinding(new(target.ObjectId,Binding)) is not {ValueType:"int"} binding)return [];
            support.Add(new(binding.Target,get(binding.Target)??new(0,binding.Initial),BlueprintInsertion.BindingType,
                "반환 연결",JsonSerializer.SerializeToElement(required)));
        }
        if(presentation.Fields(feature.Id).SingleOrDefault(spec=>spec.IsReturnLabel) is {Dynamic:false} label&&
            label.SignatureText==feature.Signature.Format()&&presentation.CanEdit(label.Target))
            support.Add(new(label.Target,get(label.Target)??new(0,JsonSerializer.SerializeToElement(label.Initial)),
                label.WireType,"반환 표시명",null));
        // Keep the same owning declaration provable after activation so
        // that adoption, verification and inverse have identical scope.
        return support.LastOrDefault()?.Target.FieldId==NativePresentation.ReturnLabel?support.ToArray():[];
    }

    // Rebuilt during replay, including virtual version-zero values. Never
    // accept a client-supplied preimage as evidence of an inverse.
    readonly Dictionary<RevisionTarget,(long Revision,RevisionChange[] Inverse)> receipts=new();
    (Guid Id,RevisionChange[] Inverse)? prepared;
    internal RevisionChange[]? Inverse(RevisionTarget node,long revision)=>
        receipts.TryGetValue(node,out var entry)&&entry.Revision==revision?entry.Inverse:null;
    internal bool Validate(RevisionCommit frame,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,
        NativePresentation presentation,Func<RevisionCommit,bool> ordinary)
    {
        prepared=null;
        var changes=frame.Changes;
        if(frame.WorkerOrigin?.HumanSupport is null&&
            (changes.Length is not (2 or 3)||!Shape(changes.Select(c=>c.Target).ToArray())))return ordinary(frame);
        if(frame.Author!="owner"||!Shape(changes.Select(c=>c.Target).ToArray()))return false;
        var source=changes[0];
        var rows=Resolve(source.Target,key=>state.GetValueOrDefault(key),presentation);
        if(frame.WorkerOrigin is {HumanSupport:not null} origin)
        {
            if(origin.Helper=="local-mcp"||!state.TryGetValue(source.Target,out var old)||
                !WorkerSourceRecipe.TryNext(old.Value.GetString()!,out string next)||source.Value.GetString()!=next||
                rows.Length<changes.Length-1)return false;
            var inverse=new List<RevisionChange>{new(source.Target,source.BaseVersion+1,old.Value)};
            for(int i=1;i<changes.Length;i++)
            {
                var row=rows[i-1];var edit=changes[i];
                if(row.Target!=edit.Target||row.Before.Version!=edit.BaseVersion||
                    row.Required is { } value&&!JsonElement.DeepEquals(value,edit.Value))return false;
                inverse.Add(new(edit.Target,edit.BaseVersion+1,row.Before.Value));
            }
            prepared=(frame.Id,inverse.ToArray());
        }
        else if(frame.WorkerOrigin is not null||!receipts.TryGetValue(source.Target,out var prior)||
            prior.Inverse.Length!=changes.Length||!prior.Inverse.Zip(changes).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&
                JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))||
            rows is not [{Required:null}]||changes.Any(c=>c.Target.FieldId==NativePresentation.ReturnLabel&&
                !rows.Any(r=>r.Target==c.Target)))return false;
        // Source-only edit keeps the entire signature. Binding and native
        // display metadata are separately valid against that same contract.
        // Only validation is projected. Commit and observation stay atomic.
        return changes.All(change=>ordinary(frame with{Changes=[change],WorkerOrigin=change==source&&frame.WorkerOrigin is not null?
            frame.WorkerOrigin with{HumanSupport=null}:null}));
    }
    internal void Applied(RevisionCommit frame)
    {
        foreach(var change in frame.Changes)receipts.Remove(change.Target);
        if(prepared is { } plan&&plan.Id==frame.Id)receipts[frame.Changes[0].Target]=(frame.Revision,plan.Inverse);
        prepared=null;
    }
}

internal sealed partial class TargetCollaborationProbe
{
    static bool NodeGroup(TargetBasis[] group)=>group.Length is 2 or 3&&
        NodeReviewContracts.Shape(group.Select(b=>new RevisionTarget(b.Id,b.Field)).ToArray());

    NodeReviewContracts.Support[] NodeSupport(RevisionTarget cell)
    {
        var owner=new Session("",roles[Tokens["writerA"]]);
        var rows=blueprints.NodeReviews.Resolve(cell,t=>journal.Contains(t)?journal.Get(t):null,presentation);
        return rows.All(r=>MayWrite(owner,r.Target)&&blueprints.Available(r.Target,journal)&&
            Describe(owner.Role,r.Target.ObjectId).Ownership=="local")?rows:[];
    }
    static TargetBasis SupportBasis(NodeReviewContracts.Support row)=>new(row.Target.ObjectId,row.Target.FieldId,row.Before.Version);

    bool CurrentNodeGroup(Session author,TargetBasis[] group,TargetBasis[] basis)=>
        !journal.IsUncertain&&enrolled&&homeApproval is not null&&author.Role.Name=="owner"&&!author.Role.Participant&&
        FullRole(author.Role)&&group.Length+basis.Length<=64&&group.All(item=>{
            var target=new RevisionTarget(item.Id,item.Field);
            return MayWrite(author,target)&&Version(target)==item.Version&&blueprints.Available(target,journal)&&
                blueprints.CompoundAvailable(target,journal.Get)&&reservations.Available(target,journal.Contains);
        })&&MixedBasis(group).SequenceEqual(basis)&&basis.All(item=>CanReceive(author.Role,new(item.Id,item.Field)));

    bool ReviewedNodeGroup(WorkerScalarReview review,TargetBasis[] group)=>
        review.Supporting is { } selected&&review.Expires>Now()&&workerReviews.ContainsKey(review.Id)&&
        review.First.Target is {NodePlan:{ } plan} node&&plan.TryGetProperty("related",out _)&&
        group[0]==new TargetBasis(node.Id,node.Field,node.Version)&&
        selected.SequenceEqual(group.Skip(1))&&CurrentWorker(review.Proposal)&&
        NodeSupport(new(node.Id,node.Field)).Take(selected.Length).Select(SupportBasis).SequenceEqual(selected);

    bool ReviewedNodeValues(WorkerScalarReview review,TargetBasis[] group,RevisionChange[] changes)
    {
        if(!ReviewedNodeGroup(review,group)||!JsonElement.DeepEquals(changes[0].Value,review.First.After))return false;
        var rows=NodeSupport(changes[0].Target);
        foreach(var (edit,row) in changes.Skip(1).Zip(rows))
        {
            if(row.Required is { } required)
            {
                if(!JsonElement.DeepEquals(edit.Value,required)||blueprints.Plan(edit.Target,edit.Value,journal) is not [var plan]||plan.Target!=edit.Target)return false;
            }
            else if(presentation.Blocker([edit],key=>journal.Contains(key)?journal.Get(key):null) is not null)return false;
        }
        return true;
    }

    GroupUndoPlan? NodeInverse(Session author,long revision,RevisionTarget cell)
    {
        if(blueprints.NodeReviews.Inverse(cell,revision) is not { } inverse)return null;
        var targets=inverse.Select(c=>new TargetBasis(c.Target.ObjectId,c.Target.FieldId,c.BaseVersion)).ToArray();
        var basis=MixedBasis(targets);
        if(!CurrentNodeGroup(author,targets,basis)||NodeSupport(cell) is not [{Required:null}])return null;
        foreach(var edit in inverse.Skip(1))
            if(edit.Target.FieldId==NodeReviewContracts.Binding?
                blueprints.Plan(edit.Target,edit.Value,journal) is not [var plan]||plan.Target!=edit.Target:
                presentation.Blocker([edit],key=>journal.Contains(key)?journal.Get(key):null) is not null)return null;
        return new(targets,basis,inverse);
    }
}
