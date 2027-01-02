using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // A short, non-musical test pulse train. No project media is used.
    static byte[] Pulses()
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        const int samples=32800;
        writer.Write("RIFF"u8);writer.Write(36+samples*2);writer.Write("WAVEfmt "u8);writer.Write(16);
        writer.Write((short)1);writer.Write((short)1);writer.Write(16000);writer.Write(32000);
        writer.Write((short)2);writer.Write((short)16);writer.Write("data"u8);writer.Write(samples*2);
        for(int i=0;i<samples;i++)writer.Write((short)(i%43==0?2400:0));
        return stream.ToArray();
    }

    async Task WireIO(Page page,NativeMcpClient client,string scopeId,string source,string store,JsonNode widget,
        Func<JsonNode,int,bool,Task> review,Func<Task<string[]>> build,bool actors)
    {
        const string projectId="shared",model="editors.get('shared')";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string js)=>Q("iframe[data-project=shared]")+".contentWindow.eval("+J(js)+")";
        string El(string css)=>LayoutElement(css);
        Task Click(string css)=>FlowPointer(page,El(css),css);
        Task<JsonNode> List()=>client.Tool("workspace_list",new{scopeId,projectId});
        string root=widget["root"].S();
        var first=widget["controls"]![0]!;
        var delay=widget["outputFunctions"]!.AsArray().Single(f=>f!["id"].S()=="Confectory.Timing::DelayValue")!;
        var back=new JsonObject{["$ref"]=delay["id"].S(),["signature"]=delay["signature"].S(),["packVersion"]=delay["packVersion"].S(),
            ["frameContract"]=delay["frame"]!["contract"].S(),["cancelOnRepeat"]=true,["onCanceled"]=root,["next"]=root,
            ["arguments"]=JsonNode.Parse(J(new object[]{new{name="amount",literal=21},new{name="milliseconds",literal=5000}})),
            ["result"]=root};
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
        string[] before=actors?[]:await build();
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
        await DefinitionArea(page,El);
        await Click("#finder-create");await Click("[data-new-definition=Sentence]");
        const string form="documents.get(schemaEditBootstrap.get('Confectory.Language/Sentence').owner)?.fields.get('object:new')";
        await page.Wait(In(form+"?.objectForm?.schemaName.value==='Confectory.Language/Sentence'"));
        string sentence="Project.Field::"+(await page.Eval(In(form+".objectForm.name.value"))).S();
        foreach(var (key,value) in new[]{("Name","Greeting"),("DefaultLocale","ko"),("Ko","시작"),("En","Start")})
            await page.Fill(In(form+".objectForm.values.get('"+key+"').control"),value);
        await page.Click(In(form+".save"));await page.Wait(model+".info.revision===13");
        await Click("#layout-close");
        Console.WriteLine("IO sentence created");
        await ReviewPanel(page,true);
        string slotId=Guid.NewGuid().ToString("N");
        var parts=new List<object>();
        foreach(var (locale,text) in new[]{("ko","시작"),("en","Start")}){
            var definition=await client.Tool("workspace_list",new{scopeId,projectId,language=true,languageId=sentence,locale});
            var item=definition["fields"]!.AsArray().Single(f=>f!["field"].S().StartsWith("$language-parts:",StringComparison.Ordinal))!;
            parts.Add(new{id=sentence,field=item["field"].S(),version=item["version"].I(),
                value=new{text,parts=new[]{new{at=text.Length,kind="slot",slotId,name="Count",type="number"}}}});
        }
        await review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=13,language=true,changes=parts}),14,true);
        const string field="StandardCaptions";
        var current=await client.Tool("workspace_read",new{scopeId,projectId,id=sound,field});
        var speaker=new{mode="none",text=""};
        object Proposal(string sentenceId,double end,string source="state",string? type=null){
            var cues=new List<object>{
                new{source="sentence",text="",sentenceId,sources=new Dictionary<string,string>{{slotId,source}},
                    speaker=new{mode="variable",text="",variableName="actor",typeId=type??io["captions"]!["spoken"]!["button"].S()},
                    id="line",start=.05,end}
            };
            for(int i=0;i<8;i++)cues.Add(new{source="text",text="Tail",speaker,id="tail"+i,start=1.8+i*.02,end=1.82+i*.02});
            var track=new{mode="segments",single=new{source="text",text="",speaker},cues};
            return new{scopeId,projectId,revision=14,language=true,
                changes=new[]{new{id=sound,field,version=current["version"].I(),value=track}}};
        }
        await client.Tool("workspace_stage",Proposal(nav,1.5),true);
        await client.Tool("workspace_stage",Proposal(sentence,.05),true);
        await client.Tool("workspace_stage",Proposal(sentence,1.5,"Text"),true);
        await client.Tool("workspace_stage",Proposal(sentence,1.5,"input/int/missing"),true);
        await client.Tool("workspace_stage",Proposal(sentence,1.5,type:nav),true);
        var proposed=await client.Tool("workspace_stage",Proposal(sentence,1.5));
        That(Frames(store).Count==14,"Caption proposal applied before review");
        await review(proposed,15,true);
        await ReviewPanel(page,false);
        Console.WriteLine("IO reviewed sentence track");
        if((await page.Eval(El("#finder")+".hidden"))!.GetValue<bool>())await Click("#finder-toggle");
        await Click("#finder-areas [data-area=io]");
        await Open(sound,"Signal");
        string standard="[data-caption-track=StandardCaptions] [data-cue=line] ";
        await page.Wait(El(standard+"[data-cue-slot]")+"?.value==='state'");
        await page.Fill(El(standard+"[data-cue-slot]"),"Width");
        await page.Wait(In("layoutDirty().length===1"));
        await page.Fill(El(standard+"[data-cue-slot]"),"state");
        await page.Wait(In("layoutDirty().length===0"));
        await page.Fill(El(standard+"[data-sound-speaker-sample]"),button);
        await page.Fill(Field(sound,"TrimStartSample"),"0.05");
        await page.Fill(El("[data-caption-track=ClosedCaptions] select"),"single");
        await page.Fill(El("[data-caption-track=ClosedCaptions] [data-caption-part=text]"),"Click");
        await page.Wait(In("layoutDirty().length===2&&!$('layout-save').disabled"));
        await Click("#layout-save");await page.Wait(model+".info.revision===16&&"+In("!layoutDirty().length"));
        await page.Fill(El("[data-sound-seek]"),"0.2");
        await Click("[data-sound-preview-mode=both]");
        await page.Wait(El("[data-caption-preview]")+".textContent==='(Click) · Charge: 시작3'");
        await page.Fill(Field(sound,"Volume"),"0");
        await page.Wait(In("!layoutState.scheduled&&layoutDirty().length===1"));
        await Click("[data-wave-preview='"+sound+"']");
        await page.Wait(In("wavePreview?.context.state==='running'&&wavePreview.buffer?.getChannelData(0).every(sample=>sample===0)&&wavePreview.output?.textContent==='(Click) · Charge: 시작3'"));
        await Click("[data-wave-preview='"+sound+"']");
        await page.Wait(In("!wavePreview"));
        await page.Fill(Field(sound,"Volume"),"50");
        await page.Wait(In("layoutDirty().length===0"));
        That(Frames(store).Count==16,"Muted preview changed project data");
        await Click("[data-definition='Project.Field::ContentLanguage']");
        await page.Fill(El("[data-translation=DefaultContentLanguage]"),"en");
        await page.Wait(El("[data-caption-preview]")+".textContent==='(Click) · Charge: Start3'");
        await page.Fill(El(standard+"[data-cue-slot]"),"input/int/amount");
        await page.Wait(El("[data-caption-preview]")+".textContent==='(Click) · Charge: Start3'");
        await page.Fill(El(standard+"[data-sound-speaker-sample]"),listing["widget"]!["controls"]!.AsArray().Single(c=>c!["screen"].S()==next)!["id"].S());
        await page.Wait(El("[data-caption-preview]")+".textContent==='(Click) · Return: Start21'");
        await page.Fill(El(standard+"[data-cue-slot]"),"state");
        await page.Wait(El("[data-caption-preview]")+".textContent==='(Click) · Return: Start12'&&"+In("layoutDirty().length===1"));
        await page.Fill(El(standard+"[data-cue-slot]"),"input/int/amount");
        await page.Wait(El("[data-caption-preview]")+".textContent==='(Click) · Return: Start21'&&"+In("layoutDirty().length===2"));
        await page.Capture(Path.Combine(tools.Evidence,"io-captions.png"));
        await Click("#layout-save");await page.Wait(model+".info.revision===17&&"+In("!layoutDirty().length"));
        await Click("#layout-close");
        Console.WriteLine("IO ko and en preview");
        if(actors){
            await ReviewPanel(page,true);
            string ns=root.Split("::")[0]+"::",owner=ns+"Actor";
            await review(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=17,schema="Stats",name="Actor",
                fieldTypes=new{Count="int"},values=new{Count=91}}),18,true);
            async Task<JsonNode> Offers()=>(await client.Tool("workspace_inspect",new{scopeId,projectId,id=owner}))["referenceAuthoring"]!;
            string site=(await Offers())["site"].S();
            Task<JsonNode> Declare(int revision,string name,object reference)=>client.Tool("workspace_stage_function",
                new{scopeId,projectId,revision,site,name,reference});
            object Supply(int count)=>new{operation="supply",owner,schema=ns+"Stats",lifetime="run",values=new{Count=count}};
            await review(await Declare(18,"Alpha",Supply(17)),19,true);
            await review(await Declare(19,"Beta",Supply(5)),20,true);
            var offers=await Offers();
            var port=offers["receivers"]!.AsArray().Single(r=>r!["supplier"].S()==ns+"Alpha")!;
            var read=new JsonObject{["operation"]="read",["owner"]=owner,["schema"]=offers["schema"].S()};
            foreach(string key in new[]{"field","supplier","fieldHash","version","route"})read[key]=port[key]!.DeepClone();
            await review(await Declare(20,"Points",read),21,true);
            async Task<JsonNode> Spec()=>(await List())["widget"]!;
            var data=await Spec();
            var alpha=data["liveSources"]!.AsArray().Single(x=>x!["id"].S()==ns+"Alpha")!;
            var reader=data["readers"]!.AsArray().Single(x=>x!["id"].S()==ns+"Points")!;
            var plus=data["functions"]!.AsArray().Single(x=>x!["id"].S()=="Confectory.IntegerOffset::Apply")!;
            await review(await client.Tool("workspace_stage_function",new{scopeId,projectId,revision=21,site=root,name="Score",type="int",
                calls=new object[]{
                    new{cell="step_points",id=ns+"Points",signature=reader["signature"].S(),
                        parameters=new object[]{new{name="actor",type=alpha["result"].S(),supplier=ns+"Alpha"},new{name="amount",type="int"}},
                        arguments=new{__call_target__=new{input="actor"}}},
                    new{cell="step_sum",id=plus["id"].S(),signature=plus["signature"].S(),packVersion=plus["packVersion"].S(),
                        arguments=new{amount=new{node="step_points"},step=new{input="amount"}}}}}),22,true);
            var score=(await Spec())["functions"]!.AsArray().Single(x=>x!["id"].S()==ns+"Score")!;
            string other="";
            foreach(var (screen,dest,amount,revision) in new[]{(root,next,3,22),(next,root,21,23)}){
                var ctrl=(await Spec())["controls"]!.AsArray().Single(c=>c!["screen"].S()==screen)!;
                other=ctrl["id"].S();
                object Stage(string supplier)=>new{scopeId,projectId,revision,changes=new[]{new{id=other,field="Action",version=ctrl["version"].I(),
                    value=new JsonObject{["$ref"]=ns+"Score",["signature"]=score["signature"].S(),["next"]=dest,["result"]=dest,
                        ["arguments"]=JsonNode.Parse(J(new object[]{new{name="actor",supplier},new{name="amount",literal=amount}}))}}}};
                await client.Tool("workspace_stage",Stage(owner),true);
                await review(await client.Tool("workspace_stage",Stage(ns+"Alpha")),revision+1,true);
            }
            Console.WriteLine("IO live actor contracts r24");
            await ReviewPanel(page,false);
            await Click("#find-placement");
            await page.Fill(El(".find-placement input"),"actor");
            string use=".find-placement [data-finder-call='"+other+"']";
            await page.Wait(El(use));await Click(use);
            await page.Wait(In("document.activeElement?.dataset.inputPin==='actor'"));
            await FlowPointer(page,In("document.activeElement"),"actor input");
            const string editor="dialog[data-call-port=actor]";
            await page.Wait(El(editor+" select")+"?.value==="+J(ns+"Alpha"));
            await page.Fill(El(editor+" select"),ns+"Beta");
            await Click(editor+" button:last-child");
            string actionField=Page.State(other,"Action");
            await page.Wait(In(actionField+".dirty"));
            var pending=(await Spec())["controls"]!.AsArray().Single(c=>c!["id"].S()==other)!;
            That(pending["binding"]!["arguments"]![0]!["supplier"].S()==ns+"Alpha","Private supplier exposed");
            await FlowPointer(page,In(actionField+".save"),"confirm receiver");
            await page.Wait(model+".info.revision===25");
            That(Frames(store).Last().Commit["WorkerOrigin"]==null,"Owner reviewed self");
            before=await build();
            var choices=(await List())["io"]!["captions"]!["spoken"]!;
            That(choices["speakers"]!.AsArray().Any(item=>item!["typeId"].S()==owner&&item["variableName"].S()=="actor"),"Missing speaker");
            if((await page.Eval(El("#finder")+".hidden"))!.GetValue<bool>())await Click("#finder-toggle");
            await Click("#finder-areas [data-area=io]");await Open(sound,"Signal");
            await page.Fill(El(standard+"[data-caption-part=typeId]"),owner);
            await page.Wait(El(standard+"[data-caption-part=variableName]")+".readOnly");
            await page.Fill(El(standard+"[data-sound-speaker-sample]"),other);
            await page.Fill(El("[data-sound-seek]"),"0.2");
            await Click("[data-sound-preview-mode=both]");
            await page.Wait(El("[data-caption-preview]")+".textContent==='(Click) · Actor: Start21'");
            await page.Capture(Path.Combine(tools.Evidence,"io-actor.png"));
            await Click("#layout-save");await page.Wait(model+".info.revision===26");
            await Click("#layout-close");
        }
        That(before.Length>0&&before.SequenceEqual(await build()),"IO data changed binary");
        Console.WriteLine("IO grouped rename and volume Undo, remapped two screens, unchanged DLLs "+before.Length);
    }

    async Task PlayIO(Page game,Func<int,string,Task> verify,bool actors)
    {
        await game.Wait("runOutput.audioAvailable&&!document.getElementById('listen').disabled");
        await game.PointerClick("document.getElementById('listen')");
        await game.Wait("runOutput.context?.state==='running'&&!!runOutput.audioCursor&&document.activeElement===canvas");
        if(!actors)await CheckPlayerFrames(game,true);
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
        await game.KeyPress("a","KeyA",65);await verify(1,actors?"[Detail] = 20":"[Detail] = 12");
        await game.Wait("runOutput.tapImage?.sha256!=="+J(image)+"&&!job.frame.inputPending&&runOutput.tapSend&&document.activeElement===canvas&&pulses.flat().length>=3600");
        const string output="document.getElementById('run-captions')",mode="document.getElementById('run-caption-mode')";
        await game.Wait(output+".textContent==="+J(actors?"(Click) · Actor: Start3":"(Click) · Charge: Start3"));
        await game.Fill(mode,"standard");await game.Wait(output+".textContent==="+J(actors?"Actor: Start3":"Charge: Start3"));
        await game.Fill(mode,"both");
        await game.Wait(output+".textContent==='(Click)'&&runOutput.captionBlocks.length>0");
        await game.Wait(output+".hidden&&runOutput.captionBlocks.length===0&&pulses.flat().length>=32000");
        That((await game.Eval("pulses.flat().length===32000&&pulses.flat().every((x,i)=>x===((i+800)%43===0?1200:0))"))!.GetValue<bool>(),"Wrong trimmed PCM");
        // The caption selector changes the available height. Aim inside the displayed image, excluding letterboxing.
        var rect=await game.Eval("surfaceFit(canvas)");
        await game.PointerClickAt(rect!["left"].D()+rect["width"].D()*100/640,rect["top"].D()+rect["height"].D()*112/360);
        await game.Wait("job.frame.inputAck===2");
        if(actors){
            await verify(2,"[Station] = 26");
            await game.Wait(output+".textContent==='(Click) · Actor: Start21'");
            await game.PointerClick("document.getElementById('listen')");
            await game.Wait("!runOutput.context&&runOutput.captionBlocks.length===0&&"+output+".hidden");
            Console.WriteLine("IO Alpha 17+3=20 Beta 5+21=26 declaration 91, Actor: Start3 / Actor: Start21");
            return;
        }
        await game.Wait(output+".textContent==='(Click) · Return: Start21'&&pulses.flat().length>32000");
        Console.WriteLine("IO 9 intervals, per-call Charge: Start3 / Return: Start21");
        await game.Fill(mode,"off");await game.Wait(output+".hidden");
        await game.Fill(mode,"closed");await game.Wait(output+".textContent==='(Click)'");
        await game.KeyPress("a","KeyA",65);
        await verify(3,"cancel-requested");
        await verify(3,"[Station] = 7");
        await game.Wait("runOutput.captionBlocks.length===0&&"+output+".hidden");
        That((await game.Eval("pulses.flat().length<64000"))!.GetValue<bool>(),"Canceled clip played to completion");
        Console.WriteLine("IO canceled the running call, cleared the clip and preserved the previous state");
        await game.PointerClick("document.getElementById('listen')");
        await game.Wait("!runOutput.context&&runOutput.captionBlocks.length===0&&"+output+".hidden");
        Console.WriteLine("IO trimmed 32000 frames at half gain, both tracks, mode, end and stop");
    }
}
