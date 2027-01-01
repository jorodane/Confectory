using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// A captured declaration is a requirement, never authority to load or run a provider.
// A port names an import on the selected entry implementation, not a filesystem path.
// Legacy entries without a surface port retain their runtime size checks.
internal sealed record PlatformReadiness(string? Problem,string[] Checks,int? Axis=null,int? Pixels=null)
{
    public bool Fits(int w,int h)=>Axis is not int axis||w<=axis&&h<=axis&&(long)w*h<=Pixels!.Value;
    internal sealed record Dimensions(string Id,int Width,int Height);
    internal static PlatformReadiness Inspect(Planner plan,IEnumerable<Dimensions> screens,
        IReadOnlySet<string> visiblePacks)
    {
        var registry=plan.Registry;
        var entry=registry.Project.Entry!;
        var binding=plan.Bindings[new(entry,entry)];
        var main=registry.Effective(binding.Implementation);
        var checks=new List<string>();
        PlatformReadiness Fail(string error)=>new(error,checks.ToArray());
        string Owner(string id){
            var ns=PackPaths.Namespace(id);
            return ns==registry.Project.Namespace?"프로젝트":visiblePacks.Contains(ns)?ns:"연결 팩";
        }
        foreach(var group in plan.Implementations.Values.GroupBy(i=>Owner(i.Id)).OrderBy(g=>g.Key,StringComparer.Ordinal)){
            int exact=0,common=0;
            foreach(var impl in group){
                if(impl.Bodies.ContainsKey(plan.Target))exact++;
                else if(impl.Bodies.ContainsKey("common"))common++;
                else return Fail(group.Key+" · 대상 전용 또는 공통 본문 누락");
            }
            checks.Add($"{group.Key} · {plan.Target} {exact} / 공통 {common}");
        }
        int scoped=plan.Bindings.Values.SelectMany(b=>b.Imports.Values.Select(row=>(b.Owner,row)))
            .Count(x=>x.row[0]!=x.Owner);
        if(scoped>0)checks.Add($"명시적 수신자 연결 {scoped}개 · 대상 구현 검사");
        foreach(var ns in visiblePacks.Order(StringComparer.Ordinal)){
            if(!registry.Packs.TryGetValue(ns,out var pack))continue;
            foreach(var (dep,expect) in pack.Dependencies.OrderBy(k=>k.Key,StringComparer.Ordinal))
                if(registry.Packs.TryGetValue(dep,out var used)&&!VersionExpectation.Matches(expect.Version,used.Version))
                    checks.Add(ns+" · 의존 팩 버전 경고");
        }
        if(!main.Values.TryGetValue("framePortsVersion",out var version))
            return new(null,[..checks,"실행 포트 미선언 · 장치와 화면 한도는 실행 시 확인"]);
        if(version.Value.ValueKind!=JsonValueKind.Number||!version.Value.TryGetInt32(out int v)||v!=1)
            return Fail("지원하지 않는 실행 포트 버전");
        int? axis=null,pixels=null;
        foreach(var (field,title,role) in new[]{("frameSurfacePort","화면","surface"),("frameInputPort","입력","input"),
            ("frameAudioPort","음원","audio"),("frameImagePort","그림","image")}){
            if(!main.Values.TryGetValue(field,out var spec))continue;
            if(spec.Value.ValueKind!=JsonValueKind.String||spec.Value.GetString() is not {Length:>0} alias||
                !binding.Imports.TryGetValue(alias,out var edge)||!plan.Bindings.TryGetValue(new(edge[0],edge[1]),out var port))
                return Fail("진입점 · "+title+" 공급 함수 연결 누락");
            var provider=registry.Effective(port.Implementation);
            if(!provider.Values.TryGetValue("runtimeCapability",out var contract)||
                contract.Value.ValueKind!=JsonValueKind.String||contract.Value.GetString()!=role)
                return Fail("진입점 · "+title+" 공급 계약 불일치");
            checks.Add("진입점 → "+title+" · "+Owner(port.Implementation)+" / "+
                (provider.Bodies.ContainsKey(plan.Target)?plan.Target:"common"));
            if(field!="frameSurfacePort")continue;
            int Limit(string key)=>provider.Values.TryGetValue(key,out var v)&&v.Value.ValueKind==JsonValueKind.Number&&
                v.Value.TryGetInt32(out var n)&&n>0?n:0;
            axis=Limit("surfaceMaxAxis");pixels=Limit("surfaceMaxPixels");
            if(axis<=0||pixels<=0)return Fail("화면 공급 함수에 최대 축·픽셀 계약이 없습니다.");
            checks.Add($"화면 한도 · 축 {axis} px / 총 {pixels} px");
        }
        if(axis==null)checks.Add("고정 표면 한도 미선언 · 실행 시 확인");
        foreach(var s in screens){
            if(axis is int max&&(s.Width>max||s.Height>max||(long)s.Width*s.Height>pixels))
                return new($"{s.Id} · {s.Width}×{s.Height} 화면 한도 초과",checks.ToArray(),axis,pixels);
        }
        return new(null,checks.ToArray(),axis,pixels);
    }
}

