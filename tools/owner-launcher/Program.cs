using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

#if DESKTOP_LESSON || DESKTOP_PROJECT
var graphical=true;
#else
var graphical=false;
#endif
try{
return await Run(args,graphical);
}catch(Exception) when(graphical&&OperatingSystem.IsWindows()){
    NativeWindow.MessageBoxW(0,"편집기를 열 수 없습니다. .NET 10 x64 SDK와 Edge 설치, 압축을 모두 푼 로컬 폴더와 쓰기 권한을 확인하세요. 기존 작업은 보존하고 새 폴더에서 다시 시도하세요.","Confectory",16);
    return 2;
}

static async Task<int> Run(string[] args,bool graphical){
var tools=Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
if(OperatingSystem.IsWindows() && tools.StartsWith(@"\\?\",StringComparison.Ordinal))tools=tools[4..];
Package.CheckDirectory(tools);
Package.Prepare();
var folder=Path.GetFullPath(Path.Combine(tools,".."));
if(OperatingSystem.IsWindows() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture!=System.Runtime.InteropServices.Architecture.X64){
    Console.Error.WriteLine("Use the x64 .NET 10 SDK on Windows.");return 2;
}
var launcherName=Path.GetFileNameWithoutExtension(Environment.ProcessPath!);
#if DESKTOP_PROJECT
args=["Project",..args];
#else
if(graphical)args=["Lesson",..args];
else if(!launcherName.Equals("dotnet",StringComparison.OrdinalIgnoreCase))args=[launcherName,..args];
#endif
if(args.Length==3 && args[1]=="--workspace"){
    var path=Path.TrimEndingDirectorySeparator(args[2]);
    if(!Path.IsPathFullyQualified(path)||Path.GetFullPath(path)!=path)throw new IOException("Choose a canonical absolute workspace path");
    Package.CheckDirectory(path);
    folder=path;
    args=[args[0]];
}
#if DESKTOP_PROJECT
if(args.Length!=1)return 1;
#else
if(args.Length!=1 || args[0] is not ("Lesson" or "Game" or "Practice" or "Lab" or "Sample" or "Tools"))return 1;
#endif
var mode=args[0];
var work=Path.Join(folder,mode switch{"Project"=>"Workspace","Lab" or "Tools"=>"L","Game"=>"G","Lesson"=>"EditLesson",_=>"PackPractice"});
var instances=Path.Join(work,"i");
if(Directory.Exists(work))Package.CheckDirectory(work);
if(Directory.Exists(instances))Package.CheckDirectory(instances);
if(OperatingSystem.IsWindows())Environment.SetEnvironmentVariable("DOTNET_CLI_HOME",Path.Join(work,"cli"));
if(mode is "Sample" or "Tools")return await CheckClient.Run(tools,instances,mode=="Tools");
bool lab=mode=="Lab";
const string projectId="shared";
var source=Path.Join(work,"p");var store=Path.Join(work,"s");
var ownerFile=Path.Join(work,"owner.key");
var manifest=Path.Join(source,"project.cproj");
var catalog=Path.Join(work,"play-home.json");
var probe=Path.Join(tools,"LocalWebProbe.dll");
// Refuse a stale overlay of the former Linux-specific SDK payload before creating a workspace.
foreach (var (name,expected) in new[]{
    ("Microsoft.CodeAnalysis.dll","55618d457128eec582017545b8929ebf195669003b6ec737110f9519e1711d28"),
    ("Microsoft.CodeAnalysis.CSharp.dll","fc571a6647ac45b0b0dc1866b795529bb2eeb93adf9be97fcd5903cf482f700a")})
{
    var file=Path.Join(tools,name);
    if(!File.Exists(file)){
        if(graphical)throw new IOException("Incomplete package");
        Console.Error.WriteLine($"Missing tools/{name}. Extract the complete Editor ZIP.");
        return 2;
    }
    using var stream=File.OpenRead(file);
    var observed=Convert.ToHexStringLower(SHA256.HashData(stream));
    if(observed!=expected){
        if(graphical)throw new IOException("Unexpected compiler");
        Console.Error.WriteLine($"Unexpected tools/{name} (SHA-256 {observed}). Editor requires its bundled portable Roslyn files.");
        return 2;
    }
}
ProcessStartInfo Cmd(params string[] args){
    var info=new ProcessStartInfo(Package.DotNet){WorkingDirectory=Package.ChildDirectory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
    info.ArgumentList.Add(probe);
    foreach(string arg in args) info.ArgumentList.Add(arg);
    return info;
}
FileStream Fresh(string path)=>OperatingSystem.IsWindows()?WindowsOwnedFile.CreateNew(path):new FileStream(path,new FileStreamOptions{
    Access=FileAccess.Write,Mode=FileMode.CreateNew,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite});
bool fresh=!Directory.Exists(work);
if(fresh){
    Directory.CreateDirectory(work);Package.CheckDirectory(work);
    using(var f=Fresh(ownerFile))f.Write(System.Text.Encoding.ASCII.GetBytes(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))));
}
void CheckPath(string file){if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("No links in sample");}
CheckPath(work);CheckPath(ownerFile);
if(mode!="Project")
using(var zip=new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream(lab?"Edit.lab.zip":"Edit.game.zip")!,ZipArchiveMode.Read)){
    foreach(var entry in zip.Entries){
        var path=Path.GetFullPath(Path.Join(source,entry.FullName));
        if(!path.StartsWith(source+Path.DirectorySeparatorChar,StringComparison.Ordinal))throw new InvalidDataException();
        if(fresh)Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        for(var dir=Path.GetDirectoryName(path);dir!=work;dir=Path.GetDirectoryName(dir!))CheckPath(dir!);
        using var bytes=entry.Open();
        if(fresh){using var output=Fresh(path);bytes.CopyTo(output);}
        else{
            CheckPath(path);
            using var f=File.OpenRead(path);
            if(!SHA256.HashData(f).SequenceEqual(SHA256.HashData(bytes)))throw new InvalidDataException("Changed baseline");
        }
    }
}
string secret=File.ReadAllText(ownerFile);
if(!System.Text.RegularExpressions.Regex.IsMatch(secret,@"\A[a-f0-9]{64}\z"))throw new InvalidDataException();
string hashOwner=Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret)));
byte[] config;
if(mode=="Project"){
    config=JsonSerializer.SerializeToUtf8Bytes(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="Project",root=source,store,
        templateName="Workspace",collaborationOwnerHash=hashOwner,frameRuntime=true}}});
}else{
string approval;
if(fresh){
    using var inspect=Process.Start(Cmd("--inspect-overlay-reconstruction",source,manifest,store,"--integrated"))!;
    var receipt=await inspect.StandardOutput.ReadToEndAsync();await inspect.WaitForExitAsync();
    if(inspect.ExitCode!=0)throw new IOException("Inspection failed");
    approval=JsonNode.Parse(receipt)!["approval"]!.GetValue<string>();
}else{
    CheckPath(catalog);
    approval=JsonNode.Parse(File.ReadAllBytes(catalog))!["projects"]![0]!["approval"]!.GetValue<string>();
}
config=JsonSerializer.SerializeToUtf8Bytes(new{mcpInstances=instances,projects=new[]{new{id=projectId,label=mode=="Lesson"?"버튼 편집 실습":"R13 / "+mode,root=source,store,projectFile=manifest,approval,collaborationOwnerHash=hashOwner,frameRuntime=!lab,localSupervision=lab||mode=="Game"}}});
if(mode=="Practice"){
    var sample=JsonNode.Parse(config)!;
    var project=sample["projects"]![0]!;
    project["label"]="선택 팩 · 격리 시험";
    project["allowWidgetPackApproval"]=true;
    project["widgetPackCandidates"]=new JsonArray("Confectory.IntegerOffset","Confectory.IntegerScale");
    config=JsonSerializer.SerializeToUtf8Bytes(sample);
}
}
if(fresh){using var f=Fresh(catalog);f.Write(config);}
else if(!File.ReadAllBytes(catalog).SequenceEqual(config))throw new IOException("Changed catalog or path. Extract a fresh copy.");
int port;
using(var socket=new TcpListener(IPAddress.Loopback,0)){socket.Start();port=((IPEndPoint)socket.LocalEndpoint).Port;}
var start=Cmd("--local-project-home",catalog,port.ToString());
start.RedirectStandardInput=true;
using var home=Process.Start(start)!;
var ready=await home.StandardOutput.ReadLineAsync();
if(ready?.StartsWith("HOME_READY ")!=true)throw new IOException("Home not ready");
object gate=new();
void Send(string line){lock(gate){if(!home.HasExited)home.StandardInput.WriteLine(line);}}
// Only the local project launcher opts in. Never take an output path
// from the browser or change the enrolled project catalog on upgrade.
bool deployment=graphical&&mode=="Project";
string outputRoot=Path.Join(work,"Build");
if(deployment){
    try{Directory.CreateDirectory(outputRoot);Package.CheckDirectory(outputRoot);}
    catch(Exception e) when(e is IOException or UnauthorizedAccessException){deployment=false;}
}
await using var desk=new OwnerDesk(port,Send,graphical,deployment);
var reviews=new Dictionary<string,JsonObject>();
if(mode=="Lesson"){
    using var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("Edit.lesson.json")!;
    using var bytes=new MemoryStream();data.CopyTo(bytes);
    Send("owner shared "+secret+(fresh?" init-widget-v1 ":" open-widget-v1 ")+Convert.ToBase64String(bytes.ToArray()));
}else Send("owner shared "+secret);
void ShowDesk(){
    string link=desk.NewEntry();
    Console.WriteLine("Confectory "+mode+" | open = reconnect, quit = exit");
    if(OperatingSystem.IsWindows()){
        var edge=new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.LocalApplicationData}
          .Select(x=>Path.Join(Environment.GetFolderPath(x),"Microsoft","Edge","Application","msedge.exe")).FirstOrDefault(File.Exists);
        try{
            var profile=Package.BrowserProfile(work);
            if(edge!=null&&Process.Start(new ProcessStartInfo(edge){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Package.ChildDirectory,ArgumentList={"--user-data-dir="+profile,"--no-first-run","--no-default-browser-check","--disable-background-networking","--disable-sync","--disable-extensions","--app="+link}}) is {} browser)
            {browser.Dispose();return;}
        }catch(Exception){Console.WriteLine("Open this private one-use address in Edge.");}
    }
    if(graphical&&OperatingSystem.IsWindows()){Send("quit");throw new IOException("Edge unavailable");}
    Console.WriteLine("Private link (2 min, do not share): "+link);
}
bool active=false;
while(await home.StandardOutput.ReadLineAsync() is {} line){
    if(line.StartsWith("HOME_READY "))continue;
    // Keep the structured diagnostic unchanged. Show escaped Unicode on a
    // separate bounded line for this local operator, never in the shared UI.
    if(line.StartsWith("HOME_JOB_FAILURE ",StringComparison.Ordinal)){
        Console.WriteLine(line);
        try{
            var reason=JsonNode.Parse(line["HOME_JOB_FAILURE ".Length..])?["reason"]?.GetValue<string>();
            if(reason is not null){
                var visible=new string(reason.Take(1024).Select(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format?' ':c).ToArray());
                Console.Error.WriteLine("Run / Build: "+visible);
            }
        }catch(JsonException){ }
        continue;
    }
    if(line.StartsWith("HOME_APPROVAL_WITHDRAWN ",StringComparison.Ordinal)){
        desk.Withdraw(line["HOME_APPROVAL_WITHDRAWN ".Length..]);
        continue;
    }
    if(line.StartsWith("HOME_REVIEW ")){
        var row=JsonNode.Parse(line["HOME_REVIEW ".Length..])!.AsObject();
        reviews[row["job"]!.GetValue<string>()]=row;
    }
    if(line.StartsWith("HOME_APPROVE_COMMAND ")){
        var exact=line["HOME_APPROVE_COMMAND ".Length..];
        if(exact.Split(' ') is not ["approve",var job,var hash]||!reviews.Remove(job,out var review)||
            review["project"]!.GetValue<string>()!=projectId||review["approval"]!.GetValue<string>()!=hash||
            !System.Text.RegularExpressions.Regex.IsMatch(exact,"^approve [a-f0-9]{48} [a-f0-9]{64}$"))
            throw new InvalidDataException("Approval command and review disagree.");
        {
            if(review["exportPath"] is {} destination){
                // The direct receipt also binds the full plan (including the
                // proof of revision, target mapping and media revision).
                if(!deployment||review["receiptHash"]==null||review["helperAction"]!.GetValue<bool>()||
                    review["plan"] is not JsonObject plan||plan["mode"]?.ToString() is not ("modular" or "fixed")||
                    review["target"]?.ToString() is not ("linux" or "windows")||
                    review["execute"]!.GetValue<bool>()||review["sourcePackage"]!.GetValue<bool>()||
                    review["modsEnabled"]!.GetValue<bool>()||review["functionBuild"]!.GetValue<bool>()||
                    review["context"]!=null||review["resourceRevision"]==null||
                    Path.GetDirectoryName(destination.ToString())!=outputRoot||
                    Path.GetFileName(destination.ToString())!=plan["outputName"]+"-"+job){
                    Send("stop "+job);continue;
                }
                desk.Present(job,hash,exact,review);continue;
            }
            bool consoleProject=mode=="Project"&&!review["frameRuntime"]!.GetValue<bool>()&&review["target"]!.GetValue<string>()=="portable";
            if(review["target"]!.GetValue<string>()!=(lab||consoleProject?"portable":OperatingSystem.IsWindows()?"windows":"linux")||
              review["exportPath"]!=null||review["functionBuild"]!.GetValue<bool>()||
              review["sourcePackage"]!.GetValue<bool>()||review["frameRuntime"]!.GetValue<bool>()!=(!lab&&!consoleProject&&review["context"]==null&&review["execute"]!.GetValue<bool>())){
                Send("stop "+job);
                Console.WriteLine("Check target (Lab portable, game windows on Windows), single request, pack DLL mode.");continue;
            }
            desk.Present(job,hash,exact,review);
        }
        continue;
    }
    if(line=="HOME_PAIR_READY"||line=="HOME_PAIR_REFUSED"){desk.Paired(line=="HOME_PAIR_READY");continue;}
    if(line.StartsWith("HOME_PARTICIPANT_REFUSED")){Send("quit");throw new IOException("Owner unlock refused");}
    if(line.StartsWith("HOME_PARTICIPANT ")){
        var owner=JsonNode.Parse(line["HOME_PARTICIPANT ".Length..])!;
        if(active||owner["owner"]?.GetValue<bool>()!=true||owner["project"]?.GetValue<string>()!=projectId)throw new IOException("Unexpected enrollment");
        active=true;
        await desk.Start();
        ShowDesk();
        if(!graphical)_=Task.Run(()=>{
            while(!home.HasExited){
                string text=Console.ReadLine()?.Trim()??"quit";
                if(text=="quit"){Send("quit");return;}
                if(text=="open")ShowDesk();
            }
        });
        continue;
    }
    Console.WriteLine(line);
}
await home.WaitForExitAsync();
return home.ExitCode;
}

static class NativeWindow
{
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
    internal static extern int MessageBoxW(nint window,string text,string caption,uint options);
}
