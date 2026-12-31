using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// The Finder tree follows explicit native editorFolder edges only. A
// classification descendant outside the copy grammar blocks the whole plan.
internal sealed partial class SemanticDeclarationCreation
{
    readonly Dictionary<string,HashSet<string>> classified=new(StringComparer.Ordinal);
    readonly HashSet<string> unsupportedCopy=new(StringComparer.Ordinal),undoneCopies=new(StringComparer.Ordinal);
    readonly HashSet<string> generatedDataFolders=new(StringComparer.Ordinal);

    void IndexCopySource(Element element)
    {
        // Keep unauthorized or unsupported descendants in the closure.
        // A reference from another pack must block a partial subtree.
        if(!nodes.ContainsKey(element.Id)&&element.Values.TryGetValue("editorFolder",out var f))
        {
            if(f.Value.ValueKind!=JsonValueKind.String){unsupportedCopy.Add(element.Id);return;}
            string folder=f.Value.GetString()!;
            if(folder.Length!=0&&RootOwned(folder))
            {
                currentFolders[element.Id]=folder;
                ChangeCount(folderChildren,folder,1);
            }
            else if(folder.Length!=0)unsupportedCopy.Add(element.Id);
        }
        IndexFolder(element.Id,FolderOf(element.Id));
        if(!nodes.ContainsKey(element.Id))return;
        if(element.Values.Keys.Any(k=>k is not ("editorFolder" or "editorBrowserGroup")||k=="editorBrowserGroup"&&element.Kind!="category")||
           element.Modules.Count+element.Includes.Count+element.Requires.Count+element.Defaults.Count+element.Provides.Count+
           element.Fields.Count+element.Data.Count+element.Options.Count+element.Imports.Count+element.Bodies.Count!=0||
           element.Function!=null||element.Tool!=null||element.Signature!=null||
           element.Uses.Count+element.Contains.Count!=outgoingRelations.GetValueOrDefault(element.Id))
            unsupportedCopy.Add(element.Id);
    }
    void IndexFolder(string id,string folder)
    {
        if(folder.Length==0)return;
        if(!classified.TryGetValue(folder,out var set))classified.Add(folder,set=new(StringComparer.Ordinal));
        set.Add(id);
    }
    internal bool CopySource(string id)
    {
        if(!RootOwned(id)||!Present(id)||individuallyRetired.Contains(id)||transferredIds.Contains(id)||unsupportedCopy.Contains(id))return false;
        var folder=FolderOf(id);
        if(nodes.TryGetValue(id,out var node))
        {
            if(!node.DescriptionWritable||!CanMove(id,folder)||ParentOf(id)!=""&&!CanEditParent(id))return false;
            return CopyEdges(id).All(edge=>CanEditRelation(edge)&&nodes.ContainsKey(RelationDestination(edge)));
        }
        // The native data reuse command has no semantic relation clauses.
        if(outgoingRelations.GetValueOrDefault(id)!=0)return false;
        return folder==""||nodes.TryGetValue(folder,out var category)&&category is {Kind:"category",Group:"concept"}&&CanEditFolder(folder);
    }
    IEnumerable<RevisionTarget> CopyEdges(string id)=>incident.TryGetValue(id,out var edges)?
        edges.Where(edge=>edge.ObjectId==id).OrderBy(edge=>edge.FieldId,StringComparer.Ordinal):[];
    internal IEnumerable<string> CopyDependencies(string id)=>CopyEdges(id).Select(RelationDestination)
        .Append(FolderOf(id)).Append(ParentOf(id)).Where(value=>value.Length!=0);

