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
        var spec=(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var fn=spec["controls"]![0]!["action"].S();
        var back=new JsonObject{["$ref"]=root,["navigate"]=true};
        await review(await client.Tool("workspace_stage_screen",new{scopeId,projectId,revision=2,root,
            id="Detail",title="Detail",initial=2,buttons=new[]{new{id="Use",key="Enter",label="Use",binding=back}}}),3,true);
        var pages=(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        string child=pages["screens"]!.AsArray().Single(x=>x!["id"].S()!=root)!["id"].S();
        var entry=pages["controls"]!.AsArray().Single(c=>c!["screen"].S()==child)!;
        var action=new JsonObject{["$ref"]=fn,["signature"]=spec["functions"]!.AsArray().Single(f=>f!["id"].S()==fn)!["signature"].S(),
            ["arguments"]=JsonNode.Parse(J(new[]{new{name="amount",source=child}})),["result"]=child};
        await review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=3,
            changes=new[]{new{id=entry["id"].S(),field="Action",version=entry["version"].I(),value=action}}}),4,true);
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
        async Task<string> Text(string name,string value,int count){
            await page.Wait(In("layoutState.textAuthoring&&!layoutState.loading&&!layoutState.scheduled"));
            await Click("#layout-add");await Click("[data-widget-choice=text]");
            await page.Fill(El("[data-text-name]"),name);await page.Fill(El("[data-text-value]"),value);
            await Click("[data-text-create]");
            await page.Wait(In("pendingWidgets.size==="+count+"&&widgetDrafts.safe()&&!layoutState.scheduled"));
            string id=(await page.Eval(In("[...pendingWidgets.keys()].at(-1)"))).S();
            await page.Wait(El("[data-layout-literal='"+id+"']")+"?.textContent==="+J(value));
            return id;
        }
        // The label crosses the button and runs past its parent's clip.
        // It must never become the input owner or consume a button index.
        string note=await Text("Note","WIDE <text> {value} 12345678901234567890",4);
        foreach(var (key,value) in new[]{("AnchorX","0"),("AnchorY","0"),("PivotX","0"),("PivotY","0"),
            ("X","20"),("Y","94"),("Width","192"),("Height","58"),("Order","80")})
            await page.Fill(Property(note,key),value);
        await page.Wait(In("!layoutState.scheduled&&widgetDrafts.safe()"));
        Console.WriteLine("TEXT private nested literal with markup");
        await Click("#layout-add");await Click("[data-widget-choice=image]");
        await page.Fill(El("[data-image-name]"),"Layer");
        await Click("[data-image-create]");
        await page.Wait(In("pendingWidgets.size===5&&widgetDrafts.safe()&&document.activeElement.hasAttribute('data-widget-move')"));
        await page.KeyPress("d","KeyD",68,2);
        await page.Wait(In("pendingWidgets.size===6&&widgetDrafts.safe()&&!layoutState.scheduled"));
        That(Frames(store).Count==4,"An unregistered picture or its copy was published");
        await page.KeyPress("z","KeyZ",90,2);
        await page.Wait(In("pendingWidgets.size===5&&widgetDrafts.safe()&&!layoutState.scheduled"));
        Console.WriteLine("IMAGE create, duplicate and undo before the first placement commit");
        await SaveNewWidget(page,In);
        try{await page.Wait(model+".info.revision===5&&"+In("!layoutState.loading&&[...layoutState.selected].some(isLayoutImage)"));}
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
        await review(await client.Tool("workspace_stage_media",request),6,false);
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
        string stackCheck="[data-layout-select='"+stack+"']";
        if(!(await page.Eval(El(stackCheck)+".checked"))!.GetValue<bool>())await Click(stackCheck);
        for(int i=0;i<2;i++){
            await page.Wait(Property(stack,"Layout")+".value==='column'");
            await page.Fill(Property(stack,"Layout"),"scroll-y");
            await page.Wait("!"+Property(stack,"ScrollContentHeight")+".disabled");
            await page.Fill(Property(stack,"ScrollContentHeight"),"248");
            await page.Wait(Property(control,"Panel")+".value==="+J(root));
            await page.Fill(Property(control,"Panel"),canvas);
            await page.Wait(Field("Image")+"?.value.includes("+J(blue)+")");
            await PickWidgetSource(page,Field("Image"),picture,"Layer");
            foreach(var (key,value) in new[]{("X","72"),("Y","100"),("Width","54"),("Height","54")})await page.Fill(Field(key),value);
            await page.Wait(In("layoutDirty().length===8&&!$('layout-save').disabled"));
            await Click("#layout-save");
            await page.Wait(model+".info.revision==="+(7+i*2)+"&&"+In("!layoutDirty().length&&!$('layout-undo').disabled"));
            var saved=Frames(store).Last().Commit;
            That(saved["WorkerOrigin"]==null&&saved["Changes"]!.AsArray().Count==8,"Wrong owner group");
            if(i==0){
                await Click("#layout-undo");await page.Wait(model+".info.revision===8");
                That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==8,"Partial picture Undo");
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
        await page.Wait(In("pendingWidgets.size===6&&widgetDrafts.safe()&&!layoutState.scheduled"));
        string copy=(await page.Eval(In("[...pendingWidgets.keys()].find(id=>localControl(id))"))).S();
        string outer=(await page.Eval(In("[...pendingWidgets.keys()][0]"))).S();
        That((await page.Eval(El("#layout-save")+".disabled"))!.GetValue<bool>()&&Frames(store).Count==9,"Duplicate Enter was accepted");
        string inner=(await page.Eval(In("[...pendingWidgets.keys()][1]"))).S();
        await page.Fill(Property(inner,"Layout"),"scroll-x");
        await page.Wait("!"+Property(inner,"ScrollContentWidth")+".disabled");
        await page.Fill(Property(inner,"ScrollContentWidth"),"500");
        await page.Fill(Property(copy,"KeyCode"),"KeyB");
        await page.Fill(Property(outer,"X"),"85");
        await page.Wait(In("!layoutState.scheduled&&!$('layout-save').disabled"));
        await page.Capture(Path.Combine(tools.Evidence,"picture-copy.png"));
        await SaveNewWidget(page,In);
        async Task Buttons(int revision,int count){
            await page.Wait(model+".info.revision==="+revision+"&&"+In("!layoutState.loading&&!tableGroup"));
            var data=(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!["controls"]!.AsArray();
            That(data.Count==count+1&&data[0]!["key"].S()=="Enter"&&(count==1||
                data[1]!["id"].S()==copy&&data[1]!["key"].S()=="KeyB"&&data[1]!["action"].S()==data[0]!["action"].S()&&
                data[1]!["result"].S()==root),"Wrong membership, shortcut or shared function");
        }
        await Buttons(10,2);
        await Click("#widget-undo");await Buttons(11,1);
        await Click("#widget-remove-undo");await Buttons(12,2);
        await Click("#layout-close");
        Console.WriteLine("IMAGE bound subtree saved, undone and restored, verified both calls via MCP");
        // The extra live control changes dispatch. Measure only the reference placements from here.
        var code=await build();
        await Click("#layout-open");
        await page.Wait(In("uiCatalog.root==="+J(root)+"&&!layoutState.loading&&layoutState.embedAuthoring"));
        await Click("#layout-add");await Click("#layout-picker-ui");
        That((await page.Eval(In("Array.from(document.querySelectorAll('[data-source-ui]'),row=>row.dataset.sourceUi)")))!.AsArray()
            .Select(row=>row.S()).SequenceEqual(new[]{child}),"Wrong readable sources or self offered");
        await Click("[data-widget-choice=ui]");
        await page.Fill(El("[data-embed-name]"),"Left");
        await Click("[data-embed-create]");
        await page.Wait(In("pendingWidgets.size===1&&widgetDrafts.safe()&&!layoutState.scheduled"));
        string left=(await page.Eval(In("[...pendingWidgets.keys()][0]"))).S();
        await page.Fill(Property(left,"SizeToContent"),"false");
        foreach(var (key,value) in new[]{("Width","320"),("Height","180"),("X","-160"),("Y","90")})
            await page.Fill(Property(left,key),value);
        await FlowPointer(page,El("[data-widget-move='"+left+"']"),"Copy UI reference",context:true);
        await Click("[data-widget-command=copy]");
        await page.Wait(In("pendingWidgets.size===2&&widgetDrafts.safe()&&!layoutState.scheduled"));
        string right=(await page.Eval(In("[...pendingWidgets.keys()][1]"))).S();
        await page.Fill(Property(right,"X"),"160");
        await page.Fill(Property(right,"Y"),"90");
        await page.Wait(In("!layoutState.scheduled&&!$('layout-save').disabled&&document.querySelectorAll('[data-embedded-ui]').length>=2"));
        That(Frames(store).Count==12,"Unpublished references escaped");
        await page.Capture(Path.Combine(tools.Evidence,"picture-references.png"));
        await SaveNewWidget(page,In);
        async Task References(int revision,int count){
            await page.Wait(model+".info.revision==="+revision+"&&"+In("!layoutState.loading&&!tableGroup&&[...layoutState.ids].filter(isLayoutEmbed).length==="+count));
            That((await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!["controls"]!.AsArray().Count==3,
                "References duplicated the source binding");
        }
        await References(13,2);await Click("#widget-undo");await References(14,0);
        await Click("#widget-remove-undo");await References(15,2);
        await page.Fill(El("#layout-document-list"),child);
        await Click("#layout-document-open");
        await page.Wait(In("uiCatalog.root==="+J(child)+"&&!layoutState.loading"));
        string title=await Text("Heading","문자 <X> {value}",1);
        await page.Fill(Property(title,"Sizing"),"content");
        await page.Fill(Property(title,"Y"),"-116");
        await page.Wait(In("!layoutState.scheduled&&widgetDrafts.safe()&&!$('layout-save').disabled"));
        That(Frames(store).Count==15,"Text draft escaped");
        await SaveNewWidget(page,In);
        await page.Wait(model+".info.revision===16");
        await Click("#layout-document-back");
        await page.Wait(In("!layoutState.loading&&uiCatalog.root==="+J(root)+"&&document.querySelectorAll('#layout-canvas [data-embedded-ui] [data-layout-literal]').length===2"));
        await page.Capture(Path.Combine(tools.Evidence,"picture-text.png"));
        await Click("#layout-close");
        async Task<JsonNode> Heading()=>await client.Tool("workspace_read",new{scopeId,projectId,id=title,field="Text"});
        const string edited="문자 <X> {value} !";
        var original=await Heading();
        That(original["value"].S()=="문자 <X> {value}","Wrong confirmed label");
        var proposal=await client.Tool("workspace_stage",new{scopeId,projectId,revision=16,
            changes=new[]{new{id=title,field="Text",version=original["version"].I(),value=edited}}});
        That((await Heading())["value"].S()==original["value"].S(),"Unapproved label");
        await ReviewPanel(page,true);
        await review(proposal,17,false);
        That((await Heading())["value"].S()==edited,"Approved label not applied");
        await ReviewPanel(page,false);
        var after=await build();
        That(code.SequenceEqual(after),"Adding UI references or editing text rebuilt executable code");
        Console.WriteLine("TEXT reviewed literal via MCP. Stable DLLs "+after.Length);
        Console.WriteLine("IMAGE paired references, private drafts, grouped Undo/Redo, stable source and DLLs");
    }

    async Task ShowGuides(Page game)
    {
        long paused=await PlayerControl(game,"pause","paused");
        Task Click(string selector)=>game.PointerClick("document.querySelector("+J(selector)+")");
        const string same="[job.frame.frame,job.frame.inputSequence,job.frame.inputAck,JSON.stringify(runOutput.tapImage),canvas.toDataURL()].join('|')";
        const string size="document.querySelector('[data-run-resolution]')";
        await Click("[data-run-developer]");
        await game.Wait("runOutput.view.presets?.length===0");
        await game.Fill(size,"custom");
        await game.Fill("document.querySelector('[data-run-preset-name]')","Original");
        await Click("[data-run-preset-save]");
        await game.Wait(size+".value.startsWith('preset:')&&!runOutput.editingPreset");
        var preset=(await game.Eval(size+".value")).S();
        await game.Fill(size,"custom");
        await game.Fill("document.getElementById('run-width')","480");
        await game.Fill("document.getElementById('run-height')","270");
        await Click("#run-resize");
        await game.Wait("runOutput.resize?.sequence===1&&runOutput.resize.ack===0&&canvas.width===640");
        await Click("#run-development>div button");
        That(await PlayerControl(game,"step","paused")==++paused,"Pending custom size changed frame");
        await game.Wait("runOutput.resize?.ack===1&&canvas.width===480&&canvas.height===270");
        await Click("[data-run-developer]");
        await game.Fill(size,preset);
        await game.Wait("runOutput.resize?.sequence===2&&runOutput.resize.ack===1&&canvas.width===480");
        await Click("#run-development>div button");
        That(await PlayerControl(game,"step","paused")==++paused,"Pending preset changed frame");
        await game.Wait("runOutput.resize?.ack===2&&canvas.width===640&&canvas.height===360");
        await Click("[data-run-developer]");
        await Click("[data-run-preset-remove]");
        await game.Wait(size+".value==='custom'&&runOutput.view.presets.length===0&&runOutput.resize.sequence===2");
        await Click("#run-development>div button");
        Console.WriteLine("PRESET paused registration, step to custom, step to original, removal preserved surface");
        var before=(await game.Eval(same)).S();
        await Click("[data-run-developer]");
        await game.Wait("document.querySelector('#run-development:popover-open')&&runOutput.guideRects?.length>0");
        await game.Wait("Array.from(document.querySelectorAll('[data-run-debug]')).every(c=>!c.checked)");
        await Click("[data-run-debug=bounds]");await Click("[data-run-debug=grid]");
        await game.Capture(Path.Combine(tools.Evidence,"picture-development.png"));
        await Click("#run-development>div button");
        await game.Wait("""
            (()=>{
              const fit=surfaceFit(canvas),layer=document.querySelector('.run-guides.grid');
              if(!layer||!layer.childElementCount)return false;
              const r=layer.getBoundingClientRect();
              return ['top','left','width','height'].every(k=>Math.abs(r[k]-fit[k])<1)&&
                getComputedStyle(layer).backgroundSize==='10% 10%, 10% 10%'&&
                getComputedStyle(layer.firstChild).outlineStyle==='dashed'&&
                document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)===canvas;
            })()
            """);
        That(before==(await game.Eval(same)).S(),"Developer guides modified pixels, layout or input");
        await game.Capture(Path.Combine(tools.Evidence,"picture-guides.png"));
        That(await PlayerControl(game,"step","paused")==paused+1,"Guided step");
        await PlayerControl(game,"resume","running");
        await game.Wait("document.activeElement===canvas&&job.frame.inputAck===5");
        Console.WriteLine("GUIDES local paused toggles, actual surface fit, pixels, layout, step and input preserved");
    }

    async Task ScrollPlay(Page game,Func<int,string,Task> verify)
    {
        await game.Wait("job.frame.scrollEnabled&&runOutput.scrollEnabled&&runOutput.tapImage.layout");
        await ShowGuides(game);
        const string geometry="runOutput.guideRects.join(',')";
        var initial=(await game.Eval(geometry)).S();
        // Check both mapped instances, not just their two outer outlines.
        const string references="0,180,320,180,8,230,96,27,127,206,66,12,320,180,320,180,328,230,96,27,447,206,66,12";
        That(initial.StartsWith("16,100,154,48,",StringComparison.Ordinal)&&
            initial.EndsWith(","+references,StringComparison.Ordinal),"Incorrect clipped or repeated UI bounds");
        Console.WriteLine("GUIDES visible "+initial);
        var fit=await game.Eval("surfaceFit(canvas)");
        double X(int x)=>fit!["left"].D()+fit["width"].D()*x/640;
        double Y(int y)=>fit!["top"].D()+fit["height"].D()*y/360;
        Task Ack(int n)=>game.Wait($"job.frame.inputAck==={n}&&!job.frame.inputPending");
        Task Pixel(int x,int y,string rgb)=>game.Wait($"[...canvas.getContext('2d').getImageData({x},{y},1,1).data].join(',')==='{rgb},255'");
        const string empty="18,36,49",green="0,255,0";
        // The existing font provider is platform dependent. Check actual
        // coverage within transparent regions, not a machine-specific bitmap.
        const string ink="(x,y,w,h)=>canvas.getContext('2d').getImageData(x,y,w,h).data.some((a,i)=>i%4===0&&a>140)";
        await game.Wait("("+ink+")(22,112,43,22)&&!("+ink+")(170,112,43,22)");
        const string strip="x=>Array.from(canvas.getContext('2d').getImageData(x,195,160,30).data).join(',')";
        await game.Wait("("+ink+")(80,195,160,30)&&("+strip+")(80)===("+strip+")(400)");
        await game.WheelAt(X(112),Y(106),1200);
        await Ack(6);await Pixel(112,6,green);await Pixel(112,106,empty);
        var moved=(await game.Eval(geometry)).S();
        That(moved.StartsWith("16,0,154,",StringComparison.Ordinal)&&moved.Contains(",72,0,54,54,",StringComparison.Ordinal)&&
            moved.EndsWith(","+references,StringComparison.Ordinal),"Scroll changed the wrong regions");
        await game.Wait("("+ink+")(22,12,43,22)&&!("+ink+")(22,112,43,22)");
        Console.WriteLine("TEXT nested label scrolled 100 pixels, clipped and repeated source labels matched");
        // Both edges inside the same button at the limit. Never a press.
        await game.MouseContact(X(112),Y(28),true);
        await game.MoveHeld(X(112),Y(10));
        await game.MouseContact(X(112),Y(10),false);
        await Ack(7);
        await game.PointerClickAt(X(112),Y(106));await Ack(8);
        await game.PointerClickAt(X(112),Y(10));await verify(9,"[Station] = 23");
        // The inner horizontal row consumes the wheel, including at its
        // limit. Neither its vertical parent nor the first tree may move.
        await game.WheelAt(X(432),Y(106),1200);await Ack(10);await Pixel(432,106,empty);
        await game.WheelAt(X(432),Y(106),1200);await Ack(11);
        await game.WheelAt(X(432),Y(106),-1200);await Ack(12);
        await Pixel(432,106,"255,0,0");await Pixel(112,6,green);
        await game.Capture(Path.Combine(tools.Evidence,"picture-scrolled.png"));
        await game.TouchSwipe(X(112),Y(8),X(112),Y(132));
        await Ack(13);await Pixel(112,106,green);await Pixel(112,6,empty);
        That(initial==(await game.Eval(geometry)).S(),"Restored scroll changed geometry");
        await game.PointerClickAt(X(112),Y(106));await verify(14,"[Station] = 27");
        await game.KeyPress("b","KeyB",66);await verify(15,"[Station] = 31");
        // Both placements use the same source control and the same logical
        // key as the main page. Only the exact occurrence may change.
        const string sample="x=>Array.from(canvas.getContext('2d').getImageData(x+8,230,96,27).data).join(',')";
        async Task<string> Pixels(int x)=>(await game.Eval("("+sample+")("+x+")")).S();
        var seed=await Pixels(0);
        That(seed==await Pixels(320),"Inconsistent initial Views");
        await game.MouseContact(X(55),Y(240),true);
        await game.MoveHeld(X(375),Y(240));
        await game.MouseContact(X(375),Y(240),false);await Ack(16);
        That(seed==await Pixels(0)&&seed==await Pixels(320),"Cross-placement release activated a View");
        await game.PointerClickAt(X(55),Y(240));await Ack(17);
        await game.Wait("("+sample+")(0)!==("+sample+")(320)");
        var updated=await Pixels(0);
        That(updated!=seed&&seed==await Pixels(320),"Shared state between occurrences");
        await game.Capture(Path.Combine(tools.Evidence,"picture-occurrences.png"));
        await game.PointerClickAt(X(375),Y(240));await Ack(18);
        await game.Wait("("+sample+")(0)===("+sample+")(320)");
        That(updated==await Pixels(320),"Wrong second occurrence");
        await game.KeyPress("Enter","Enter",13);await verify(19,"[Station] = 35");
        That(updated==await Pixels(0)&&updated==await Pixels(320),"Keyboard dispatched twice");
        Console.WriteLine("SCROLL nested clipping, wheel, edge drag, independent copies, touch, tap and key");
    }
}
