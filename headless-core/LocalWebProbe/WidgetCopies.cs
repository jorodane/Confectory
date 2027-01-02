using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class WidgetLayouts
{
    internal string? CopyType(string id)=>ids.GetValueOrDefault(id) is Panel or Button or Image or Embed or Text?ids[id]:null;
    internal bool HasButtons=>ids.ContainsValue(Button);
    static JsonElement ReferenceValue(JsonElement value)=>value.ValueKind==JsonValueKind.String?TypedDataCatalog.NativeText(value):value;
    internal void TrackCopy(string id,string schema,bool active,bool text,bool responsive=false,bool fitted=false)
    {
        if(!active){ids.Remove(id);CaptionedButtons.Remove(id);Responsive.Remove(id);Fitted.Remove(id);return;}
        ids.Add(id,schema);
        if(responsive)Responsive.Add(id);
        if(fitted)Fitted.Add(id);
        if(schema==Button&&text)CaptionedButtons.Add(id);
    }

    ILookup<string?,string> Children(Func<RevisionTarget,RevisionValue?> get)
    {
        var members=ids.Keys.Where(id=>CopyType(id)!=null).ToArray();
        int N(string id,string field)=>get(new(id,field))?.Value.GetInt32()??0;
        var roots=members.Where(id=>ids[id]==Panel).ToDictionary(id=>N(id,"Id"));
        string? Parent(string id)=>ids[id]==Button?
            ReferenceValue(get(new(id,"Panel"))!.Value).GetProperty("$ref").GetString():roots.GetValueOrDefault(N(id,"ParentId"));
        return members.OrderBy(c=>N(c,"Order")).ThenBy(c=>c,StringComparer.Ordinal).ToLookup(Parent,StringComparer.Ordinal);
    }

    // An earlier copy can occupy the next ordinal slot at the same order.
    // Pick a free prefix before it. Allocation still checks the final pair.
    internal string CopyStem(string source,string stem,Func<RevisionTarget,RevisionValue?> get)
    {
        var siblings=Children(get).Single(group=>group.Contains(source));
        string? next=siblings.SkipWhile(id=>id!=source).Skip(1).FirstOrDefault();
        if(next==null||get(new(source,"Order"))!.Value.GetInt32()!=get(new(next,"Order"))!.Value.GetInt32())return stem;
        string local=next.Split("::")[1];
        while(stem.Length<23&&StringComparer.Ordinal.Compare(stem+"copy",local)>=0&&local.StartsWith(stem,StringComparison.Ordinal))
            stem+="0";
        return stem;
    }

    // Only ownership edges participate. A SourceUI, Action, image or external
    // PressedBinding is never a child, even when its target is also selected.
    // Each declaration needs two basis addresses (marker and presence).
    // ProposeTableGroup accepts at most 64 basis addresses.
    internal const int MaxWidgetGroup=64/2;
    internal string[]? CopyTree(string source,Func<RevisionTarget,RevisionValue?> get,ISet<string>? selection=null)
    {
        if(CopyType(source)==null||DocumentRoots.Contains(source))return null;
        var children=Children(get);
        var result=new List<string>();
        void Visit(string id){
            if(result.Count>MaxWidgetGroup)return;
            if(result.Contains(id))throw new InvalidDataException("Invalid widget hierarchy");
            result.Add(id);
            foreach(var child in children[id])if(selection==null||selection.Contains(child))Visit(child);
        }
        Visit(source);
        return result.Count<=MaxWidgetGroup?result.ToArray():null;
    }

    internal sealed record Destination(int Id,string Name,int Order);
    internal Dictionary<string,Destination>? AllocateCopies(string root,Dictionary<string,string> map,Func<RevisionTarget,RevisionValue?> get)
    {
        if(ids.Count+map.Count>64||ids.Values.Count(v=>v==Panel)+map.Keys.Count(id=>ids[id]==Panel)>32)return null;
        var widgets=ids.Keys.Where(id=>CopyType(id)!=null).ToArray();
        int N(string id,string field)=>get(new(id,field))?.Value.GetInt32()??0;
        string Title(string id)=>get(new(id,"Name"))!.Value.GetString()!.Trim();
        var used=widgets.Select(id=>NameKey(Title(id))).ToHashSet(StringComparer.Ordinal);
        var numbers=widgets.Select(id=>N(id,"Id")).ToHashSet();
        var siblings=Children(get).SelectMany(group=>{
            var peers=group.ToArray();
            return peers.Select(id=>(id,peers));
        }).ToDictionary(row=>row.id,row=>row.peers);
        var result=new Dictionary<string,Destination>();
        int next=FirstDecorationId;
        foreach(var (id,dest) in map){
            while(numbers.Contains(next))next++;
            string original=Title(id);
            var suffix=System.Text.RegularExpressions.Regex.Match(original,"[0-9]+$");
            var serial=suffix.Success&&suffix.Length<59?System.Numerics.BigInteger.Parse(suffix.Value)+1:2;
            string stem=suffix.Success&&suffix.Length<59?original[..suffix.Index]:original+" ";
            string name;
            do{
                string tail=serial.ToString(System.Globalization.CultureInfo.InvariantCulture);serial++;
                int length=Math.Min(60-tail.Length,stem.Length);
                if(length>0&&char.IsHighSurrogate(stem[length-1]))length--;
                name=stem[..length]+tail;
            }while(!used.Add(NameKey(name)));
            var peers=siblings[id];
            int index=Array.IndexOf(peers,id);
            int order=N(id,"Order");
            if(id==root){
                // UIOrder and the canvas both tie-break by ordinal declaration ID.
                // Never rewrite a neighbour's order behind its editor.
                if(StringComparer.Ordinal.Compare(dest,id)<0){
                    if(order==int.MaxValue)return null;
                    order++;
                }
                if(index+1<peers.Length){
                    string after=peers[index+1];
                    if(order>N(after,"Order")||order==N(after,"Order")&&StringComparer.Ordinal.Compare(dest,after)>0)return null;
                }
            }else if(peers.Select(k=>N(k,"Order")).Distinct().Count()!=peers.Length)order=index;
            result.Add(id,new(next++,name,order));
        }
        return result;
    }
    internal bool CheckCopies(Dictionary<string,(string Schema,JsonElement Values)> pending,Func<RevisionTarget,RevisionValue?> get)
    {
        if(pending.Keys.Any(Includes))return false;
        try{
            foreach(var (id,row) in pending)TrackCopy(id,row.Schema,true,row.Values.TryGetProperty("Text",out _),row.Values.TryGetProperty("Sizing",out _),row.Values.TryGetProperty("CanvasFitWidth",out _));
            return Valid([],t=>pending.TryGetValue(t.ObjectId,out var row)?row.Values.GetProperty(t.FieldId):get(t)!.Value,initial:true);
        }finally{foreach(var (id,row) in pending)TrackCopy(id,row.Schema,false,false);}
    }
}

