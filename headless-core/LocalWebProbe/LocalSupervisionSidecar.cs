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
        // Only the transient, unbound capture lifecycle. No package persistence or delivery.
        body=body.Replace("body common \"MainBody.csbody\";",
            "import Confectory.YogiBox::Create as YogiCreate () -> string;\n"+
            "import Confectory.YogiBox::Snapshot as YogiSnapshot (string) -> string;\n"+
            "import Confectory.YogiBox::Discard as YogiDiscard (string) -> void;\n"+
            "import Confectory.WorkerTasks::CancelReady as WorkerTasksCancelReady (string,string,long,string,string) -> void;\nbody common \"MainBody.csbody\";");
        foreach(string function in new[]{"Exactly","Create","Snapshot","Discard"})
            bindings.Add($"provide Confectory.YogiBox::{function} with Confectory.YogiBox::{function}Body;");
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
        // Execute the scoped transformation in the Worker provider. No
        // pre-filled chunks, expected answer, source code or file access.
        fixtureProvider=fixtureProvider.Replace("var chunks=request[", """
            if(request["bindingEdit"] is {} edit){
              if((int)state[1]>0)return "{\"kind\":\"completed\"}";
              if(edit["fields"] is {} rows){
                var changes=new System.Text.Json.Nodes.JsonArray();
                var seen=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                foreach(var item in rows.AsArray()){
                  string name=item!["field"]!.GetValue<string>();
                  var value=item["value"]!;
                  if(!seen.Add(name)||System.Text.Json.Nodes.JsonNode.DeepEquals(value,item["before"]))throw new InvalidOperationException();
                  switch(item["type"]!.GetValue<string>()){
                    case "int": _=value.GetValue<int>();break;
                    case "bool": _=value.GetValue<bool>();break;
                    case "string": _=value.GetValue<string>();break;
                    default:throw new InvalidOperationException();
                  }
                  changes.Add(new System.Text.Json.Nodes.JsonObject{["id"]=edit["id"]!.DeepClone(),["field"]=name,
                    ["version"]=item["version"]!.DeepClone(),["value"]=value.DeepClone()});
                }
                state[1]=1;
                return new System.Text.Json.Nodes.JsonObject{["kind"]="delta",["text"]=changes.ToJsonString()}.ToJsonString();
              }
              var action=edit["binding"]!.DeepClone();
              var pin=System.Linq.Enumerable.Single(action["arguments"]!.AsArray(),p=>p!["name"]!.GetValue<string>()==edit["name"]!.GetValue<string>())!;
              if(pin["literal"] is null||pin["source"] is not null)throw new InvalidOperationException();
              var literal=edit["literal"]!.DeepClone();
              switch(edit["type"]!.GetValue<string>()){
                case "int": _=literal.GetValue<int>();break;
                case "bool": _=literal.GetValue<bool>();break;
                case "string": _=literal.GetValue<string>();break;
                default:throw new InvalidOperationException();
              }
              pin["literal"]=literal;
              var delta=new System.Text.Json.Nodes.JsonObject{["id"]=edit["id"]!.DeepClone(),["field"]="Action",
                ["version"]=edit["version"]!.DeepClone(),["value"]=action};
              state[1]=1;
              return new System.Text.Json.Nodes.JsonObject{["kind"]="delta",["text"]=delta.ToJsonString()}.ToJsonString();
            }
            var chunks=request[
            """);
        Write(root,"Provider.csbody",fixtureProvider);
        Write(root,"Policy.csbody",Text("Supervision.fixture.Policy.csbody").Replace("10000","120000"));
        string verify=Text("Supervision.fixture.Verifier.csbody");
        Write(root,"Verifier.csbody","""
            var spec=System.Text.Json.Nodes.JsonNode.Parse(specification)!;
            if(spec["bindingEdit"] is not null)return evidence=="checked binding delta"&&
                AppDomain.CurrentDomain.GetData("BindingExpected") is string expected&&
                System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(expected),System.Text.Json.Nodes.JsonNode.Parse(progress));
            if(spec["blueprintNode"] is { } plan){
              var proof=System.Text.Json.Nodes.JsonNode.Parse(evidence)!;var check=proof["check"]!;
              var delta=System.Text.Json.Nodes.JsonNode.Parse(progress)!;var cell=delta["target"]!;
              return proof["mode"]?.ToString()=="independent-node"&&proof["executed"]?.GetValue<bool>()==false&&
                proof["compilerIdentity"] is not null&&proof["artifactKey"]?.ToString().Length==64&&
                proof["assemblySha256"]?.ToString().Length==64&&proof["referenceSha256"]?.ToString().Length==64&&
                check["definitionHash"]!.ToString()==plan["assignment"]!["definitionHash"]!.ToString()&&
                check["sourceHash"]!.ToString().Length==64&&check["assignmentHash"]!.ToString()==plan["assignmentHash"]!.ToString()&&
                check["version"]!.GetValue<long>()==plan["sourceRevision"]!.GetValue<long>()+1&&
                check["confirmedRevision"]!.GetValue<long>()>0&&check["buildRevision"]!.GetValue<long>()>=check["confirmedRevision"]!.GetValue<long>()&&
                System.Text.Json.Nodes.JsonNode.DeepEquals(cell["nodePlan"],plan)&&delta["after"] is not null&&
                System.Linq.Enumerable.All(new[]{"id","field"},key=>check[key]!.ToString()==spec["location"]![key]!.ToString()&&cell[key]!.ToString()==check[key]!.ToString());
            }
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

    // Native global composition is intentionally smaller: three actual
    // source packs, no WorkerTasks/Augment/Save/editor project registry.
    internal static void RunGlobal(string root,string store)
    {
        if(!Path.IsPathFullyQualified(root)||!Path.IsPathFullyQualified(store)||Directory.Exists(root)||File.Exists(root))
            throw new InvalidDataException("Private global Helper workspace required");
        using var ownership=TargetJournalDirectory.Open(root,true);
        foreach(string folder in new[]{"agent","helper","file-stream"})
        {
            string prefix="Supervision."+folder+".";
            foreach(string name in typeof(LocalSupervisionSidecar).Assembly.GetManifestResourceNames().Where(n=>n.StartsWith(prefix,StringComparison.Ordinal)))
                Write(root,"packs/"+folder+"/"+name[prefix.Length..],ReadResource(name));
        }
        string manifest=Text("Supervision.fixture.project.cpack").Replace("../../packs/","packs/").Replace("../../targets/dotnet/","target/");
        manifest=string.Join("\n",manifest.Split('\n').Where(line=>!line.Contains("Confectory.WorkerTasks",StringComparison.Ordinal)&&
            !line.StartsWith("element Release",StringComparison.Ordinal)&&!line.StartsWith("element Counts",StringComparison.Ordinal)&&!line.StartsWith("element Verifier",StringComparison.Ordinal)));
        string main=string.Join("\n",Text("Supervision.fixture.Main.celem").Split('\n').Where(line=>!line.Contains("Confectory.WorkerTasks",StringComparison.Ordinal)));
        main=main.Insert(main.LastIndexOf('}'),"provide Confectory.Helper::ProjectContext with Confectory.Helper::ProjectContextBody;\nprovide Confectory.Helper::RememberScoped with Confectory.Helper::RememberScopedBody;\n");
        string body=string.Join("\n",Text("Supervision.fixture.MainBody.celem").Split('\n').Where(line=>!line.Contains("Confectory.WorkerTasks",StringComparison.Ordinal)&&
            !line.StartsWith("import Example.Supervision::",StringComparison.Ordinal)&&!line.StartsWith("import Confectory.Helper::Talk ",StringComparison.Ordinal)&&
            !line.StartsWith("import Confectory.Helper::Inspect ",StringComparison.Ordinal)&&!line.StartsWith("import Confectory.Helper::Remember ",StringComparison.Ordinal)));
        body=body.Replace("body common \"MainBody.csbody\";","import Confectory.Helper::ProjectContext as HelperProjectContext (string,string,string,string,bool) -> string;\n"+
            "import Confectory.Helper::RememberScoped as HelperRememberScoped (string,string,string,string,string,string,string) -> void;\nbody common \"MainBody.csbody\";");
        Write(root,"project.cpack",manifest);Write(root,"Main.celem",main);Write(root,"MainBody.celem",body);Write(root,"MainBody.csbody",NativeGlobalHelperAdapter.Source);
        foreach(string name in new[]{"Provider.celem","Policy.celem","Policy.csbody"})Write(root,name,ReadResource("Supervision.fixture."+name));
        var provider=Text("Supervision.fixture.Provider.csbody").Replace("var chunks=request[\"chunks\"]",
            "if(request[\"kind\"]?.GetValue<string>()==\"helper-global\"){if((int)state[1]>0)return \"{\\\"kind\\\":\\\"completed\\\"}\";state[1]=1;return new System.Text.Json.Nodes.JsonObject{[\"kind\"]=\"delta\",[\"text\"]=\"Local global mock reply: \"+request[\"message\"]!.GetValue<string>()+\" [history: \"+request[\"history\"]!.AsArray().Count+\", common: \"+request[\"context\"]![\"memory\"]!.AsArray().Count+\"]\"}.ToJsonString();}var chunks=request[\"chunks\"]");
        Write(root,"Provider.csbody",provider);
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})Write(root,"target/"+name,ReadResource("ProbeTarget."+name));
        foreach(string name in new[]{"Confectory.Build.DotNet.dll","Confectory.Build.DotNet.deps.json","Confectory.Build.DotNet.runtimeconfig.json","Microsoft.CodeAnalysis.dll","Microsoft.CodeAnalysis.CSharp.dll"})
            Write(root,"target/bin/Release/net10.0/"+name,ReadResource("ProbeTarget."+name));
        var builder=new Builder(Path.Combine(root,"project.cpack"),"portable");
        var plan=new Planner(builder.Registry,"portable").Plan();
        foreach(var pair in new[]{("Confectory.Agent::Provider","Example.Supervision::Provider"),("Confectory.Helper::ProjectContext","Confectory.Helper::ProjectContextBody"),
            ("Confectory.Helper::RememberScoped","Confectory.Helper::RememberScopedBody"),("Confectory.FileStream::Commit","Confectory.FileStream::CommitBody")})
            if(!plan.Bindings.TryGetValue(new("Example.Supervision::Main",pair.Item1),out var binding)||binding.Implementation!=pair.Item2||
               plan.Bindings.Values.Any(candidate=>candidate.Function==pair.Item1&&candidate.Implementation!=pair.Item2))throw new InvalidDataException("Fixed global binding not proven");
        var report=builder.Build("");var command=report["run"]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray();
        var launch=new ProcessStartInfo(command[0]){UseShellExecute=false,CreateNoWindow=true};
        foreach(var arg in command.Skip(1))launch.ArgumentList.Add(arg);
        launch.Environment["CONFECTORY_SUPERVISION_DIR"]=store;
        using var runtime=Process.Start(launch)??throw new IOException("Native global Helper unavailable");
        runtime.WaitForExit();if(runtime.ExitCode!=0)throw new InvalidOperationException("Native global Helper failed");
    }

    internal static void PrepareGlobalData(string root)
    {
        EnsurePrivate(Path.Combine(root,"helpers"));EnsurePrivate(Path.Combine(root,"history"));
        foreach(string directory in new[]{"helpers","history"})
        foreach(string path in Directory.EnumerateFileSystemEntries(Path.Combine(root,directory)))
        {
            string name=Path.GetFileName(path);
            if(name==".confectory")
            {
                if(new DirectoryInfo(path).LinkTarget is not null||!Directory.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked global Helper metadata refused");
                foreach(string child in Directory.EnumerateFileSystemEntries(path))
                {if(Path.GetFileName(child)!="source-transaction.lock")throw new IOException("Uncertain global Helper transaction; preserve evidence");VerifyFile(child);}
            }
            else if(directory=="helpers"?name=="helpers.json":name.EndsWith(".json",StringComparison.Ordinal)&&name.Length==69&&
                name[..^5].All(c=>c is >='0' and <='9' or >='a' and <='f'))VerifyFile(path);
            else throw new IOException("Unexpected global Helper data; preserve evidence");
        }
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
        var acl=new DirectoryInfo(WindowsLocalPath.Native(path)).GetAccessControl();var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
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
