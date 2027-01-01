using Confectory.Headless.Core;
using System.Text.Json;

internal sealed partial class TargetCollaborationProbe
{
    HashSet<string> FrameSourceIds()=>rigAssets is {} rig?
        rig.Pairs.SelectMany(p=>RigAssetCatalog.FrameSprites(journal.Get(p.Render).Value.GetString()!)).ToHashSet(StringComparer.Ordinal):[];

    static string WidgetSaveError(IEnumerable<RevisionChange> changes)=>
        changes.Any(c=>c.Target.FieldId=="SourceImage"&&c.BaseVersion>0)?
          "위젯의 고정 원본은 변경할 수 없습니다. 기존 자료 교체는 사용 위치와 영역을 확인하세요. 초안은 유지됩니다.":
          "정의 이름 중복·언어 값, 위젯 이름·ID·키 중복, 해상도·부모 또는 소유자 승인 그림·음원을 확인하세요. 초안은 유지됩니다.";

    // Check the final field set inside the same commit lock. Only explicit
    // D01 swaps of a common PNG may replace legacy slot assignments.
    bool SpriteSourcePlan(WidgetLayouts widgets,RevisionChange[] changes,string? replacePicture,bool inverse)
    {
        var assigned=changes.Where(c=>c.Target.FieldId=="SourceImage"&&widgets.IsSprite(c.Target.ObjectId)&&
            journal.Contains(c.Target)&&journal.Get(c.Target).Value.GetString()!="").ToArray();
        if(assigned.Length==0)return true;
        var frames=FrameSourceIds();
        if(assigned.Any(c=>widgets.FixedSources.Contains(c.Target.ObjectId)||frames.Contains(c.Target.ObjectId)))return false;
        if(inverse){
            // SubmitTableGroup has already matched the exact retained inverse.
            // A later consumer must never be stranded by undoing first use.
            foreach(var c in assigned.Where(c=>c.Value.GetString()==""))
                foreach(var slot in widgets.ImageSlots.Where(widgets.IsImage))
                    if((changes.FirstOrDefault(item=>item.Target==slot)?.Value??journal.Get(slot).Value).GetString()=="sprite:"+c.Target.ObjectId)return false;
            return true;
        }
        if(replacePicture==null)return false;
        var before=WidgetLayouts.Picture(journal.Get(assigned[0].Target).Value);
        var after=WidgetLayouts.Picture(assigned[0].Value);
        return before?.Id==replacePicture&&after!=null&&before.Id!=after.Id&&
            Resources(false)?.SpriteSource(before)!=null&&changes.All(c=>
                (widgets.IsImage(c.Target)||c.Target.FieldId=="SourceImage"&&widgets.IsSprite(c.Target.ObjectId))&&
                journal.Contains(c.Target)&&JsonElement.DeepEquals(journal.Get(c.Target).Value,journal.Get(assigned[0].Target).Value)&&
                JsonElement.DeepEquals(c.Value,assigned[0].Value));
    }

    bool VisibleReference(Role role,string id)=>role.Read.Contains(id)&&CatalogContains(id)&&
        semantic?.Retired(id)!=true&&creation?.Lifetime?.Active(id)!=false;
    bool ReadableReference(Role role,RevisionTarget t)=>VisibleReference(role,t.ObjectId)&&journal.Contains(t)&&
        CanReadField(role,t)&&creation?.Available(t,journal)!=false;

