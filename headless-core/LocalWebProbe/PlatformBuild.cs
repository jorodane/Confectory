using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// A projection of the approved target mappings. A choice never contains a path,
// a compiler option, a command, a mod loader or an execution capability.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record DeploymentProfile(string Configuration,string Architecture,string PackageFormat);
internal sealed record PlatformChoice(string Mode,string Title,string Layout,string Entry,
    bool Execute=false,bool Export=false,bool Mods=false,bool Function=false,bool Fixed=false,bool LinuxHost=false)
{
    // The current DotNet linker emits optimized, framework-dependent IL.
    // Neither a different RID nor an apphost can be requested by renaming it.
    public DeploymentProfile? Deployment=>Export?new("release",LinuxHost?"x64":Layout switch{
        "android-source"=>"managed","browser-static"=>"wasm",_=>"anycpu"},
        Layout switch{"android-source" or "browser-static"=>Layout,_=>"directory"}):null;
}
internal sealed record PlatformTarget(string Name,string? Provider,string? Blocked,string Requirements,
    string? ExportBlocked,string? RunBlocked,PlatformChoice[] Choices,PlatformReadiness? Readiness);
internal sealed record PlatformCatalog(string Identity,string Proof,long Revision,long? ResourceRevision,
    string Project,string Version,string? Entry,string[] Dependencies,PlatformTarget[] Targets,
    TargetCollaborationProbe.DisplayPlan? Display,bool Frame,bool OwnerDesk,string[] InputDevices,int Pictures,int Sounds,string Policy,string Limit)
{
    internal PlatformChoice Select(string target,string mode,string proof)
    {
        if(proof!=Proof||Targets.SingleOrDefault(t=>t.Name==target)?.Choices.SingleOrDefault(c=>c.Mode==mode) is not {} choice)
            throw new InvalidOperationException("빌드 설정이 변경됐거나 지원하지 않는 조합입니다. 목록을 갱신하세요.");
        return choice;
    }
}
internal sealed partial class TargetCollaborationProbe
{
    internal sealed record PlatformHost(string Id,bool Export,bool Frame,bool Function,bool Desk);
    PlatformHost? platformHost;
    internal void ConfigurePlatform(PlatformHost host){lock(gate)platformHost=host;}
    internal PlatformCatalog Platforms()
    {
        lock(gate){
            if(platformHost is not {} host||HomeSettings(null) is not {} settings||journal.IsUncertain)
                throw new InvalidOperationException("Approved confirmed project required");
            long? resources=host.Export?(Resources(false)?.CurrentRevision??0):null;
            var dependencies=settings.Packs.Where(p=>p.Required&&p.Registered)
                .Select(p=>p.Namespace+"@"+p.Version).Order(StringComparer.Ordinal).ToArray();
            // Only the declared device classes and linked resource counts leave
            // the project. No raw bindings, paths, device identity or asset IDs.
            var actions=ConfirmedInputs();
            string[] devices=actions is null?[]:WidgetLayouts.InputRoutes(actions).Routes.Keys
                .Select(key=>key.Contains("Gamepad",StringComparison.Ordinal)?"gamepad":
                    key.Contains("Mouse",StringComparison.Ordinal)?"mouse":"keyboard")
                .Distinct().Order(StringComparer.Ordinal).ToArray();
            int pictures=ConfirmedPictureReferences().Length,sounds=ConfirmedSounds().Length;
            var native=OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":"";
            var display=DisplaySettings();
            string? mediaError=null;
            if(pictures>0||sounds>0){
                try{VerifyPictureReferences();}
                catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException){
                    mediaError="연결 자료의 형식·내용 또는 접근 권한을 확인하세요.";
                }
            }
            PlatformTarget Row(string name)
            {
                var target=settings.Targets.SingleOrDefault(t=>t.Name==name);
                bool special=name is "browser" or "android";
                bool desktop=name is "windows" or "linux";
                bool graphical=desktop&&host.Frame&&PlayerAvailable;
                bool named=graphical&&name=="linux"&&LocalRuntimePackage.LinuxHostAvailable;
                bool cross=host.Desk&&name!=(host.Frame?native:"portable");
                string? export=host.Desk&&(!host.Export||!desktop)?"이 실행기에서 승인된 로컬 데스크톱 배포 폴더가 없습니다.":!host.Export?
                    enrolled?"협업 세션에서 배포 권한 없음":"별도 로컬 배포 폴더가 등록되지 않음":null;
                string? blocked=target==null?"승인된 타깃 매핑 없음":!target.Enabled?"프로젝트에서 비활성":
                    !target.AvailableOnHost?"Linux 호스트 필요":settings.Entry==null?"진입점 없음":
                    cross&&export!=null?export:special?export:null;
                string? run=cross?"현재 실행기에서 실행할 수 없는 타깃입니다.":special?"내보내기 전용":host.Frame&&name!=native?"프레임 실행에는 현재 OS 타깃 필요":null;
                string requirements=name switch{
                    "android"=>".NET 10 관리 DLL + Android 소스만 내보냅니다. APK/AAB는 Android 워크로드·SDK·서명 설정과 패키징 공급자가 필요합니다.",
                    "browser"=>"BrowserWasm 정적 배포 · WebAssembly 빌드 도구와 브라우저 필요",
                    "linux"=>(named?"Linux x64 실행 파일 · .NET 10 x64 런타임 필요 · 셸 실행도 가능(./run)":"Linux 셸(./run) · .NET 10 관리 DLL")+
                        " · AppImage에는 AppDir 구성과 appimagetool 공급자가 필요합니다.",
                    "windows"=>".NET 10 관리 DLL 폴더 · Windows용 apphost.exe가 포함되지 않아 별도 EXE와 콘솔 없는 시작을 제공하지 않습니다.",
                    _=>".NET 10 · 이식 가능한 관리 DLL"};
                if(graphical)requirements+=name=="linux"?" 독립 게임 창에는 SDL 2.0.18 이상(libSDL2-2.0.so.0)과 그래픽 세션이 필요합니다.":
                    " SDL2.dll은 별도입니다. .NET 10 호스트와 아키텍처가 같은 SDL 2.0.18 이상을 player/SDL2.dll로 두고 배포 폴더에서 dotnet player/Confectory.Player.dll을 실행하세요.";
                var readiness=blocked==null&&!special?CheckPlatform(settings,name,display):null;
                blocked??=mediaError??readiness?.Problem;
                var choices=new List<PlatformChoice>();
                if(blocked==null){
                    if(special)choices.Add(new("export","내보내기",name=="android"?"android-source":"browser-static",name=="android"?"Android 프로젝트":"정적 웹 폴더",Export:true));
                    else{
                        string entry=name=="linux"?"./run":"dotnet Confectory.App.dll";
                        if(!cross)foreach(bool mods in new[]{false,true}){
                            string suffix=mods?"-mods":"",tag=mods?" · 모드 표식 허용":"";
                            choices.Add(new("build"+suffix,"Build"+tag,Builder.ArtifactLayout,entry,Mods:mods));
                            if(run==null)choices.Add(new("run"+suffix,"Build / Run"+tag,Builder.ArtifactLayout,entry,Execute:true,Mods:mods));
                        }
                        if(host.Function&&!host.Frame&&!host.Desk&&pictures==0&&sounds==0)
                            choices.Add(new("function","개발용 함수 DLL",Builder.DevelopmentArtifactLayout,entry,Function:true));
                        if(export==null){
                            if(named)entry="./〈출력 이름〉";
                            else if(graphical&&name=="windows")entry="dotnet player/Confectory.Player.dll";
                            choices.Add(new("modular","팩별 DLL 배포",Builder.ArtifactLayout,entry,Export:true,LinuxHost:named));
                            choices.Add(new("fixed","통합 DLL + 필수 데이터 배포",Builder.FixedDataLayout,entry,Export:true,Fixed:true,LinuxHost:named));
                        }
                    }
                }
                return new(name,target?.Id,blocked,requirements,export,run,choices.ToArray(),readiness);
            }
            var rows=new[]{"linux","windows","portable","browser","android"}.Select(Row).ToArray();
            var identity=JsonData.Digest(new{workspaceKey,homeApproval,host.Id,settings.Namespace,settings.Version});
            var proof=JsonData.Digest(new{identity,display,host,revision=journal.Revision,resources,settings.ConfigurationVersion,settings.Entry,dependencies,rows,devices,pictures,sounds});
            return new(identity,proof,journal.Revision,resources,settings.Namespace,settings.Version,settings.Entry,
                dependencies,rows,display,host.Frame,host.Desk,devices,pictures,sounds,
                host.Desk?"배포는 소유자가 직접 선택한 확정본과 연결된 그림·소리만 포함합니다. 배포 폴더는 Workspace/Build 아래에 만듭니다.":
                "일반 빌드는 확정된 연결 자료만, 배포는 승인한 자료 리비전 전체를 포함합니다. 실행과 배포는 별도 승인 대상입니다.",
                "모드는 공개 연결 정보에만 기록합니다. 외부 상속 선언과 로딩 권한은 바뀌지 않습니다. 연결 검사는 승인 선언 기준입니다. 새 그래프와 실제 사본은 컴파일 직전에 다시 검사합니다.");
        }
    }
}

