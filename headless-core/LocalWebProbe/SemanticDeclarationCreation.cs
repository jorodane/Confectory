using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native declarations without an executable body or instances. The
// command participates in the same namespace reservations and journal
// as object/schema/function creation. No new data store or source write.
internal sealed class SemanticDeclarationCreation
{
    public const string Type="semantic-create",Form="semantic:new",Description="$description",Group="$browser-group",Folder="$editor-folder",Presence="$semantic-presence";
    const string Prefix="semantic:create:",Claim="$declaration";
    public sealed record Declaration(string Name,string Kind,string Description,string? Group);
    readonly string projectNamespace;
    readonly HashSet<string> names,paths;
    sealed record Metadata(string Kind,string? Group,string Description,string? Folder,bool Existing,bool DescriptionWritable);
    readonly Dictionary<string,Metadata> nodes=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> currentFolders=new(StringComparer.Ordinal);
    readonly Dictionary<string,Metadata> existing=new(StringComparer.Ordinal);
    const string UsePrefix="$use:",ContainPrefix="$contain:";
    readonly Dictionary<string,HashSet<string>> fixedStructural=new(StringComparer.Ordinal),containments=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,int> originalRelations=new();
    readonly HashSet<RevisionTarget> activeRelations=[];
    readonly HashSet<string> blockedRemoval=new(StringComparer.Ordinal),retired=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> relationCounts=new(StringComparer.Ordinal),folderChildren=new(StringComparer.Ordinal);
    bool closedRemovalProof;
    bool Present(string id)=>!retired.Contains(id);
    public bool Retired(string id)=>retired.Contains(id);
    public bool CanRetirePotential(string id)=>closedRemovalProof&&nodes.ContainsKey(id)&&!blockedRemoval.Contains(id);
    public bool CanRetireNow(string id)=>CanRetirePotential(id)&&FolderOf(id)==""&&
        relationCounts.GetValueOrDefault(id)==0&&folderChildren.GetValueOrDefault(id)==0;
    static void ChangeCount(Dictionary<string,int> counts,string id,int delta)
    {if(id.Length>0)counts[id]=checked(counts.GetValueOrDefault(id)+delta);}
    void CountRelation(RevisionTarget target,int delta)
    {ChangeCount(relationCounts,target.ObjectId,delta);ChangeCount(relationCounts,RelationDestination(target),delta);}
    public bool Overlaps(RevisionTarget left,RevisionTarget right)
    {
        if(left.FieldId==Presence)return IsMetadata(right)&&
            (left.ObjectId==right.ObjectId||IsRelation(right)&&RelationDestination(right)==left.ObjectId);
        return right.FieldId==Presence&&Overlaps(right,left);
    }
    public static bool IsRelation(RevisionTarget target)=>target.FieldId.StartsWith(UsePrefix,StringComparison.Ordinal)||target.FieldId.StartsWith(ContainPrefix,StringComparison.Ordinal);
    public static bool IsMetadata(RevisionTarget target)=>target.FieldId is Description or Folder or Presence||IsRelation(target);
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
        foreach(var locator in project.Elements.Values.Where(locator=>Kind(locator.Kind)))
        {
            var declaration=inputs.CatalogDeclaration(selection.Project,locator);
            string? group=declaration.Kind=="concept"?"concept":!declaration.Values.TryGetValue("editorBrowserGroup",out var g)?"concept":
                g.Value.ValueKind==JsonValueKind.String&&BrowserGroup(g.Value.GetString())?g.Value.GetString():null;
            string? folder=!declaration.Values.TryGetValue("editorFolder",out var f)?"":f.Value.ValueKind==JsonValueKind.String?f.Value.GetString():null;
            var node=new Metadata(declaration.Kind,group,declaration.Description,folder,true,
                (declaration.Parent is null||declaration.DescriptionPresent)&&declaration.Description.Length<=1024);
            result.nodes.Add(declaration.Id,node);result.existing.Add(declaration.Id,node);
            if(folder is not null){result.currentFolders.Add(declaration.Id,folder);ChangeCount(result.folderChildren,folder,1);}
        }
        // With no admitted local semantic node, this API can introduce only
        // new isolated category/concept declarations. Their structural
        // adjacency starts empty and is indexed by confirmed creation;
        // no edge to an old nonsemantic declaration can be authored here.
        // Avoid walking unrelated declarations in this common project.
        if(result.nodes.Count==0)return result;
        var admitted=new List<Element>();
        foreach(var (manifest,path) in inputs.CatalogManifests())
        foreach(var locator in manifest.Elements.Values)
        {
            var element=inputs.CatalogDeclaration(path,locator);admitted.Add(element);
            result.fixedStructural.Add(element.Id,element.Modules.Concat(element.Includes).Select(edge=>edge.Id)
                .Concat(element.Fields.Values.Where(field=>field.Kind=="compound").Select(field=>field.Type))
                .Concat(element.Parent is null?[]:[element.Parent]).ToHashSet(StringComparer.Ordinal));
            result.containments.Add(element.Id,element.Contains.Select(edge=>edge.Id).ToHashSet(StringComparer.Ordinal));
            if(!result.nodes.ContainsKey(element.Id))continue;
            foreach(var (kind,edges) in new[]{("use",element.Uses),("contain",element.Contains)})
            foreach(var edge in edges)
            {
                if(!result.nodes.TryGetValue(edge.Id,out var destination)||destination.Kind!=edge.Kind)continue;
                var target=RelationTarget(element.Id,kind,edge.Id);
                result.originalRelations[target]=result.originalRelations.GetValueOrDefault(target)+1;
                if(result.activeRelations.Add(target))result.CountRelation(target,1);
            }
        }
        // Existing closed-body proof is necessary, not sufficient: unknown
        // metadata might denote an element. Only the native editor group and
        // folder keys on local semantic declarations are understood here.
        result.closedRemovalProof=objects?.RemovalProof==true&&admitted.All(element=>
            element.Values.All(pair=>result.nodes.ContainsKey(element.Id)&&pair.Key is "editorBrowserGroup" or "editorFolder"&&
                pair.Value.Value.ValueKind==JsonValueKind.String));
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
        return result;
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
            if(closedRemovalProof)fields.Add(new(Presence,"bool",CanRetirePotential(id),JsonSerializer.SerializeToElement(true)));
            foreach(var target in originalRelations.Keys.Where(target=>target.ObjectId==id&&CanEditRelation(target)))
                fields.Add(new(target.FieldId,"bool",true,JsonSerializer.SerializeToElement(true)));
            yield return (id,fields.ToArray());
        }
    }
    public string[] FolderChoices(string id,Func<string,bool> visible)=>nodes.TryGetValue(id,out var node)&&node.Group is not null?
        nodes.Where(pair=>Present(pair.Key)&&pair.Value.Kind=="category"&&pair.Value.Group==node.Group&&pair.Key!=id&&visible(pair.Key))
            .Select(pair=>pair.Key).Order(StringComparer.Ordinal).Prepend("").ToArray():[];
    public string FolderOf(string id)=>currentFolders.GetValueOrDefault(id,"");
    bool CanMove(string id,string destination)
    {
        if(!Present(id)||!nodes.TryGetValue(id,out var node)||node.Group is null||node.Folder is null)return false;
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
    public bool CanEditRelation(RevisionTarget target)=>IsRelation(target)&&Present(target.ObjectId)&&nodes.ContainsKey(target.ObjectId)&&
        Present(RelationDestination(target))&&nodes.ContainsKey(RelationDestination(target))&&originalRelations.GetValueOrDefault(target)<=1;
    public string[] RelationChoices(Func<string,bool> visible)=>nodes.Keys.Where(id=>Present(id)&&visible(id)).Order(StringComparer.Ordinal).ToArray();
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
        }
        return true;
    }
    bool ValidRelation(RevisionTarget target,JsonElement value)=>CanEditRelation(target)&&value.ValueKind is JsonValueKind.True or JsonValueKind.False&&
        value.GetBoolean()!=activeRelations.Contains(target)&&(!value.GetBoolean()||RelationKind(target)=="use"||CanContain(target.ObjectId,RelationDestination(target)));
    public bool CanCreateRelation(RevisionTarget target,JsonElement value)=>IsRelation(target)&&
        originalRelations.GetValueOrDefault(target)==0&&value.ValueKind==JsonValueKind.True&&ValidRelation(target,value);
    public bool ValidMetadata(RevisionTarget target,JsonElement value)
    {
        if(target.FieldId==Presence)return CanRetirePotential(target.ObjectId)&&
            value.ValueKind is JsonValueKind.True or JsonValueKind.False&&
            value.GetBoolean()!=Present(target.ObjectId)&&(value.GetBoolean()||CanRetireNow(target.ObjectId));
        if(!Present(target.ObjectId))return false;
        if(IsRelation(target))return ValidRelation(target,value);
        if(!nodes.TryGetValue(target.ObjectId,out var node)||value.ValueKind!=JsonValueKind.String)return false;
        if(target.FieldId==Description)return node.DescriptionWritable&&DescriptionValue(value);
        return target.FieldId==Folder&&value.GetString()!.Length<=256&&CanMove(target.ObjectId,value.GetString()!);
    }
    public bool CanCreatePresence(RevisionTarget target,JsonElement value)=>target.FieldId==Presence&&
        nodes.TryGetValue(target.ObjectId,out var node)&&!node.Existing&&ValidMetadata(target,value)&&value.ValueKind==JsonValueKind.False;
    public bool HasPresence(string id)=>closedRemovalProof&&nodes.ContainsKey(id);
    public bool CanCreateFolder(RevisionTarget target,JsonElement value)=>target.FieldId==Folder&&
        nodes.TryGetValue(target.ObjectId,out var node)&&!node.Existing&&ValidMetadata(target,value)&&value.GetString()!="";
    public bool CanEditFolder(string id)=>nodes.TryGetValue(id,out var node)&&node.Folder is not null&&CanMove(id,FolderOf(id));
    public void ObserveApplied(RevisionCommit commit)
    {
        foreach(var change in commit.Changes)
        {
            if(Marker(change.Target) is { } marker)
            {
                var definition=Read(marker.Kind,marker.Name,change.Value)!;
                var id=Id(marker.Name);
                nodes.Add(id,new(definition.Kind,definition.Group??"concept",definition.Description,"",false,true));
                currentFolders.Add(id,"");fixedStructural.Add(id,[]);containments.Add(id,[]);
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
                ChangeCount(folderChildren,FolderOf(change.Target.ObjectId),-1);
                currentFolders[change.Target.ObjectId]=change.Value.GetString()!;
                ChangeCount(folderChildren,FolderOf(change.Target.ObjectId),1);
            }
            else if(change.Target.FieldId==Presence)
            {
                if(change.Value.GetBoolean())retired.Remove(change.Target.ObjectId);else retired.Add(change.Target.ObjectId);
            }
        }
    }
    string Id(string name)=>projectNamespace+"::"+name;
    static string FileName(string name)=>"overlay-declaration-"+name+".celem";
    bool CanName(string? name)=>name is not null&&Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&
        !names.Contains(name)&&!paths.Contains(FileName(name));
    static bool Kind(string? kind)=>kind is "category" or "concept";
    static bool BrowserGroup(string? group)=>group is "concept" or "info" or "feature" or "module";
    static bool DescriptionValue(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString()!.Length<=1024;
    public (string Kind,string Name)? Marker(RevisionTarget target)
    {
        if(target.ObjectId!=Anchor||target.FieldId is not { } field||!field.StartsWith(Prefix,StringComparison.Ordinal))return null;
        var parts=field[Prefix.Length..].Split(':');
        return parts is [var kind,var name]&&Kind(kind)&&CanName(name)?(kind,name):null;
    }
    RevisionTarget Marker(string kind,string name)=>new(Anchor,Prefix+kind+":"+name);
    RevisionTarget ClaimTarget(string name)=>new(Id(name),Claim);
    RevisionTarget DescriptionTarget(string name)=>new(Id(name),Description);
    RevisionTarget GroupTarget(string name)=>new(Id(name),Group);
    public RevisionTarget[] Claims(RevisionTarget target)=>Marker(target) is { } marker?[ClaimTarget(marker.Name)]:[];
    string? Local(RevisionTarget target)=>target.ObjectId.StartsWith(projectNamespace+"::",StringComparison.Ordinal)&&
        CanName(target.ObjectId[(projectNamespace.Length+2)..])?target.ObjectId[(projectNamespace.Length+2)..]:null;
    static bool Shape(JsonElement value,params string[] names)=>value.ValueKind==JsonValueKind.Object&&
        value.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(names.Order(StringComparer.Ordinal));
    static string Source(Declaration value,string id)=>$"{value.Kind} {id} {{ description {JsonSerializer.Serialize(value.Description)}; "+
        (value.Group is null?"":$"value editorBrowserGroup = {JsonSerializer.Serialize(value.Group)}; ")+"}\n";
    Declaration? Read(string kind,string name,JsonElement value)
    {
        if(!Shape(value,"description","group")||!DescriptionValue(value.GetProperty("description")))return null;
        var group=value.GetProperty("group");
        if(kind=="category"?(group.ValueKind!=JsonValueKind.String||!BrowserGroup(group.GetString())):group.ValueKind!=JsonValueKind.Null)return null;
        var definition=new Declaration(name,kind,value.GetProperty("description").GetString()!,kind=="category"?group.GetString():null);
        try
        {
            var parsed=new Parser(Source(definition,Id(name)),"<semantic-creation>").ParseElement();
            if(parsed.Id!=Id(name)||parsed.Kind!=kind||parsed.Description!=definition.Description)return null;
        }
        catch(BuildError){return null;}
        return definition;
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains)
    {
        if(Marker(target) is not { } marker||contains(target)||contains(ClaimTarget(marker.Name))||
            contains(new(Id(marker.Name),"$contract"))||Read(marker.Kind,marker.Name,value) is not { } definition)return null;
        var result=new List<RevisionChange>{
            new(target,0,value),new(ClaimTarget(marker.Name),0,JsonSerializer.SerializeToElement("semantic:"+marker.Kind)),
            new(DescriptionTarget(marker.Name),0,JsonSerializer.SerializeToElement(definition.Description))};
        if(definition.Group is { } group)result.Add(new(GroupTarget(marker.Name),0,JsonSerializer.SerializeToElement(group)));
        return result.ToArray();
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)=>
        CanCreateFolder(target,value)||CanCreateRelation(target,value)||CanCreatePresence(target,value)|| (Marker(target) is { } marker?Read(marker.Kind,marker.Name,value) is not null:
        Local(target) is not null&&(target.FieldId==Claim&&value.ValueKind==JsonValueKind.String&&value.GetString() is "semantic:category" or "semantic:concept"||
            target.FieldId==Description&&DescriptionValue(value)||target.FieldId==Group&&value.ValueKind==JsonValueKind.String&&BrowserGroup(value.GetString())));
    public bool ValidField(RevisionTarget target,JsonElement value)=>ValidMetadata(target,value);
    public bool ValidateCreation(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var markers=commit.Changes.Where(change=>Marker(change.Target) is not null).ToArray();
        return markers is [var marker]&&Plan(marker.Target,marker.Value,state.ContainsKey) is { } expected&&expected.Length==commit.Changes.Length&&
            expected.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    }
    public IEnumerable<Declaration> Created(RevisionJournal journal)=>journal.Targets(Anchor).Where(target=>Marker(target) is not null)
        .OrderBy(target=>target.FieldId,StringComparer.Ordinal).Select(target=>
        {
            var marker=Marker(target)!.Value;return ReadCreated(marker.Kind,marker.Name,journal);
        });
    public Declaration ReadCreated(string kind,string name,RevisionJournal journal)
    {
        var initial=Read(kind,name,journal.Get(Marker(kind,name)).Value)!;
        return initial with{Description=journal.Get(DescriptionTarget(name)).Value.GetString()!};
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
            foreach(var field in new[]{Description,Folder})
            {
                var target=new RevisionTarget(id,field);
                if(journal.Contains(target)&&journal.Get(target).Version>1)
                    edits.Add(new(id,field,journal.Get(target).Value.GetString()!));
            }
        }
        foreach(var item in Created(journal))
        {
            var id=Id(item.Name);if(Absent(id,journal))continue;var target=new RevisionTarget(id,Folder);
            if(journal.Contains(target))edits.Add(new(id,Folder,journal.Get(target).Value.GetString()!));
        }
        foreach(var id in existing.Keys.Concat(Created(journal).Select(item=>Id(item.Name))).Where(id=>!Absent(id,journal)))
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
    public static void ApplyMetadata(string manifest,Dictionary<string,byte[]> files,MetadataEdit[] edits)
    {
        if(edits.Length==0)return;
        var registered=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        foreach(var edit in edits)
        {
            if(PackPaths.Namespace(edit.Id)!=registered.Namespace||!registered.Elements.TryGetValue(edit.Id.Split("::")[1],out var locator)||!Kind(locator.Kind))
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
                if(PackPaths.Namespace(destination)!=registered.Namespace||!registered.Elements.TryGetValue(destName,out var dest)||!Kind(dest.Kind))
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
        if(declarations.Length==0)return;
        byte[] prior=files[manifest];string text=LegacyRead.Decode(prior);
        foreach(var item in declarations)
        {
            string path=Path.Combine(Path.GetDirectoryName(manifest)!,FileName(item.Name));
            if(files.ContainsKey(path))throw new InvalidDataException("Semantic declaration path collision");
            string source=Source(item,Id(item.Name));var parsed=new Parser(source,path).ParseElement();
            if(parsed.Kind!=item.Kind||parsed.Id!=Id(item.Name)||parsed.Description!=item.Description||
                (item.Group is null?parsed.Values.Count!=0:parsed.Values.Count!=1||parsed.Values["editorBrowserGroup"].Value.GetString()!=item.Group))
                throw new InvalidDataException("Semantic declaration reconstruction mismatch");
            byte[] bytes=LegacyRead.Encode(source,false);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {item.Name} {item.Kind} {JsonSerializer.Serialize(FileName(item.Name))};");
        }
        var next=new Parser(text,manifest).ParseManifest();
        if(declarations.Any(item=>!next.Elements.TryGetValue(item.Name,out var locator)||locator.Kind!=item.Kind||locator.Path!=FileName(item.Name)))
            throw new InvalidDataException("Semantic declaration registration mismatch");
        byte[] edited=LegacyRead.Encode(text,LegacyRead.HasBom(prior));File.WriteAllBytes(manifest,edited);files[manifest]=edited;
    }
}