internal sealed partial class ObjectCreationSpec
{
    // A new subtree uses the same revision-bound declaration reservations as
    // a copy. Each head names its confirmed enclosing panel and a fresh local
    // declaration. Never use the enclosing panel as the value template.
    internal static bool NewWidget(RevisionTarget target)=>target.FieldId.Split(':') is
        ["$duplicate",_,_,"new-CanvasLayout" or "new-ButtonLayout" or "new-TextLayout" or "new-ImageLayout" or "new-EmbeddedLayout"];
    internal string? DeclarationKey(RevisionTarget target,string name)
    {
        if(!NewWidget(target))return CopyKey(target.ObjectId,name);
        if(!NominalAuthoring||!CopyNameAvailable(name)||typed?.Widgets?.CopyType(target.ObjectId)!=WidgetLayouts.Panel)return null;
        var schema="Confectory.UIOrder::"+target.FieldId.Split(':')[3][4..];
        if(!fixedSchemas.ContainsKey(schema)||KeyForId(schema) is not {} local)return null;
        var key="use:"+local+":"+name;
        return CanKey(key)&&SchemaFor(key)==schema&&MarkerName(Marker(key))==key?key:null;
    }

    // A membership Redo renews the Undo receipt, not the immutable
    // creation addresses in that receipt.
    internal long OriginalWidgetRevision {get;private set;}

