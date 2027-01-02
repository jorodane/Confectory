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
        await Click("#layout-add");await Click("[data-widget-choice=image]");
        await page.Fill(El("[data-image-name]"),"Layer");
        await Click("[data-image-create]");
        await page.Wait(In("pendingWidgets.size===1&&widgetDrafts.safe()&&document.activeElement.hasAttribute('data-widget-move')"));
        await page.KeyPress("d","KeyD",68,2);
        await page.Wait(In("pendingWidgets.size===2&&widgetDrafts.safe()&&!layoutState.scheduled"));
        That(Frames(store).Count==2,"An unregistered picture or its copy was published");
        await page.KeyPress("z","KeyZ",90,2);
        await page.Wait(In("pendingWidgets.size===1&&widgetDrafts.safe()&&!layoutState.scheduled"));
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
        for(int i=0;i<2;i++){
            await page.Wait(Field("Image")+"?.value.includes("+J(blue)+")");
            await PickWidgetSource(page,Field("Image"),picture,"Layer");
            foreach(var (key,value) in new[]{("X","72"),("Y","100"),("Width","54"),("Height","54")})await page.Fill(Field(key),value);
            await page.Wait(In("layoutDirty().length===5&&!$('layout-save').disabled"));
            await Click("#layout-save");
            await page.Wait(model+".info.revision==="+(5+i*2)+"&&"+In("!layoutDirty().length&&!$('layout-undo').disabled"));
            var saved=Frames(store).Last().Commit;
            That(saved["WorkerOrigin"]==null&&saved["Changes"]!.AsArray().Count==5,"Wrong owner group");
            if(i==0){
                await Click("#layout-undo");await page.Wait(model+".info.revision===6");
                That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==5,"Partial picture Undo");
            }
        }
        await page.Capture(Path.Combine(tools.Evidence,"picture-editor.png"));
        await PickWidgetSource(page,Field("Image"),"");
        await page.Wait(In("layoutDirty().length===1"));
        await Click("#layout-close");
        That(before.Length>0&&before.SequenceEqual(await build()),"Media data changed binary");
        Console.WriteLine("IMAGE grouped owner edit and Undo, clear draft private, unchanged DLLs "+before.Length);
    }
}
