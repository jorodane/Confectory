using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpProjectSlot()=>PanelScenario(true,projectSlot:true);

    // The same declaration as the Home authoring journey, this time
    // on an empty graphical entry with only the standard UI dependencies.
    async Task<int> ConnectProjectSlot(NativeMcpClient client,Page p,string scopeId,string store,Func<string,bool,Task> review)
    {
        const string projectId="shared",model="editors.get('shared')",ns="Blank.Panel::",owner=ns+"Counter",
            feature=ns+"Reward",rules=ns+"Rules",bound=ns+"Resolve",tool="workspace_stage_method";
        Task<JsonNode> List()=>client.Tool("workspace_list",new{scopeId,projectId});
        var sites=(await List())["methodAuthoring"]!;
        string pack=sites["projectPack"].S(),site=sites["declarationSite"].S();
        That(pack+"::"==ns&&sites["packs"]!.AsArray().Count==0,"Unexpected managed namespace");
        async Task Approve(JsonNode proposal,int revision)
        {
            await review(proposal["task"].S(),true);
            That(Frames(store).Count==revision-1,"Premature project write");
            await p.Click("document.getElementById('worker-approve')");
            await p.Wait(model+".info.revision==="+revision);
            That(Frames(store).Last().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp","Lost proposal origin");
            Console.WriteLine("PROJECT reviewed r"+revision);
        }
        await Approve(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=1,schema="Counterdata",name="Counter",
            fieldTypes=new{Count="int"},values=new{Count=2}}),2);
        await Approve(await client.Tool("workspace_stage_view",new{scopeId,projectId,revision=2,name="Dashboard",title="Points",
            @object=owner,schema=ns+"Counterdata",renderer="element-view-card"}),3);
        var declaration=new{scopeId,projectId,revision=3,site,operation="declare",pack,name="Reward",
            parameters=new[]{new{name="points",type="int"}},type="int",expression="points + 7"};
        foreach(var bad in new[]{declaration with{pack="Unknown.Lib"},declaration with{pack="Confectory.UIOrder"},
            declaration with{revision=2},declaration with{name="Counter"},declaration with{expression="points; return 42"}})
            await client.Tool(tool,bad,true);
        await Approve(await client.Tool(tool,declaration),4);
        var method=(await client.Tool("workspace_inspect",new{scopeId,projectId,id=feature}))["methodScope"]!;
        string signature=method["signature"].S();
        That(!method["canAdd"]!.GetValue<bool>(),"Additional managed provider rights granted");
        await client.Tool(tool,new{scopeId,projectId,revision=4,site=feature,operation="provider",function=feature,
            signature,name="Other",expression="points + 3"},true);
        await Approve(await client.Tool(tool,new{scopeId,projectId,revision=4,site=sites["moduleSite"].S(),operation="module",pack,name="Rules",
            members=new[]{new{function=feature,provider=feature+"_Body"}}}),5);
        var call=new{scopeId,projectId,revision=5,site=owner,operation="bind",function=feature,signature,name="Resolve"};
        await client.Tool(tool,call,true);
        await Approve(await client.Tool(tool,new{scopeId,projectId,revision=5,site=owner,operation="attach",destination=rules}),6);
        await client.Tool(tool,call with{revision=6,signature="wrong"},true);
        await Approve(await client.Tool(tool,call with{revision=6}),7);
        var widget=(await List())["widget"]!;
        var funcs=widget["functions"]!.AsArray();
        var target=funcs.Single(f=>f!["id"].S()==bound)!;
        That(target["moduleCall"]!["owner"].S()==owner&&!funcs.Any(f=>f!["id"].S()==feature),"Scoped function escaped its receiver");
        string id=BoardId+"__Left";
        var action=new JsonObject{["$ref"]=bound,["signature"]=target["signature"].S(),["result"]=BoardId,
            ["arguments"]=new JsonArray(new JsonObject{["name"]="points",["source"]=BoardId})};
        int version=widget["controls"]!.AsArray().Single(c=>c!["id"].S()==id)!["version"].I();
        await Approve(await client.Tool("workspace_stage",new{scopeId,projectId,revision=7,
            changes=new[]{new{id,field="Action",version,value=action}}}),8);
        await Approve(await client.Tool("workspace_stage_declaration",new{scopeId,projectId,revision=8,kind="concept",name="Device",description="Score device"}),9);
        var relation=new{scopeId,projectId,revision=9,source=ns+"Device",destination=owner,kind="use"};
        await client.Tool("workspace_stage_relation",relation with{kind="contain"},true);
        await client.Tool("workspace_stage_relation",relation with{destination=feature},true);
        await Approve(await client.Tool("workspace_stage_relation",relation),10);
        var hits=await client.Tool("workspace_inspect",new{scopeId,projectId,id=ns+"Counterdata",referenceSearch=new{within=ns+"Device"}});
        That(hits["options"]!.AsArray().Single()!["id"].S()==owner,"Missing object within confirmed concept");
        return 10;
    }
}