    internal string[]? ExpandCopies(string[] roots)
    {
        var all=new HashSet<string>(roots,StringComparer.Ordinal);
        if(all.Count!=roots.Length||roots.Length is 0 or >16)return null;
        var pending=new Queue<string>(roots);
        while(pending.TryDequeue(out var id))
        {
            if(!CopySource(id))return null;
            if(nodes.GetValueOrDefault(id)?.Kind!="category"||!classified.TryGetValue(id,out var children))continue;
            foreach(var child in children)
            {
                if(!Present(child)||individuallyRetired.Contains(child)||!all.Add(child))continue;
                if(all.Count>16)return null;
                pending.Enqueue(child);
            }
        }
        if(!roots.Any(nodes.ContainsKey))return roots;
        var ordered=new List<string>();
        while(all.Count!=0)
        {
            var next=all.Where(id=>!all.Contains(FolderOf(id))&&!all.Contains(ParentOf(id))).Order(StringComparer.Ordinal).FirstOrDefault();
            if(next==null)return null;
            all.Remove(next);ordered.Add(next);
        }
        return ordered.ToArray();
    }
    internal bool ExactCopies(RevisionTarget[] heads)
    {
        var roots=heads.Where(t=>!t.FieldId.EndsWith(":child",StringComparison.Ordinal)).Select(t=>t.ObjectId).ToArray();
        return ExpandCopies(roots) is {} order&&order.SequenceEqual(heads.Select(t=>t.ObjectId));
    }
    internal RevisionTarget? CopyMarkerFor(string source,string name)=>
        nodes.TryGetValue(source,out var node)&&!name.Contains('/')&&CanName(name)?Marker(node.Kind,name):null;

    // Reuse the native declaration planner. Internal parents may not yet
    // exist in the pre-commit state. Resolve only the proven source edges
    // through the complete injective map, never by display text.
    internal bool AppendCopy(string source,string name,Dictionary<string,string> map,
        Func<RevisionTarget,RevisionValue?> get,List<RevisionChange> changes)
    {
        string dest=map[source];
        string Map(string id)=>map.GetValueOrDefault(id,id);
        if(nodes.TryGetValue(source,out var node))
        {
            if(CopyMarkerFor(source,name) is not {} marker||get(new(source,Description)) is not {} text)return false;
            var value=JsonSerializer.SerializeToElement(new{description=text.Value.GetString(),group=node.Kind=="category"?node.Group:null});
            if(Plan(marker,value,get) is not {} declaration)return false;
            changes.AddRange(declaration);
            if(ParentOf(source) is {Length:>0} parent)
                changes.Add(new(new(dest,Parent),0,Text(Map(parent))));
            foreach(var edge in CopyEdges(source))
                changes.Add(new(RelationTarget(dest,RelationKind(edge),Map(RelationDestination(edge))),0,JsonSerializer.SerializeToElement(true)));
        }
        if(FolderOf(source) is {Length:>0} folder)
            changes.Add(new(new(dest,Folder),0,Text(Map(folder))));
        return true;
    }
    // Per-target admission only. DeclarationReservations verifies the full
    // native expansion and basis, including every descendant, on replay.
    bool CopyShape(RevisionTarget target,JsonElement value)=>RootOwned(target.ObjectId)&&Local(target)!=null&&
        !nodes.ContainsKey(target.ObjectId)&&
        (target.FieldId==Folder&&value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0 and <=256}||
         IsRelation(target)&&RootOwned(RelationDestination(target))&&value.ValueKind==JsonValueKind.True);

    void RetireCopiedTree(RevisionCommit commit)
    {
        foreach(var head in commit.Changes.TakeWhile(c=>ObjectCreationSpec.CopyTarget(c.Target)))
        {
            var id=Id(head.Target.FieldId.Split(':')[2]);
            if(!nodes.ContainsKey(id)&&!generatedDataFolders.Contains(id))continue;
            var folder=FolderOf(id);
            classified.GetValueOrDefault(folder)?.Remove(id);
            ChangeCount(folderChildren,folder,-1);
            currentFolders.Remove(id);generatedDataFolders.Remove(id);
            if(!nodes.Remove(id))continue;
            ChangeCount(parentChildren,ParentOf(id),-1);
            foreach(var edge in CopyEdges(id).ToArray()){activeRelations.Remove(edge);CountRelation(edge,-1);}
            fixedStructural.Remove(id);containments.Remove(id);currentParents.Remove(id);plainInheritance.Remove(id);
            retired.Add(id);undoneCopies.Add(id);
        }
    }
}
