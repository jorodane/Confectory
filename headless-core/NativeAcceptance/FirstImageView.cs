using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task PlacePictures(Page page,NativeMcpClient client,string scopeId,string source,string store,string root,string control,
        Func<JsonNode,int,bool,Task> review,Func<Task<string[]>> build)
    {
        const string projectId="shared",model="editors.get('shared')";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string js)=>Q("iframe[data-project=shared]")+".contentWindow.eval("+J(js)+")";
        string El(string css)=>LayoutElement(css);
        Task Click(string css)=>FlowPointer(page,El(css),css);
        await page.Viewport(1640,1140);
        await ReviewPanel(page,false);
        if((await page.Eval(model+".conversation.open"))!.GetValue<bool>())await page.PointerClick(Q("#logs-toggle"));
        await page.Click(Q("#resource-toggle"));await page.Wait(model+".resources?.revision===0");
        async Task<string> Import(string name,byte[] data,int revision){
            string path=Path.Combine(source+"-pictures",name+".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);HostTools.WriteFixture(path,data);
            await page.ChooseFile("#resource-file",path);await page.Wait(model+".resourceDraft!=null");
            string id=(await page.Eval(model+".resourceDraft.id")).S();
            await page.Click(Q("#resource-import"));await page.Wait(model+".resources.revision==="+revision+"&&!"+model+".resourceSending");
            return id;
        }
        string red=await Import("Under",PicturePng(255,0,0),1);
        string blue=await Import("Old",PicturePng(0,0,255),2);
        var green=PicturePng(0,255,0,6);
        string picked=await Import("Layer",green,3);
        string picture=J(new{id=picked,hash=Convert.ToHexStringLower(SHA256.HashData(green))});
        await page.Click(Q("#resource-close"));
        Console.WriteLine("IMAGE imported three PNGs");
        if((await page.Eval(El("#finder")+".hidden"))!.GetValue<bool>())await Click("#finder-toggle");
        await page.Fill(El("#catalog-search"),root);
        var check="[data-select-id='"+root+"']";
        await page.Wait(El(check));
        if(!(await page.Eval(El(check)+".checked"))!.GetValue<bool>())await Click(check);
        await Click("#layout-open");
        await page.Wait(In("uiCatalog.root==="+J(root)+"&&!layoutState.loading"));
        Console.WriteLine("IMAGE authoring "+await page.Eval(In("[layoutState.imageAuthoring,schemaEditBootstrap.has(imageLayoutSchema),layoutState.pictureOwner,layoutState.firstDecorationId]")));
        // The live screen is the root. Its children use the standard UIOrder
        // picker, tree and ordinary declaration transaction.
        async Task<string> Container(string kind,string name,int count){
            await page.Wait(In("!layoutState.loading&&!layoutState.scheduled&&layoutState.containerAuthoring"));
            await Click("#layout-add");await Click("[data-widget-choice="+kind+"]");
            await page.Fill(El("[data-panel-name]"),name);await Click("[data-panel-create]");
            await page.Wait(In("pendingWidgets.size==="+count+"&&widgetDrafts.safe()&&!layoutState.scheduled"));
            return (await page.Eval(In("[...pendingWidgets.keys()].at(-1)"))).S();
        }
        string stack=await Container("column","Stack",1);
        string Property(string id,string key)=>El("[data-layout-properties='"+id+"'] [data-layout-field='"+key+"']");
        // Centre anchor and pivot. Bounds in the 640 x 360 viewport are
        // (0, 0, 170, 148), clipping the 192-wide live button on two axes.
        foreach(var (key,value) in new[]{("Width","170"),("Height","148"),("X","-235"),("Y","-106")})
            await page.Fill(Property(stack,key),value);
        await Container("row","Line",2);
        string canvas=await Container("canvas","Slot",3);
        await Click("#layout-add");await Click("[data-widget-choice=image]");
        await page.Fill(El("[data-image-name]"),"Layer");
        await Click("[data-image-create]");
        await page.Wait(In("pendingWidgets.size===4&&widgetDrafts.safe()&&document.activeElement.hasAttribute('data-widget-move')"));
        await page.KeyPress("d","KeyD",68,2);
        await page.Wait(In("pendingWidgets.size===5&&widgetDrafts.safe()&&!layoutState.scheduled"));
        That(Frames(store).Count==2,"An unregistered picture or its copy was published");
        await page.KeyPress("z","KeyZ",90,2);
        await page.Wait(In("pendingWidgets.size===4&&widgetDrafts.safe()&&!layoutState.scheduled"));
        Console.WriteLine("IMAGE create, duplicate and undo before the first placement commit");
        await SaveNewWidget(page,In);
        try{await page.Wait(model+".info.revision===3&&"+In("!layoutState.loading&&[...layoutState.selected].some(isLayoutImage)"));}
        catch{Console.WriteLine("IMAGE creation "+await page.Eval(In("[$('layout-status').textContent,[...layoutState.selected]]")));throw;}
        string image=(await page.Eval(In("[...layoutState.selected].find(isLayoutImage)"))).S();
        That(Frames(store).Last().Commit["WorkerOrigin"]==null,"Owner reviewed self");
        await Click("#layout-close");
        await ReviewPanel(page,true);
        var query=new{scopeId,projectId,media=true};
        var list=await client.Tool("workspace_list",query);
        That(list["links"]!.AsArray().Count==0,"Media exposed before grant");
        async Task Grant(string file,string id){
            if(!(await page.Eval(Q("#media-panel")+".open"))!.GetValue<bool>())await page.Click(Q("#media-panel summary"));
            await page.Fill(Q("#media-code"),list["code"].S());await page.Click(Q("#media-load"));await page.Wait("!"+model+".mediaBusy");
            await page.Fill(Q("#media-source"),file);
            string slot=(await page.Eval("[..."+Q("#media-slot")+".options].find(x=>x.text.startsWith("+J(id+" / Image")+"))?.value??'missing'")).S();
            That(slot!="missing","Image slot unavailable "+id);
            await page.Fill(Q("#media-slot"),slot);await page.Click(Q("#media-allow"));await page.Wait("!"+model+".mediaBusy");
        }
        await Grant(red,control);await Grant(blue,image);
        list=await client.Tool("workspace_list",query);
        string[] links=list["links"]!.AsArray().Select(row=>row!["link"].S()).ToArray();
        That(links.Length==2&&!list.ToJsonString().Contains(picked),"Incorrect asset grant");
        var request=new{scopeId,projectId,links};
        await review(await client.Tool("workspace_stage_media",request),4,false);
        That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Partial media review");
        await client.Tool("workspace_stage_media",request,true);
        await ReviewPanel(page,false);
        var before=await build();
        Console.WriteLine("IMAGE reviewed two exact media links");
        await Click("#layout-open");
        await page.Wait(In("uiCatalog.root==="+J(root)+"&&!layoutState.loading&&layoutState.ids.has("+J(image)+")"));
        check="[data-layout-select='"+image+"']";
        if(!(await page.Eval(El(check)+".checked"))!.GetValue<bool>())await Click(check);
        string Field(string name)=>El("[data-layout-properties='"+image+"'] [data-layout-field='"+name+"']");
        string buttonCheck="[data-layout-select='"+control+"']";
        if(!(await page.Eval(El(buttonCheck)+".checked"))!.GetValue<bool>())await Click(buttonCheck);
        for(int i=0;i<2;i++){
            await page.Wait(Property(control,"Panel")+".value==="+J(root));
            await page.Fill(Property(control,"Panel"),canvas);
            await page.Wait(Field("Image")+"?.value.includes("+J(blue)+")");
            await PickWidgetSource(page,Field("Image"),picture,"Layer");
            foreach(var (key,value) in new[]{("X","72"),("Y","100"),("Width","54"),("Height","54")})await page.Fill(Field(key),value);
            await page.Wait(In("layoutDirty().length===6&&!$('layout-save').disabled"));
            await Click("#layout-save");
            await page.Wait(model+".info.revision==="+(5+i*2)+"&&"+In("!layoutDirty().length&&!$('layout-undo').disabled"));
            var saved=Frames(store).Last().Commit;
            That(saved["WorkerOrigin"]==null&&saved["Changes"]!.AsArray().Count==6,"Wrong owner group");
            if(i==0){
                await Click("#layout-undo");await page.Wait(model+".info.revision===6");
                That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==6,"Partial picture Undo");
            }
        }
        await page.Capture(Path.Combine(tools.Evidence,"picture-editor.png"));
        await PickWidgetSource(page,Field("Image"),"");
        await page.Wait(In("layoutDirty().length===1"));
        await Click("#layout-close");
        That(before.Length>0&&before.SequenceEqual(await build()),"Media data changed binary");
        Console.WriteLine("IMAGE grouped owner edit and Undo, clear draft private, unchanged DLLs "+before.Length);

        // Duplicate the actual bound control and its layout. Leave the
        // original picture draft unchecked and keep it out of the journal.
        await Click("#layout-open");
        await page.Wait(In("uiCatalog.root==="+J(root)+"&&!layoutState.loading&&layoutState.ids.has("+J(control)+")"));
        if((await page.Eval(El(check)+".checked"))!.GetValue<bool>())await Click(check);
        await FlowPointer(page,El("[data-widget-move='"+stack+"']"),"Open widget menu",context:true);
        await page.Wait(El("[data-widget-command=copy]")+"?.isConnected");
        await Click("[data-widget-command=copy]");
        await page.Wait(In("pendingWidgets.size===5&&widgetDrafts.safe()&&!layoutState.scheduled"));
        string copy=(await page.Eval(In("[...pendingWidgets.keys()].find(id=>localControl(id))"))).S();
        string outer=(await page.Eval(In("[...pendingWidgets.keys()][0]"))).S();
        That((await page.Eval(El("#layout-save")+".disabled"))!.GetValue<bool>()&&Frames(store).Count==7,"Duplicate Enter was accepted");
        await page.Fill(Property(copy,"KeyCode"),"KeyB");
        await page.Fill(Property(outer,"X"),"85");
        await page.Wait(In("!layoutState.scheduled&&!$('layout-save').disabled"));
        await page.Capture(Path.Combine(tools.Evidence,"picture-copy.png"));
        await SaveNewWidget(page,In);
        async Task Buttons(int revision,int count){
            await page.Wait(model+".info.revision==="+revision+"&&"+In("!layoutState.loading&&!tableGroup"));
            var data=(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!["controls"]!.AsArray();
            That(data.Count==count&&data[0]!["key"].S()=="Enter"&&(count==1||
                data[1]!["id"].S()==copy&&data[1]!["key"].S()=="KeyB"&&data[1]!["action"].S()==data[0]!["action"].S()&&
                data[1]!["result"].S()==root),"Wrong membership, shortcut or shared function");
        }
        await Buttons(8,2);
        await Click("#widget-undo");await Buttons(9,1);
        await Click("#widget-remove-undo");await Buttons(10,2);
        await Click("#layout-close");
        Console.WriteLine("IMAGE bound subtree saved, undone and restored, verified both calls via MCP");
    }
}
