using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task TargetDependencies()
    {
        string source=Path.Combine(tools.Root,"transitive-source"),store=source+"-store";
        string fixture=Path.Combine(tools.Root,"target-fixture");await LegacyFixture(fixture);
        Directory.CreateDirectory(source);
        Directory.Move(Path.Combine(fixture,"compiler"),Path.Combine(source,"compiler"));
        var files=new Dictionary<string,string>{
            ["app/project.cproj"]="""
                project Alt.App version "1" {
                  standalone true; entry Alt.App::Main;
                  registry Confectory.Build.DotNet "../compiler/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
                  registry Alt.Math "../math/pack.cpack"; dependency Alt.Math version "1";
                  registry Alt.Contract "../contract/pack.cpack";
                  target portable Confectory.Build.DotNet::Portable;
                  target windows Confectory.Build.DotNet::Portable;
                  target linux Confectory.Build.DotNet::Linux;
                  element Main function "entry.celem"; element Body implementation "entry-body.celem";
                }
                """,
            ["app/entry.celem"]="function Alt.App::Main () -> int { provide Alt.App::Main with Alt.App::Body; }",
            ["app/entry-body.celem"]="implementation Alt.App::Body for Alt.App::Main () -> int { import Alt.Math::Double as Double () -> int; body common \"entry.csbody\"; }",
            ["app/entry.csbody"]="Console.WriteLine(\"factor=\" + calls.Double.Invoke()); return 0;",
            ["math/pack.cpack"]="pack Alt.Math version \"1\" { dependency Alt.Contract version \"1\"; element Double function \"double.celem\"; element DoubleBody implementation \"double-body.celem\"; element FactorBody implementation \"factor.celem\"; }",
            ["math/double.celem"]="function Alt.Math::Double () -> int { provide Alt.Math::Double with Alt.Math::DoubleBody; provide Alt.Contract::Factor with Alt.Math::FactorBody; }",
            ["math/double-body.celem"]="implementation Alt.Math::DoubleBody for Alt.Math::Double () -> int { import Alt.Contract::Factor as Factor () -> int in Alt.Math::Double; body common \"double.csbody\"; }",
            ["math/double.csbody"]="return calls.Factor.Invoke() + 1;",
            ["math/factor.celem"]="implementation Alt.Math::FactorBody for Alt.Contract::Factor () -> int { body common \"factor-common.csbody\"; body windows \"factor-windows.csbody\"; body linux \"factor-linux.csbody\"; }",
            ["math/factor-common.csbody"]="return 3;",["math/factor-windows.csbody"]="return 4;",["math/factor-linux.csbody"]="return 5;",
            ["contract/pack.cpack"]="pack Alt.Contract version \"1\" { element Factor function \"factor.celem\"; }",
            ["contract/factor.celem"]="function Alt.Contract::Factor () -> int { }"
        };
        foreach(var pair in files){Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(source,pair.Key))!);Write(source,pair.Key,pair.Value);}
        string project=Path.Combine(source,"app","project.cproj");string[] scope=[];
        string originalManifest=files["app/project.cproj"];
        var(digest,_)=await tools.Inspect(source,store,scope,project);
        foreach(var (text,expected) in new[]{
            (originalManifest.Replace("../contract/pack.cpack","../../contract/pack.cpack"),"Registry escapes the approved source root"),
            (originalManifest.Replace("target windows Confectory.Build.DotNet::Portable","target windows Confectory.Build.DotNet::Linux"),"Standalone project with exact supported native target mappings required"),
            (originalManifest.Replace("registry Alt.Contract \"../contract/pack.cpack\";",""),"MISSING_NAMESPACE")})
        {
            Write(source,"app/project.cproj",text);
            var rejected=await tools.Command(tools.Dotnet,[tools.Dll,"--inspect-overlay-reconstruction",source,project,store],timeout:30,useTemp:true);
            That(rejected.Code!=0&&rejected.Err.Contains(expected,StringComparison.Ordinal),"Wrong target/dependency refusal: "+expected+"; actual exit "+rejected.Code+"; stderr "+rejected.Err);
        }
        Write(source,"app/project.cproj",originalManifest);
        Write(source,"contract/pack.cpack",files["contract/pack.cpack"].Replace("Alt.Contract","Alt.Imposter"));
        var mismatch=await tools.Command(tools.Dotnet,[tools.Dll,"--inspect-overlay-reconstruction",source,project,store],timeout:30,useTemp:true);
        That(mismatch.Code!=0&&mismatch.Err.Contains("Registered pack identity mismatch",StringComparison.Ordinal),"Wrong pack ID accepted");
        Write(source,"contract/pack.cpack",files["contract/pack.cpack"]);
        var original=Snapshot(source);
        await using(var server=await tools.Server(source,store,digest,scope:scope,project:project,trace:true)){}
        foreach(var (target,n) in OperatingSystem.IsWindows()?new[]{("portable",4),("windows",5)}:new[]{("portable",4),("windows",5),("linux",6)})
        {
            var receipt=await Build(store,0,digest,target,authored:false);
            try{That(receipt["stdout"].S().Trim()=="factor="+n&&receipt["report"]!["includedPacks"]!.AsArray().Select(x=>x.S()).ToHashSet().SetEquals(["Alt.App","Alt.Math","Alt.Contract"]),"Transitive target selection");Same(source,original);}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        Write(source,"math/factor-windows.csbody","return + ;");
        string bad=Path.Combine(tools.Root,"transitive-bad-store");var(badDigest,_)=await tools.Inspect(source,bad,scope,project);
        await using(var server=await tools.Server(source,bad,badDigest,scope:scope,project:project,trace:true)){}
        var invalid=await tools.Command(tools.Dotnet,[tools.Dll,"--run-overlay-approved-test",bad,"0",badDigest,"windows"],useTemp:true);
        That(invalid.Code!=0&&invalid.Err.Contains("error CS",StringComparison.Ordinal)&&!invalid.Out.Contains("factor=4",StringComparison.Ordinal),"Broken specific implementation fell back");
        await tools.Refuse("--build-overlay-approved-test",bad,"0",badDigest,"android");
        pass("sibling registry/transitive abstract provider and target selection, escaped registry/missing namespace/pack identity refusal, invalid specific body does not fall back");
    }
}
