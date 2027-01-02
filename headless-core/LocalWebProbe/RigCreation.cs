using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;
using Confectory.Core;

internal sealed partial class RigAssetCatalog
{
    // Creation is one indivisible set of local declarations. There is no
    // document with an empty Action set in the journal or in a build.
    internal const string RootClaim="native:RigSource";
    internal static bool IsRootClaim(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString()==RootClaim;
    internal static bool RootReceipt(RevisionCommit c)=>c.Changes.Length is 4 or 6&&
        c.Changes[0].Target.FieldId=="$declaration"&&IsRootClaim(c.Changes[0].Value);
    bool registered;
    bool rootEligible;
    public bool CanStart=>rootEligible&&(registryOwner!=null||Rig!=null)&&JointNamesEnabled&&SpriteFrames;
    bool partProvider,latePart;
    public bool ExplicitPartId=>NativeId!=null||latePart;
    public bool CanStartPart=>CanStart&&partProvider;
    public bool CanAppendPart=>partProvider&&Rig!=null&&Parts==null&&(registered||CanStart);
    public string PartId(Guid token)=>RootOwner+"::P"+token.ToString("N")[..24];
    public static bool PartReceipt(RevisionCommit c)=>c.Changes is [var marker,var data]&&
        marker.Target.FieldId=="$declaration"&&IsRootClaim(marker.Value)&&marker.BaseVersion==0&&
        data.Target==new RevisionTarget(marker.Target.ObjectId,Field)&&data.BaseVersion==0;
    // Keep the existing PartDocument wire format. Its rig key must resolve
    // to one stable native owner in this approved project, including replay.
    RigAssetCatalog? PartOwner(RevisionCommit commit)
    {
        var key=OwnerKey(commit.Changes[1].Value.GetString()!,"rig");
        return key==null?null:Pairs.SingleOrDefault(p=>p.Rig!=null&&OwnerKey(p.rigValue!,"id")==key);
    }
    public RevisionChange[] PartChanges(Guid token)=>[
        new(new(PartId(token),"$declaration"),0,JsonSerializer.SerializeToElement(RootClaim)),
        new(new(PartId(token),Field),0,JsonSerializer.SerializeToElement(EmptyPart(OwnerKey(rigValue!,"id")!)))];
    bool ValidPart(RevisionCommit c,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        try{
            if(!CanStart||c.Author is not ("writerA" or "owner")||c.WorkerOrigin!=null||
                PartOwner(c) is not {CanAppendPart:true,Rig:{} rig} pair||pair.RootOwner!=RootOwner||
                !state.TryGetValue(rig,out var current)||!state.TryGetValue(pair.Render,out var drawing))return false;
            string text=current.Value.GetString()!;
            return pair.PartChanges(c.Id).Zip(c.Changes).All(x=>x.First.Target==x.Second.Target&&
                JsonElement.DeepEquals(x.First.Value,x.Second.Value))&&
                !state.Keys.Any(t=>string.Equals(t.ObjectId,pair.PartId(c.Id),StringComparison.OrdinalIgnoreCase))&&
                OwnerKey(text,"id")==OwnerKey(pair.rigValue!,"id")&&Compatible(text,drawing.Value.GetString()!)&&
                NativeRigAssetPolicy.Plan(c.Changes[1].Value.GetString()!,text)=="[]";
        }catch(Exception e)when(ExpectedError(e)){return false;}
    }
    void ObservePart(RevisionCommit c)
    {
        var pair=PartOwner(c)!;
        pair.latePart=true;
        pair.Parts=c.Changes[1].Target;
    }
    public string RootOwner=>registryOwner??PackPaths.Namespace(Rig!.ObjectId);
    public string[] RootIds(Guid token,bool part)=> (part?new[]{"R","D","P"}:new[]{"R","D"})
        .Select(prefix=>RootOwner+"::"+prefix+token.ToString("N")[..24]).ToArray();
    public IEnumerable<(RevisionTarget Target,string Type)> NewDocuments()
    {
        foreach(var pair in Pairs){
            if(pair.registered){
                yield return (pair.Rig!,RigType);
                yield return (pair.Render,RenderType);
            }
            if((pair.registered||pair.latePart)&&pair.Parts!=null)yield return (pair.Parts,PartType);
        }
    }
    static string EmptyPart(string rig)=>JsonSerializer.Serialize(new{schemaVersion=1,rig,parts=Array.Empty<object>()});
    static string FirstRender(string name,string rig,string action,string meaning,PictureRef first,PictureRef last){
        var frames=new[]{new{id="First",keyPose="Start",picture=new{id=first.Id,hash=first.Hash}},
                         new{id="Last",keyPose="End",picture=new{id=last.Id,hash=last.Hash}}};
        return JsonSerializer.Serialize(new{schemaVersion=1,categories=new[]{new{id="Base"}},
            @object=new{id=rig,category="Base",expression=name,rig,actions=new[]{new{id=action,meaning,motion=action}},
            pictureTracks=new[]{new{action,mode="poses",frames}}}});
    }
    public RevisionChange[] RootChanges(Guid token,string name,string text,PictureRef first,PictureRef last,bool part)
    {
        if(!CanStart||part&&!CanStartPart||name is not {Length:>0 and <=80}||name.Trim()!=name||name.Any(char.IsControl)||
           text is not {Length:>0 and <=MaxRigDocument}||!FitsJoints(text,JointLimit)||!Valid(RigType,JsonSerializer.SerializeToElement(text)))
            throw new ArgumentException("Invalid root");
        var rig=JsonNode.Parse(text)!;
        var native=rig["id"]!.GetValue<string>();
        var ids=RootIds(token,part);
        var action=rig["actions"]!.AsArray().Single()!;
        var poses=action["keyPoses"]!.AsArray();
        var delta=action["deltas"]!.AsArray().Single()!;
        if(native!=ids[0].Split("::")[1]||rig["joints"]![0]!["id"]!.ToString()!="Root"||rig["joints"]![0]!["parent"]!=null||
           rig["joints"]!.AsArray().Any(j=>j!["name"]==null)||action.AsObject().ContainsKey("jointTracksV1")||action.AsObject().ContainsKey("duration")||
           poses[0]!["id"]!.ToString()!="Start"||poses[1]!["id"]!.ToString()!="End"||
           delta["duration"]!.GetValue<double>()<.01||!JsonNode.DeepEquals(delta["easing"],JsonNode.Parse("[0,0,1,1]")))
            throw new ArgumentException("Invalid first motion");
        var render=FirstRender(name,native,action["id"]!.ToString(),action["meaning"]!.ToString(),first,last);
        if(!Valid(RenderType,JsonSerializer.SerializeToElement(render))||!Compatible(text,render))throw new ArgumentException("Invalid track");
        var documents=new[]{text,render,EmptyPart(native)};
        return ids.SelectMany((id,i)=>new RevisionChange[]{
            new(new(id,"$declaration"),0,JsonSerializer.SerializeToElement(RootClaim)),
            new(new(id,Field),0,JsonSerializer.SerializeToElement(documents[i]))}).ToArray();
    }
    bool ValidRoot(RevisionCommit c,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        try{
            if(!CanStart||c.Author is not ("writerA" or "owner")||c.WorkerOrigin!=null)return false;
            var rig=c.Changes[1].Value.GetString()!;
            var art=JsonNode.Parse(c.Changes[3].Value.GetString()!)!["object"]!;
            var frames=art["pictureTracks"]![0]!["frames"]!;
            PictureRef Pic(int i)=>new(frames[i]!["picture"]!["id"]!.ToString(),frames[i]!["picture"]!["hash"]!.ToString());
            var expected=RootChanges(c.Id,art["expression"]!.ToString(),rig,Pic(0),Pic(1),c.Changes.Length==6);
            var id=OwnerKey(rig,"id");
            return expected.Zip(c.Changes).All(x=>x.First.Target==x.Second.Target&&x.Second.BaseVersion==0&&
                JsonElement.DeepEquals(x.First.Value,x.Second.Value)&&!state.Keys.Any(t=>string.Equals(t.ObjectId,x.First.Target.ObjectId,StringComparison.OrdinalIgnoreCase)))&&
                Pairs.All(p=>p.Rig!=null&&OwnerKey(state[p.Rig].Value.GetString()!,"id") is {} current&&
                    current!=id&&current==OwnerKey(p.rigValue!,"id"));
        }catch(Exception e)when(ExpectedError(e)){return false;}
    }
    void ObserveRoot(RevisionCommit c)
    {
        var bone=c.Changes[1];var art=c.Changes[3];
        string rig=bone.Value.GetString()!,render=art.Value.GetString()!;
        siblings.Add(new(bone.Target.ObjectId,art.Target.ObjectId,rig,render,true){
            registered=true,JointLimit=JointLimit,NativeId=OwnerKey(rig,"id"),Description=JsonNode.Parse(render)!["object"]!["expression"]!.ToString(),
            SpriteFrames=true,TracksEnabled=TracksEnabled,JointNamesEnabled=true,PlaybackEndEnabled=PlaybackEndEnabled,NamedVariants=NamedVariants,
            MeshEnabled=MeshEnabled,SkinEnabled=SkinEnabled,SkinPlacement=SkinPlacement,ModelSkins=ModelSkins,BasicSkinOnly=BasicSkinOnly,partProvider=partProvider,LayerTransforms=LayerTransforms,bindingProvider=bindingProvider,
            Parts=c.Changes.Length==6?c.Changes[5].Target:null,partValue=c.Changes.Length==6?c.Changes[5].Value.GetString():null});
    }
}

internal sealed partial class TargetCollaborationProbe
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    sealed record PartPlan(Guid Token,long Revision,string Source,long Version,string Render,string Part);
    bool MayAddPart(Session s,RigAssetCatalog? pair)=>MayStartRig(s)&&pair is {CanAppendPart:true,Rig:{} source}&&
        MeshOwner(s.Role,pair)&&MayWrite(s,source)&&CanReceive(s.Role,pair.Render)&&
        blueprints.TargetGraphs.ActiveScope(creation!.Anchor)&&semantic?.TypedTransfer?.Destination(creation.Anchor) is null;
    IResult PlanPart(Session s,string source)
    {
        var pair=rigAssets?.Pair(source);
        if(pair?.Rig?.ObjectId!=source||!MayAddPart(s,pair))return Results.StatusCode(403);
        var token=Guid.NewGuid();
        var id=pair.PartId(token);
        if(!AvailableRigId(id))return Results.Conflict(new{error="새 Part 선언 위치를 확인하세요."});
        s.PartRequest=new(token,journal.Revision,source,journal.Get(pair.Rig).Version,pair.Render.ObjectId,id);
        return Results.Json(s.PartRequest);
    }
    IResult RegisterPart(Session s,PartPlan plan,bool cancel)
    {
        if(s.PartRequest!=plan)return Results.Conflict(new{error="Part 등록 요청이 바뀌었습니다. 원본에서 다시 시작하세요."});
        s.PartRequest=null;
        if(cancel)return Results.Ok();
        var pair=rigAssets?.Pair(plan.Source);
        if(pair?.Rig?.ObjectId!=plan.Source||!MayAddPart(s,pair))return Results.StatusCode(403);
        if(plan.Revision!=journal.Revision||plan.Version!=journal.Get(pair.Rig).Version||pair.Render.ObjectId!=plan.Render||
            plan.Part!=pair.PartId(plan.Token)||!AvailableRigId(plan.Part))
            return Results.Conflict(new{error="원본이나 선언 위치가 변경되었습니다. 다시 확인하세요."});
        RevisionCommit commit;
        try{commit=journal.Commit(plan.Token,s.Role.Name,pair.PartChanges(plan.Token));}
        catch(Exception e)when(e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException)
        {return Results.Conflict(new{error="Part를 등록할 수 없습니다. 최신 원본과 저장 상태를 확인하세요."});}
        var part=pair.Parts!;
        PublishNative(part,RigAssetCatalog.PartType);
        object Entry(Session v)=>new{kind="part-created",revision=commit.Revision,rig=plan.Source,render=plan.Render,
            id=plan.Part,entry=Describe(v.Role,plan.Part),editable=MayWrite(v,part)};
        foreach(var v in sessions.Values.Where(v=>v.Local&&CanReceive(v.Role,part)&&CanPreviewLayers(v.Role,pair)))
            Emit(v,part,Entry(v));
        return Results.Json(Entry(s));
    }
    sealed record RootPlan(Guid Token,long Revision,string Owner,string? Source,string Rig,string Render,string? Parts,int JointLimit);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    sealed record RootSave(RootPlan Plan,string Name,string Document,RigAssetCatalog.PictureRef First,RigAssetCatalog.PictureRef Last,bool Part);
    bool MayStartRig(Session s)=>integrated&&s.Local&&FullRole(s.Role)&&LocalPictureOwner(s.Role)&&
        rigAssets is {CanStart:true}&&creation is {Pair:true}&&s.Role.Read.Contains(creation.Anchor)&&
        CatalogContains(creation.Anchor)&&!journal.IsUncertain&&
        (rigAssets.Primary is {} primary?PictureOwner(s.Role,primary)&&primary.Rig is {} rig&&MayWrite(s,rig):
            blueprints.TargetGraphs.ActiveScope(creation.Anchor)&&semantic?.TypedTransfer?.Destination(creation.Anchor) is null&&
            descriptors.GetValueOrDefault(new(creation.Anchor,ObjectCreationSpec.Form)) is {Writable:true,Type:ObjectCreationSpec.Type});
    bool FirstPicturePlan(Session s)=>rigAssets is {Primary:null}&&s.RootRequest is {Source:null} plan&&
        plan.Revision==journal.Revision&&MayStartRig(s);
    bool AvailableRigId(string id)=>creation!.CanDeclareNative(id)&&!CatalogContains(id)&&
        !pending.Keys.Any(t=>t.ObjectId==id||reservations.Claims(t).Any(c=>c.ObjectId==id));
    IResult PlanRig(Session s)
    {
        if(!MayStartRig(s))return Results.StatusCode(403);
        var token=Guid.NewGuid();
        var ids=rigAssets!.RootIds(token,rigAssets.CanStartPart);
        if(!ids.All(AvailableRigId))return Results.Conflict(new{error="프로젝트 선언 위치를 확인하세요."});
        s.RootRequest=new(token,journal.Revision,rigAssets.RootOwner,rigAssets.Primary?.Rig?.ObjectId,ids[0],ids[1],ids.ElementAtOrDefault(2),rigAssets.JointLimit);
        return Results.Json(s.RootRequest);
    }
    IResult ModelBones(Session s,Guid token,string? id,string? hash)
    {
        if(!MayStartRig(s))return Results.StatusCode(403);
        if(s.RootRequest is not {} plan||plan.Token!=token||plan.Revision!=journal.Revision)
            return Results.Conflict(new{error="뼈대 생성 위치가 변경되었습니다."});
        try{
            var ledger=Resources(false);
            if(id==null&&hash==null)return Results.Json(ledger?.Models(".fbx")??[]);
            if(id!=null&&hash!=null&&ledger!=null)return Results.Json(ledger.FbxJoints(id,hash,plan.JointLimit));
        }catch(InvalidDataException e){return Results.Conflict(new{error=e.Message});}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidOperationException){}
        return Results.Conflict(new{error="현재 모델 자료와 읽기 권한을 확인하세요."});
    }
    // Only an authorized local draft can inspect a file without archiving it.
    // Read outside the journal lock. Recheck session, plan and revision after IO.
    static readonly SemaphoreSlim localModelRead=new(1,1);
    IResult LocalModel(HttpContext c,Session s,Guid token)
    {
        if(!MayStartRig(s))return Results.StatusCode(403);
        if(s.RootRequest is not {} plan||plan.Token!=token||plan.Revision!=journal.Revision)
            return Results.Conflict(new{error="뼈대 생성 위치가 변경되었습니다."});
        if(c.Request.ContentType!="application/octet-stream"||c.Request.Headers.ContainsKey("Content-Encoding"))
            return Results.StatusCode(415);
        if(c.Request.ContentLength is not long size||size is <27 or >FbxSkeleton.LocalBytes)
            return Results.Conflict(new{error="64 MiB 이하의 FBX Binary 파일을 선택하세요."});
        return new PeerReply(async()=>{
            if(!localModelRead.Wait(0))return Results.Conflict(new{error="다른 모델을 읽고 있습니다."});
            try{
                var limit=c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if(limit is {IsReadOnly:false})limit.MaxRequestBodySize=size;
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                var data=GC.AllocateUninitializedArray<byte>((int)size);
                await c.Request.Body.ReadExactlyAsync(data,timeout.Token);
                var result=FbxSkeleton.Extract(data,plan.JointLimit);
                return WithSession(c,now=>now==s&&s.RootRequest==plan&&plan.Revision==journal.Revision&&MayStartRig(now)?
                    Results.Json(result):Results.StatusCode(403));
            }catch(InvalidDataException e){return Results.Conflict(new{error=e.Message});}
            catch(Exception e)when(e is IOException or OperationCanceledException){
                return Results.Conflict(new{error="파일을 끝까지 읽지 못했습니다."});
            }finally{localModelRead.Release();}
        });
    }
    // Assistants may inspect bytes they supply. An MCP grant alone never
    // gives access to the owner's file catalog, root plans or private poses.
    internal object InspectFbx(string encoded)
    {
        lock(gate){
            if(!FullRole(McpRole())||rigAssets is not {CanStart:true})throw new InvalidOperationException();
            byte[] bytes=Convert.FromBase64String(encoded);
            if(bytes.Length>FbxSkeleton.McpBytes)throw new InvalidDataException();
            return FbxSkeleton.Extract(bytes,rigAssets.JointLimit);
        }
    }
    IResult SaveRig(Session s,RootSave request)
    {
        if(!MayStartRig(s))return Results.StatusCode(403);
        if(request.Plan is not {} plan||s.RootRequest!=plan||plan.Revision!=journal.Revision||
            request.Part&&plan.Parts==null||!rigAssets!.RootIds(plan.Token,request.Part).All(AvailableRigId))
            return Results.Conflict(new{error="프로젝트 또는 생성 위치가 바뀌었습니다. 입력을 확인하고 다시 시작하세요."});
        RevisionCommit commit;
        try{
            var changes=rigAssets.RootChanges(plan.Token,request.Name,request.Document,request.First,request.Last,request.Part);
            if(!VerifyCombinedPictures(RigAssetCatalog.References(changes[3].Value.GetString()!)))
                return Results.Conflict(new{error="그림이 없거나 변경되었습니다. 다시 선택하세요."});
            commit=journal.Commit(plan.Token,s.Role.Name,changes);
        }catch(Exception e)when(e is ArgumentException or JsonException or InvalidOperationException or FormatException or OverflowException or
            IndexOutOfRangeException or NullReferenceException or KeyNotFoundException or IOException or UnauthorizedAccessException){
            return Results.Conflict(new{error="관절 계층·변환과 동작 시간·그림 및 저장 상태를 확인하세요."});
        }
        s.RootRequest=null;
        var pair=rigAssets.Pair(plan.Rig)!;
        var rows=pair.NewDocuments().ToArray();
        foreach(var row in rows)PublishNative(row.Target,row.Type);
        object Entry(Session viewer)=>new{kind="rig-created",revision=commit.Revision,pair=new{
            rig=plan.Rig,render=plan.Render,parts=pair.Parts?.ObjectId,description=pair.Description,
            joints=pair.JointIndex(journal),addPart=MayAddPart(viewer,pair),attach=MeshOwner(viewer.Role,pair),variantOwner=CanDeclareVariant(viewer,pair)?pair.Owner:null},
            entries=rows.Select(row=>new{id=row.Target.ObjectId,entry=Describe(viewer.Role,row.Target.ObjectId),editable=MayWrite(viewer,row.Target)}).ToArray()};
        foreach(var viewer in sessions.Values.Where(v=>v.Local&&rows.All(row=>CanReceive(v.Role,row.Target))))
            Emit(viewer,pair.Rig!,Entry(viewer));
        return Results.Json(Entry(s));
    }
}