    // Resolve each edge against a previously validated parent. Use the
    // ordinary single-object constructor and its full pack/type checks.
    // Only this locked planning pass can see the temporary membership.
    bool AppendWidgetCreations(List<(string Source,string Key,SchemaView Schema)> keys,
        Func<RevisionTarget,RevisionValue?> get,List<RevisionChange> changes,HashSet<string> live)
    {
        var widgets=typed!.Widgets!;
        var inputs=changes.Where(c=>!LiveButton(c.Target)).ToArray();
        var overlay=new Dictionary<RevisionTarget,RevisionValue>();
        RevisionValue? Read(RevisionTarget t)=>overlay.GetValueOrDefault(t)??get(t);
        var parents=new Dictionary<string,string>();
        var numbers=widgets.ButtonParents.ToDictionary(id=>Read(new(id,"Id"))!.Value.GetInt32());
        var staged=new List<string>();
        try{
            foreach(var (source,key,schema) in keys){
                var data=inputs[staged.Count].Value;
                if(data.ValueKind!=JsonValueKind.Object||data.TryGetProperty("DocumentTitle",out _)||
                    Plan(Marker(key),data,Read) is not {} plan||plan[^1].Target!=EvolutionTarget(key))return false;
                var parent=schema.Id==WidgetLayouts.Button?
                    TypedDataCatalog.NativeText(data.GetProperty("Panel")).GetProperty("$ref").GetString():
                    numbers.GetValueOrDefault(data.GetProperty("ParentId").GetInt32());
                if(parent==null||parents.GetValueOrDefault(parent,parent)!=source)return false;
                var id=Id(key);
                if(schema.Id==WidgetLayouts.Panel){
                    numbers.Add(data.GetProperty("Id").GetInt32(),id);
                    parents.Add(id,source);
                }
                foreach(var c in plan.SkipLast(1)){
                    overlay.Add(c.Target,new(1,c.Value));
                    changes.Add(c);
                }
                widgets.TrackCopy(id,schema.Id,true,data.TryGetProperty("Text",out _),
                    data.TryGetProperty("Sizing",out _),data.TryGetProperty("CanvasFitWidth",out _));
                staged.Add(id);
            }
            if(live.Count==0)return true;
            var buttons=new List<(string,string,JsonElement)>();
            foreach(var c in changes.Where(c=>LiveButton(c.Target))){
                string name=c.Target.FieldId.Split(':')[2];
                if(!live.Remove(name)||c.Value.ValueKind!=JsonValueKind.Object||
                    c.Value.GetProperty("Panel").GetProperty("$ref").GetString() is not {} parent||
                    parents.GetValueOrDefault(parent,parent)!=c.Target.ObjectId)return false;
                buttons.Add((Id(name),parent,c.Value));
            }
            return live.Count==0&&widgets.Game!.AppendButtons(buttons,Read,changes);
        }finally{foreach(var id in staged)widgets.TrackCopy(id,"",false,false);}
    }

    internal static bool WidgetHead(RevisionTarget t)=>t.FieldId.EndsWith(":widget",StringComparison.Ordinal);
    // Planning and peer voting see only identities. Membership is resolved
    // against the owner's submitted values under the same revision lock.
    internal bool WidgetSelection(RevisionTarget[] targets)=>targets.Length>0&&WidgetHead(targets[0])&&
        targets.Skip(1).All(t=>t.FieldId.EndsWith(":child",StringComparison.Ordinal))&&
        typed?.Widgets is {} widgets&&targets.All(t=>widgets.CopyType(t.ObjectId)!=null&&!widgets.DocumentRoots.Contains(t.ObjectId));

