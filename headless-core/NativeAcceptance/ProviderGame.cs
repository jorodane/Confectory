using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task<int> ProviderGame(NativeMcpClient client,string scopeId,string store,string target,string function,
        Func<string,bool,Task> review,Page page,HomeHost host,Func<int,Task<string>> build)
    {
        const string projectId="shared",model="editors.get('shared')";
        Task<JsonNode> List()=>client.Tool("workspace_list",new{scopeId,projectId});
        async Task Accept(JsonNode proposal,int r,bool native=true){
            await review(proposal["task"].S(),native);
            That(Frames(store).Count==r-1,"Unreviewed game change");
            await page.Click("document.querySelector('#worker-approve')");
            await page.Wait(model+".info.revision==="+r);
            Console.WriteLine("GAME approved r"+r);
        }
        var spec=(await List())["blankPanel"]??throw new IOException("Missing blank panel after installation");
        string entry=spec["entry"].S();
        var fn=spec["functions"]!.AsArray().Single(o=>o!["id"].S()==function)!;
        That(fn["targets"]!.AsObject().Count==1&&fn["targets"]![target].S()==target,"Unapproved target advertised");
        var call=new JsonObject{["$ref"]=function,["signature"]=fn["signature"].S(),["packVersion"]=fn["packVersion"].S(),
            ["arguments"]=Parse("""[{"name":"n","source":"Points"},{"name":"delta","literal":2}]"""),
            ["outputs"]=Parse("""[{"name":"bonus","state":"Bonus"},{"name":"active","state":"Active"}]"""),["result"]="Points"};
        var panel=new{scopeId,projectId,revision=3,entry,screen="Board",state="Points",type="int",initial=3,
            states=new object[]{new{id="Bonus",label="Bonus",type="int",initial=0},new{id="Active",label="Active",type="bool",initial=false}},
            buttons=new[]{new{id="Left",label="Add",key="Enter",binding=call},new{id="Right",label="Relay",key="Space",binding=call}}};
        var wrong=call.DeepClone().AsObject();wrong["packVersion"]="0";
        await client.Tool("workspace_stage_widget",panel with{buttons=[panel.buttons[0] with{binding=wrong},panel.buttons[1]]},true);
        await Accept(await client.Tool("workspace_stage_widget",panel),4);
        async Task<JsonNode> Read()=>(await List())["widget"]!;
        var widget=await Read();
        var pack=widget["outputFunctions"]!.AsArray().Single(f=>f!["id"].S()==function)!;
        var calls=Parse("""
            [{"cell":"step_source","parameters":[{"name":"n","type":"int"},{"name":"delta","type":"int"}],
              "arguments":{"n":{"input":"n"},"delta":{"input":"delta"}}},
             {"cell":"step_sink","arguments":{"n":{"node":"step_source.bonus"},"delta":{"input":"delta"}}}]
            """).AsArray();
        foreach(var step in calls)foreach(var key in new[]{"id","signature","packVersion"})step![key]=pack[key]!.DeepClone();
        Task<JsonNode> Relay(bool fail)=>client.Tool("workspace_stage_function",new{scopeId,projectId,revision=4,
            site=widget["compose"]!["site"].S(),name="Relay",type="int",calls},fail);
        calls[1]!["arguments"]!["n"]!["node"]="step_source.active";await Relay(true);
        calls[1]!["arguments"]!["n"]!["node"]="step_source.bonus";await Accept(await Relay(false),5);
        widget=await Read();
        var relay=widget["functions"]!.AsArray().Single(f=>f!["id"].S()==entry.Split("::")[0]+"::Relay")!;
        var right=widget["controls"]!.AsArray().Single(f=>f!["key"].S()=="Space")!;
        var binding=right["binding"]!.DeepClone().AsObject();
        binding.Remove("packVersion");binding.Remove("outputs");binding["$ref"]=relay["id"].S();binding["signature"]=relay["signature"].S();
        await Accept(await client.Tool("workspace_stage",new{scopeId,projectId,revision=5,
            changes=new[]{new{id=right["id"].S(),field="Action",version=right["version"].I(),value=binding}}}),6);
        var platforms=(await client.Tool("workspace_list",new{scopeId,projectId,platforms=true}))["targets"]!.AsArray();
        foreach(var platform in platforms.Where(t=>t!["name"].S() is "linux" or "windows" or "portable")){
            bool matching=platform!["name"].S()==target;
            That(matching==(platform["blocked"]==null)&&matching==platform["choices"]!.AsArray().Any(),
                "Wrong build admission "+platform);
        }
        Console.WriteLine("GAME platform "+target+" only, alternate desktop targets blocked");
        var archive=Directory.GetFiles(Path.Combine(tools.Root,"transfer"),"*.zip").Single();
        async Task<string[]> Files(int revision){
            string path=await build(revision);
            string dir=Path.GetDirectoryName(Directory.GetFiles(path,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
            That(File.Exists(Path.Combine(dir,"run"))==(target=="linux"),"Incorrect launcher for "+target);
            using var zip=ZipFile.OpenRead(archive);
            var dlls=zip.Entries.Where(e=>e.FullName.EndsWith(".dll")).ToArray();
            That(dlls.Length==3&&Directory.GetFiles(dir,"HC_*.dll").Length==3,"Unexpected provider closure");
            foreach(var entry in dlls){
                using var input=entry.Open();
                That(entry.FullName.Contains("/"+target+"/")&&SHA256.HashData(input).SequenceEqual(
                    SHA256.HashData(File.ReadAllBytes(Path.Combine(dir,entry.Name)))),"Game loaded a different provider");
            }
            return Directory.GetFiles(dir,"*.dll").Select(file=>Path.GetFileName(file)+"="+
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))).Order().ToArray();
        }
        var before=await Files(6);
        var root=widget["root"].S();
        var old=await client.Tool("workspace_read",new{scopeId,projectId,id=root,field="Initial"});
        var delta=new{scopeId,projectId,revision=6,changes=new[]{new{id=root,field="Initial",version=old["version"].I(),value=5}}};
        await Accept(await client.Tool("workspace_stage",delta),7,false);
        await client.Tool("workspace_stage",delta,true);
        That(before.SequenceEqual(await Files(7))&&host.ViewBuildTiming().Last()["compiled"].I()==0,"Data change rebuilt game");
        Console.WriteLine("GAME exact three pack assemblies, same "+before.Length+" DLLs, compile/link 0 after Initial 3 -> 5");
        return 7;
    }
}
