using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native declarations without an executable body or instances. The
// command participates in the same namespace reservations and journal
// as object/schema/function creation. No new data store or source write.
internal sealed partial class SemanticDeclarationCreation
{
    public const string Type="semantic-create",Form="semantic:new",Description="$description",Group="$browser-group",Folder="$editor-folder",Presence="$semantic-presence",Parent="$extends";
    const string Prefix="semantic:create:",Claim="$declaration";
    public sealed record Declaration(string Name,string Kind,string Description,string? Group,string? Parent=null);
    readonly string projectNamespace;
    readonly HashSet<string> names,paths;
    sealed record Destination(string Manifest,HashSet<string> Names,HashSet<string> Paths);
    readonly Dictionary<string,Destination> managedDestinations=new(StringComparer.Ordinal);
    readonly HashSet<string> liveDestinations=new(StringComparer.Ordinal);
    internal void GrantEmptyManaged(LiveManagedPack pack)
    {
        managedDestinations.Add(pack.Namespace,new(pack.RelativeManifest,new(StringComparer.OrdinalIgnoreCase),new(StringComparer.OrdinalIgnoreCase){"pack.cpack"}));
        liveDestinations.Add(pack.Namespace);
    }
    public string[] ManagedDestinations()=>managedDestinations.Keys.Order(StringComparer.Ordinal).ToArray();
    sealed record Metadata(string Kind,string? Group,string Description,string? Folder,bool Existing,bool DescriptionWritable);
    readonly Dictionary<string,Metadata> nodes=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> currentFolders=new(StringComparer.Ordinal);
    readonly Dictionary<string,Metadata> existing=new(StringComparer.Ordinal);
    const string UsePrefix="$use:",ContainPrefix="$contain:";
    readonly Dictionary<string,HashSet<string>> fixedStructural=new(StringComparer.Ordinal),containments=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,int> originalRelations=new();
    readonly HashSet<string> relationObjects=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> currentParents=new(StringComparer.Ordinal),originalParents=new(StringComparer.Ordinal),previousParents=new(StringComparer.Ordinal);
    readonly HashSet<string> plainInheritance=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> parentChildren=new(StringComparer.Ordinal),outgoingRelations=new(StringComparer.Ordinal);
    readonly HashSet<RevisionTarget> activeRelations=[];
    // Per-declaration incident edges; a group never scans the project.
    readonly Dictionary<string,HashSet<RevisionTarget>> incident=[];
    sealed record RetiredBundle(string Root,RevisionTarget[] Targets,long Revision,string Author);
    readonly Dictionary<string,RetiredBundle> bundles=new(StringComparer.Ordinal);
    readonly Dictionary<long,RetiredBundle> bundlesByRevision=[];
    // Closed, captured ownership groups use the same presence targets
    // and accepted-frame inverse index as native semantic subtrees.
    readonly Dictionary<string,string[]> nativeGroups=new(StringComparer.Ordinal);
    readonly Dictionary<string,(string Code,string[] Ids)> nativeBlockers=new(StringComparer.Ordinal);
    public bool NativeCandidate(string id)=>nativeGroups.ContainsKey(id)||nativeBlockers.ContainsKey(id);
    public (string Code,string[] Ids)? NativeBlocker(string root)
    {
        if(nativeBlockers.TryGetValue(root,out var blocked))return blocked;
        if(!nativeGroups.TryGetValue(root,out var members)||!Present(root))return null;
        var retired=members.Where(individuallyRetired.Contains).ToArray();
        if(retired.Length!=0)return ("native_member_retired",retired);
        var references=members.Where(id=>objectCreation?.Lifetime?.HasIncoming(id)==true).ToArray();
        if(references.Length!=0)return ("native_reference_in_use",references);
        var views=members.SelectMany(id=>nativeViews?.ActiveBindingsFor(id)??[]).Where(id=>!members.Contains(id)).Distinct(StringComparer.Ordinal).ToArray();
        if(views.Length!=0)return ("native_active_view",views);
        if(nativeViews?.GroupValid(members.ToHashSet(StringComparer.Ordinal),false)==false)return ("native_view_binding",members.Where(id=>nativeViews.BoundTarget(id) is not null).ToArray());
        return null;
    }
    readonly HashSet<string> nativeMembers=new(StringComparer.Ordinal),individuallyRetired=new(StringComparer.Ordinal);
    ObjectCreationSpec? objectCreation;
    NativeViewSettings? nativeViews;
    public void AttachViews(NativeViewSettings views)=>nativeViews=views;
    public TypedPackTransfer? TypedTransfer{get;private set;}
    public bool HasNativeGroups=>nativeGroups.Count!=0;
    public bool NativeMember(string id)=>nativeMembers.Contains(id);
    public bool NativeRoot(string id)=>nativeGroups.ContainsKey(id);
    public string[] NativeDeleted(RevisionJournal journal)=>nativeMembers.Where(id=>Absent(id,journal)).Order(StringComparer.Ordinal).ToArray();
    public bool BlocksNativeEdit(RevisionTarget target)
    {
        if(TypedTransfer?.Blocks(target)==true||NativeMember(target.ObjectId)&&Retired(target.ObjectId))return true;
        if(objectCreation?.MarkerName(target) is { } key&&
            nativeGroups.ContainsKey(objectCreation.SchemaFor(key))&&Retired(objectCreation.SchemaFor(key)))return true;
        return false;
    }
    public string? UndoRoot(long revision)=>TypedTransfer?.Active is { } typed&&typed.Revision==revision?typed.Plan.Root:bundlesByRevision.GetValueOrDefault(revision)?.Root??transfers.Values.FirstOrDefault(item=>item.Revision==revision)?.Destination;
    readonly HashSet<string> blockedRemoval=new(StringComparer.Ordinal),retired=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> relationCounts=new(StringComparer.Ordinal),folderChildren=new(StringComparer.Ordinal);
    bool closedRemovalProof;
    // Separate positive proof for transfer; never grants ordinary deletion.
    ClosedContractProof? transferProof;
    bool transferInventory;
    sealed record TransferReceipt(string Destination,long Revision,string Author,(string Source,string Destination)[] Members,RevisionTarget[] OldEdges,RevisionTarget[] NewEdges);
    // Explicit two-member closure. Both newly authored declarations must
    // be known, with unchanged scope and exact tracked edges. No implicit
    // movement of an arbitrary descendant or public CLR type.
    public string? TransferChild(RevisionTarget target)
    {
        if(Marker(target) is not {Kind:"category"} marker||!marker.Name.Contains('/'))return null;
        var parts=target.FieldId[Prefix.Length..].Split(':');
        return parts.Length==4?parts[3]:null;
    }
    (string Source,string Destination)[] TransferMembers(RevisionTarget target)
    {
        if(Transfer(target) is not { } root)return [];
        return TransferChild(target) is { } child?[root,(Id(child),PackPaths.Namespace(root.Destination)+"::"+child)]:[root];
    }
    bool TransferNode(string id)=>nodes.TryGetValue(id,out var node)&&!node.Existing&&Present(id)&&FolderOf(id)==""&&ParentOf(id)==""&&
        folderChildren.GetValueOrDefault(id)==0&&parentChildren.GetValueOrDefault(id)==0;
    RevisionTarget[]? TransferGroupEdges(RevisionTarget target)
    {
        var pairs=TransferMembers(target);
        if(pairs.Length!=2||pairs.Any(pair=>!TransferNode(pair.Source)||!TransferProof(pair.Source)||!TransferProof(pair.Destination)||transferredIds.Contains(pair.Source))||
            nodes[pairs[0].Source].Kind!="category"||nodes[pairs[1].Source].Kind!="concept"||
            !(containments.GetValueOrDefault(pairs[0].Source)??[]).SetEquals([pairs[1].Source])||
            (containments.GetValueOrDefault(pairs[1].Source)?.Count??0)!=0)return null;
        var members=pairs.Select(pair=>pair.Source).ToHashSet(StringComparer.Ordinal);
        var edges=members.SelectMany(id=>incident.GetValueOrDefault(id)??[]).Distinct().OrderBy(edge=>edge.ObjectId,StringComparer.Ordinal).ThenBy(edge=>edge.FieldId,StringComparer.Ordinal).ToArray();
        return edges.Length<=12&&edges.All(edge=>CanEditRelation(edge)&&originalRelations.GetValueOrDefault(edge)==0&&members.Contains(RelationDestination(edge))&&
            (members.Contains(edge.ObjectId)||RelationKind(edge)=="use"&&RootOwned(edge.ObjectId)))?edges:null;
    }
    RevisionTarget[]? TransferPlanEdges(RevisionTarget target)=>TransferChild(target) is not null?TransferGroupEdges(target):
        Transfer(target) is { } pair?TransferEdges(pair.Source):null;
    static RevisionTarget RemapEdge(RevisionTarget edge,(string Source,string Destination)[] pairs)
    {
        string Map(string id)=>pairs.FirstOrDefault(pair=>pair.Source==id).Destination??id;
        return RelationTarget(Map(edge.ObjectId),RelationKind(edge),Map(RelationDestination(edge)));
    }
    // The admitted pack dependency points from ProjectPack to the managed
    // pack. Only existing inbound native use edges can be retargeted here.
    // No reverse dependency, containment/classification or code migration.
    RevisionTarget[]? TransferEdges(string id)
    {
        if(!nodes.TryGetValue(id,out var node)||node.Existing||!Present(id)||FolderOf(id)!=""||ParentOf(id)!=""||
            folderChildren.GetValueOrDefault(id)!=0||parentChildren.GetValueOrDefault(id)!=0)return null;
        var edges=(incident.GetValueOrDefault(id)??[]).OrderBy(edge=>edge.ObjectId,StringComparer.Ordinal).ThenBy(edge=>edge.FieldId,StringComparer.Ordinal).ToArray();
        return edges.Length<=16&&edges.All(edge=>RelationKind(edge)=="use"&&edge.ObjectId!=id&&RootOwned(edge.ObjectId)&&
            RelationDestination(edge)==id&&CanEditRelation(edge)&&originalRelations.GetValueOrDefault(edge)==0)?edges:null;
    }
    readonly Dictionary<string,TransferReceipt> transfers=new(StringComparer.Ordinal);
    readonly HashSet<string> transferredIds=new(StringComparer.Ordinal);
    bool TransferProof(string id)=>transferInventory&&transferProof?.Allows(id)==true;
    public bool TransferUndoAvailable(string id)=>transfers.ContainsKey(id);
    public (string Source,string Destination)? Transfer(RevisionTarget target)
    {
        if(Marker(target) is not { } marker)return null;
        var parts=target.FieldId[Prefix.Length..].Split(':');
        if(parts.Length is not (3 or 4)||!marker.Name.Contains('/'))return null;
        return (Id(parts[2]),Id(marker.Name));
    }
    public bool CanTransfer(RevisionTarget target)=>Transfer(target) is { } pair&&
        !liveDestinations.Contains(PackPaths.Namespace(pair.Destination))&&TransferProof(pair.Source)&&TransferProof(pair.Destination)&&!transferredIds.Contains(pair.Source)&&
        TransferPlanEdges(target) is not null&&nodes[pair.Source].Kind==Marker(target)!.Value.Kind;
    public RevisionTarget[] TransferAffected(RevisionTarget target)=>Transfer(target) is { } pair?
        [..TransferMembers(target).SelectMany(member=>new RevisionTarget[]{new(member.Source,Presence),new(member.Source,Description),new(member.Destination,Description),new(member.Destination,Presence)}),
         ..(TransferPlanEdges(target)??[]).SelectMany(edge=>new[]{edge,RemapEdge(edge,TransferMembers(target))})]:[];
    public string[] TransferChoices(Func<string,bool> visible)=>!transferInventory?[]:nodes.Keys.Where(id=>RootOwned(id)&&visible(id)&&
        TransferProof(id)&&TransferEdges(id) is not null&&!transferredIds.Contains(id)).Order(StringComparer.Ordinal).ToArray();
    public (RevisionTarget[] Targets,bool[] Values,long Revision,string Author)? TransferInverse(string id,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!transfers.TryGetValue(id,out var receipt))return null;
        var sources=receipt.Members.Select(member=>member.Source).ToHashSet(StringComparer.Ordinal);
        if(receipt.Members.Any(member=>!TransferProof(member.Source)||!TransferProof(member.Destination)||!Present(member.Destination)||Present(member.Source)||
            FolderOf(member.Destination)!=""||ParentOf(member.Destination)!=""||folderChildren.GetValueOrDefault(member.Destination)!=0||parentChildren.GetValueOrDefault(member.Destination)!=0||
            get(new(member.Destination,Description))?.Version!=1||
            !(incident.GetValueOrDefault(member.Destination)??[]).SetEquals(receipt.NewEdges.Where(edge=>edge.ObjectId==member.Destination||RelationDestination(edge)==member.Destination)))||
            receipt.OldEdges.Any(edge=>(!sources.Contains(edge.ObjectId)&&!Present(edge.ObjectId))||get(edge)?.Value.ValueKind!=JsonValueKind.False)||
            receipt.NewEdges.Any(edge=>get(edge)?.Version!=1||get(edge)?.Value.ValueKind!=JsonValueKind.True))return null;
        return ([..receipt.Members.SelectMany(member=>new RevisionTarget[]{new(member.Destination,Presence),new(member.Source,Presence)}),..receipt.NewEdges,..receipt.OldEdges],
            [..receipt.Members.SelectMany(_=>new[]{false,true}),..receipt.NewEdges.Select(_=>false),..receipt.OldEdges.Select(_=>true)],receipt.Revision,receipt.Author);
    }
    bool Present(string id)=>!retired.Contains(id);
    public bool Retired(string id)=>retired.Contains(id);
    public bool GroupedRetired(string id)=>bundles.ContainsKey(id);
    public bool CanRetirePotential(string id)=>!transferredIds.Contains(id)&&closedRemovalProof&&(nodes.ContainsKey(id)&&!blockedRemoval.Contains(id)||NativeMember(id));
    public bool CanRetireNow(string id)=>CanRetirePotential(id)&&FolderOf(id)==""&&
        relationCounts.GetValueOrDefault(id)==0&&folderChildren.GetValueOrDefault(id)==0&&
        ParentOf(id)==""&&parentChildren.GetValueOrDefault(id)==0;
    static void ChangeCount(Dictionary<string,int> counts,string id,int delta)
    {if(id.Length>0)counts[id]=checked(counts.GetValueOrDefault(id)+delta);}
    void CountRelation(RevisionTarget target,int delta)
    {
        ChangeCount(relationCounts,target.ObjectId,delta);ChangeCount(relationCounts,RelationDestination(target),delta);ChangeCount(outgoingRelations,target.ObjectId,delta);
        foreach(string id in new[]{target.ObjectId,RelationDestination(target)}.Distinct(StringComparer.Ordinal))
        {
            if(!incident.TryGetValue(id,out var edges))incident.Add(id,edges=[]);
            if(delta>0)edges.Add(target);else edges.Remove(target);
        }
    }
    public static bool GroupShape(IEnumerable<RevisionTarget> targets)
    {
        var items=targets.ToArray();
        return items.Length>=2&&items.All(TypedPackTransfer.IsTarget)||items.Length>=2&&items[0].FieldId==Presence&&items.Count(t=>t.FieldId==Presence)>=2&&
            (items.All(t=>t.FieldId==Presence)||items.Length>=3&&items.Any(IsRelation));
    }
    public (RevisionTarget[] Targets,bool Restore,long? UndoRevision,string? Author)? BundlePlan(string root)
    {
        if(!closedRemovalProof||!NativeRoot(root)&&(!nodes.TryGetValue(root,out var node)||node.Kind!="category"))return null;
        if(bundles.TryGetValue(root,out var bundle))
            return bundle.Root==root&&bundle.Targets.Where(t=>t.FieldId==Presence).All(t=>!Present(t.ObjectId)&&CanRetirePotential(t.ObjectId))&&
                (nativeViews?.GroupValid(bundle.Targets.Where(t=>t.FieldId==Presence).Select(t=>t.ObjectId).ToHashSet(StringComparer.Ordinal),true)??true)?
                (bundle.Targets,true,bundle.Revision,bundle.Author):null;
        if(!Present(root))return null;
        if(nativeGroups.TryGetValue(root,out var native))
        {
            if(native.Any(id=>!Present(id)||individuallyRetired.Contains(id)||objectCreation?.Lifetime?.HasIncoming(id)==true||nativeViews?.ActiveBindingsFor(id).Any(view=>!native.Contains(view,StringComparer.Ordinal))==true)||
                nativeViews?.GroupValid(native.ToHashSet(StringComparer.Ordinal),false)==false)return null;
            // Group members are exact admitted declarations, not arbitrary
            // dependency traversal during Save. Values stay in the same
            // journal targets, inaccessible to mutation until restoration.
            return (native.Select(id=>new RevisionTarget(id,Presence)).ToArray(),false,null,null);
        }
        var members=new HashSet<string>(StringComparer.Ordinal);var stack=new Stack<string>();stack.Push(root);
        while(stack.TryPop(out var id))
        {
            if(!members.Add(id))continue;
            if(members.Count>32||!Present(id)||!CanRetirePotential(id)||FolderOf(id)!=""||folderChildren.GetValueOrDefault(id)!=0||
                ParentOf(id)!=""||parentChildren.GetValueOrDefault(id)!=0||!containments.TryGetValue(id,out var children))return null;
            foreach(string child in children)stack.Push(child);
        }
        if(members.Count<2)return null;
        var edges=members.SelectMany(id=>incident.GetValueOrDefault(id)??[]).Distinct().ToArray();
        if(edges.Length+members.Count>64||edges.Any(edge=>!members.Contains(edge.ObjectId)||!members.Contains(RelationDestination(edge))||!CanEditRelation(edge)))return null;
        var targets=members.Where(id=>id!=root).Order(StringComparer.Ordinal).Prepend(root).Select(id=>new RevisionTarget(id,Presence))
            .Concat(edges.OrderBy(t=>t.ObjectId,StringComparer.Ordinal).ThenBy(t=>t.FieldId,StringComparer.Ordinal)).ToArray();
        return (targets,false,null,null);
    }
    // Explicit bounded union of independently proven, disjoint native bundles.
    // No arbitrary references are inferred and no Save performs a source scan.
    public (RevisionTarget[] Targets,bool Restore,long? UndoRevision,string? Author)? CombinedBundle(string root,string additional)
    {
        var roots=additional.Split(',',StringSplitOptions.None).Prepend(root).ToArray();
        if(roots.Length is <2 or >4||roots.Distinct(StringComparer.Ordinal).Count()!=roots.Length)return null;
        var targets=new List<RevisionTarget>();var seen=new HashSet<RevisionTarget>();
        foreach(string id in roots)
        {
            if(!NativeRoot(id)||BundlePlan(id) is not {Restore:false} plan||targets.Count+plan.Targets.Length>64||
                plan.Targets.Any(target=>!seen.Add(target)))return null;
            targets.AddRange(plan.Targets);
        }
        return (targets.ToArray(),false,null,null);
    }
    public string? AdditionalRoots(RevisionTarget[] targets)
    {
        if(targets.Length<2||BundlePlan(targets[0].ObjectId) is not {Restore:false} first||
            first.Targets.Length>=targets.Length||!first.Targets.SequenceEqual(targets.Take(first.Targets.Length)))return null;
        var roots=new List<string>();int offset=first.Targets.Length;
        while(offset<targets.Length&&roots.Count<3)
        {
            string root=targets[offset].ObjectId;
            if(BundlePlan(root) is not {Restore:false} next||!next.Targets.SequenceEqual(targets.Skip(offset).Take(next.Targets.Length)))return null;
            roots.Add(root);offset+=next.Targets.Length;
        }
        return offset==targets.Length?string.Join(",",roots):null;
    }
    (RevisionTarget[] Targets,bool Restore,long? UndoRevision,string? Author)? BundleForTargets(RevisionTarget[] targets)
    {
        if(targets.Length<2||BundlePlan(targets[0].ObjectId) is not { } first)return null;
        if(first.Targets.SequenceEqual(targets))return first;
        return AdditionalRoots(targets) is { } additional&&CombinedBundle(targets[0].ObjectId,additional) is { } exact&&exact.Targets.SequenceEqual(targets)?exact:null;
    }
    // Shape allowance for journal's per-target check only. The exact
    // aggregate validator below remains mandatory for single and group
    // frames; normal interactive ValidMetadata is never weakened.
    public bool JournalGroupShape(RevisionTarget target,JsonElement value)=>
        CopyShape(target,value)||TypedTransfer?.Shape(target,value)==true||value.ValueKind is JsonValueKind.True or JsonValueKind.False&&
        (target.FieldId==Presence&&(CanRetirePotential(target.ObjectId)||transferredIds.Contains(target.ObjectId)||TransferProof(target.ObjectId)&&nodes.ContainsKey(target.ObjectId))||IsRelation(target)&&(closedRemovalProof&&nodes.ContainsKey(target.ObjectId)&&nodes.ContainsKey(RelationDestination(target))||
            transferInventory&&(RelationKind(target)=="use"&&RootOwned(target.ObjectId)&&HasRelationPanel(target.ObjectId)&&
            (RootOwned(RelationDestination(target))||managedDestinations.ContainsKey(PackPaths.Namespace(RelationDestination(target))))||
            managedDestinations.ContainsKey(PackPaths.Namespace(target.ObjectId))&&PackPaths.Namespace(target.ObjectId)==PackPaths.Namespace(RelationDestination(target))&&
            TransferProof(target.ObjectId)&&TransferProof(RelationDestination(target))&&Local(target) is not null&&Local(new(RelationDestination(target),Claim)) is not null||
            RootOwned(target.ObjectId)&&RootOwned(RelationDestination(target))&&HasRelationPanel(target.ObjectId)&&HasRelationPanel(RelationDestination(target)))));
    public bool ValidateGroup(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.Changes[0].Target.FieldId==Presence&&transfers.ContainsKey(commit.Changes[0].Target.ObjectId))
        {
            var inverse=TransferInverse(commit.Changes[0].Target.ObjectId,key=>state.GetValueOrDefault(key));
            return commit.WorkerOrigin is null&&inverse is { } moved&&commit.Author==moved.Author&&commit.Changes.Length==moved.Targets.Length&&
                commit.Changes.Select(change=>change.Target).SequenceEqual(moved.Targets)&&commit.Changes.Zip(moved.Values).All(pair=>
                    pair.First.Value.ValueKind is JsonValueKind.True or JsonValueKind.False&&pair.First.Value.GetBoolean()==pair.Second&&
                    pair.First.BaseVersion==(state.GetValueOrDefault(pair.First.Target)?.Version??0));
        }
        if(!GroupShape(commit.Changes.Select(change=>change.Target))||
            BundleForTargets(commit.Changes.Select(change=>change.Target).ToArray()) is not { } plan||plan.Restore&&commit.Author!=plan.Author||
            !plan.Targets.SequenceEqual(commit.Changes.Select(change=>change.Target)))return false;
        // The only reviewed group extension is a complete, bounded
        // removal using the same native closure proof. A restore remains
        // the explicit human group Undo; transfers stay excluded above.
        if(commit.WorkerOrigin is { } origin&&(!ReviewedMcp(origin)||plan.Restore||commit.Changes.Length>8||
            BundlePlan(commit.Changes[0].Target.ObjectId) is not {Restore:false} single||
            !single.Targets.SequenceEqual(plan.Targets)))return false;
        return commit.Changes.All(change=>change.Value.ValueKind is JsonValueKind.True or JsonValueKind.False&&change.Value.GetBoolean()==plan.Restore&&
            (state.TryGetValue(change.Target,out var prior)?prior.Version==change.BaseVersion&&prior.Value.ValueKind is JsonValueKind.True or JsonValueKind.False&&prior.Value.GetBoolean()!=plan.Restore:
                !plan.Restore&&change.Target.FieldId==Presence&&change.BaseVersion==0&&
                    (NativeMember(change.Target.ObjectId)||nodes.TryGetValue(change.Target.ObjectId,out var virtualNode)&&!virtualNode.Existing)));
    }
    public bool Overlaps(RevisionTarget left,RevisionTarget right)
    {
        if(TypedPackTransfer.IsTarget(left)||TypedPackTransfer.IsTarget(right))return left.ObjectId==right.ObjectId;
        if(left.FieldId==Presence&&NativeMember(left.ObjectId))
        {
            if(left.ObjectId==right.ObjectId)return true;
            if(objectCreation?.MarkerName(right) is { } key&&
                (objectCreation.SchemaFor(key)==left.ObjectId||objectCreation.Id(key)==left.ObjectId))return true;
        }
        if(right.FieldId==Presence&&NativeMember(right.ObjectId)&&left.FieldId!=Presence)
            return Overlaps(right,left);
        if(left.FieldId==Presence)return IsMetadata(right)&&
            (left.ObjectId==right.ObjectId||IsRelation(right)&&RelationDestination(right)==left.ObjectId);
        return right.FieldId==Presence&&Overlaps(right,left);
    }
    public static bool IsRelation(RevisionTarget target)=>target.FieldId.StartsWith(UsePrefix,StringComparison.Ordinal)||target.FieldId.StartsWith(ContainPrefix,StringComparison.Ordinal);
    public static bool IsMetadata(RevisionTarget target)=>target.FieldId is Description or Folder or Presence or Parent||IsRelation(target);
    public static string RelationKind(RevisionTarget target)=>target.FieldId.StartsWith(ContainPrefix,StringComparison.Ordinal)?"contain":"use";
    public static string RelationDestination(RevisionTarget target)=>target.FieldId[(RelationKind(target)=="contain"?ContainPrefix.Length:UsePrefix.Length)..];
    static RevisionTarget RelationTarget(string id,string relation,string destination)=>new(id,(relation=="contain"?ContainPrefix:UsePrefix)+destination);
    static JsonElement Text(string value)=>JsonSerializer.SerializeToElement(value);
    public string Anchor{get;}
    SemanticDeclarationCreation(string ns,string anchor,IEnumerable<string> names,IEnumerable<string> paths)
    {projectNamespace=ns;Anchor=anchor;this.names=names.ToHashSet(StringComparer.OrdinalIgnoreCase);this.paths=paths.ToHashSet(StringComparer.OrdinalIgnoreCase);}
    public static SemanticDeclarationCreation? Admit(ReconstructionInputs? inputs,ObjectCreationSpec? objects,FunctionCreation? functions)
    {
        if(inputs?.Selection is not { } selection||(objects?.Anchor??functions?.Anchor) is not { } anchor)return null;
        bool integrated=ObjectCreationSpec.Integrated(selection.ObjectSchema);
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        // Closed authoring is already an approved legacy-format scope with
        // literal-only C# and no opaque code or external project pack. Enable
        // semantic editing there only when an actual semantic declaration
        // is admitted. Integrated authored projects keep deletion disabled.
        if(!integrated&&!(objects is {Pair:true,RemovalProof:true}&&project.Elements.Values.Any(locator=>Kind(locator.Kind))))return null;
        string directory=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string prefix=directory.Length==0?"":directory+"/";
        var result=new SemanticDeclarationCreation(project.Namespace,anchor,project.Elements.Keys,inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]));
        if(objects!=null)objects.CopySemantics=result;
        if(integrated&&objects is {Pair:true,RemovalProof:false})result.objectCreation=objects;
        var managed=ManagedPackScope.Admit(inputs);
        if(managed is not null&&selection.ManagedAuthoring)
        {
            // Both paths come from the exact registered captured manifests,
            // never from a requested destination path.
            string virtualRoot=Path.Combine(Path.GetTempPath(),"confectory-managed-semantic-path");
            string rootDirectory=Path.Combine(virtualRoot,directory);
            var manifests=inputs.CatalogManifests().ToArray();
            foreach(var (pack,path) in manifests.Where(row=>managed.Owns(row.Manifest.Namespace+"::Pack")))
            {
                string ownerDirectory=DeclarationInventory.DirectoryPart(path).Replace('\\','/');
                if(manifests.Count(item=>string.Equals(DeclarationInventory.DirectoryPart(item.Path).Replace('\\','/'),ownerDirectory,StringComparison.OrdinalIgnoreCase))!=1)
                    continue; // no separate filename reservation domain

                string ownerPrefix=ownerDirectory.Length==0?"":ownerDirectory+"/";
                string relative=Path.GetRelativePath(rootDirectory,Path.Combine(virtualRoot,path));
                result.managedDestinations.Add(pack.Namespace,new(relative,pack.Elements.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase),
                    inputs.Files.Keys.Where(file=>file.StartsWith(ownerPrefix,StringComparison.OrdinalIgnoreCase))
                        .Select(file=>file[ownerPrefix.Length..].Split('/')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase)));
            }
        }
        foreach(var locator in project.Elements.Values.Where(locator=>Kind(locator.Kind)))
        {
            var declaration=inputs.CatalogDeclaration(selection.Project,locator);
            string? group=declaration.Kind=="concept"?"concept":!declaration.Values.TryGetValue("editorBrowserGroup",out var g)?"concept":
                g.Value.ValueKind==JsonValueKind.String&&BrowserGroup(g.Value.GetString())?g.Value.GetString():null;
            string? folder=!declaration.Values.TryGetValue("editorFolder",out var f)?"":f.Value.ValueKind==JsonValueKind.String?f.Value.GetString():null;
            var node=new Metadata(declaration.Kind,group,declaration.Description,folder,true,
                (declaration.Parent is null||declaration.DescriptionPresent)&&declaration.Description.Length<=1024);
            result.nodes.Add(declaration.Id,node);result.existing.Add(declaration.Id,node);
            result.currentParents.Add(declaration.Id,declaration.Parent??"");result.originalParents.Add(declaration.Id,declaration.Parent??"");
            ChangeCount(result.parentChildren,declaration.Parent??"",1);
            // Native extends merges modules, bindings, descriptions and values.
            // At this boundary admit only plain metadata ancestry; a change
            // must not silently rebind executable providers or data schemas.
            if(declaration.Modules.Count==0&&declaration.Includes.Count==0&&declaration.Provides.Count==0&&
                declaration.Uses.Count==0&&declaration.Contains.Count==0&&declaration.Fields.Count==0&&declaration.Data.Count==0&&
                declaration.Values.Keys.All(key=>key is "editorBrowserGroup" or "editorFolder"))
                result.plainInheritance.Add(declaration.Id);
            if(folder is not null){result.currentFolders.Add(declaration.Id,folder);ChangeCount(result.folderChildren,folder,1);}
        }
        // With no admitted local semantic node, this API can introduce only
        // new isolated category/concept declarations. Their structural
        // adjacency starts empty and is indexed by confirmed creation;
        // no edge to an old nonsemantic declaration can be authored here.
        // Avoid walking unrelated declarations in this common project.
        if(result.nodes.Count==0&&selection.ObjectSchema!=ObjectCreationSpec.DataScope&&result.managedDestinations.Count==0)return result;
        var admitted=new List<Element>();
        foreach(var (manifest,path) in inputs.CatalogManifests())
        foreach(var locator in manifest.Elements.Values)
        {
            var element=inputs.CatalogDeclaration(path,locator);admitted.Add(element);
            result.fixedStructural.Add(element.Id,element.Modules.Concat(element.Includes).Select(edge=>edge.Id)
                .Concat(element.Fields.Values.Where(field=>field.Kind=="compound").Select(field=>field.Type)).ToHashSet(StringComparer.Ordinal));
            result.currentParents.TryAdd(element.Id,element.Parent??"");
            result.containments.Add(element.Id,element.Contains.Select(edge=>edge.Id).ToHashSet(StringComparer.Ordinal));
        }
        // With a real semantic inventory already admitted, ordinary native
        // use/contain can also link a directly owned, non-inherited object
        // to a Category/Concept. Keep schema uses and the shared schema
        // evolution ownership proof untouched; no closed-removal profile
        // or module/provider-bearing object is admitted to this extension.
        if(integrated&&objects?.RemovalProof!=true&&result.nodes.Count!=0)
        {
            var inherited=admitted.Select(element=>element.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
            foreach(var element in admitted.Where(element=>element.Kind=="object"&&PackPaths.Namespace(element.Id)==project.Namespace&&
                element.Parent is null&&!inherited.Contains(element.Id)&&objects?.ImportedObject(element.Id)!=true&&
                element.Modules.Count==0&&element.Provides.Count==0&&
                element.Uses.Count(edge=>edge.Kind=="schema")==1&&element.Uses.All(edge=>edge.Kind is "schema" or "category" or "concept")&&
                element.Contains.All(edge=>edge.Kind is "category" or "concept")))
                result.relationObjects.Add(element.Id);
        }
        foreach(var element in admitted.Where(element=>result.HasRelationPanel(element.Id)))
        foreach(var (kind,edges) in new[]{("use",element.Uses),("contain",element.Contains)})
        foreach(var edge in edges)
        {
            var target=RelationTarget(element.Id,kind,edge.Id);
            if(!result.RelationPair(target.ObjectId,edge.Id)||result.RelationElementKind(edge.Id)!=edge.Kind)continue;
            result.originalRelations[target]=result.originalRelations.GetValueOrDefault(target)+1;
            if(result.activeRelations.Add(target))result.CountRelation(target,1);
        }
        foreach(var element in admitted)result.IndexCopySource(element);
        // Existing closed-body proof is necessary, not sufficient: unknown
        // metadata might denote an element. Only the native editor group and
        // folder keys on local semantic declarations are understood here.
        if(result.managedDestinations.Count!=0){result.transferProof=new ClosedContractProof(inputs);result.TypedTransfer=TypedPackTransfer.Admit(inputs,result.transferProof,objects);}
        result.transferInventory=result.managedDestinations.Count!=0&&result.transferProof?.Enabled==true&&admitted.All(element=>
            element.Values.All(pair=>Kind(element.Kind)&&pair.Key is "editorBrowserGroup" or "editorFolder"&&pair.Value.Value.ValueKind==JsonValueKind.String));
        result.closedRemovalProof=objects?.RemovalProof==true&&admitted.All(element=>
            (NativeProjectView.ClosedPresentation(element)||element.Values.All(pair=>result.nodes.ContainsKey(element.Id)&&pair.Key is "editorBrowserGroup" or "editorFolder"&&
                pair.Value.Value.ValueKind==JsonValueKind.String)));
        if(result.closedRemovalProof)
            foreach(var (id,node) in result.existing)
            {
                var declaration=admitted.Single(element=>element.Id==id);
                if(project.Entry==id||project.Always.Any(edge=>edge.Id==id)||project.Targets.Values.Any(edge=>edge.Id==id)||
                    declaration.Parent is not null||declaration.Uses.Count!=0||declaration.Contains.Count!=0||
                    declaration.Modules.Count!=0||declaration.Provides.Count!=0||node.Folder is null||node.Group is null||
                    admitted.Any(element=>ObjectCreationSpec.References(element,id))||
                    admitted.Any(element=>element.Values.TryGetValue("editorFolder",out var value)&&value.Value.ValueKind==JsonValueKind.String&&value.Value.GetString()==id))
                    result.blockedRemoval.Add(id);
            }
        if(result.closedRemovalProof&&selection is {Authored:false,ObjectSchema:ObjectCreationSpec.DataScope}&&objects is not null)
            result.AdmitNativeGroups(project,admitted,objects);
        return result;
    }
    void AdmitNativeGroups(Manifest project,List<Element> declarations,ObjectCreationSpec objects)
    {
        objectCreation=objects;
        var inventory=declarations.ToDictionary(e=>e.Id,StringComparer.Ordinal);
        bool Local(Element e)=>PackPaths.Namespace(e.Id)==project.Namespace;
        bool NoExtraEdges(Element e)=>e.Parent is null&&e.Modules.Count==0&&e.Includes.Count==0&&e.Requires.Count==0&&e.Defaults.Count==0&&
            e.Contains.Count==0&&e.Values.Count==0&&e.Options.Count==0&&e.Imports.Count==0;
        void Add(string root,IEnumerable<string> children)
        {
            var ids=children.Order(StringComparer.Ordinal).Prepend(root).ToArray();
            var set=ids.ToHashSet(StringComparer.Ordinal);
            if(ids.Length is <2 or >32||ids.Length!=set.Count||ids.Any(id=>!inventory.TryGetValue(id,out var e)||!Local(e)||nativeMembers.Contains(id)))return;
            var roots=ids.Where(id=>id==objects.Anchor||project.Entry==id||project.Always.Any(edge=>edge.Id==id)||project.Targets.Values.Any(edge=>edge.Id==id)).ToArray();
            if(roots.Length!=0){nativeBlockers[root]=("native_manifest_root",roots);return;}
            // All native declaration references are evaluated once at
            // admission: includes/provides/requires, signatures/imports,
            // data, fields, ancestry, and manifest roots. No Save scan.
            var blockers=declarations.Where(e=>!set.Contains(e.Id)&&ids.Any(id=>ObjectCreationSpec.References(e,id)))
                .Select(e=>e.Id).Order(StringComparer.Ordinal).ToArray();
            if(blockers.Length!=0){nativeBlockers[root]=("native_dependency",blockers);return;}
            nativeGroups.Add(root,ids);nativeMembers.UnionWith(ids);
        }
        foreach(var (schema,consumers) in objects.NativeGroupCandidates())
        {
            var root=inventory[schema];
            // Primitive data objects and their exact direct schema use
            // only. Any reference/contract elsewhere vetoes the bundle.
            if(!NoExtraEdges(root)||root.Uses.Count!=0||root.Provides.Count!=0||
                consumers.Any(id=>!NoExtraEdges(inventory[id])||inventory[id].Provides.Count!=0))continue;
            var views=declarations.Where(view=>Local(view)&&NativeProjectView.ClosedPresentation(view)&&
                consumers.Contains(view.Uses.Single().Id,StringComparer.Ordinal)).Select(view=>view.Id);
            Add(schema,consumers.Concat(views));
        }
        foreach(var function in declarations.Where(e=>e.Kind=="function"&&Local(e)&&NoExtraEdges(e)&&e.Uses.Count==0&&e.Provides.Count==1))
        {
            if(!function.Provides.TryGetValue(function.Id,out var provide)||!inventory.TryGetValue(provide.Id,out var implementation)||
                implementation.Kind!="implementation"||implementation.Function!=function.Id||!NoExtraEdges(implementation)||
                implementation.Uses.Count!=0||implementation.Provides.Count!=0||implementation.Bodies.Count==0||
                implementation.Bodies.Values.Any(body=>body.SourceKind!="csharp")||function.Signature is null||implementation.Signature is null||
                function.Signature.Format()!=implementation.Signature.Format())continue;
            // The established closed-data admission has already proven
            // every body is a literal return (no arbitrary C# references).
            // Native function/provider edges are the only internal edges.
            Add(function.Id,[implementation.Id]);
        }
    }
    public bool IsKnown(string id)=>nodes.ContainsKey(id);
    // Initial fields are derived solely from approved declaration bytes. Old
    // journals did not contain these targets; creation receipt layout stays
    // unchanged. New nodes start with a virtual root at version zero.
    public IEnumerable<(string Id,TargetProjectField[] Fields)> InitialFields()
    {
        foreach(var (id,node) in existing)
        {
            var fields=new List<TargetProjectField>();
            if(node.DescriptionWritable)fields.Add(new(Description,"string",true,Text(node.Description)));
            if(node.Folder is not null&&node.Group is not null&&CanMove(id,node.Folder))
                fields.Add(new(Folder,"string",true,Text(node.Folder)));
            if(CanEditParent(id))fields.Add(new(Parent,"string",true,Text(ParentOf(id))));
            if(closedRemovalProof)fields.Add(new(Presence,"bool",CanRetirePotential(id),JsonSerializer.SerializeToElement(true)));
            foreach(var target in originalRelations.Keys.Where(target=>target.ObjectId==id&&CanEditRelation(target)))
                fields.Add(new(target.FieldId,"bool",true,JsonSerializer.SerializeToElement(true)));
            yield return (id,fields.ToArray());
        }
        foreach(string id in relationObjects)
            yield return (id,originalRelations.Keys.Where(target=>target.ObjectId==id&&CanEditRelation(target))
                .Select(target=>new TargetProjectField(target.FieldId,"bool",true,JsonSerializer.SerializeToElement(true))).ToArray());
    }
    public string[] FolderChoices(string id,Func<string,bool> visible)=>nodes.TryGetValue(id,out var node)&&node.Group is not null?
        nodes.Where(pair=>RootOwned(pair.Key)&&Present(pair.Key)&&pair.Value.Kind=="category"&&pair.Value.Group==node.Group&&pair.Key!=id&&visible(pair.Key))
            .Select(pair=>pair.Key).Order(StringComparer.Ordinal).Prepend("").ToArray():[];
    public string FolderOf(string id)=>currentFolders.GetValueOrDefault(id,"");
    bool CanMove(string id,string destination)
    {
        if(!RootOwned(id)||destination.Length!=0&&!RootOwned(destination)||!Present(id)||!nodes.TryGetValue(id,out var node)||node.Group is null||node.Folder is null)return false;
        // A classification edge has no inheritance meaning. A chain must
        // remain local, same-group, category-only and acyclic; unknown
        // existing metadata is not silently repaired.
        var visited=new HashSet<string>(StringComparer.Ordinal){id};
        string cursor=destination;
        while(cursor.Length!=0)
        {
            if(!visited.Add(cursor)||!Present(cursor)||!nodes.TryGetValue(cursor,out var parent)||parent.Kind!="category"||
                parent.Group!=node.Group||!currentFolders.TryGetValue(cursor,out var next))return false;
            cursor=next;
        }
        return true;
    }
    public bool HasRelationPanel(string id)=>RootOwned(id)&&(nodes.ContainsKey(id)||relationObjects.Contains(id));
    string? RelationElementKind(string id)=>nodes.TryGetValue(id,out var node)?node.Kind:relationObjects.Contains(id)?"object":null;
    bool RelationPair(string source,string destination)=>HasRelationPanel(source)&&HasRelationPanel(destination)&&
        (nodes.ContainsKey(source)||nodes.ContainsKey(destination));
    // Authored data can be used by a concept. It stays under its
    // own schema. Never infer containment, a reverse edit or a grant.
    bool CanUseData(string id)=>nodes.TryGetValue(id,out var node)&&node.Kind=="concept"&&RootOwned(id)&&Present(id)&&
        objectCreation is {NominalAuthoring:true,RemovalProof:false};
    bool DirectUse(string owner,string id)=>CanUseData(owner)&&objectCreation!.DirectPair(id)&&TypedTransfer?.Destination(id)==null;
    public string[] DataUses(string owner,Func<string,bool> visible)=>CanUseData(owner)?objectCreation!.DirectPairs()
        .Where(id=>TypedTransfer?.Destination(id)==null&&visible(id)).Order(StringComparer.Ordinal).ToArray():[];
    public bool CanEditRelation(RevisionTarget target)=>IsRelation(target)&&Present(target.ObjectId)&&
        Present(RelationDestination(target))&&originalRelations.GetValueOrDefault(target)<=1&&
        (RelationPair(target.ObjectId,RelationDestination(target))||
         RelationKind(target)=="use"&&DirectUse(target.ObjectId,RelationDestination(target)));
    public string[] RelationChoices(string owner,Func<string,bool> visible)=>nodes.Keys.Concat(relationObjects)
        .Where(id=>Present(id)&&visible(id)&&RelationPair(owner,id)).Order(StringComparer.Ordinal).ToArray();
    bool CanContain(string id,string destination)
    {
        var done=new HashSet<string>(StringComparer.Ordinal);
        var remaining=new Stack<string>();remaining.Push(destination);
        while(remaining.TryPop(out var current))
        {
            if(current==id)return false;
            if(!done.Add(current))continue;
            if(!fixedStructural.TryGetValue(current,out var fixedEdges)||!containments.TryGetValue(current,out var children))return false;
            foreach(var edge in fixedEdges.Concat(children))remaining.Push(edge);
            if(currentParents.GetValueOrDefault(current,"") is {Length:>0} parent)remaining.Push(parent);
        }
        return true;
    }
    public string ParentOf(string id)=>currentParents.GetValueOrDefault(id,"");
    public string? PreviousParent(string id)=>previousParents.GetValueOrDefault(id);
    bool PlainChain(string id,string kind)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        while(id.Length!=0)
        {
            if(!RootOwned(id)||!seen.Add(id)||!Present(id)||!nodes.TryGetValue(id,out var node)||node.Kind!=kind||
                !plainInheritance.Contains(id)||outgoingRelations.GetValueOrDefault(id)!=0)return false;
            id=ParentOf(id);
        }
        return true;
    }
    public bool CanEditParent(string id)=>RootOwned(id)&&nodes.TryGetValue(id,out var node)&&PlainChain(id,node.Kind);
    bool ValidParent(string id,string parent)=>CanEditParent(id)&&
        (parent.Length==0||PlainChain(parent,nodes[id].Kind)&&CanContain(id,parent));
    public string[] ParentChoices(string id,Func<string,bool> visible)=>nodes.TryGetValue(id,out var node)?
        nodes.Where(pair=>RootOwned(pair.Key)&&pair.Key!=id&&pair.Value.Kind==node.Kind&&visible(pair.Key)&&Present(pair.Key))
            .Select(pair=>pair.Key).Order(StringComparer.Ordinal).Prepend("").ToArray():[];
    public string[] VariationChoices(Func<string,bool> visible)=>nodes.Keys.Where(id=>visible(id)&&CanEditParent(id)).Order(StringComparer.Ordinal).ToArray();
    public bool CanCreateParent(RevisionTarget target,JsonElement value)=>target.FieldId==Parent&&
        nodes.TryGetValue(target.ObjectId,out var node)&&!node.Existing&&value.ValueKind==JsonValueKind.String&&
        value.GetString() is {Length:>0} parent&&ValidParent(target.ObjectId,parent);
    bool ValidRelation(RevisionTarget target,JsonElement value)=>CanEditRelation(target)&&value.ValueKind is JsonValueKind.True or JsonValueKind.False&&
        value.GetBoolean()!=activeRelations.Contains(target)&&(!value.GetBoolean()||RelationKind(target)=="use"||CanContain(target.ObjectId,RelationDestination(target)));
    public bool CanCreateRelation(RevisionTarget target,JsonElement value)=>IsRelation(target)&&
        originalRelations.GetValueOrDefault(target)==0&&value.ValueKind==JsonValueKind.True&&ValidRelation(target,value);
    public bool ValidMetadata(RevisionTarget target,JsonElement value)
    {
        if(target.FieldId==Presence)return CanRetirePotential(target.ObjectId)&&!NativeMember(target.ObjectId)&&!bundles.ContainsKey(target.ObjectId)&&
            value.ValueKind is JsonValueKind.True or JsonValueKind.False&&
            value.GetBoolean()!=Present(target.ObjectId)&&(value.GetBoolean()||CanRetireNow(target.ObjectId));
        if(!Present(target.ObjectId))return false;
        if(IsRelation(target))return ValidRelation(target,value);
        if(!nodes.TryGetValue(target.ObjectId,out var node)||value.ValueKind!=JsonValueKind.String)return false;
        if(target.FieldId==Description)return node.DescriptionWritable&&DescriptionValue(value);
        if(target.FieldId==Parent)return value.GetString()!.Length<=256&&ValidParent(target.ObjectId,value.GetString()!);
        return target.FieldId==Folder&&value.GetString()!.Length<=256&&CanMove(target.ObjectId,value.GetString()!);
    }
    public bool CanCreatePresence(RevisionTarget target,JsonElement value)=>target.FieldId==Presence&&
        nodes.TryGetValue(target.ObjectId,out var node)&&!node.Existing&&ValidMetadata(target,value)&&value.ValueKind==JsonValueKind.False;
    public bool HasPresence(string id)=>(closedRemovalProof||transferredIds.Contains(id))&&nodes.ContainsKey(id);
    public bool CanCreateFolder(RevisionTarget target,JsonElement value)=>target.FieldId==Folder&&
        nodes.TryGetValue(target.ObjectId,out var node)&&!node.Existing&&ValidMetadata(target,value)&&value.GetString()!="";
    public bool CanEditFolder(string id)=>nodes.TryGetValue(id,out var node)&&node.Folder is not null&&CanMove(id,FolderOf(id));
    public void ObserveApplied(RevisionCommit commit)
    {
        if(TypedTransfer?.Observe(commit)==true)return;
        bool copying=ObjectCreationSpec.CopyTarget(commit.Changes[0].Target);
        if(copying&&commit.Changes[0].Value.ValueKind==JsonValueKind.False){RetireCopiedTree(commit);return;}
        bool creating=copying||Marker(commit.Changes[0].Target) is not null;
        var transfer=Transfer(commit.Changes[0].Target);
        bool undoTransfer=commit.Changes[0].Target.FieldId==Presence&&transfers.ContainsKey(commit.Changes[0].Target.ObjectId)&&commit.Changes.Length>=2;
        if(transfer is { } pair)
        {
            var members=TransferMembers(commit.Changes[0].Target);
            foreach(var member in members){transferredIds.Add(member.Source);transferredIds.Add(member.Destination);}
            var oldEdges=commit.Changes.Where(change=>IsRelation(change.Target)&&change.Value.ValueKind==JsonValueKind.False).Select(change=>change.Target).ToArray();
            var newEdges=oldEdges.Select(edge=>RemapEdge(edge,members)).ToArray();
            transfers.Add(pair.Destination,new(pair.Destination,commit.Revision,commit.Author,members,oldEdges,newEdges));
        }
        if(undoTransfer)transfers.Remove(commit.Changes[0].Target.ObjectId);
        if(transferInventory&&(!creating||copying)&&!undoTransfer&&commit.Changes.Any(change=>!IsMetadata(change.Target)&&
            !(change.Target.FieldId.Length>0&&char.IsAsciiLetter(change.Target.FieldId[0])&&change.Target.FieldId.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_')&&
              change.Value.ValueKind is JsonValueKind.Number or JsonValueKind.String or JsonValueKind.True or JsonValueKind.False)))
            transferInventory=false;

        if(objectCreation?.IsRetirement(commit.Changes[0].Target,commit.Changes[0].Value,out var singleId,out bool singlePresent)==true)
        {if(singlePresent)individuallyRetired.Remove(singleId);else individuallyRetired.Add(singleId);}
        if(!undoTransfer&&commit.Changes.Length>=2&&commit.Changes[0].Target.FieldId==Presence&&GroupShape(commit.Changes.Select(change=>change.Target)))
        {
            var presence=commit.Changes.Where(change=>change.Target.FieldId==Presence).ToArray();
            if(commit.Changes[0].Value.GetBoolean())
            {
                bundlesByRevision.Remove(bundles[presence[0].Target.ObjectId].Revision);
                foreach(var member in presence)bundles.Remove(member.Target.ObjectId);
            }
            else
            {
                var bundle=new RetiredBundle(commit.Changes[0].Target.ObjectId,commit.Changes.Select(change=>change.Target).ToArray(),commit.Revision,commit.Author);
                bundlesByRevision.Add(bundle.Revision,bundle);
                foreach(var member in presence)bundles.Add(member.Target.ObjectId,bundle);
            }
        }
        foreach(var change in commit.Changes)
        {
            if(Marker(change.Target) is { } marker)
            {
                var definition=Read(marker.Kind,marker.Name,change.Value)!;
                var id=Id(marker.Name);
                nodes.Add(id,new(definition.Kind,definition.Group??"concept",definition.Description,"",false,true));
                currentFolders.Add(id,"");fixedStructural.Add(id,[]);containments.Add(id,[]);
                currentParents.Add(id,"");plainInheritance.Add(id);
            }
            else if(IsRelation(change.Target))
            {
                bool present=change.Value.GetBoolean();
                if(present)activeRelations.Add(change.Target);else activeRelations.Remove(change.Target);
                CountRelation(change.Target,present?1:-1);
                if(RelationKind(change.Target)=="contain")
                {
                    var edges=containments[change.Target.ObjectId];
                    if(present)edges.Add(RelationDestination(change.Target));else edges.Remove(RelationDestination(change.Target));
                }
            }
            else if(change.Target.FieldId==Folder)
            {
                if(copying&&!nodes.ContainsKey(change.Target.ObjectId))generatedDataFolders.Add(change.Target.ObjectId);
                classified.GetValueOrDefault(FolderOf(change.Target.ObjectId))?.Remove(change.Target.ObjectId);
                IndexFolder(change.Target.ObjectId,change.Value.GetString()!);
                ChangeCount(folderChildren,FolderOf(change.Target.ObjectId),-1);
                currentFolders[change.Target.ObjectId]=change.Value.GetString()!;
                ChangeCount(folderChildren,FolderOf(change.Target.ObjectId),1);
            }
            else if(change.Target.FieldId==Parent)
            {
                if(!creating)previousParents[change.Target.ObjectId]=ParentOf(change.Target.ObjectId);
                ChangeCount(parentChildren,ParentOf(change.Target.ObjectId),-1);
                currentParents[change.Target.ObjectId]=change.Value.GetString()!;
                ChangeCount(parentChildren,ParentOf(change.Target.ObjectId),1);
            }
            else if(change.Target.FieldId==Presence)
            {
                if(change.Value.GetBoolean())retired.Remove(change.Target.ObjectId);else retired.Add(change.Target.ObjectId);
            }
        }
    }
    bool RootOwned(string id)=>PackPaths.Namespace(id)==projectNamespace;
    string Owner(string name)=>name.Contains('/')?name.Split('/')[0]:projectNamespace;
    static string NativeName(string name)=>name.Contains('/')?name.Split('/')[^1]:name;
    string Id(string name)=>Owner(name)+"::"+NativeName(name);
    static string FileName(string name)=>"overlay-declaration-"+NativeName(name)+".celem";
    bool CanName(string? name)
    {
        if(name is null||name.Count(c=>c=='/')>1||!Regex.IsMatch(NativeName(name),@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant))return false;
        if(!name.Contains('/'))return !names.Contains(name)&&!paths.Contains(FileName(name));
        return managedDestinations.TryGetValue(Owner(name),out var destination)&&!destination.Names.Contains(NativeName(name))&&!destination.Paths.Contains(FileName(name));
    }
    static bool Kind(string? kind)=>kind is "category" or "concept";
    static bool BrowserGroup(string? group)=>group is "concept" or "info" or "feature" or "module";
    static bool DescriptionValue(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString()!.Length<=1024;
    public (string Kind,string Name)? Marker(RevisionTarget target)
    {
        if(target.ObjectId!=Anchor||target.FieldId is not { } field||!field.StartsWith(Prefix,StringComparison.Ordinal))return null;
        var parts=field[Prefix.Length..].Split(':');
        if(parts is [var kind,var name]&&Kind(kind)&&CanName(name))return (kind,name);
        // One explicit native containment bundle: fresh ProjectPack
        // Category and fresh Concept. The two names encode target-only
        // claim identities; values remain outside preflight.
        if(parts is ["category",var root,var child]&&!root.Contains('/')&&!child.Contains('/')&&
            !root.Equals(child,StringComparison.OrdinalIgnoreCase)&&CanName(root)&&CanName(child))return ("category",root);
        // Explicit category + concept transfer, both to the same approved
        // management pack, with their native names retained.
        if(parts is ["category",var folder,var original,var member]&&folder.Contains('/')&&!original.Contains('/')&&!member.Contains('/')&&
            NativeName(folder)==original&&!original.Equals(member,StringComparison.OrdinalIgnoreCase)&&CanName(folder)&&CanName(original)&&CanName(member)&&
            CanName(Owner(folder)+"/"+member))return ("category",folder);
        // Root to a specifically admitted management pack, same local name.
        return parts is [var movedKind,var destination,var source]&&Kind(movedKind)&&CanName(destination)&&CanName(source)&&
            destination.Contains('/')&&!source.Contains('/')&&NativeName(destination)==source?(movedKind,destination):null;
    }
    RevisionTarget Marker(string kind,string name)=>new(Anchor,Prefix+kind+":"+name);
    RevisionTarget ClaimTarget(string name)=>new(Id(name),Claim);
    RevisionTarget DescriptionTarget(string name)=>new(Id(name),Description);
    RevisionTarget GroupTarget(string name)=>new(Id(name),Group);
    public string? BundleChild(RevisionTarget target)
    {
        if(Marker(target) is not {Kind:"category"} marker||marker.Name.Contains('/'))return null;
        var parts=target.FieldId[Prefix.Length..].Split(':');
        return parts.Length==3?parts[2]:null;
    }
    public RevisionTarget[] Claims(RevisionTarget target)=>Marker(target) is { } marker?
        BundleChild(target) is { } child?[ClaimTarget(marker.Name),ClaimTarget(child)]:
        TransferChild(target) is { } member?[ClaimTarget(marker.Name),ClaimTarget(Owner(marker.Name)+"/"+member)]:[ClaimTarget(marker.Name)]:[];
    string? Local(RevisionTarget target)
    {
        var parts=target.ObjectId.Split("::",StringSplitOptions.None);
        if(parts is not [var owner,var name])return null;
        string marker=owner==projectNamespace?name:owner+"/"+name;
        return CanName(marker)?marker:null;
    }
    static bool Shape(JsonElement value,params string[] names)=>value.ValueKind==JsonValueKind.Object&&
        value.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(names.Order(StringComparer.Ordinal));
    static string Source(Declaration value,string id)=>$"{value.Kind} {id}"+(value.Parent is null?"":" extends "+value.Parent)+$" {{ description {JsonSerializer.Serialize(value.Description)}; "+
        (value.Group is null?"":$"value editorBrowserGroup = {JsonSerializer.Serialize(value.Group)}; ")+"}\n";
    Declaration? Read(string kind,string name,JsonElement value)
    {
        bool bundle=kind=="category"&&Shape(value,"description","group","childDescription")&&
            DescriptionValue(value.GetProperty("childDescription"));
        if((!Shape(value,"description","group")&&!Shape(value,"description","group","parent")&&!bundle)||
            !DescriptionValue(value.GetProperty("description")))return null;
        var group=value.GetProperty("group");
        if(kind=="category"?(group.ValueKind!=JsonValueKind.String||!BrowserGroup(group.GetString())):group.ValueKind!=JsonValueKind.Null)return null;
        string? parent=null;
        if(value.TryGetProperty("parent",out var parentValue))
        {
            if(parentValue.ValueKind!=JsonValueKind.String||parentValue.GetString() is not {Length:>0 and <=256} chosen)return null;
            parent=chosen;
        }
        var definition=new Declaration(name,kind,value.GetProperty("description").GetString()!,kind=="category"?group.GetString():null,parent);
        try
        {
            var parsed=new Parser(Source(definition,Id(name)),"<semantic-creation>").ParseElement();
            if(parsed.Id!=Id(name)||parsed.Kind!=kind||parsed.Description!=definition.Description||parsed.Parent!=definition.Parent)return null;
        }
        catch(BuildError){return null;}
        return definition;
    }
    // Exact eight-change recipe using two ordinary declaration plans
    // plus one native containment. Both endpoints are new, so the
    // admitted graph cannot contain a backward path or external edge.
    RevisionChange[]? DeclarationBundle(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(BundleChild(target) is not { } child||Marker(target) is not { } marker||get(target) is not null||
            !Shape(value,"description","group","childDescription")||!DescriptionValue(value.GetProperty("description"))||
            !DescriptionValue(value.GetProperty("childDescription"))||value.GetProperty("group").ValueKind!=JsonValueKind.String||
            value.GetProperty("group").GetString()!="concept")return null;
        var rootValue=JsonSerializer.SerializeToElement(new{description=value.GetProperty("description").GetString(),group="concept"});
        var childValue=JsonSerializer.SerializeToElement(new{description=value.GetProperty("childDescription").GetString(),group=(string?)null});
        var root=Plan(Marker("category",marker.Name),rootValue,get);
        var leaf=Plan(Marker("concept",child),childValue,get);
        var edge=RelationTarget(Id(marker.Name),"contain",Id(child));
        if(root is not {Length:4}||leaf is not {Length:3}||get(edge) is not null)return null;
        return [new(target,0,value),..root.Skip(1),..leaf,new(edge,0,JsonSerializer.SerializeToElement(true))];
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(BundleChild(target) is not null)return DeclarationBundle(target,value,get);
        if(value.ValueKind==JsonValueKind.Object&&value.TryGetProperty("childDescription",out _))return null;
        if(Transfer(target) is { } pair)
        {
            if(!CanTransfer(target)||get(new(pair.Source,Description)) is not { } current)return null;
            var node=nodes[pair.Source];
            if(!JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(new{description=current.Value.GetString(),group=node.Kind=="category"?node.Group:null})))return null;
        }
        if(Marker(target) is not { } marker||get(target) is not null||get(ClaimTarget(marker.Name)) is not null||
            get(new(Id(marker.Name),"$contract")) is not null||Read(marker.Kind,marker.Name,value) is not { } definition||
            definition.Parent is { } parent&&(Owner(marker.Name)!=projectNamespace||!PlainChain(parent,definition.Kind)))return null;
        var result=new List<RevisionChange>{
            new(target,0,value),new(ClaimTarget(marker.Name),0,JsonSerializer.SerializeToElement("semantic:"+marker.Kind)),
            new(DescriptionTarget(marker.Name),0,JsonSerializer.SerializeToElement(definition.Description))};
        if(definition.Group is { } group)result.Add(new(GroupTarget(marker.Name),0,JsonSerializer.SerializeToElement(group)));
        if(definition.Parent is { } chosenParent)result.Add(new(new(Id(marker.Name),Parent),0,Text(chosenParent)));
        if(Transfer(target) is { } moved)
        {
            var members=TransferMembers(target);
            if(TransferChild(target) is { } child)
            {
                if(get(new(Id(child),Description)) is not { } childDescription)return null;
                string name=Owner(Marker(target)!.Value.Name)+"/"+child;
                var childValue=JsonSerializer.SerializeToElement(new{description=childDescription.Value.GetString(),group=(string?)null});
                if(Plan(Marker("concept",name),childValue,get) is not {Length:3} childPlan)return null;
                result.AddRange(childPlan);
            }
            foreach(var member in members)
                result.Add(new(new(member.Source,Presence),get(new(member.Source,Presence))?.Version??0,JsonSerializer.SerializeToElement(false)));
            foreach(var edge in TransferPlanEdges(target)!)
            {
                var next=RemapEdge(edge,members);
                if(get(edge) is not { } prior||prior.Value.ValueKind!=JsonValueKind.True||get(next) is not null)return null;
                result.Add(new(edge,prior.Version,JsonSerializer.SerializeToElement(false)));
                result.Add(new(next,0,JsonSerializer.SerializeToElement(true)));
            }
        }
        return result.ToArray();
    }
    // Shape only; aggregate ValidateCreation must prove the complete
    // fresh-endpoint bundle. Ordinary missing-endpoint relation commits
    // still fail their existing exact native relation validator.
    bool FreshBundleEdge(RevisionTarget target,JsonElement value)=>IsRelation(target)&&RelationKind(target)=="contain"&&
        value.ValueKind==JsonValueKind.True&&target.ObjectId!=RelationDestination(target)&&RootOwned(target.ObjectId)&&
        RootOwned(RelationDestination(target))&&!nodes.ContainsKey(target.ObjectId)&&!nodes.ContainsKey(RelationDestination(target))&&
        Local(target) is not null&&Local(new(RelationDestination(target),Claim)) is not null;
    public bool CanInitialize(RevisionTarget target,JsonElement value)=>
        CanCreateFolder(target,value)||CanCreateRelation(target,value)||FreshBundleEdge(target,value)||CanCreatePresence(target,value)||CanCreateParent(target,value)|| (Marker(target) is { } marker?Read(marker.Kind,marker.Name,value) is not null:
        Local(target) is not null&&(target.FieldId==Claim&&value.ValueKind==JsonValueKind.String&&value.GetString() is "semantic:category" or "semantic:concept"||
            target.FieldId==Description&&DescriptionValue(value)||target.FieldId==Parent&&value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0 and <=256}||
            target.FieldId==Group&&value.ValueKind==JsonValueKind.String&&BrowserGroup(value.GetString())));
    public bool ValidField(RevisionTarget target,JsonElement value)=>ValidMetadata(target,value);
    static bool ReviewedMcp(RevisionWorkerOrigin origin)=>origin.Helper=="local-mcp"&&origin.Task=="mcp-"+origin.Worker&&
        origin.Dependencies is null&&origin.Projection is null;
    public bool ValidateCreation(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var markers=commit.Changes.Where(change=>Marker(change.Target) is not null).ToArray();
        if(markers.Length==0)return false;
        var marker=markers[0];
        bool bundle=BundleChild(marker.Target) is not null;
        bool transferGroup=TransferChild(marker.Target) is not null;
        if(transferGroup?(markers.Length!=2||commit.WorkerOrigin is not null):
            bundle?(markers.Length!=2||commit.WorkerOrigin is null||!ReviewedMcp(commit.WorkerOrigin)):
            (markers.Length!=1||commit.WorkerOrigin is not null&&(!ReviewedMcp(commit.WorkerOrigin)||
                Transfer(marker.Target) is not null||Marker(marker.Target) is not { } reviewed||reviewed.Name.Contains('/'))))return false;
        return Plan(marker.Target,marker.Value,key=>state.GetValueOrDefault(key)) is { } expected&&expected.Length==commit.Changes.Length&&
            expected.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    }
    public IEnumerable<Declaration> Created(RevisionJournal journal)=>journal.Targets(Anchor).Where(target=>Marker(target) is {} m&&!undoneCopies.Contains(Id(m.Name)))
        .OrderBy(target=>target.FieldId,StringComparer.Ordinal).Select(target=>
        {
            var marker=Marker(target)!.Value;return ReadCreated(marker.Kind,marker.Name,journal,target);
        });
    public Declaration ReadCreated(string kind,string name,RevisionJournal journal,RevisionTarget? receipt=null)
    {
        var initial=Read(kind,name,journal.Get(receipt??Marker(kind,name)).Value)!;
        var parentTarget=new RevisionTarget(Id(name),Parent);
        string? parent=journal.Contains(parentTarget)?journal.Get(parentTarget).Value.GetString():null;
        return initial with{Description=journal.Get(DescriptionTarget(name)).Value.GetString()!,Parent=string.IsNullOrEmpty(parent)?null:parent};
    }
    public bool Absent(string id,RevisionJournal journal)=>journal.Contains(new(id,Presence))&&!journal.Get(new(id,Presence)).Value.GetBoolean();
    public string[] DeletedExisting(RevisionJournal journal)=>existing.Keys.Where(id=>Absent(id,journal)).Order(StringComparer.Ordinal).ToArray();
    public sealed record MetadataEdit(string Id,string Field,string Value);
    public MetadataEdit[] Edits(RevisionJournal journal)
    {
        var edits=new List<MetadataEdit>();
        foreach(var id in existing.Keys)
        {
            if(Absent(id,journal))continue;
            foreach(var field in new[]{Description,Folder,Parent})
            {
                var target=new RevisionTarget(id,field);
                if(journal.Contains(target)&&journal.Get(target).Version>1&&
                    (field!=Parent||journal.Get(target).Value.GetString()!=originalParents[id]))
                    edits.Add(new(id,field,journal.Get(target).Value.GetString()!));
            }
        }
        foreach(var item in Created(journal))
        {
            var id=Id(item.Name);if(Absent(id,journal))continue;var target=new RevisionTarget(id,Folder);
            if(journal.Contains(target))edits.Add(new(id,Folder,journal.Get(target).Value.GetString()!));
        }
        foreach(var id in generatedDataFolders.Where(id=>!individuallyRetired.Contains(id)).Order(StringComparer.Ordinal))
            edits.Add(new(id,Folder,FolderOf(id)));
        foreach(var id in existing.Keys.Concat(relationObjects).Concat(Created(journal).Select(item=>Id(item.Name))).Where(id=>!Absent(id,journal)))
            foreach(var target in journal.Targets(id).Where(IsRelation))
            {
                bool present=journal.Get(target).Value.GetBoolean();
                if(present!=(originalRelations.GetValueOrDefault(target)>0))
                    edits.Add(new(id,target.FieldId,present?"true":"false"));
            }
        return edits.ToArray();
    }
    // Parser-validated source and a trivia-aware token walk. Only the
    // requested native literal is replaced, or the exact statement added.
    static readonly Regex MetadataTokens=new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*|[{};=]|[^\s]",RegexOptions.CultureInvariant);
    public void ApplyManagedMetadata(string manifest,Dictionary<string,byte[]> files,MetadataEdit[] edits)
    {
        foreach(var group in edits.GroupBy(edit=>PackPaths.Namespace(edit.Id),StringComparer.Ordinal))
        {
            string path=group.Key==projectNamespace?manifest:Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,managedDestinations[group.Key].Manifest));
            ApplyMetadata(path,files,group.ToArray());
        }
    }
    public static void ApplyMetadata(string manifest,Dictionary<string,byte[]> files,MetadataEdit[] edits)
    {
        if(edits.Length==0)return;
        var registered=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        foreach(var edit in edits)
        {
            if(PackPaths.Namespace(edit.Id)!=registered.Namespace||!registered.Elements.TryGetValue(edit.Id.Split("::")[1],out var locator)||
                !(Kind(locator.Kind)||locator.Kind=="object"&&(edit.Field==Folder||IsRelation(new(edit.Id,edit.Field)))||
                    locator.Kind=="schema"&&edit.Field==Parent))
                throw new InvalidDataException("Metadata owner not registered");
            string path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,locator.Path));
            byte[] original=files[path];string text=LegacyRead.Decode(original);
            var before=new Parser(text,path).ParseElement();
            string literal=JsonSerializer.Serialize(edit.Value);
            var relationTarget=new RevisionTarget(edit.Id,edit.Field);
            if(IsRelation(relationTarget))
            {
                string relation=RelationKind(relationTarget),destination=RelationDestination(relationTarget);
                var destName=destination.Split("::")[1];
                var destinationManifest=registered;
                string destinationNamespace=PackPaths.Namespace(destination);
                if(destinationNamespace!=registered.Namespace)
                {
                    if(relation!="use"||edit.Value!="true"||!registered.Dependencies.ContainsKey(destinationNamespace)||
                        !registered.Registry.TryGetValue(destinationNamespace,out var registration))
                        throw new InvalidDataException("Unproved cross-pack relation");
                    string dependencyPath=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,registration.Path));
                    if(!files.TryGetValue(dependencyPath,out var dependencyBytes))throw new InvalidDataException("Missing registered relation dependency");
                    destinationManifest=new Parser(LegacyRead.Decode(dependencyBytes),dependencyPath).ParseManifest();
                    if(destinationManifest.Namespace!=destinationNamespace)throw new InvalidDataException("Relation dependency namespace differs");
                }
                if(!destinationManifest.Elements.TryGetValue(destName,out var dest)||
                    !(Kind(dest.Kind)||dest.Kind=="object"&&Kind(locator.Kind))||
                    !(Kind(locator.Kind)||Kind(dest.Kind)))
                    throw new InvalidDataException("Reconstructed relation destination not registered");
                var references=relation=="contain"?before.Contains:before.Uses;
                var matches=references.Where(edge=>edge.Id==destination&&edge.Kind==dest.Kind).ToArray();
                if(edit.Value=="true")
                {
                    if(matches.Length!=0)throw new InvalidDataException("Duplicate reconstructed relation");
                    text=LegacyDirectDataEdit.InsertStatement(text,$"{relation} {dest.Kind} {destination};");
                }
                else
                {
                    if(matches is not [var match])throw new InvalidDataException("Exact relation source not found");
                    int start=LegacyScalarEdit.Offset(text,match.Loc);
                    var statement=Regex.Match(text[start..],@"\A"+relation+@"\s+"+dest.Kind+@"\s+"+Regex.Escape(destination)+@"\s*;",RegexOptions.CultureInvariant);
                    // The admitted grammar may include comments between tokens.
                    // Locate the exact semicolon using the same trivia-aware walk.
                    if(!statement.Success)
                    {
                        var parts=MetadataTokens.Matches(text,start).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).TakeWhile(token=>token.Value!=";").ToArray();
                        if(parts.Length==0||parts[0].Index!=start||parts[0].Value!=relation||
                            string.Concat(parts.Skip(1).Select(token=>token.Value))!=dest.Kind+destination)
                            throw new InvalidDataException("Exact relation token range not proven");
                        int semicolon=MetadataTokens.Matches(text,parts[^1].Index+parts[^1].Length).First(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).Index;
                        if(text[semicolon]!=';')throw new InvalidDataException("Relation terminator not proven");
                        // Preserve internal comments/trivia: remove just the
                        // native tokens and semicolon, leaving surrounding bytes.
                        var spans=parts.Select(token=>(token.Index,token.Length)).Append((semicolon,1)).OrderByDescending(span=>span.Item1);
                        foreach(var span in spans)text=text.Remove(span.Item1,span.Item2);
                    }
                    else text=text.Remove(start,statement.Length);
                }
                var afterRelation=new Parser(text,path).ParseElement();
                var actual=relation=="contain"?afterRelation.Contains:afterRelation.Uses;
                if(afterRelation.Id!=edit.Id||afterRelation.Kind!=before.Kind||
                    actual.Count(edge=>edge.Id==destination&&edge.Kind==dest.Kind)!=(edit.Value=="true"?1:0))
                    throw new InvalidDataException("Reconstructed relation mismatch");
                byte[] relationBytes=LegacyRead.Encode(text,LegacyRead.HasBom(original));File.WriteAllBytes(path,relationBytes);files[path]=relationBytes;
                continue;
            }
            var tokens=MetadataTokens.Matches(text).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).ToArray();
            if(edit.Field==Parent)
            {
                int brace=Array.FindIndex(tokens,token=>token.Value=="{");
                if(brace<1)throw new InvalidDataException("Native inheritance header missing");
                string prefix=before.Kind+before.Id;int header=0;string observed="";
                while(header<brace&&observed.Length<prefix.Length)observed+=tokens[header++].Value;
                if(observed!=prefix)throw new InvalidDataException("Native declaration header identity differs");
                int extends=header<brace&&tokens[header].Value=="extends"?header:-1;
                if(before.Parent is null)
                {
                    if(extends>=0||edit.Value.Length==0)throw new InvalidDataException("Unexpected inheritance delta");
                    text=text.Insert(tokens[brace].Index," extends "+edit.Value+" ");
                }
                else
                {
                    if(extends<1||string.Concat(tokens[(extends+1)..brace].Select(token=>token.Value))!=before.Parent)
                        throw new InvalidDataException("Exact native parent header not proven");
                    // Preserve trivia: remove exact header tokens; insert the
                    // replacement at the native extends position when needed.
                    int start=tokens[extends].Index;
                    foreach(var token in tokens[extends..brace].Reverse())text=text.Remove(token.Index,token.Length);
                    if(edit.Value.Length!=0)text=text.Insert(start,"extends "+edit.Value+" ");
                }
                var afterParent=new Parser(text,path).ParseElement();
                if(afterParent.Id!=edit.Id||afterParent.Kind!=before.Kind||afterParent.Parent!=(edit.Value.Length==0?null:edit.Value))
                    throw new InvalidDataException("Reconstructed inheritance differs");
                byte[] parentBytes=LegacyRead.Encode(text,LegacyRead.HasBom(original));File.WriteAllBytes(path,parentBytes);files[path]=parentBytes;
                continue;
            }
            // Categories/concepts have no compound data body. A statement
            // starts immediately after the outer brace or a semicolon.
            Match? selected=null;
            for(int i=1;i<tokens.Length;i++)
            {
                if(tokens[i-1].Value is not ("{" or ";"))continue;
                if(edit.Field==Description&&tokens[i].Value=="description"){selected=tokens[i+1];break;}
                if(edit.Field==Folder&&tokens[i].Value=="value"&&tokens[i+1].Value=="editorFolder"&&tokens[i+2].Value=="=")
                {selected=tokens[i+3];break;}
            }
            bool present=edit.Field==Description?before.DescriptionPresent:before.Values.ContainsKey("editorFolder");
            if(present!=(selected is not null))throw new InvalidDataException("Metadata literal location not proven");
            if(selected is not null)
            {
                string expected=edit.Field==Description?before.Description:before.Values["editorFolder"].Value.GetString()!;
                if(JsonSerializer.Deserialize<string>(selected.Value)!=expected)throw new InvalidDataException("Metadata literal mismatch");
                text=text[..selected.Index]+literal+text[(selected.Index+selected.Length)..];
            }
            else text=LegacyDirectDataEdit.InsertStatement(text,edit.Field==Description?$"description {literal};":$"value editorFolder = {literal};");
            var after=new Parser(text,path).ParseElement();
            if(after.Id!=edit.Id||after.Kind!=before.Kind||after.Parent!=before.Parent||
                (edit.Field==Description?after.Description!=edit.Value:after.Values["editorFolder"].Value.GetString()!=edit.Value))
                throw new InvalidDataException("Reconstructed native metadata mismatch");
            byte[] bytes=LegacyRead.Encode(text,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
        }
    }
    public string DeclarationId(Declaration item)=>Id(item.Name);
    public TargetProjectField[] Fields(Declaration item,RevisionJournal journal)
    {
        var result=new List<TargetProjectField>{new(Description,"string",true,journal.Get(DescriptionTarget(item.Name)).Value)};
        if(item.Group is not null)result.Add(new(Group,"string",false,journal.Get(GroupTarget(item.Name)).Value));
        return result.ToArray();
    }
    public void Materialize(string manifest,Dictionary<string,byte[]> files,Declaration[] declarations)
    {
        foreach(var group in declarations.GroupBy(item=>Owner(item.Name),StringComparer.Ordinal))
        {
            string destination=group.Key==projectNamespace?manifest:Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,managedDestinations[group.Key].Manifest));
            if(!files.ContainsKey(destination)||new Parser(LegacyRead.Decode(files[destination]),destination).ParseManifest().Namespace!=group.Key)
                throw new InvalidDataException("Approved semantic declaration manifest differs");
            MaterializeOwner(destination,files,group.ToArray());
        }
    }
    void MaterializeOwner(string manifest,Dictionary<string,byte[]> files,Declaration[] declarations)
    {
        byte[] prior=files[manifest];string text=LegacyRead.Decode(prior);
        foreach(var item in declarations)
        {
            string path=Path.Combine(Path.GetDirectoryName(manifest)!,FileName(item.Name));
            if(files.ContainsKey(path))throw new InvalidDataException("Semantic declaration path collision");
            string source=Source(item,Id(item.Name));var parsed=new Parser(source,path).ParseElement();
            if(parsed.Kind!=item.Kind||parsed.Id!=Id(item.Name)||parsed.Description!=item.Description||parsed.Parent!=item.Parent||
                (item.Group is null?parsed.Values.Count!=0:parsed.Values.Count!=1||parsed.Values["editorBrowserGroup"].Value.GetString()!=item.Group))
                throw new InvalidDataException("Semantic declaration reconstruction mismatch");
            byte[] bytes=LegacyRead.Encode(source,false);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {NativeName(item.Name)} {item.Kind} {JsonSerializer.Serialize(FileName(item.Name))};");
        }
        var next=new Parser(text,manifest).ParseManifest();
        if(declarations.Any(item=>!next.Elements.TryGetValue(NativeName(item.Name),out var locator)||locator.Kind!=item.Kind||locator.Path!=FileName(item.Name)))
            throw new InvalidDataException("Semantic declaration registration mismatch");
        byte[] edited=LegacyRead.Encode(text,LegacyRead.HasBom(prior));File.WriteAllBytes(manifest,edited);files[manifest]=edited;
    }
}