internal sealed partial class LocalProjectHome
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record PlanSelection(string Proof,string Mode,string? OutputName=null,DeploymentProfile? Deployment=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record PlanCheck(string Id,string Target,PlanSelection Plan);
    IResult CheckPlan(PlanCheck request)
    {
        if(request.Plan is not {} plan||!slots.TryGetValue(request.Id,out var slot)||!slot.Unlocked||slot.State is not {} state)return Results.NotFound();
        var catalog=state.Platforms();
        var c=catalog.Select(request.Target,plan.Mode,plan.Proof);
        ValidatePlatform(state,new(request.Id,catalog.Revision,request.Target,c.Execute,ResourceRevision:c.Export?catalog.ResourceRevision:null,
            FunctionBuild:c.Function,ModsEnabled:c.Mods,FixedApplication:c.Fixed,Plan:plan));
        return Results.Json(new{valid=true});
    }
    static void ValidatePlatform(TargetCollaborationProbe state,RunRequest r)
    {
        if(r.Plan is not {} p){
            // Legacy ordinary Home requests still use the same entry requirements.
            // Node, context, stage, scene and source exports have different roots.
            if(r.Context==null&&r.Scene==null&&!r.InteractiveStage&&!r.SourcePackage&&r.NodeTask==null&&
               !r.IncludeResources&&r.Target is ("linux" or "windows" or "portable"))
                state.CheckOrdinaryEntry(r.Target);
            return;
        }
        var catalog=state.Platforms();
        var c=catalog.Select(r.Target,p.Mode,p.Proof);
        // Old non-paired Home clients may omit the provider-owned defaults.
        if((p.Deployment!=null||catalog.OwnerDesk)&&p.Deployment!=c.Deployment)
            throw new InvalidDataException("현재 공급자가 지원하지 않는 구성·아키텍처·출력 형식입니다.");
        if(catalog.Revision!=r.Revision||c.Execute!=r.Execute||r.Context!=null||r.Scene!=null||r.InteractiveStage||
           r.CompareWith!=null||r.NodeTask!=null||r.IncludeResources||r.SourcePackage||c.Function!=r.FunctionBuild||
           r.FixedApplication!=c.Fixed||r.ModsEnabled!=c.Mods||r.ResourceRevision!=(c.Export?catalog.ResourceRevision:null)||
           (c.Export? p.OutputName is not {Length:>0 and <=80} name||name!=name.Trim()||c.LinuxHost&&!LocalRuntimePackage.ValidLauncherName(name)||
              name.Any(ch=>ch is '/' or '\\'||char.IsControl(ch)||char.GetUnicodeCategory(ch)==System.Globalization.UnicodeCategory.Format)||
              !DeclarationInventory.WindowsComponent(name)||System.Text.Encoding.UTF8.GetByteCount(name)>200:p.OutputName!=null))
            throw new InvalidDataException("빌드 프로필과 요청 또는 출력 폴더 이름이 일치하지 않습니다.");
    }
}