internal sealed partial class TargetCollaborationProbe
{
    readonly ReconstructionInputs? platformInputs;
    Registry? planningRegistry;
    long planningRevision=-1;
    bool screenAccess;
    readonly Dictionary<string,PlatformReadiness> planned=new(StringComparer.Ordinal);
    Registry PlanningRegistry(HomeProjectSettings settings)
    {
        if(planningRegistry is not null)return planningRegistry;
        var inputs=platformInputs!;
        var root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"platform-view-"+Guid.NewGuid().ToString("N"));
        var stats=new BuildStatistics();
        var registry=new Registry(Path.Combine(root,inputs.Selection!.Project),new Documents("",stats,path=>
            inputs.Files.TryGetValue(Path.GetRelativePath(root,path).Replace('\\','/'),out var bytes)?bytes:
                throw new InvalidDataException("Outside captured declarations")),stats);
        var project=registry.Project;
        project.Entry=settings.Entry;
        foreach(var dep in settings.Packs.Where(p=>p.Direct&&p.Registered&&registry.Packs.ContainsKey(p.Namespace)))
            project.Dependencies.TryAdd(dep.Namespace,new(dep.Version,project.Loc));
        // Apply confirmed target overrides on the private read projection only.
        bool Captured(string id)=>PackPaths.Namespace(id)==project.Namespace&&project.Elements.ContainsKey(id.Split("::")[1]);
        void Variant(string id,string target,string path,string kind){
            if(Captured(id)){
                var body=registry.Get(id,"implementation");
                body.Bodies[target]=new(path,body.Loc,id,kind);
            }
        }
        if(targetBodies!=null){
            foreach(var slot in targetBodies.Removed(journal))
                if(Captured(slot.Target.ObjectId))registry.Get(slot.Target.ObjectId,"implementation").Bodies.Remove(slot.Variant);
            foreach(var item in targetBodies.Created(journal))
                Variant(item.Slot.Target.ObjectId,item.Slot.Variant,item.Slot.BodyFile,"csharp");
        }
        foreach(var row in blueprints.TargetGraphs.MaterializedEntries(journal))
            Variant(row.Entry.Implementation,row.Entry.Variant,row.Entry.GraphPath,"blueprint");
        return planningRegistry=registry;
    }
    internal void CheckOrdinaryEntry(string target)
    {
        lock(gate){
            if(platformHost!=null&&HomeSettings(null) is {} settings&&
                CheckPlatform(settings,target,DisplaySettings()).Problem is {} failure)
                throw new InvalidDataException(failure);
        }
    }
    PlatformReadiness CheckPlatform(HomeProjectSettings settings,string target,DisplayPlan? display)
    {
        if(planningRevision!=journal.Revision||screenAccess!=(display!=null)){
            screenAccess=display!=null;
            planned.Clear();planningRegistry=null;planningRevision=journal.Revision;
        }
        if(planned.TryGetValue(target,out var cached))return cached;
        PlatformReadiness Check(){
            if(platformInputs?.Selection is null)return new(null,["재구성 대상 아님 · 실행 시 검사"]);
            var visible=settings.Packs.Where(p=>p.Required&&p.Registered).Select(p=>p.Namespace).ToHashSet(StringComparer.Ordinal);
            if(settings.Entry!=null&&projectConfig?.Imported?.Namespace==PackPaths.Namespace(settings.Entry))
                return new(null,["가져온 진입 팩 · 확정 사본에서 연결 검사"]);
            try{
                var registry=PlanningRegistry(settings);
                var plan=new Planner(registry,target).Plan();
                int virtuals=0;
                foreach(var use in functions?.ApprovalPackCalls(journal)??[]){
                    if(functions!.HasDispatch(use.Id))virtuals++;
                    if(projectConfig?.GameProvider(use) is {Binary:{} binary}){
                        if(!visible.Contains(binary.Namespace)||!projectConfig.MatchesProvider(binary,use,target))
                            return new("공급 팩의 실행 DLL이 선택한 타깃 또는 계약과 일치하지 않습니다.",[]);
                        continue; // target implementation attached to the detached build only
                    }
                    var ns=PackPaths.Namespace(use.Id);
                    if(!visible.Contains(ns)||!registry.Packs.TryGetValue(ns,out var pack)||pack.Version!=use.Version||
                        !use.Targets.TryGetValue(target,out var variant))
                        return new("호출에 필요한 팩 버전 또는 타깃 미지원",[]);
                    plan.Bind(settings.Entry!,use.Id);
                    var impl=plan.Bindings[new(settings.Entry!,use.Id)].Implementation;
                    if(impl!=use.Implementation||!registry.Effective(impl).Bodies.ContainsKey(variant))
                        return new("선택한 팩 호출 계약과 실제 구현이 다릅니다.",[]);
                }
                var projected=display==null?null:ProjectConfiguration.ScreenValues(display.Items,target);
                var screens=(display?.Screens??[]).Select(s=>new PlatformReadiness.Dimensions(s.Id,
                    projected!.TryGetValue(new(s.Id,"Width"),out var w)?w.GetInt32():s.Width,
                    projected!.TryGetValue(new(s.Id,"Height"),out var h)?h.GetInt32():s.Height));
                var result=PlatformReadiness.Inspect(plan,screens,visible);
                return virtuals>0?result with{Checks=[..result.Checks,$"승인된 동적 파견표 {virtuals}개 · 모든 후보 연결 검사"]}:result;
            }catch(BuildError e){
                var reason=e.Diagnostic.Code switch{
                    "MISSING_TARGET_IMPLEMENTATION"=>"대상 전용 및 공통 구현 누락",
                    "MISSING_IMPLEMENTATION"=>"수신자 구현 누락",
                    "DEFAULT_CONFLICT"=>"기본 구현 충돌",
                    "MISSING_NAMESPACE" or "DEPENDENCY"=>"의존 팩 누락",
                    _=>"진입점 또는 연결 계약 불일치"};
                // No diagnostic paths, private module IDs, bodies or raw values in the shared plan.
                var site=planningRegistry?.Elements.Values.FirstOrDefault(x=>x.Loc.File==e.Diagnostic.Location.File);
                var owner=site==null?null:PackPaths.Namespace(site.Id);
                var where=owner==settings.Namespace?"프로젝트":owner!=null&&visible.Contains(owner)?owner:"연결";
                return new(where+" · "+reason+" ("+e.Diagnostic.Code+")",[]);
            }catch(Exception e) when(e is InvalidDataException or ArgumentException or KeyNotFoundException){
                return new("승인된 선언에서 실행 계약을 확인할 수 없습니다.",[]);
            }
        }
        return planned[target]=Check();
    }
}
