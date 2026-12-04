using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class LocalSupervisionSidecar
{
    // Fixed native composition from the existing source packs; never a
    // user's runtime entry, arbitrary imported function or live provider.
    static byte[] ReadResource(string name)
    {
        using var stream=typeof(LocalSupervisionSidecar).Assembly.GetManifestResourceStream(name)??throw new IOException("Missing fixed supervision resource");
        using var output=new MemoryStream();stream.CopyTo(output);return output.ToArray();
    }
    static string Text(string name)=>LegacyRead.Decode(ReadResource(name));
    static void Write(string root,string relative,byte[] bytes)
    {
        string path=Path.Combine(root,relative);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write);stream.Write(bytes);
    }
    static void Write(string root,string relative,string text)=>Write(root,relative,Encoding.UTF8.GetBytes(text));
    internal static void Run(string root,string store,string project)
    {
        if(!Path.IsPathFullyQualified(root)||!Path.IsPathFullyQualified(store)||project.Length!=64||
            project.Any(c=>!char.IsAsciiHexDigit(c))||Directory.Exists(root)||File.Exists(root))
            throw new InvalidDataException("Private fixed supervision workspace required");
        using var ownership=TargetJournalDirectory.Open(root,true);
        string[] folders=["agent","helper","worker-tasks","file-stream",..NativeAugmentProjection.Packs.Select(pack=>pack.Folder),"fixture"];
        foreach(string folder in folders)
        {
            string prefix="Supervision."+folder+".";
            foreach(string name in typeof(LocalSupervisionSidecar).Assembly.GetManifestResourceNames().Where(n=>n.StartsWith(prefix,StringComparison.Ordinal)))
            {
                string leaf=name[prefix.Length..];
                if(folder=="fixture"&&leaf is "project.cpack" or "MainBody.csbody" or "Provider.csbody" or "Policy.csbody" or "Verifier.csbody" or "Main.celem" or "MainBody.celem")continue;
                Write(root,folder=="fixture"?leaf:"packs/"+folder+"/"+leaf,ReadResource(name));
            }
        }
        string manifest=Text("Supervision.fixture.project.cpack").Replace("../../packs/","packs/").Replace("../../targets/dotnet/","target/");
        var declarations=new List<string>();
        string main=Text("Supervision.fixture.Main.celem"),body=Text("Supervision.fixture.MainBody.celem");
        // Project conversations must not use the private Helper.Talk
        // shortcut. ProjectContext is the native scoped-memory boundary.
        body=string.Join("\n",body.Split('\n').Where(line=>!line.StartsWith("import Confectory.Helper::Talk ",StringComparison.Ordinal)&&
            !line.StartsWith("import Confectory.Helper::Inspect ",StringComparison.Ordinal)&&!line.StartsWith("import Confectory.Helper::Remember ",StringComparison.Ordinal)));
        body=body.Replace("body common \"MainBody.csbody\";","import Confectory.Helper::ProjectContext as HelperProjectContext (string,string,string,string,bool) -> string;\n"+
            "import Confectory.Helper::RememberScoped as HelperRememberScoped (string,string,string,string,string,string,string) -> void;\nbody common \"MainBody.csbody\";");
        var bindings=new List<string>();
        foreach(var pack in NativeAugmentProjection.Packs)
            declarations.Add($"registry {pack.Namespace} \"packs/{pack.Folder}/pack.cpack\"; dependency {pack.Namespace} version \"0.1.0\";");
        foreach(var call in NativeAugmentProjection.Calls)
        {
            body=body.Replace("body common \"MainBody.csbody\";", $"import Confectory.Augment::{call.Function} as {call.Alias} {call.Signature};\nbody common \"MainBody.csbody\";");
            bindings.Add($"provide Confectory.Augment::{call.Function} with Confectory.Augment::{call.Function}Body;");
        }
        foreach(string function in new[]{"Context","CancelReady"})bindings.Add($"provide Confectory.WorkerTasks::{function} with Confectory.WorkerTasks::{function}Body;");
        foreach(var provider in NativeAugmentProjection.Providers)
        {
            declarations.Add($"element {provider.Name} implementation \"{provider.Name}.celem\";");
            bindings.Add($"provide {provider.Function} with Example.Supervision::{provider.Name};");
            Write(root,provider.Name+".celem",$"implementation Example.Supervision::{provider.Name} for {provider.Function} {provider.Contract} {{ body common \"{provider.Name}.csbody\"; }}");
            Write(root,provider.Name+".csbody",provider.Body);
        }
        manifest=manifest.Insert(manifest.LastIndexOf('}'),string.Join("\n",declarations)+"\n");
        main=main.Insert(main.LastIndexOf('}'),string.Join("\n",bindings)+"\n");
        Write(root,"project.cpack",manifest);Write(root,"Main.celem",main);Write(root,"MainBody.celem",body);
        Write(root,"MainBody.csbody",NativeSupervisionAdapter.Source);
        // Original deterministic gate provider, with only an explicit
        // local Helper conversation response added. No external IO.
        var fixtureProvider=Text("Supervision.fixture.Provider.csbody").Replace(
            "var chunks=request[\"chunks\"]", "if(request[\"kind\"]?.GetValue<string>()==\"helper-chat\"){if((int)state[1]>0)return \"{\\\"kind\\\":\\\"completed\\\"}\";state[1]=1;return new System.Text.Json.Nodes.JsonObject{[\"kind\"]=\"delta\",[\"text\"]=\"Local mock reply: \"+request[\"message\"]!.GetValue<string>()+\" [project entries: \"+request[\"context\"]![\"memory\"]!.AsArray().Count+\"]\"}.ToJsonString();}var chunks=request[\"chunks\"]");
        Write(root,"Provider.csbody",fixtureProvider);
        Write(root,"Policy.csbody",Text("Supervision.fixture.Policy.csbody").Replace("10000","120000"));
        string verify=Text("Supervision.fixture.Verifier.csbody");
        Write(root,"Verifier.csbody","""
            var spec=System.Text.Json.Nodes.JsonNode.Parse(specification)!;
            if(spec["completion"]?.ToString()=="exact confirmed worker group delta"){
              if(!evidence.StartsWith("confirmed:",StringComparison.Ordinal)||!long.TryParse(evidence.Substring(10),out long r)||r<=0)return false;
              var deltas=System.Text.Json.Nodes.JsonNode.Parse(progress)?.AsArray();var targets=spec["workerTargets"]!.AsArray();
              return deltas is not null&&targets.Count==deltas.Count&&System.Linq.Enumerable.All(System.Linq.Enumerable.Zip(targets,deltas),pair=>System.Text.Json.Nodes.JsonNode.DeepEquals(pair.First,pair.Second?["target"])&&pair.Second?["after"] is not null);
            }
            if(spec["completion"]?.ToString() is "exact confirmed worker source and projection" or "exact confirmed worker compound removal"){
              if(!evidence.StartsWith("confirmed:",StringComparison.Ordinal)||!long.TryParse(evidence.Substring(10),out long revision)||revision<=0)return false;
              var delta=System.Text.Json.Nodes.JsonNode.Parse(progress);
              return delta is not null&&System.Text.Json.Nodes.JsonNode.DeepEquals(delta["target"],spec["workerTarget"])&&delta["after"] is not null&&
                (spec["completion"]!.ToString()=="exact confirmed worker source and projection"?delta["projection"] is not null:delta["projection"] is null);
            }
            if(spec["completion"]?.ToString()=="exact confirmed worker scalar delta"){
              if(!evidence.StartsWith("confirmed:",StringComparison.Ordinal)||!long.TryParse(evidence.Substring(10),out long revision)||revision<=0)return false;
              var delta=System.Text.Json.Nodes.JsonNode.Parse(progress);
              return delta is not null&&System.Text.Json.Nodes.JsonNode.DeepEquals(delta["target"],spec["workerTarget"])&&delta["after"] is not null;
            }
            """+"\n"+verify);
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})Write(root,"target/"+name,ReadResource("ProbeTarget."+name));
        foreach(string name in new[]{"Confectory.Build.DotNet.dll","Confectory.Build.DotNet.deps.json","Confectory.Build.DotNet.runtimeconfig.json","Microsoft.CodeAnalysis.dll","Microsoft.CodeAnalysis.CSharp.dll"})
            Write(root,"target/bin/Release/net10.0/"+name,ReadResource("ProbeTarget."+name));
        var builder=new Builder(Path.Combine(root,"project.cpack"),"portable");
        var plan=new Planner(builder.Registry,"portable").Plan();
        foreach(var provider in NativeAugmentProjection.Providers)
            if(!plan.Bindings.TryGetValue(new("Example.Supervision::Main",provider.Function),out var binding)||
               binding.Implementation!="Example.Supervision::"+provider.Name||
               plan.Bindings.Values.Any(candidate=>candidate.Function==provider.Function&&candidate.Implementation!=binding.Implementation))
                throw new InvalidDataException("Fixed Augment provider binding not proven");
        foreach(string function in new[]{"ProjectContext","RememberScoped"})
            if(!plan.Bindings.TryGetValue(new("Example.Supervision::Main","Confectory.Helper::"+function),out var scoped)||
                scoped.Implementation!="Confectory.Helper::"+function+"Body")
                throw new InvalidDataException("Native scoped Helper binding not proven");
        var report=builder.Build("");
        var command=report["run"]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray();
        var launch=new ProcessStartInfo(command[0]){UseShellExecute=false,CreateNoWindow=true};
        foreach(var arg in command.Skip(1))launch.ArgumentList.Add(arg);
        launch.Environment["CONFECTORY_SUPERVISION_DIR"]=store;
        launch.Environment["CONFECTORY_SUPERVISION_PROJECT"]=project;
        launch.Environment["CONFECTORY_SUPERVISION_WORK"]=root;
        // This process is the fixed local fixture, not an external model.
        using var runtime=Process.Start(launch)??throw new IOException("Native supervision unavailable");
        runtime.WaitForExit();
        if(runtime.ExitCode!=0)throw new InvalidOperationException("Native supervision session failed");
    }

    internal static string PrepareStore(string projectStore)
    {
        string root=Path.Combine(projectStore,"supervision");
        EnsurePrivate(root);EnsurePrivate(Path.Combine(root,"helpers"));EnsurePrivate(Path.Combine(root,"tasks"));EnsurePrivate(Path.Combine(root,"augment"));
        foreach(string name in Directory.EnumerateFileSystemEntries(root))
            if(Path.GetFileName(name) is not ("helpers" or "tasks" or "augment"))throw new IOException("Unexpected supervision store entry");
        foreach(var pair in new[]{("helpers","helpers.json"),("tasks","tasks.json"),("augment","augment.json")})
        {
            string folder=Path.Combine(root,pair.Item1);
            foreach(string path in Directory.EnumerateFileSystemEntries(folder))
            {
                string name=Path.GetFileName(path);
                if(name==pair.Item2)VerifyFile(path);
                else if(name==".confectory")
                {
                    if(new DirectoryInfo(path).LinkTarget is not null||!Directory.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked supervision metadata refused");
                    foreach(string child in Directory.EnumerateFileSystemEntries(path))
                    {if(Path.GetFileName(child)!="source-transaction.lock")throw new IOException("Uncertain supervision transaction; preserve evidence");VerifyFile(child);}
                }
                else throw new IOException("Unexpected supervision history; preserve evidence");
            }
        }
        return root;
    }
    static void EnsurePrivate(string path)
    {
        if(OperatingSystem.IsLinux())
        {
            if(!Directory.Exists(path))LinuxSourceFiles.CreatePrivateDirectory(path);
            LinuxSourceFiles.RequireDirectories(path);
            if(File.GetUnixFileMode(path)!=(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute))throw new IOException("Private supervision directory required");
        }
        else if(OperatingSystem.IsWindows())EnsureWindows(path);
        else throw new PlatformNotSupportedException();
    }
    [SupportedOSPlatform("windows")]
    static void EnsureWindows(string path)
    {
        using var identity=WindowsIdentity.GetCurrent();var user=identity.User??throw new IOException("Current owner required");
        if(!Directory.Exists(path))WindowsFixtureFiles.CreatePrivateDirectory(path,user);
        using var handle=WindowsFixtureFiles.Open(path,true,pinDirectory:true);
        var acl=new DirectoryInfo(path).GetAccessControl();var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
        if(!Equals(acl.GetOwner(typeof(SecurityIdentifier)),user)||!acl.AreAccessRulesProtected||rules.Count!=1||
            rules[0] is not FileSystemAccessRule {AccessControlType:AccessControlType.Allow} rule||!Equals(rule.IdentityReference,user))
            throw new IOException("Private supervision ACL required");
    }
    static void VerifyFile(string path)
    {
        if(OperatingSystem.IsLinux())_=LinuxSourceFiles.CaptureImportSource(path);
        else if(OperatingSystem.IsWindows())VerifyWindowsFile(path);
    }
    [SupportedOSPlatform("windows")]
    static void VerifyWindowsFile(string path)
    {
        using var file=WindowsFixtureFiles.ReadHandle(path);
        WindowsFixtureFiles.VerifyOpenFile(file.SafeFileHandle);
        if(file.Length>4*1024*1024)throw new IOException("Bounded supervision history required");
    }
}
