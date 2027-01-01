using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // A short, non-musical test pulse train. No project media is used.
    static byte[] Pulses()
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        const int samples=3600;
        writer.Write("RIFF"u8);writer.Write(36+samples*2);writer.Write("WAVEfmt "u8);writer.Write(16);
        writer.Write((short)1);writer.Write((short)1);writer.Write(16000);writer.Write(32000);
        writer.Write((short)2);writer.Write((short)16);writer.Write("data"u8);writer.Write(samples*2);
        for(int i=0;i<samples;i++)writer.Write((short)(i%43==0?2400:0));
        return stream.ToArray();
    }

    async Task WireIO(Page page,NativeMcpClient client,string scopeId,string source,string store,JsonNode widget,
        Func<JsonNode,int,bool,Task> review,Func<Task<string[]>> build)
    {
        const string projectId="shared",model="editors.get('shared')";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string js)=>Q("iframe[data-project=shared]")+".contentWindow.eval("+J(js)+")";
        string El(string css)=>LayoutElement(css);
        Task Click(string css)=>FlowPointer(page,El(css),css);
        Task<JsonNode> List()=>client.Tool("workspace_list",new{scopeId,projectId});
        string root=widget["root"].S();
        var first=widget["controls"]![0]!;
        var back=new JsonObject{["$ref"]=root,["navigate"]=true};
        await review(await client.Tool("workspace_stage_screen",new{scopeId,projectId,revision=2,root,id="Detail",title="Detail",initial=12,
            buttons=new[]{new{id="Return",label="Return",key="Enter",binding=back}}}),3,true);
        var docs=(await List())["widget"]!["screens"]!.AsArray();
        var next=docs.Single(doc=>doc!["id"].S()!=root)!["id"].S();
        var action=new JsonObject{["$ref"]=first["action"].S(),["signature"]=widget["functions"]!.AsArray().Single(f=>f!["id"].S()==first["action"].S())!["signature"].S(),
            ["arguments"]=JsonNode.Parse(J(new[]{new{name="amount",source=root}})),["result"]=root,["next"]=next};
        await review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=3,
            changes=new[]{new{id=first["id"].S(),field="Action",version=first["version"].I(),value=action}}}),4,true);
        var io=(await List())["io"]!;
        await review(await client.Tool(io["operation"].S(),new{scopeId,projectId,revision=4,schema=io["input"].S(),
            name="Nav",values=new{Name="Navigate",KeyCode="KeyB"}}),5,true);
        await page.Viewport(1640,1140);
        await ReviewPanel(page,false);
        if((await page.Eval(model+".conversation.open"))!.GetValue<bool>())await page.PointerClick(Q("#logs-toggle"));
        await page.Click(Q("#resource-toggle"));await page.Wait(model+".resources?.revision===0");
        string path=source+"-pulse.wav";
        HostTools.WriteFixture(path,Pulses());
        await page.ChooseFile("#resource-file",path);await page.Wait(model+".resourceDraft!=null");
        string file=(await page.Eval(model+".resourceDraft.id")).S();
        await page.Click(Q("#resource-import"));await page.Wait(model+".resources.revision===1&&!"+model+".resourceSending");
        await page.Click(Q("#resource-close"));
        if((await page.Eval(El("#finder")+".hidden"))!.GetValue<bool>())await Click("#finder-toggle");
        await Click("#finder-areas [data-area=io]");await Click("#finder-create");await Click("[data-new-definition=Sound]");
        await page.Fill(El("[data-definition-name]"),"Pulse");await Click("[data-create-definition]");
        await page.Wait(model+".info.revision===6&&"+In("layoutState.ioOnly&&!layoutState.loading"));
        await Click("#layout-close");
        Console.WriteLine("IO owner created Sound");
        var listing=await List();
        string Id(string kind)=>listing["io"]!["definitions"]!.AsArray().Single(d=>d!["schema"].S()==io[kind].S())!["id"].S();
        string nav=Id("input"),sound=Id("sound");
        await ReviewPanel(page,true);
        var query=new{scopeId,projectId,media=true};
        var list=await client.Tool("workspace_list",query);
        That(list["links"]!.AsArray().Count==0,"Media exposed before grant");
        if(!(await page.Eval(Q("#media-panel")+".open"))!.GetValue<bool>())await page.Click(Q("#media-panel summary"));
        await page.Fill(Q("#media-code"),list["code"].S());await page.Click(Q("#media-load"));await page.Wait("!"+model+".mediaBusy");
        await page.Fill(Q("#media-source"),file);
        string slot=(await page.Eval("[..."+Q("#media-slot")+".options].find(x=>x.text.startsWith("+J(sound+" / Sound")+"))?.value??'missing'")).S();
        That(slot!="missing","Sound slot unavailable");
        await page.Fill(Q("#media-slot"),slot);await page.Click(Q("#media-allow"));await page.Wait("!"+model+".mediaBusy");
        list=await client.Tool("workspace_list",query);
        var request=new{scopeId,projectId,links=new[]{list["links"]!.AsArray().Single()!["link"].S()}};
        await review(await client.Tool("workspace_stage_media",request),7,false);
        await client.Tool("workspace_stage_media",request,true);
        var changes=listing["widget"]!["controls"]!.AsArray().SelectMany(control=>{
            string id=control!["id"].S();
            return new[]{new{id,field="InputAction",version=control["inputActionVersion"].I(),value=nav},
                new{id,field="SoundCue",version=control["soundCueVersion"].I(),value=sound}};
        }).ToArray();
        That(changes.Length==4,"Missing second screen");
        await client.Tool("workspace_stage",new{scopeId,projectId,revision=7,changes=new[]{changes[0] with{value=sound}}},true);
        await review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=7,changes}),8,true);
        await ReviewPanel(page,false);
        var before=await build();
        async Task Open(string id,string name){
            if((await page.Eval(El("#finder")+".hidden"))!.GetValue<bool>())await Click("#finder-toggle");
            await page.Fill(El("#catalog-search"),name);
            await Click("[data-browse-id='"+id+"']");
            await page.Wait(In("layoutState.ioOnly&&!layoutState.loading&&layoutState.selected.has("+J(id)+")"));
        }
        string Field(string id,string key)=>El("[data-layout-properties='"+id+"'] [data-layout-field='"+key+"']");
        await Open(sound,"Pulse");
        await Click("[data-widget-remove='"+sound+"']");
        await page.Wait(In("!widgetRequest&&$('widget-confirm').hidden&&$('widget-message').textContent.includes('삭제할 수 없습니다')"));
        That(Frames(store).Count==8,"Removed referenced sound");
        for(int i=0;i<2;i++){
            await page.Wait(Field(sound,"Name")+".value==='Pulse'");
            await page.Fill(Field(sound,"Name"),"Signal");
            await page.Fill(Field(sound,"Volume"),"50");
            await page.Wait(In("layoutDirty().length===2&&!$('layout-save').disabled"));
            await Click("#layout-save");
            await page.Wait(model+".info.revision==="+(9+i*2)+"&&"+In("!layoutDirty().length&&!$('layout-undo').disabled"));
            var saved=Frames(store).Last().Commit;
            That(saved["WorkerOrigin"]==null&&saved["Changes"]!.AsArray().Count==2,"Wrong owner group");
            if(i==0){
                await Click("#layout-undo");await page.Wait(model+".info.revision===10");
                That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Partial sound Undo");
            }
        }
        await page.Capture(Path.Combine(tools.Evidence,"io-sound.png"));await Click("#layout-close");
        await Open(nav,"Navigate");
        await page.Fill(Field(nav,"KeyCode"),"KeyA");await Click("#layout-save");
        await page.Wait(model+".info.revision===12&&"+In("!layoutDirty().length"));
        await page.Capture(Path.Combine(tools.Evidence,"io-action.png"));await Click("#layout-close");
        await Click("#finder-areas [data-area='']");
        await page.Fill(El("#catalog-search"),root);
        string select="[data-select-id='"+root+"']";
        await page.Wait(El(select));
        if(!(await page.Eval(El(select)+".checked"))!.GetValue<bool>())await Click(select);
        await Click("#layout-open");
        await page.Wait(In("uiCatalog.root==="+J(root)+"&&!layoutState.loading"));
        string button=first["id"].S();
        select="[data-layout-select='"+button+"']";
        if(!(await page.Eval(El(select)+".checked"))!.GetValue<bool>())await Click(select);
        string input=Field(button,"InputAction"),cue=Field(button,"SoundCue");
        await page.Wait(input+"?.value==="+J(nav)+"&&"+cue+"?.selectedOptions[0]?.text==='Signal'");
        await page.Capture(Path.Combine(tools.Evidence,"io-links.png"));
        await page.Fill(input,"");await page.Fill(cue,"");
        await page.Wait(In("layoutDirty().length===2&&!$('layout-save').disabled"));
        var confirmed=(await List())["widget"]!["controls"]!.AsArray().Single(c=>c!["id"].S()==button)!;
        That(confirmed["inputAction"].S()==nav&&confirmed["soundCue"].S()==sound,"Local link drafts leaked");
        await page.Fill(input,nav);await page.Fill(cue,sound);
        await page.Wait(In("layoutDirty().length===0"));
        await Click("#layout-close");
        That(before.Length>0&&before.SequenceEqual(await build()),"IO data changed binary");
        Console.WriteLine("IO grouped rename and volume Undo, remapped two screens, unchanged DLLs "+before.Length);
    }

    async Task PlayIO(Page game,Func<int,string,Task> verify)
    {
        await game.Wait("runOutput.audioAvailable&&!document.getElementById('listen').disabled");
        await game.PointerClick("document.getElementById('listen')");
        await game.Wait("runOutput.context?.state==='running'&&!!runOutput.audioCursor&&document.activeElement===canvas");
        await game.Eval("""
            (()=>{
              window.pulses=[];
              const start=AudioBufferSourceNode.prototype.start;
              AudioBufferSourceNode.prototype.start=function(...args){
                const b=this.buffer;
                pulses.push(Array.from(b.getChannelData(0),v=>Math.round(v*32768)));
                return start.apply(this,args)
              }
            })()
            """);
        string image=(await game.Eval("runOutput.tapImage.sha256")).S();
        await game.KeyPress("a","KeyA",65);await verify(1,"[Detail] = 12");
        await game.Wait("runOutput.tapImage?.sha256!=="+J(image)+"&&!job.frame.inputPending&&runOutput.tapSend&&document.activeElement===canvas&&pulses.flat().length>=3600");
        var rect=await game.Eval("canvas.getBoundingClientRect().toJSON()");
        await game.PointerClickAt(rect!["x"].D()+rect["width"].D()*40/640,rect["y"].D()+rect["height"].D()*104/360);
        await verify(2,"[Station] = 7");
        await game.Wait("pulses.flat().length>=7200");
        That((await game.Eval("pulses.flat().length===7200&&pulses.flat().every((x,i)=>x===(i%3600%43===0?1200:0))"))!.GetValue<bool>(),"Wrong click PCM");
        Console.WriteLine("IO two 3600 sample pulses at half gain");
    }
}