internal sealed partial class LocalMcpBridge
{
    internal sealed record PlatformReview(string Id,string Ticket,bool Accept);
    sealed record PlatformSuggestion(string Client,string Ticket,string Proof,string Target,string Mode,string Reason,long Revision,string? Screen,string? Size);
    static object SuggestPlatform(Scope s,string client,JsonObject args)
    {
        Shape(args,"scopeId","projectId","proof","target","mode","reason","screen","size");
        if(s.ReadOnly)throw new McpRefusal("operation_refused");
        var catalog=s.State.Platforms();
        string target=Text(args,"target",32),mode=Text(args,"mode",32),reason=Text(args,"reason",160);
        string? screen=null,size=null;
        var proof=Text(args,"proof",64);
        if(mode=="resolution"){
            screen=Text(args,"screen",512);size=Text(args,"size",16);
            if(catalog.Proof!=proof||catalog.Display is not {} plan||!plan.Targets.Contains(target)||
                !catalog.Targets.Any(t=>t.Name==target&&(t.Blocked==null||t.Readiness?.Axis!=null))||
                !plan.Screens.Any(s=>s.Id==screen))throw new McpRefusal("operation_refused");
            var row=plan.Items.EnumerateArray().SingleOrDefault(r=>r.GetProperty("width")+"x"+r.GetProperty("height")==size);
            if(row.ValueKind!=JsonValueKind.Object||(long)row.GetProperty("width").GetInt32()*row.GetProperty("height").GetInt32()>8847360||
                catalog.Targets.Single(t=>t.Name==target).Readiness?.Fits(row.GetProperty("width").GetInt32(),row.GetProperty("height").GetInt32())==false||
                row.TryGetProperty("screens",out var links)&&links.TryGetProperty(target,out _)||
                plan.Screens.Any(other=>other.Id!=screen&&other.Width+"x"+other.Height==size&&
                    !ProjectConfiguration.ScreenValues(plan.Items,target).ContainsKey(new(other.Id,"Width"))))
                throw new McpRefusal("operation_refused");
        }else if(args.ContainsKey("screen")||args.ContainsKey("size")||catalog.Select(target,mode,proof).Export)
            throw new McpRefusal("operation_refused");
        // Remote authoring has no export root, resource, private action or OS grant.
        if(reason.Trim().Length==0||reason.Any(c=>char.IsControl(c)||
            char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))throw new McpRefusal("operation_refused");
        var suggestion=new PlatformSuggestion(client,Guid.NewGuid().ToString("N"),catalog.Proof,target,mode,reason,catalog.Revision,screen,size);
        if(s.BuildSuggestion is {} prior&&prior.Proof==catalog.Proof){
            if(prior!=suggestion with{Ticket=prior.Ticket})throw new McpRefusal("operation_refused");
            suggestion=prior;
        }
        s.BuildSuggestion=suggestion;
        return new{suggestion.Ticket,suggestion.Revision,requested=true,executed=false};
    }
    static object? PendingPlatform(Scope? s)
    {
        if(s?.BuildSuggestion is not {} r)return null;
        return new{r.Ticket,r.Reason,r.Revision,r.Target,r.Mode,r.Proof,r.Screen,r.Size};
    }
    internal object DecidePlatform(PlatformReview request)
    {
        lock(gate){
            Expire();
            if(scope is not {ReadOnly:false} s||s.Project!=request.Id||s.BuildSuggestion is not {} r||r.Ticket!=request.Ticket)
                throw new InvalidOperationException("이 제안은 더 이상 유효하지 않습니다.");
            if(request.Accept){
                var current=s.State.Platforms();
                if(current.Proof!=r.Proof)throw new InvalidOperationException("Expired platform choice");
                if(r.Screen==null)current.Select(r.Target,r.Mode,r.Proof);
            }
            s.BuildSuggestion=null;
            return new{adopted=request.Accept,r.Proof,r.Mode,r.Target,r.Revision,r.Screen,r.Size,executed=false};
        }
    }
}
