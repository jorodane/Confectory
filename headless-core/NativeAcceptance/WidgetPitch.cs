using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task WidgetPitch()
    {
        const int revisionCount=6;
        const string ns="Sample.Screens::",model="editors.get('screens')",frame="document.querySelector('iframe[data-project=screens]')";
        string source=Path.Combine(tools.Root,"pitch"),store=source+"-store",config=source+"-home.json";
        string sample=CopyWidgetProject(source);
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Clip",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string Inside(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string C(string css)=>Inside(Q(css));
        string Field(string name,string key)=>C($"[data-layout-properties='{ns+name}'] [data-layout-field='{key}']");
        string A(string field)=>Field("Primary",field);
        string B(string field)=>Field("Secondary",field);
        async Task Open(Page p,string hostToken){
            await p.Fill(Q("#home-token"),hostToken);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click(Q("#project-list [data-open-project=screens]"));
            await p.Wait(model+"?.ready===true");await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
        }
        async Task Layout(Page p){
            foreach(var name in new[]{"Primary","Secondary","Left","Right"}){
                await p.Fill(C("#catalog-search"),ns+name);
                var select=C($"[data-select-id='{ns+name}']");
                await p.Wait(select+"!=null");
                if(!(await p.Eval(select+".checked"))!.GetValue<bool>())await p.Click(select);
            }
            await p.Fill(C("#catalog-search"),"");
            await p.Click(C("#layout-open"));
            await p.Wait(Inside("!layoutState.loading&&layoutState.waves.length===4")+"&&"+A("PlaybackRate")+"&&"+B("PitchSemitones"));
        }
        Task Listen(Page p,string name)=>Press(p,C("[data-wave-preview='"+ns+name+"']"));
        async Task Press(Page p,string button){
            await p.Wait(button+"&&!"+button+".disabled");
            var pos=await p.Eval("(()=>{const f="+frame+",b="+button+";b.scrollIntoView({block:'center'});const r=b.getBoundingClientRect(),a=f.getBoundingClientRect();return [a.x+f.clientLeft+r.x+r.width/2,a.y+f.clientTop+r.y+r.height/2]})()");
            await p.PointerClickAt(pos![0].D(),pos[1].D());
        }
        string Hash(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        string Digest(int[] values)=>Hash(values.SelectMany(n=>new[]{(byte)n,(byte)(n>>8)}).ToArray());
        const string capture="""
            (()=>{
              window.audioLog=[];window.stoppedSources=new Set();
              const stop=AudioBufferSourceNode.prototype.stop;
              AudioBufferSourceNode.prototype.stop=function(...args){stoppedSources.add(this);return stop.apply(this,args)};
              const start=AudioBufferSourceNode.prototype.start;
              AudioBufferSourceNode.prototype.start=function(...args){
                const b=this.buffer;
                if(b.sampleRate!==16000||b.numberOfChannels!==1)throw Error('Unexpected format');
                audioLog.push({when:args[0]??0,offset:args[1]??0,loop:this.loop,seconds:b.duration,samples:Array.from(b.getChannelData(0),x=>x*32768),node:this});
                return start.apply(this,args)
              }
            })()
            """;
        // A one-second 400 Hz region. The loud guard samples before and
        // after it must never contribute, including the shifted loop seam.
        var wave=new byte[44+80000*2];
        File.ReadAllBytes(Path.Combine(sample,"sounds","bell.wav")).AsSpan(0,44).CopyTo(wave);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4),wave.Length-8);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(40),wave.Length-44);
        for(int i=0;i<80000;i++)BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(44+i*2),
            i is >=4000 and <20000?(short)Math.Round(12000*Math.Sin(Math.PI*(i%40)/20)):(short)27000);
        // Same basename and pitch, reversed polarity. Sample equality proves the chosen ID.
        var variant=wave.ToArray();
        for(int i=44;i<variant.Length;i+=2)
            BinaryPrimitives.WriteInt16LittleEndian(variant.AsSpan(i),(short)-BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(i)));
        byte[] Short(int frames){
            var data=wave[..(44+frames*2)];
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4),data.Length-8);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(40),data.Length-44);
            return data;
        }
        string replacement="";
        var clips=new List<object>();
        var navigation=new List<object>();
        var waveform=new List<object>();
        string savedCue="";
        string Wave(string name="Primary")=>Transport("canvas[data-sound-waveform]",name);
        string Zoom(string name="Primary")=>Transport("[data-sound-zoom]",name);
        string CueButton(string name="Primary")=>Transport("[data-sound-add-caption]",name);
        string Option(string lane)=>C("dialog[open] [data-sound-add-track="+lane+"]");
        string Popup(string selector="")=>C("[data-sound-caption-editor]:popover-open "+selector);
        string Part(string part)=>Popup("[data-caption-part="+part+"]");
        string Cancel()=>C("dialog[open] [data-sound-add-cancel]");
        async Task Peaks(Page page,string name,int zoom){
            await page.Wait(Wave(name)+"?.dataset.ready==='true'&&"+Wave(name)+".width==="+720*zoom);
            var heights=await page.Eval("(()=>{const c="+Wave(name)+",ctx=c.getContext('2d');return [.15,.7,2].map(t=>{const data=ctx.getImageData(Math.floor(t*c.width/15)*3,0,1,c.height).data;return Array.from(data).filter((x,i)=>i%4===2&&x>100).length})})()");
            That(heights![0].I()==48&&heights[1].I()==21&&heights[2].I()==48,"Unexpected source peaks "+heights);
            waveform.Add(new{name,zoom,heights});
        }
        string Transport(string selector,string name="Primary")=>C($"[data-layout-properties='{ns+name}'] "+selector);
        string Slider(string name="Primary")=>Transport("[data-sound-seek]",name);
        string Caption(string name="Primary")=>Transport("[data-caption-preview]",name);
        string Nav(string step)=>Transport($"[data-sound-nav='{step}']");
        async Task At(Page page,string action,double expected,string text,string name="Primary"){
            await page.Wait(Inside("!wavePreview")+"&&Math.abs("+Slider(name)+".valueAsNumber-"+J(expected)+")<1e-7&&"+Caption(name)+".textContent==="+J(text));
            navigation.Add(new{action,seconds=(await page.Eval(Slider(name)+".valueAsNumber")).D(),caption=text});
        }
        var captured=new Dictionary<string,int[]>();
        int[] Samples(JsonNode? array)=>array!.AsArray().Select(n=>n!.GetValue<int>()).ToArray();
        void Measure(string name,int[] data,int frames,int hz){
            That(data.Length==frames&&data.All(n=>Math.Abs(n)<=12000),name+" length or guard samples: "+data.Length);
            var crossings=Enumerable.Range(1,data.Length-1).Where(i=>data[i-1]<=0&&data[i]>0).ToArray();
            That(crossings.Length>2,name+" silent output");
            double measured=16000d*(crossings.Length-1)/(crossings[^1]-crossings[0]);
            That(Math.Abs(measured-hz)<2,name+" measured Hz "+measured);
            captured[name]=data;
            clips.Add(new{name,frames,seconds=frames/16000d,measured,hash=Digest(data)});
        }
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage(host.Url)){
            await Open(p,host.Token);
            string path=Path.Combine(tools.Root,"interval.wav");HostTools.WriteFixture(path,wave);
            await p.DropFinderFiles("screens",0,path);
            await p.Wait(Q("#resource-local-wave")+".paused&&Math.abs("+Q("#resource-local-wave")+".duration-5)<.001&&!"+Q("#resource-import")+".disabled");
            That((await p.Eval(model+".resources.revision===0&&"+model+".resourceDraft.parent===null"))!.GetValue<bool>()&&Frames(store).Count==0,"WAV drop implicitly saved");
            Console.WriteLine("PASS Finder WAV: five-second local paused preview, no implicit storage or edit");
            var id=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(Q("#resource-import"));
            await p.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
            string asset=J(new{id,hash=Hash(wave)});
            async Task<string> Import(string filename,byte[] bytes,int rev){
                string folder=Path.Combine(tools.Root,"wave-selection");Directory.CreateDirectory(folder);
                string input=Path.Combine(folder,filename);HostTools.WriteFixture(input,bytes);
                await p.ChooseFile("#resource-file",input);await p.Wait(model+".resourceDraft!=null");
                string key=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(Q("#resource-import"));
                await p.Wait(model+".resources.revision==="+rev+"&&"+model+".resourceDraft===null");
                return key;
            }
            var malformed=Short(1000);BinaryPrimitives.WriteInt32LittleEndian(malformed.AsSpan(24),44100);
            string bad=await Import("invalid.wav",malformed,2);
            string tiny=await Import("tiny.wav",Short(4000),3);
            string partial=await Import("tail.wav",Short(12000),4);
            await p.Fill(Q("#resource-layout-name"),"Variants");await p.Click(Q("#resource-new-folder"));await p.Click(Q("#resource-layout-confirm"));
            await p.Wait(model+".resources.revision===5&&!"+model+".resourceSending");
            await p.Fill(Q("#resource-folder"),(await p.Eval(model+".resources.folders[0].id")).S());
            string other=await Import("interval.wav",variant,6);
            replacement=J(new{id=other,hash=Hash(variant)});
            await p.Click(Q("#resource-close"));await Layout(p);
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            async Task Arrange(){
                foreach(string name in new[]{"Primary","Secondary"}){
                    string F(string key)=>Field(name,key);
                    string Track(string child)=>C($"[data-layout-properties='{ns+name}'] [data-caption-track='StandardCaptions'] "+child);
                    await p.Fill(F("Sound"),asset);
                    await p.Wait("!"+F("PlaybackRate")+".disabled");
                    if(name=="Primary"){
                        await p.Fill(F("PlaybackRate"),"0.25");await p.Wait(C("#layout-save")+".disabled");
                        await p.Fill(F("PlaybackRate"),"2");await p.Click(F("Loop"));
                    }else await p.Fill(F("PitchSemitones"),"12");
                    await p.Fill(F("TrimStartSample"),"0.25");await p.Fill(F("TrimEndSample"),"1.25");
                    // Applying the same asset and cut after Undo can recover a private cursor.
                    await p.Wait(Wave(name)+"?.dataset.ready==='true'&&"+Inside("!layoutState.scheduled"));
                    await p.Click(Transport("[data-sound-nav=start]",name));
                    await p.Wait(Slider(name)+".valueAsNumber===0.25");
                    await p.Fill(Slider(name),"0.5");
                    var dirty=await p.Eval(Inside("layoutDirty().length"));
                    await p.Click(CueButton(name));await p.Click(Cancel());
                    await p.Wait(Track("select")+".value==='none'&&"+Inside("layoutDirty().length")+"==="+dirty!.I());
                    await p.Click(CueButton(name));
                    That((await p.Eval(Option("standard")+".parentNode.textContent.includes('1.25초까지')"))!.GetValue<bool>(),"Incorrect range "+await p.Eval(C("dialog[open][data-sound-add-menu]")+".textContent"));
                    await p.Click(Option("standard"));
                    That((await p.Eval("!"+Option("standard")))!.GetValue<bool>(),"Add failed "+await p.Eval(C("dialog[open][data-sound-add-menu]")+"?.textContent"));
                    await p.Wait(Track("[data-caption-part=start]")+"?.value==='0.5'&&"+Track("[data-caption-part=end]")+".value==='1.25'");
                    await p.Wait(Popup()+"?.dataset.soundCaptionEditor==='standard'&&"+Part("start")+".value==='0.5'");
                    await p.Fill(Part("end"),"1");await p.Fill(Part("text"),name);
                    await p.Wait(Track("[data-caption-part=text]")+".value==="+J(name)+"&&"+Track("[data-caption-part=end]")+".value==='1'");
                    await p.Click(Popup("[data-sound-caption-close]"));
                    if(name=="Secondary"){
                        await p.Fill(Slider(name),"1");
                        // Blur/change and the next menu click can occur before requestAnimationFrame.
                        await p.Eval("(()=>{const text="+Track("[data-caption-part=text]")+";text.value='Secondary edited';text.dispatchEvent(new Event('change',{bubbles:true}));"+CueButton(name)+".click()})()");
                        await p.Click(Option("closed"));
                        await p.Wait(Track("[data-caption-part=text]")+".value==='Secondary edited'&&!"+Option("closed"));
                        await p.Wait(Popup()+"?.dataset.soundCaptionEditor==='closed'&&"+Part("start")+".value==='1'");
                        savedCue=(await p.Eval(Popup("[data-sound-caption]")+".dataset.soundCaption")).S();
                        That(Guid.TryParse(savedCue,out _),"New cue has no stable ID");
                        await p.Fill(Part("text"),"Tail");await p.Click(Popup("[data-sound-caption-close]"));
                        await p.Fill(Track("[data-caption-part=text]"),name);
                        var text=Transport("[data-caption-track=ClosedCaptions] [data-caption-part=text]",name);
                        await p.Wait(text+"?.value==='Tail'");
                        await p.Wait(Transport("[data-sound-cue-lane=closed] button",name)+"?.textContent==='Tail'");
                        await At(p,"closed in",1,"(Tail)",name);
                    }
                    await p.Click(Transport("[data-sound-nav=start]",name));
                }
                await p.Wait(Inside("layoutDirty().length===10&&!$('layout-save').disabled"));
            }
            await Arrange();await p.Click(C("#layout-close"));await Layout(p);
            await p.Wait(A("PlaybackRate")+".value==='2'&&"+B("PitchSemitones")+".value==='12'");
            await Peaks(p,"Primary",1);await Peaks(p,"Secondary",1);
            await Press(p,Wave());await p.Wait("Math.abs("+Slider()+".valueAsNumber-2.5)<.05");
            await p.Fill(Slider(),"0.75");await p.Fill(Zoom(),"4");await Peaks(p,"Primary",4);
            const string geometry="""
                (c=>{
                  const t=c.parentNode,b=t.querySelector('[data-sound-cue-block]'),h=t.querySelector('[data-sound-head]'),r=c.getBoundingClientRect();
                  const v=t.parentNode.getBoundingClientRect(),q=b.getBoundingClientRect();
                  return [(q.left-r.left)*5/r.width,q.width*5/r.width,parseFloat(h.style.left)/20,v.width/r.width];
                })
                """;
            var alignment=await p.Eval(geometry+"("+Wave()+")");
            That(Math.Abs(alignment![0].D()-.5)<.001&&Math.Abs(alignment[1].D()-.5)<.001&&
                Math.Abs(alignment[2].D()-.75)<.001&&Math.Abs(alignment[3].D()-.25)<.001,"Zoom alignment "+alignment);
            var hit=await p.Eval("(()=>{const f="+frame+",c="+Wave()+";c.parentNode.parentNode.scrollIntoView({block:'center'});const r=c.getBoundingClientRect(),a=f.getBoundingClientRect();return [a.x+f.clientLeft+r.x+r.width*.16,a.y+f.clientTop+r.y+r.height/2]})()");
            await p.PointerClickAt(hit![0].D(),hit[1].D());await p.Wait("Math.abs("+Slider()+".valueAsNumber-.8)<.02");
            waveform.Add(new{alignment,click=(await p.Eval(Slider()+".valueAsNumber")).D()});
            foreach(var (at,standard,closed) in new[]{("0.8",false,true),("0.495",false,true),("0.3",true,true),("1.25",false,false),("0",false,false)}){
                await p.Fill(Slider(),at);await p.Click(CueButton());
                await p.Wait(Option("standard")+".disabled!=="+J(standard)+"&&"+Option("closed")+".disabled!=="+J(closed));
                if(at=="0.3")That((await p.Eval(Option("standard")+".parentNode.textContent.includes('0.5초까지')"))!.GetValue<bool>(),"Next cue limit");
                await p.Click(Cancel());
                waveform.Add(new{at,standard,closed});
            }
            await p.Click(Nav("start"));
            await p.Eval(Inside(capture));
            await Listen(p,"Primary");await p.Wait(Inside("audioLog[0]?.loop&&wavePreview?.output?.textContent==='Primary'"));
            Measure("preview-speed",Samples(await p.Eval(Inside("audioLog[0].samples"))),8000,400);
            await Listen(p,"Secondary");await p.Wait(Inside("audioLog[0].node.context.state==='closed'&&wavePreview?.output?.textContent==='Secondary'"));
            Measure("preview-pitch",Samples(await p.Eval(Inside("audioLog[1].samples"))),16000,800);
            await p.Wait(Inside("wavePreview===null"));
            await At(p,"one-shot end",1.25,"자막 없음","Secondary");
            await p.Click(Nav("start"));await At(p,"trim start",.25,"자막 없음");
            await Press(p,Slider());
            await p.Wait("Math.abs("+Slider()+".valueAsNumber-2.5)<.1");
            navigation.Add(new{action="pointer midpoint",seconds=(await p.Eval(Slider()+".valueAsNumber")).D()});
            await p.Fill(Slider(),"0.63");await At(p,"seek",.63,"Primary");
            await p.Click(Nav("1"));await At(p,"+1",19d/30,"Primary");
            await p.Click(Nav("-1"));await At(p,"-1",18d/30,"Primary");
            await p.Click(Nav("-10"));await At(p,"-10",8d/30,"자막 없음");
            await p.Click(Nav("10"));await At(p,"+10",18d/30,"Primary");
            await p.Fill(Slider(),"1");await At(p,"cue end",1,"자막 없음");
            await p.Click(Transport("[data-sound-cue-seek]"));await At(p,"cue start",.5,"Primary");
            await p.Click(Nav("end"));await At(p,"trim end",1.25,"자막 없음");
            await p.Click(Nav("10"));await At(p,"outside cut",47d/30,"자막 없음");
            await p.Fill(Slider(),"5");await p.Click(Nav("1"));await At(p,"EOF",5,"자막 없음");
            await p.Fill(Slider(),"0");await p.Click(Nav("-1"));await At(p,"lower bound",0,"자막 없음");
            await p.Fill(Slider(),"1.246");await Listen(p,"Primary");
            await p.Wait(Inside("audioLog[2]?.offset===0&&audioLog[2].loop&&wavePreview?.output?.textContent==='Primary'"));
            await Listen(p,"Primary");
            await p.Wait(Inside("!wavePreview&&audioLog[2].node.context.state==='closed'"));
            var paused=(await p.Eval(Slider()+".valueAsNumber")).D();
            That(paused>=.25&&paused<1.25,"Paused position outside source cut");
            await Task.Delay(120);
            await At(p,"pause",paused,paused>=.5&&paused<1?"Primary":"자막 없음");
            await Listen(p,"Primary");await p.Wait(Inside("audioLog.length===4&&wavePreview?.source"));
            double expectedOffset=paused>=1.245?0:Math.Ceiling((paused-.25)*8000-1e-8)/16000;
            double resumed=(await p.Eval(Inside("audioLog[3].offset"))).D();
            That(Math.Abs(resumed-expectedOffset)<1e-8,"Resume did not translate paused source time to output samples");
            await p.Fill(Slider(),"0.75");
            await p.Wait(Inside("audioLog[4]?.offset===.25&&stoppedSources.has(audioLog[3].node)&&wavePreview?.output?.textContent==='Primary'"));
            await p.Wait(Inside("wavePreview?.output?.textContent==='자막 없음'"));
            await p.Wait(Inside("wavePreview?.output?.textContent==='Primary'&&audioLog.length===5"));
            await p.Wait("(()=>{const h="+Transport("[data-sound-head]")+",s="+Slider()+";return Math.abs(parseFloat(h.style.left)/20-s.valueAsNumber)<1e-6&&s.valueAsNumber>=.5&&s.valueAsNumber<1})()");
            await p.Fill(Slider(),"1.25");
            await p.Wait(Inside("audioLog[5]?.offset===0&&audioLog[5].loop&&stoppedSources.has(audioLog[4].node)"));
            await p.Click(Nav("end"));await At(p,"pause on navigation",1.25,"자막 없음");
            await p.Fill(Slider("Secondary"),"0.75");await Listen(p,"Secondary");
            await p.Wait(Inside("audioLog[6]?.offset===.5&&wavePreview?.output?.textContent==='Secondary'"));
            await p.Fill(Slider("Secondary"),"2");
            await p.Wait(Inside("wavePreview===null"));await At(p,"shifted end",1.25,"자막 없음","Secondary");
            await p.Fill(Slider(),"0.75");await p.Click(C("#layout-close"));await Layout(p);
            await At(p,"reopen draft",.75,"Primary");
            await p.Wait(Inside("layoutDirty().length===10")+"&&"+A("TrimStartSample")+".value==='0.25'&&"+A("TrimEndSample")+".value==='1.25'");
            That(Frames(store).Count==0,"Navigation or preview wrote a draft");
            File.WriteAllText(Path.Combine(tools.Evidence,"widget-seek.json"),J(new{navigation,paused,resumed,expectedOffset,
                nodes=await p.Eval(Inside("audioLog.map(({seconds,offset,loop})=>({seconds,offset,loop}))"))}));
            pass("Source timeline, 30 fps steps and limits, cue start/end and jump, pause, resume, seek during loop and pitch-only offset");
            async Task Save(int n){
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+n+"&&!"+C("#layout-undo")+".disabled");
            }
            await Save(1);await p.Click(C("#layout-undo"));
            await p.Wait(model+".info.revision===2&&"+A("Sound")+".value===''&&"+B("Sound")+".value===''&&!"+A("Loop")+".checked");
            await Arrange();await Save(3);
            That(Frames(store).Count==3&&Frames(store).All(f=>f.Commit["Changes"]!.AsArray().Count==10),"Split sound commit");
            foreach(string property in new[]{"playbackRate","pitchSemitones"}){
                string invalid="(async()=>{const f=documents.get('Sample.Screens::Primary').fields.get('Sound'),v=JSON.parse(f.saved.value);v."+property+"=25;const t=target(f,f.saved.version),r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:JSON.stringify(v)});return false}catch(e){return e.message.includes('위젯')}})()";
                That((await p.Eval(Inside(invalid)))!.GetValue<bool>()&&Frames(store).Count==3,"Accepted invalid "+property);
            }
            if(host.Trace is {} trace){
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Source, compiler or project assembly used during sound Save");
            }
            await p.Fill(Zoom(),"8");await Peaks(p,"Primary",8);
            await p.Fill(Slider(),"0.875");await At(p,"before refresh",.875,"Primary");
            await p.Click(Transport("[data-sound-preview-mode=standard]"));
            await p.Wait(Inside("!layoutDirty().length&&$('layout-save').disabled"));
            await p.Navigate(host.Url);await Open(p,host.Token);await Layout(p);
            await At(p,"after refresh",.875,"Primary");await Peaks(p,"Primary",8);
            await p.Wait(Transport("[data-sound-preview-mode=standard]")+".getAttribute('aria-pressed')==='true'");
            await p.Wait(Inside("!layoutDirty().length&&!wavePreview&&$('layout-save').disabled"));
            That(Frames(store).Count==3,"Refresh changed the journal");

            string trigger=C("[data-widget-wave-source='"+ns+"Secondary']");
            string Dialog(string selector)=>C("dialog[data-wave-source] "+selector);
            string Tile(string key)=>Dialog("[data-source-id='"+key+"']");
            string apply=Dialog("[data-source-apply]"),listen=Dialog("[data-source-listen]"),search=Dialog("input");
            string state=Inside("JSON.stringify(['Loop','Volume','TrimStartSample','TrimEndSample','StandardCaptions','ClosedCaptions'].map(key=>layoutValue('Sample.Screens::Secondary',key)))");
            var baseline=(await p.Eval(state)).S();
            async Task Check(string expected,int revision){
                await p.Wait(B("Sound")+".value==="+J(expected)+"&&"+B("PitchSemitones")+".value==='12'&&"+state+"==="+J(baseline));
                That(Frames(store).Count==revision,"Picker changed another field or revision");
            }
            async Task Pick(string key){
                await p.Click(Tile(key));await p.Wait("!"+listen+".disabled");
            }
            async Task Applied(){
                await p.Click(apply);
                await p.Wait("!"+C("dialog[data-wave-source]")+"&&"+Inside("document.activeElement")+"==="+trigger);
            }
            await p.Eval(Inside(capture));
            string undo=C("[data-sound-undo='"+ns+"Secondary']");
            await p.Click(undo);await p.Wait(C("#layout-status")+".textContent.includes('독립적으로')");
            await Check(asset,3);
            await p.Fill(A("Volume"),"72");await p.Fill(Slider("Secondary"),"0.75");
            await p.Click(trigger);await p.Wait(Tile(id)+"&&"+Tile(other)+"&&!"+Tile(bad)+"&&"+apply+".disabled");
            That((await p.Eval(Inside("call('/api/widget-wave',"+J(new{id=bad,hash=Hash(malformed)})+").then(()=>false,()=>true)")))!.GetValue<bool>(),"Invalid rate decoded");
            await p.Fill(search,"absent-file");await p.Wait(Dialog(".source-options")+".childElementCount===0");
            await p.Fill(search,"interval.wav");
            await p.Wait(Dialog(".source-options")+".childElementCount===2&&"+Tile(id)+".textContent.includes('현재')&&"+Tile(other)+".textContent.includes('Variants')");
            await p.Fill(search,"ＶＡＲＩＡＮＴＳ");
            await p.KeyPress("ArrowDown","ArrowDown",40);await p.Wait(Inside("document.activeElement")+"==="+Tile(other));
            await p.KeyPress("Enter","Enter",13);await p.Wait("!"+apply+".disabled&&"+Inside("audioLog.length===0"));
            await Press(p,listen);
            await p.Wait(Inside("audioLog[0]?.node.context.state==='running'&&audioLog[0].seconds===5&&!audioLog[0].loop&&audioLog[0].samples.length===80000&&audioLog[0].samples[0]===-27000&&audioLog[0].samples[4010]===-12000"));
            await Check(asset,3);await p.Escape();
            await p.Wait(Inside("audioLog[0].node.context.state==='closed'&&stoppedSources.has(audioLog[0].node)")+"&&"+Inside("document.activeElement")+"==="+trigger);
            await At(p,"picker cancel",.75,"Secondary","Secondary");
            await p.Wait(A("Volume")+".value==='72'&&"+Inside("layoutDirty().length===1"));
            Console.WriteLine("WAV_PICKER invalid rate, same name, keyboard, raw 80000 samples at 16000 Hz, Esc, stop, focus, cursor and other draft PASS");
            await p.Click(trigger);await Pick(tiny);
            await p.Wait(apply+".disabled&&"+Dialog("small[role=status]")+".textContent.includes('시작점')");
            await Check(asset,3);await Pick(partial);
            await p.Wait("!"+apply+".disabled&&"+Dialog("small[role=status]")+".textContent.includes('자막 2개')&&"+Dialog("small[role=status]")+".textContent.includes('0.75')");
            await Applied();await Check(J(new{id=partial,hash=Hash(Short(12000))}),3);
            await p.Wait(Inside("soundRegion('Sample.Screens::Secondary').frames===8000")+"&&"+B("TrimEndSample")+".value==='1.25'");
            await Listen(p,"Secondary");await p.Wait(Inside("audioLog[1]?.samples.length===8000&&audioLog[1].seconds===.5"));
            await p.Wait(Inside("wavePreview===null"));
            Console.WriteLine("WAV_PICKER EOF at start blocked, effective .25 to .75 = 8000 frames, stored end 1.25 and both caption lanes unchanged PASS");
            await p.Click(trigger);await Pick(other);await Press(p,listen);
            await p.Wait(Inside("audioLog[2]?.node.context.state==='running'"));
            await p.Click(Dialog("[data-source-cancel]"));await p.Wait(Inside("audioLog[2].node.context.state==='closed'&&stoppedSources.has(audioLog[2].node)"));
            await Check(J(new{id=partial,hash=Hash(Short(12000))}),3);
            await p.Fill(A("Volume"),"100");
            async Task Replace(int n){
                await p.Click(trigger);await p.Fill(search,other);await Pick(other);await Applied();
                await Check(replacement,n-1);
                await p.Wait(Inside("layoutDirty().length===1")+"&&"+A("Sound")+".value==="+J(asset));
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+n+"&&!"+undo+".disabled");
                await Check(replacement,n);
            }
            await Replace(4);await p.Click(undo);await Check(asset,4);
            await p.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===5&&!"+undo+".disabled");
            await Check(asset,5);await Replace(6);
            That(Frames(store).Skip(3).All(f=>f.Commit["Changes"]!.AsArray().Single()!["Target"]!["FieldId"].S()=="Sound"),"Unexpected extra commit");
            await p.Click(Transport("[data-sound-nav=start]","Secondary"));await Listen(p,"Secondary");
            await p.Wait(Inside("audioLog[3]?.samples.length===16000"));
            var changed=Samples(await p.Eval(Inside("audioLog[3].samples")));
            That(!changed.SequenceEqual(captured["preview-pitch"]),"New ID played old samples");
            Measure("preview-pitch",changed,16000,800);
            Console.WriteLine("WAV_PICKER only Secondary.Sound r4 / Undo r5 / r6, replacement preview 16000 samples at +12 PASS");
            await p.Click(trigger);await Pick(id);await Press(p,listen);
            await p.Wait(Inside("audioLog[4]?.node.context.state==='running'&&audioLog[3].node.context.state==='closed'"));
            await p.Eval(Inside("call('/api/disconnect',{})"));
            await p.Wait(Inside("!connected&&!sourceDialog&&audioLog[4].node.context.state==='closed'&&stoppedSources.has(audioLog[4].node)"));
            That(Frames(store).Count==6,"Session loss changed the journal");
            Console.WriteLine("WAV_PICKER session lost while auditioning, context closed without extra revision PASS");
        }
        pass("Home WAV preview, source trim, independent speed and pitch, duration guard, invalid settings, ten-field Save and group Undo");
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await browser.NewPage(host.Url)){
            await Open(p,host.Token);await Layout(p);
            await p.Wait(A("PlaybackRate")+".value==='2'&&"+B("PitchSemitones")+".value==='12'&&"+A("Loop")+".checked");
            await p.Wait(B("Sound")+".value==="+J(replacement)+"&&"+B("TrimEndSample")+".value==='1.25'");
            await At(p,"new context",.25,"자막 없음");
            await p.Click(Transport("[data-sound-cue-lane=closed] button","Secondary"));
            await p.Wait(Popup("[data-sound-caption]")+".dataset.soundCaption==="+J(savedCue)+"&&"+Part("text")+"?.value==='Tail'&&"+Part("start")+".value==='1'&&"+Part("end")+".value==='1.25'");
            await p.Click(Popup("[data-sound-caption-close]"));
            await p.Wait(Inside("layoutDirty().length===0"));
            await p.Fill(Slider(),"0.9");await At(p,"editor only",.9,"Primary");
            await p.Fill(B("PitchSemitones"),"-12");await p.Wait(Inside("layoutDirty().length===1"));
            await Peaks(p,"Secondary",1);
            await p.Click(C("#layout-close"));
            async Task<string> Job(bool play){
                if(play)await p.PointerClick(Q("#run"));else await p.Click(Q("#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["playerWindow"]!.GetValue<bool>()==play&&review["revision"].I()==revisionCount,"Wrong phase snapshot");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=play?"running":"completed";
                await p.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()==state,"Widget job failed "+host.FailureReason(id));
                return job;
            }
            await Job(false);
            string playerJob=await Job(true);
            string? target=null;
            for(int i=0;i<100&&target is null;i++){
                var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
                target=targets.SingleOrDefault(row=>row!["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                    row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
                if(target is null)await Task.Delay(100);
            }
            That(target is not null,"No separate Play window");
            var session=(await browser.Send("Target.attachToTarget",new{targetId=target,flatten=true}))["sessionId"].S();
            await using var game=new Page(browser,session,null);
            await browser.Send("Page.bringToFront",session:session);
            await game.Wait("!window.opener&&runOutput?.surfaceCursor&&job.frame.inputEnabled&&!listen.disabled",45);
            await game.Eval(capture);
            await game.Eval("""
                (()=>{
                  window.plays=[];window.pitchCaptions=[];
                  new MutationObserver(()=>{
                    if(pitchCaptions.length<128)pitchCaptions.push([runOutput?.context?.currentTime,$('run-captions').textContent]);
                  }).observe($('run-captions'),{childList:true,subtree:true});
                  const original=consumeRunAudio;
                  consumeRunAudio=async function(state,packet,generation){
                    if(packet.chunks?.some(c=>c.replace)){audioLog=[];plays.push(packet.captions)}
                    await original(state,packet,generation);
                  };
                })()
                """);
            await game.PointerClick(Q("#listen"));
            await game.Wait("runOutput.context?.state==='running'&&!!runOutput.audioCursor&&document.activeElement===canvas");
            await game.KeyPress("Enter","Enter",13);
            await game.Wait("plays.length===1&&$('run-captions').textContent==='Primary'");
            await game.Wait("audioLog.reduce((n,b)=>n+b.samples.length,0)>=16000");
            var loop=Samples(await game.Eval("audioLog.flatMap(b=>b.samples).slice(0,16000)"));
            Measure("play-speed",loop[..8000],8000,400);
            That(loop[..8000].SequenceEqual(loop[8000..]),"Different second cycle");
            await game.KeyPress(" ","Space",32);
            try{
                await game.Wait("plays.length===2&&$('run-captions').textContent==='Secondary'");
                await game.Wait("$('run-captions').textContent==='(Tail)'");
            }finally{
                Console.WriteLine("PITCH_CAPTIONS "+await game.Eval("JSON.stringify({plays,pitchCaptions,mode:$('run-caption-mode').value,focus:document.activeElement?.id})"));
            }
            await game.Wait("audioLog.reduce((n,b)=>n+b.samples.length,0)>=16000&&runOutput.sources.size===0&&$('run-captions').hidden");
            Measure("play-pitch",Samples(await game.Eval("audioLog.flatMap(b=>b.samples)")),16000,800);
            var plays=(await game.Eval("plays"))!.AsArray();
            foreach(string effect in new[]{"speed","pitch"}){
                var data=captured["play-"+effect];int n=data.Length;
                var block=plays[effect=="speed"?0:1]!;
                var lines=block["lines"]!.AsArray();
                var line=lines.Single(l=>l!["track"].S()=="standard")!;
                That(lines.Count==(effect=="speed"?1:2),"Extra lines");
                if(effect=="pitch"){
                    var tail=lines.Single(l=>l!["track"].S()=="closed")!;
                    That(tail["start"].I()==12000&&tail["end"].I()==16000,"Wrong closed caption clock");
                }
                That(block["frames"].I()==n&&line["start"].I()==n/4&&line["end"].I()==3*n/4,"Wrong caption clock");
                That(data.SequenceEqual(captured["preview-"+effect]),"Native/preview PCM mismatch "+effect);
            }
            That((await p.Eval("!runOutput&&"+playerJob+".frame===null"))!.GetValue<bool>(),"Editor relayed game audio");
            await browser.Send("Target.closeTarget",new{targetId=target});await p.Wait(playerJob+".state==='completed'",35);
            await p.Click(C("#layout-open"));await p.Wait(Inside("!layoutState.loading&&layoutDirty().length===1")+"&&"+B("PitchSemitones")+".value==='-12'");
            That(Frames(store).Count==revisionCount,"Play saved a private pitch");
            File.WriteAllText(Path.Combine(tools.Evidence,"widget-pitch.json"),J(new{clips,plays,waveform,savedCue,navigation,sourceHash=Hash(wave),replacementHash=Hash(variant)}));
        }
        Same(source,original);
        pass("Restart, approved Build and separate Play, 2x at 400 Hz vs +12 at 800 Hz, exact preview PCM, loop, switch and source captions");
    }
}