    // Same direct PNG links as the usage browser, projected from confirmed
    // fields under the session lock. Never list drafts or unbound pack assets.
    IResult LinkedPictures(Session session)
    {
        var role=session.Role;
        if(!session.Local||!integrated||!FullRole(role)||!WidgetOwner(role)&&!PictureOwner(role))
            return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="확정 상태를 다시 확인하세요."});
        var linked=new HashSet<RigAssetCatalog.PictureRef>();
        foreach(var rig in rigAssets?.Pairs??[])
            if(PictureOwner(role,rig)&&ReadableReference(role,rig.Render))
                linked.UnionWith(RigAssetCatalog.References(journal.Get(rig.Render).Value.GetString()!));
        if(WidgetOwner(role)&&Widgets is {} widgets)
            foreach(var slot in widgets.ImageSlots){
                if(!ReadableReference(role,slot))continue;
                var value=journal.Get(slot).Value;
                if(widgets.IsImage(slot)&&widgets.SpriteLink(value))continue;
                if(WidgetLayouts.Picture(value) is {} image)linked.Add(image);
            }
        ManagedResourceLedger.PictureChoice[] pictures=linked.Count==0?[]:Resources(false)?.Pictures()??[];
        return Results.Json(new{revision=journal.Revision,
            items=pictures.Where(p=>linked.Contains(new(p.Id,p.Hash))).ToArray()});
    }

    // Explicit, read-only projection of confirmed direct bindings. No file
    // search, no parsing of user strings, no new write/approval endpoint.
    IResult ReferenceUses(Session session,string kind,string source)
    {
        var role=session.Role;
        if(kind=="impact")
            return ProjectImpact(role,source) is {} report?Results.Json(report):Results.StatusCode(403);
        bool Visible(string id)=>VisibleReference(role,id);
        if(!integrated||!FullRole(role)||kind is not ("picture" or "wave" or "definition")||
            (kind=="definition"?!Visible(source):!WidgetOwner(role)&&!(kind=="picture"&&PictureOwner(role))))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="확정 상태를 다시 확인하세요."});
        var choices=new Dictionary<string,object>(StringComparer.Ordinal);
        var uses=new List<object>();
        var members=new List<object>();
        void Declare(string id)
        {
            if(choices.ContainsKey(id))return;
            var info=Describe(role,id);
            choices.Add(id,new{id,name=Widgets?.Title(id)??info.DisplayName});
        }
        void Include(RevisionTarget t,string binding,JsonElement value,long version,string[] options,bool editable=true)
        {
            bool writable=editable&&IndependentTableTarget(session,t);
            uses.Add(new{id=t.ObjectId,name=Widgets?.Title(t.ObjectId)??Describe(role,t.ObjectId).DisplayName,
                field=t.FieldId,binding,value,version,writable,options=writable?options:Array.Empty<string>()});
        }
        bool Readable(RevisionTarget t)=>ReadableReference(role,t);
        IResult TooMany()=>Results.Json(new{error="사용 위치 또는 후보가 너무 많습니다. 개별 편집기를 이용하세요."},statusCode:413);
        if(kind=="definition")
        {
            Declare(source);
            // Navigation only. Never hand a compound leaf to the direct
            // replacement planner or disclose other values in its root.
            if(typedData is {} data&&data.CapturedObject(source))
            foreach(var path in data.MemberUses(source))
            {
                var root=data.RootTarget(path);
                if(!Readable(root)||!Readable(path)||!CanReceive(role,root)||!CanReceive(role,path)||
                    data.Find(root) is not {RawRoot:false,IsDefault:false} entry||
                    entry.Contract is not {Kind:"compound",Cardinality:"single"} contract||
                    !role.Read.Contains(contract.Origin)||!role.Read.Contains(contract.Type)||
                    data.Find(path) is not {} leaf||leaf.Contract is not {Kind:"reference",Cardinality:"single"}||
                    !role.Read.Contains(leaf.Contract.Type)||!role.Read.Contains(leaf.Contract.Origin)||
                    !data.DataPath(leaf).SequenceEqual(new[]{entry.Field,leaf.Field}))continue;
                var saved=journal.Get(path);
                if(TypedDataCatalog.Native(saved.Value) is not {ValueKind:JsonValueKind.Object} reference||
                    !reference.TryGetProperty("$ref",out var link)||link.GetString()!=source||!data.Valid(path,saved.Value))continue;
                if(members.Count>=256)return TooMany();
                members.Add(new{id=root.ObjectId,name=Describe(role,root.ObjectId).DisplayName,
                    field=root.FieldId,property=entry.Field,member=leaf.Field,path=path.FieldId,
                    version=journal.Get(root).Version,leafVersion=saved.Version});
            }
            if(references!=null)
            foreach(var t in references.DirectTargets)
            {
                if(!Readable(t)||!descriptors.TryGetValue(t,out var descriptor)||descriptor.ReferenceSchema==null)continue;
                var saved=journal.Get(t);
                var value=typedData?.EffectiveProjection(t,descriptor,journal,saved).Value??saved.Value;
                if(value.ValueKind!=JsonValueKind.Object||!value.TryGetProperty("$ref",out var link)||link.GetString()!=source)continue;
                var options=references.Choices(t).Where(id=>id!=source&&Visible(id)).ToArray();
                if(uses.Count>=256||options.Length>512)return TooMany();
                foreach(var id in options)Declare(id);
                Include(t,"reference",value,saved.Version,options,descriptor.Writable&&JsonElement.DeepEquals(saved.Value,value));
            }
        }
        var pictures=kind=="picture"?Resources(false)?.Pictures()??[]:[];
        var waves=kind=="wave"?Resources(false)?.Waves()??[]:[];
        foreach(var image in pictures)choices.Add(image.Id,image);
        foreach(var wave in waves)choices.Add(wave.Id,wave);
        if(!choices.ContainsKey(source))return Results.Conflict(new{error="현재 프로젝트의 지원되는 PNG 또는 PCM16 WAV를 선택하세요."});
        // The render pack owns the compound document and its inverse.
        // Link to that editor without handing the client the document in a lookup.
        foreach(var rig in rigAssets?.Pairs??[])if(PictureOwner(role,rig)&&Readable(rig.Render))
        {
            var render=journal.Get(rig.Render);
            string text=render.Value.GetString()!;
            if(kind=="picture"&&RigAssetCatalog.References(text).Any(r=>r.Id==source&&pictures.Any(p=>p.Id==r.Id&&p.Hash==r.Hash))||
               kind=="definition"&&RigAssetCatalog.FrameSprites(text).Contains(source,StringComparer.Ordinal))
                Include(rig.Render,"render",JsonSerializer.SerializeToElement<object?>(null),render.Version,[],false);
        }
        if(WidgetOwner(role)&&Widgets is {} widgets)
        {
            if(kind=="definition")
                foreach(string owner in presentation.DisplaysOf(source).Concat(presentation.ValueConsumers(source)).Where(Visible)){
                    if(uses.Count>=256)return TooMany();
                    var t=new RevisionTarget(owner,NativePresentation.Display);
                    Include(t,"display",JsonSerializer.SerializeToElement<object?>(null),presentation.Value(t,journal).Version,[],false);
                }
            if(kind=="definition")
                foreach(string owner in presentation.ConsumersOf(source).Where(Visible))
                {
                    if(uses.Count>=256)return TooMany();
                    var target=new RevisionTarget(owner,NativePresentation.ConceptLabels);
                    Include(target,"labels",JsonSerializer.SerializeToElement<object?>(null),presentation.Value(target,journal).Version,[],false);
                }
            if(kind=="definition")
                foreach(var use in presentation.WordUses(source).Where(t=>Visible(t.ObjectId)&&CanReadField(role,t))){
                    if(uses.Count>=256)return TooMany();
                    Include(use,"sentence",JsonSerializer.SerializeToElement<object?>(null),presentation.Value(use,journal).Version,[],false);
                }
            var frames=kind=="picture"?FrameSourceIds():[];
            // Do not offer a blank legacy placeholder as a replacement.
            var alternatives=kind=="definition"&&widgets.IsSprite(source)?
                widgets.Sprites.Where(id=>id!=source&&Readable(new(id,"SourceImage"))&&
                    journal.Get(new(id,"SourceImage")).Value.GetString()!="").ToArray():[];
            foreach(string sprite in alternatives)Declare(sprite);
            var slots=kind=="wave"?widgets.SoundSlots.Select(id=>new RevisionTarget(id,"Sound")):widgets.ImageSlots;
            foreach(var t in slots.Where(Readable))
            {
                var saved=journal.Get(t);
                var value=saved.Value;
                bool sprite=widgets.IsImage(t)&&widgets.SpriteLink(value);
                if(kind=="definition")
                {
                    if(!sprite||value.GetString()!="sprite:"+source)continue;
                    Include(t,"sprite",value,saved.Version,alternatives);
                    continue;
                }
                if(sprite)continue;
                double? rate=null;
                var current=kind=="wave"?(WidgetLayouts.Sound(value,out rate) is {} audio?
                    new RigAssetCatalog.PictureRef(audio.Id,audio.Hash):null):WidgetLayouts.Picture(value);
                if(current==null||current.Id!=source)continue;
                int N(string key)=>journal.Get(new(t.ObjectId,key)).Value.GetInt32();
                if(kind=="picture"&&pictures.Any(image=>image.Id==source&&image.Hash==current.Hash))
                {
                    bool crop=widgets.IsSprite(t.ObjectId);
                    if(crop&&(widgets.FixedSources.Contains(t.ObjectId)||frames.Contains(t.ObjectId))){
                        Include(t,"fixedSprite",value,saved.Version,[],false);
                        continue;
                    }
                    Include(t,kind,value,saved.Version,pictures.Where(p=>p.Id!=source&&(!crop||
                        N("X")+N("Width")<=p.Width&&N("Y")+N("Height")<=p.Height)).Select(p=>p.Id).ToArray());
                }
                if(kind=="wave"&&waves.Any(w=>w.Id==source&&w.Hash==current.Hash))
                {
                    bool trim=widgets.IsRegion(new(t.ObjectId,"TrimStartSample"));
                    Include(t,kind,value,saved.Version,waves.Where(w=>w.Id!=source&&(!trim||
                        WidgetLayouts.FitsClip(w.Samples,N("TrimStartSample"),N("TrimEndSample"),rate??1)&&N("TrimEndSample")<=w.Samples)).Select(w=>w.Id).ToArray());
                }
            }
        }
        if(uses.Count+members.Count>256||choices.Count>513)return TooMany();
        return Results.Json(new{source,kind,uses,members,choices=choices.Values});
    }
}
