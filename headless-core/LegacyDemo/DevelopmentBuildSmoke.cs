using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

// Native compiler input oracle, only over a newly generated synthetic
// project. The browser acceptance uses the separate approved host path.
internal static class DevelopmentBuildSmoke
{
    public static void Run(string root,string targetManifest)
    {
        if(Directory.Exists(root))throw new IOException("Fresh development smoke directory required");
        string app=Path.Combine(root,"app"),lib=Path.Combine(root,"lib");
        Directory.CreateDirectory(app);Directory.CreateDirectory(lib);
        const string ns="Dev.Native",foreign="Dev.Library",a=ns+"::",l=foreign+"::";
        string manifest=Path.Combine(app,"project.cproj"),compiler=JsonSerializer.Serialize(Path.GetFullPath(targetManifest));
        void W(string folder,string file,string text)=>File.WriteAllText(Path.Combine(folder,file),text);
        void Check(bool okay,string message){if(!okay)throw new InvalidOperationException(message);Console.WriteLine("PASS "+message);}
        W(lib,"pack.cpack",$"pack {foreign} version \"1\" {{ element Extra function \"extra.celem\"; element ExtraBody implementation \"extra-body.celem\"; }}");
        W(lib,"extra.celem",$"function {l}Extra () -> int {{ provide {l}Extra with {l}ExtraBody; }}");
        W(lib,"extra-body.celem",$"implementation {l}ExtraBody for {l}Extra () -> int {{ body common \"extra.csbody\"; }}");
        W(lib,"extra.csbody","return 20;");
        W(app,"project.cproj",$"project {ns} version \"1\" {{ standalone true; entry {a}Main; registry {foreign} \"../lib/pack.cpack\"; dependency {foreign} version \"1\"; registry Confectory.Build.DotNet {compiler}; dependency Confectory.Build.DotNet version \"0.1.0\"; target portable Confectory.Build.DotNet::Portable; element Main function \"main.celem\"; element MainBody implementation \"main-body.celem\"; element Calc function \"calc.celem\"; element CalcBody implementation \"calc-body.celem\"; element Other function \"other.celem\"; element OtherBody implementation \"other-body.celem\"; }}");
        W(app,"main.celem",$"function {a}Main () -> int {{ provide {a}Main with {a}MainBody; }}");
        W(app,"other.celem",$"function {a}Other () -> int {{ provide {a}Other with {a}OtherBody; }}");
        W(app,"other-body.celem",$"implementation {a}OtherBody for {a}Other () -> int {{ body common \"other.csbody\"; }}");
        W(app,"other.csbody","return 7;");
        string path="calc.csbody";
        void Configure(bool extended)
        {
            string decl=extended?"int n, int ignored":"int n",import=extended?"int, int":"int",arguments=extended?"3, 99":"3";
            W(app,"calc.celem",$"function {a}Calc ({decl}) -> int {{ provide {a}Calc with {a}CalcBody; }}");
            W(app,"calc-body.celem",$"implementation {a}CalcBody for {a}Calc ({decl}) -> int {{ body common {JsonSerializer.Serialize(path)}; }}");
            W(app,"main-body.celem",$"implementation {a}MainBody for {a}Main () -> int {{ import {a}Calc as Calc ({import}) -> int; import {a}Other as Other () -> int; import {l}Extra as Extra () -> int; body common \"main.csbody\"; }}");
            W(app,"main.csbody",$"Console.WriteLine(calls.Calc.Invoke({arguments})+\",\"+calls.Other.Invoke()+\",\"+calls.Extra.Invoke()); return 0;");
        }
        string source="static string Location([System.Runtime.CompilerServices.CallerFilePath] string path=\"\") => path; Console.WriteLine(Location()); return n+1;";
        W(app,path,source);Configure(false);
        string[] all=[a+"CalcBody",a+"MainBody",a+"OtherBody",l+"ExtraBody"];
        JsonObject Build()=>new Builder(manifest,"portable",null,null,new Builder.DevelopmentFunctions()).Build("");
        string[] Units(JsonObject report,string field)=>report["statistics"]![field]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray();
        int Invokes(JsonObject report,string op)=>report["statistics"]!["targetInvocations"]?[op]?.GetValue<int>()??0;
        string Key(JsonObject r,string id)=>r["implementationArtifacts"]![id.Split("::")[0]]!["implementationArtifacts"]![id]!["key"]!.GetValue<string>();
        void Result(JsonObject r,string expectedPath)
        {
            var command=r["run"]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray();
            var run=Processes.Run(command);
            Check(run.ExitCode==0&&run.Stdout.Split('\n').Select(s=>s.TrimEnd('\r')).Contains(expectedPath)&&run.Stdout.Contains("4,7,20"),"actual distinct implementation runtime and CallerFilePath");
        }
        var first=Build();Check(Units(first,"compiledImplementations").ToHashSet().SetEquals(all)&&Invokes(first,"compile-pack")==4,"cold selected native implementation DLLs");
        string firstPath=Path.GetFullPath(Path.Combine(app,path));Result(first,firstPath);
        var unchanged=Build();Check(Invokes(unchanged,"compile-pack")==0,"unchanged direct native development Build compiles zero");
        Directory.CreateDirectory(Path.Combine(app,"moved"));path="moved/calc.csbody";W(app,path,source);Configure(false);
        var moved=Build();Check(Units(moved,"compiledImplementations").SequenceEqual([a+"CalcBody"])&&Invokes(moved,"compile-pack")==1&&all.Where(id=>id!=a+"CalcBody").All(id=>Key(moved,id)==Key(unchanged,id)),"same source bytes at distinct physical path invalidate only that function");
        string movedPath=Path.GetFullPath(Path.Combine(app,path));Result(moved,movedPath);Result(first,firstPath);
        Configure(true);
        var contract=Build();
        Check(Units(contract,"compiledImplementations").ToHashSet().SetEquals(all.Take(3))&&Units(contract,"reusedImplementations").SequenceEqual([l+"ExtraBody"])&&Invokes(contract,"compile-contract")==1&&Key(contract,a+"OtherBody")!=Key(moved,a+"OtherBody"),"changed public contract invalidates physical owning contract pack and all affected clients, independent library unchanged");
        Result(contract,movedPath);Result(moved,movedPath);
        var again=Build();Check(Invokes(again,"compile-contract")==0&&Invokes(again,"compile-pack")==0,"unchanged revised contract closure reuses all");
        File.WriteAllText(Path.Combine(root,"development-oracle.json"),JsonSerializer.Serialize(new{cold=first["statistics"],moved=moved["statistics"],contract=contract["statistics"],warm=again["statistics"]}));
    }
}