    internal RevisionChange[]? WidgetEdits(RevisionTarget[] targets,JsonElement[] values,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!WidgetSelection(targets)||values.Length!=targets.Length)return null;
        var edits=new Dictionary<RevisionTarget,RevisionChange>();
        for(int i=0;i<targets.Length;i++)
        {
            if(values[i].ValueKind==JsonValueKind.True)continue;
            if(values[i].ValueKind!=JsonValueKind.Object)return null;
            var id=targets[i].ObjectId;
            foreach(var property in values[i].EnumerateObject())
            {
                var t=new RevisionTarget(id,property.Name);
                if(property.Name is "Id" or "DocumentTitle"||get(t) is not {} prior||
                    !edits.TryAdd(t,new(t,prior.Version,property.Value)))return null;
            }
        }
        return edits.Values.ToArray();
    }

    bool AppendWidgetCopies(List<(string Source,string Key,SchemaView Schema)> keys,Dictionary<string,string> map,
        Func<RevisionTarget,RevisionValue?> get,List<RevisionChange> changes)
    {
        var widgets=typed!.Widgets!;
        var heads=changes.Select(c=>c.Target).ToArray();
        var valuesByHead=changes.Select(c=>c.Value).ToArray();
        if(WidgetEdits(heads,valuesByHead,get) is not {} edits)return false;
        var schemas=keys.ToDictionary(row=>row.Source,row=>row.Schema);
        if(edits.Any(c=>!schemas[c.Target.ObjectId].Fields.ContainsKey(c.Target.FieldId)))return false;
        var overlay=edits.ToDictionary(c=>c.Target,c=>new RevisionValue(c.BaseVersion,c.Value));
        RevisionValue? Read(RevisionTarget t)=>overlay.GetValueOrDefault(t)??get(t);
        // A child moved out in this draft is not part of the copy. Every
        // included descendant must still have an unbroken ownership path.
        var selection=valuesByHead[0].ValueKind==JsonValueKind.Object?map.Keys.ToHashSet(StringComparer.Ordinal):null;
        if(widgets.CopyTree(keys[0].Source,Read,selection) is not {} tree||!tree.SequenceEqual(map.Keys))return false;
        if(widgets.AllocateCopies(keys[0].Source,map,Read) is not {} allocated)return false;
        var pending=new Dictionary<string,(string,JsonElement)>();
        var parentIds=keys.Where(k=>k.Schema.Id==WidgetLayouts.Panel).ToDictionary(k=>get(new(k.Source,"Id"))!.Value.GetInt32(),k=>allocated[k.Source].Id);
        foreach(var (source,key,schema) in keys)
        {
            var dest=map[source];var slot=allocated[source];
            if(get(Marker(key))!=null||get(new(dest,Claim))!=null)return false;
            var values=new Dictionary<string,JsonElement>();
            foreach(var (field,type) in schema.Fields.OrderBy(row=>row.Key,StringComparer.Ordinal)){
                var current=Read(new(source,field));
                if(current==null&&WidgetLayouts.OptionalLayoutField(field))continue;
                if(current==null&&(schema.Id,field) is (WidgetLayouts.Panel,"DocumentTitle") or (WidgetLayouts.Button,"Text"))continue;
                if(current==null)return false;
                var value=current.Value;
                if(field=="Name")value=JsonSerializer.SerializeToElement(slot.Name);
                if(field=="Id")value=JsonSerializer.SerializeToElement(slot.Id);
                if(field=="Order")value=JsonSerializer.SerializeToElement(slot.Order);
                if(field=="ParentId"&&parentIds.TryGetValue(value.GetInt32(),out int parent))value=JsonSerializer.SerializeToElement(parent);
                if(TypedDataCatalog.IsFixedType(type)){
                    if(value.ValueKind==JsonValueKind.String)value=TypedDataCatalog.NativeText(value);
                    if(field=="Panel"&&map.TryGetValue(value.GetProperty("$ref").GetString()!,out string? owner))
                        value=JsonSerializer.SerializeToElement(new Dictionary<string,string>{{"$ref",owner}});
                    value=JsonSerializer.SerializeToElement(value.GetRawText());
                }
                if(!ValidValue(type,dest,value,schema.Id,field))return false;
                values.Add(field,value);
            }
            var data=JsonSerializer.SerializeToElement(values);
            pending.Add(dest,(schema.Id,data));
            changes.Add(new(Marker(key),0,data));
            changes.Add(new(new(dest,Claim),0,JsonSerializer.SerializeToElement(key)));
            changes.AddRange(values.Select(pair=>new RevisionChange(new(dest,pair.Key),0,pair.Value)));
        }
        return widgets.CheckCopies(pending,get);
    }
}
