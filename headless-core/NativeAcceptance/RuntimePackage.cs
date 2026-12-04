using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task RuntimePackage()
    {
        string root=Path.Combine(tools.Root,"legacy asset runtime"),package=Path.Combine(tools.Root,"legacy resource package"),
            restored=Path.Combine(tools.Root,"legacy resource restored"),runtime=Path.Combine(tools.Root,"native runtime package"),refused=Path.Combine(tools.Root,"runtime refused");
        var prepared=await tools.Probe("--prepare-local-editor-example",root);
        string store=prepared["store"].S(),manifest=prepared["project"].S(),source=Path.GetDirectoryName(manifest)!,config=prepared["catalog"].S();
        string id=Guid.NewGuid().ToString("N"),command=Guid.NewGuid().ToString("N"),project=Guid.NewGuid().ToString("N");
        const string ns="Project.CounterStudio",message="native resource 데이터";
        byte[] content=Encoding.UTF8.GetBytes(message);
        string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string hash=Hash(content);
        // An ordinary authored native consumer imports the existing WebUI
        // and RuntimeBase contracts. The export never guesses an entry or
        // executes copied content.
        foreach(var (folder,pack) in new[]{("web-ui","Confectory.WebUI"),("runtime-base","Confectory.RuntimeBase")})
        {
            string destination=Path.Combine(source,"runtime",folder);Directory.CreateDirectory(destination);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)))
                HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(file)),File.ReadAllBytes(file));
            Append(source,"project.cproj",$"registry {pack} \"runtime/{folder}/pack.cpack\"; dependency {pack} version \"0.1.0\";");
        }
        Append(source,"project.cproj","""
            element StateBody implementation "state.celem";
            element InvokeBody implementation "invoke.celem";
            """);
        Append(source,"main.celem",$$"""
            provide Confectory.WebUI::State with {{ns}}::StateBody;
            provide Confectory.WebUI::Invoke with {{ns}}::InvokeBody;
            """);
        foreach(string name in new[]{"CreateOwner","CreateInstance","Write","Subscribe","Poll","Unsubscribe","DisposeOwner"})
            Append(source,"main.celem",$"provide Confectory.RuntimeBase::{name} with Confectory.RuntimeBase::{name}Body;");
        Write(source,"state.celem",$"implementation {ns}::StateBody for Confectory.WebUI::State (string context) -> string {{ body common \"state.csbody\"; }}");
        Write(source,"invoke.celem",$"implementation {ns}::InvokeBody for Confectory.WebUI::Invoke (string context,string endpoint,string input,string cancellation) -> string {{ body common \"invoke.csbody\"; }}");
        Write(source,"state.csbody","return \"{\\\"scope\\\":{},\\\"revision\\\":0,\\\"state\\\":{}}\";");
        Write(source,"invoke.csbody","return \"null\";");
        Append(source,"main_body.celem","""
            import Confectory.WebUI::Open as Open (string,string) -> string;
            import Confectory.WebUI::Resource as Resource (string,string) -> string[];
            import Confectory.WebUI::Close as Close (string) -> bool;
            """);
        Write(source,"main.csbody",$$"""
            var resources=System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"web-resources.json")))!.AsObject();
            if(resources.Count!=1||!resources.ContainsKey("assets/{{id}}"))throw new InvalidOperationException("Expected approved resource ID");
            resources["index.html"]=new System.Text.Json.Nodes.JsonObject{["mime"]="text/html",["base64"]="PGh0bWw+PC9odG1sPg=="};
            var descriptor=new System.Text.Json.Nodes.JsonObject{["id"]="asset-example",["version"]="1",["entry"]="index.html",["endpoints"]=new System.Text.Json.Nodes.JsonArray(),["resourceDirectory"]=AppContext.BaseDirectory,["resources"]=resources};
            string owner=calls.Open.Invoke("fixture",descriptor.ToJsonString());
            try{
                var asset=calls.Resource.Invoke(owner,"assets/{{id}}");
                if(asset[0]!="application/octet-stream"||asset[2].ToLowerInvariant()!="{{hash}}")throw new InvalidOperationException("Native resource identity differs");
                Console.WriteLine("asset: "+System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(asset[1])));
                try{calls.Resource.Invoke(owner,"assets/missing");throw new InvalidOperationException("Unknown ID accepted");}
                catch(ArgumentException){}
            }finally{if(!calls.Close.Invoke(owner))throw new InvalidOperationException("Native resource owner remained");}
            return 0;
            """);
        // Native v1 Request persisted grammar, including the exact original
        // per-item import proof; no actual user file or original writer.
        string metadata=Path.Combine(source,".confectory");Directory.CreateDirectory(metadata);
        Write(metadata,"project-identity.json",J(new{version=1,projectId=project,manifest,@namespace=ns}));
        var item=new JsonObject{["id"]=id,["name"]="메모.txt",["type"]="text/plain",["size"]=content.Length,["hash"]=hash,["modifiedAt"]=7L,["data"]=Convert.ToBase64String(content).Replace('+','-').Replace('/','_')};
        var intent=new JsonObject{["revision"]="missing",["command"]=command,["item"]=item.DeepClone()};
        string proof=Hash(Encoding.UTF8.GetBytes(intent.ToJsonString()));
        item["kind"]="document";item["createdAt"]=DateTimeOffset.UtcNow.ToString("O",System.Globalization.CultureInfo.InvariantCulture);
        item["import"]=new JsonObject{["command"]=command,["digest"]=proof,["base"]="missing"};
        var legacy=new JsonObject{["version"]=1,["project"]=project,["manifest"]=manifest,["items"]=new JsonArray(item),
            ["receipt"]=new JsonObject{["command"]=command,["digest"]=proof,["base"]="missing",["id"]=id}};
        string legacyPath=Path.Combine(metadata,"resources.v1.json");Write(metadata,"resources.v1.json",legacy.ToJsonString());
        string digest=Hash(File.ReadAllBytes(legacyPath));
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="counter",label="Native resource example",root=source,store,projectFile=manifest,approval}}}));
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        async Task<Page> Owner(HomeHost host,string slot)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project="+slot+"]')");
            await p.Wait("editors.get("+J(slot)+")?.ready===true");return p;
        }
        var original=Snapshot(source);
        await using(var host=await StartHome(config)){await using var p=await Owner(host,"counter");}
        That(!File.Exists(Path.Combine(store,"resources.journal")),"Legacy metadata imported without explicit command");
        await tools.Refuse("--export-local-editor-package-legacy-resources",store,"0",approval,"-",manifest,new string('0',64),refused);
        string sidecar=Path.Combine(metadata,"resource-layout.v1.json");HostTools.WriteFixtureText(sidecar,"{}");
        await tools.Refuse("--export-local-editor-package-legacy-resources",store,"0",approval,"-",manifest,digest,refused);
        That(File.ReadAllText(sidecar)=="{}"&&!Directory.Exists(refused),"Unsupported legacy layout changed");
        File.Delete(sidecar);Same(source,original);
        string originalCatalog=File.ReadAllText(legacyPath);
        legacy["items"]![0]!["import"]!["digest"]=new string('0',64);
        Write(metadata,"resources.v1.json",legacy.ToJsonString());
        string badProof=Hash(File.ReadAllBytes(legacyPath));
        await tools.Refuse("--export-local-editor-package-legacy-resources",store,"0",approval,"-",manifest,badProof,refused);
        That(Hash(File.ReadAllBytes(legacyPath))==badProof&&!Directory.Exists(refused),"Invalid legacy proof overwritten");
        Write(metadata,"resources.v1.json",originalCatalog);Same(source,original);
        var exported=await tools.Probe("--export-local-editor-package-legacy-resources",store,"0",approval,"-",manifest,digest,package);
        That(exported["legacyResourceDigest"].S()==digest&&exported["compiled"]!.GetValue<bool>()==false&&exported["executed"]!.GetValue<bool>()==false&&!File.Exists(Path.Combine(store,"resources.journal")),"Legacy import changed existing store or executed");
        var packageBytes=Snapshot(package);Same(source,original);
        var result=await tools.Probe("--restore-local-editor-package",package,exported["digest"].S(),restored);
        string restoredStore=result["store"].S(),restoredApproval=result["approval"].S();
        await using(var host=await StartHome(result["catalog"].S()))
        {
            await using var p=await Owner(host,"restored");
            await p.Click(E("resource-toggle"));await p.Wait("editors.get('restored').resources?.revision===1");
            await p.Click("document.querySelector("+J("[data-resource-id=\""+id+"\"]")+")");
            await p.Wait("editors.get('restored').resourceRead?.preview==="+J(message));
        }
        pass("native v1 owned legacy resource import proof, exact digest and sidecar refusal, explicit fresh native package restore with unchanged source and managed ledger");
        await tools.Refuse("--export-local-runtime",restoredStore,"0","0",restoredApproval,"portable","-",refused);
        That(!Directory.Exists(refused),"Stale runtime package created output");
        var artifact=await tools.Probe("--export-local-runtime",restoredStore,"0","1",restoredApproval,"portable","-",runtime);
        That(artifact["compiled"]!.GetValue<bool>()&&!artifact["executed"]!.GetValue<bool>(),"Runtime packaging implicitly executed");
        That(File.ReadAllBytes(Path.Combine(runtime,"assets",id)).AsSpan().SequenceEqual(content),"Runtime resource bytes differ");
        var runtimeBytes=Snapshot(runtime);
        // Execute only the explicitly authorized fixture package after
        // relocation; no original project or managed store is consulted.
        string relocated=runtime+"-relocated";Directory.Move(runtime,relocated);
        var run=await tools.Command(tools.Dotnet,[Path.Combine(relocated,"Confectory.App.dll")],useTemp:true);
        That(run.Code==0&&run.Out.Contains("asset: "+message,StringComparison.Ordinal),"Actual native exported resource lookup failed: "+run.Err);
        Same(relocated,runtimeBytes);Same(source,original);Same(package,packageBytes);
        // The native WebUI Open checks actual resource bytes against the
        // approved descriptor, before any lookup returns them.
        string resource=Path.Combine(relocated,"assets",id);
        var changed=content.ToArray();changed[^1]^=1;File.WriteAllBytes(resource,changed);
        var rejected=await tools.Command(tools.Dotnet,[Path.Combine(relocated,"Confectory.App.dll")],useTemp:true);
        That(rejected.Code!=0&&!rejected.Out.Contains("asset: ",StringComparison.Ordinal),"Native WebUI accepted changed resource");
        File.WriteAllBytes(resource,content);Same(relocated,runtimeBytes);
        string native=runtime+"-native";
        string target=OperatingSystem.IsLinux()?"linux":"windows";
        var second=await tools.Probe("--export-local-runtime",restoredStore,"0","1",restoredApproval,target,"-",native);
        That(second["target"].S()==target&&!second["executed"]!.GetValue<bool>(),"Native target export differs");
        var nativeRun=OperatingSystem.IsLinux()?await tools.Command(Path.Combine(native,"run"),[],useTemp:true):
            await tools.Command(tools.Dotnet,[Path.Combine(native,"Confectory.App.dll")],useTemp:true);
        That(nativeRun.Code==0&&nativeRun.Out.Contains("asset: "+message,StringComparison.Ordinal),"Native target packaged Run differs: "+nativeRun.Err);
        await tools.Refuse("--export-local-runtime",restoredStore,"0","1",restoredApproval,"portable","-",relocated);
        That(Frames(restoredStore).Count==0,"Runtime export wrote declaration history");
        pass("native portable Pack/CLR runtime export, existing WebUI file-backed resource lookup at stable confirmed ID and exact bytes, changed resource refusal, portable relocation and host target explicit Run, stale/no-overwrite guards");
    }
}
