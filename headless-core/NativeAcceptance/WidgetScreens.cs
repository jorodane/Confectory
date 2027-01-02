using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    string CopyWidgetProject(string source)
    {
        string sample=Path.Combine(tools.Repo,"examples","widget-screens");
        void Copy(string from,string dest)
        {
            Directory.CreateDirectory(dest);
            foreach(string path in Directory.GetFiles(from).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"||Path.GetFileName(path)=="pack.cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
        }
        Copy(sample,source);
        foreach(string pack in new[]{"ui-order","window-placement","base-ui","runtime-base","render-authoring","run-surface","frame-control","run-audio","language"})
            Copy(Path.Combine(tools.Repo,"packs",pack),Path.Combine(source,"packs",pack));
        Copy(Path.Combine(tools.Repo,"targets","dotnet"),Path.Combine(source,"dotnet"));
        Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../packs/","packs/").Replace("../../targets/dotnet/","dotnet/"));
        return sample;
    }

    public async Task WidgetScreens()
    {
        const string ns="Sample.Screens::",slot="screens",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"widgets"),store=source+"-store",config=source+"-home.json";
        string sample=CopyWidgetProject(source);
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id=slot,label="Widget screens",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        string path=source+"-red.png";HostTools.WriteFixture(path,PicturePng(255,0,0));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Field(string name,string field)=>C($"[data-layout-properties='{ns+name}'] [data-layout-field='{field}']");
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click(Q("#project-list [data-open-project=screens]"));
            await p.Wait(model+"?.ready===true");await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");return p;
        }
        async Task Preview(Page p)
        {
            await BrowseLayout(p,C,ns,"Start","Back","Compact","Primary","Secondary","Left","Right","Inset");
            await p.Wait(Inside("layoutState.screens.length===2&&!layoutState.loading&&layoutState.ids.size===9"));
        }
        async Task Change(Page p,string image)
        {
            await p.Fill(Field("Start","Name")," Ｂａｃｋ ");
            await p.Wait(C("#layout-canvas")+".dataset.invalid!=='0'&&"+C("#layout-save")+".disabled");
            await p.Fill(Field("Start","Name"),"Play");
            await p.Fill(Field("Start","Panel"),ns+"Right");
            await p.Fill(Field("Start","Order"),"3");
            await p.Fill(Field("Right","ParentId"),"1");
            await p.Fill(Field("Inset","ParentId"),"2");
            await p.Fill(Field("Inset","Order"),"2");
            await p.Wait(Field("Left","ParentId")+".querySelector('option[value=\"3\"]').disabled");
            await p.Fill(Field("Left","AnchorMaxX"),"100");
            await p.Fill(Field("Left","MarginLeft"),"8");
            await p.Fill(Field("Left","MarginRight"),"8");
            await p.Fill(Field("Right","AnchorX"),"50");
            await p.Fill(Field("Right","AnchorMaxX"),"100");
            await p.Fill(Field("Start","X"),"-22");
            await p.Fill(Field("Start","AnchorY"),"0");
            await p.Fill(Field("Start","AnchorMaxY"),"100");
            await p.Fill(Field("Start","MarginTop"),"25");
            await p.Fill(Field("Start","MarginBottom"),"25");
            await p.Fill(Field("Back","AnchorX"),"0");
            await p.Fill(Field("Back","AnchorMaxX"),"100");
            await p.Fill(Field("Back","MarginLeft"),"51");
            await p.Fill(Field("Back","MarginRight"),"51");
            await p.Fill(Field("Start","Width"),"60");
            await p.Fill(Field("Start","AnchorX"),"100");
            await p.Fill(Field("Start","PivotX"),"100");
            await p.Fill(Field("Compact","Width"),"320");
            await PickWidgetSource(p,Field("Start","Image"),image);
            await p.Wait(Inside("layoutDirty().length===25&&!$('layout-save').disabled"));
        }
        string widget=Q("[data-layout-id='Sample.Screens::Start']");
        async Task CheckPreview(Page p)
        {
            async Task Size(string preset,int width){
                await p.Fill(C("#layout-screen"),ns+preset);
                // The non-interactive anchor overlay can follow the last widget.
                // No other sibling may cover Start or change its hit priority.
                await p.Wait(Inside("(()=>{const start="+widget+",right=start?.parentNode,left=right?.parentNode,back="+Q("[data-layout-id='Sample.Screens::Back']")+
                    ";return $('layout-canvas').style.width==='"+width+"px'&&start?.querySelector('img')?.naturalWidth>0&&right?.dataset.layoutId==='Sample.Screens::Right'&&left?.dataset.layoutId==='Sample.Screens::Left'&&left.style.width==='"+(width-16)+"px'&&right.style.width==='"+(width/2-8)+"px'&&start.style.left==='"+(width/2-90)+"px'&&start.style.height==='50px'&&back.style.width==='"+(width/2-110)+"px'&&"+
                    "(right.lastElementChild===start||start.nextElementSibling===right.lastElementChild&&right.lastElementChild.matches('svg.layout-references[aria-hidden=true]')&&getComputedStyle(right.lastElementChild).pointerEvents==='none')&&start.previousElementSibling.dataset.layoutId==='Sample.Screens::Inset'&&back.nextElementSibling===start.previousElementSibling})()"));
            }
            await Size("Compact",320);
            await Size("Wide",480);
        }
        string image="",asset="",built="",first="",second="",unused="";
        byte[] Wave(string name)=>File.ReadAllBytes(Path.Combine(sample,"sounds",name+".wav"));
        byte[] Expected(string name,int volume){
            byte[] pcm=Wave(name)[44..];
            for(int i=0;i<pcm.Length;i+=2){
                int sampleValue=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(i,2));
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i,2),(short)(sampleValue*volume/100));
            }
            return pcm;
        }
        string Hash(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        string Sound(string id,string name)=>J(new{id,hash=Hash(Wave(name))});
        async Task Bind(Page p)
        {
            string dialog="[data-press-dialog]",capture="[data-press-capture='Sample.Screens::Primary']";
            await p.Click(C(capture));await p.KeyPress("a","KeyA",65);await p.Click(C(dialog+" button:last-child"));
            await p.Wait(Field("Primary","KeyCode")+".value==='Enter'");
            await p.Click(C(capture));await p.KeyPress(" ","Space",32);await p.Wait(C(dialog+" button")+".disabled&&"+C(dialog+" p")+".textContent.includes('이미')");
            await p.KeyPress("a","KeyA",65);await p.Click(C(dialog+" button"));
            await PickWidgetSource(p,Field("Primary","Sound"),Sound(first,"knock"));
            await PickWidgetSource(p,Field("Secondary","Sound"),Sound(second,"bell"));
            await p.Fill(Field("Secondary","Volume"),"50");
            await p.Wait(Inside("layoutDirty().length===4&&!$('layout-save').disabled"));
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");await p.ChooseFile("#resource-file",path);
            await p.Wait(model+".resourceDraft!=null");asset=(await p.Eval(model+".resourceDraft.id")).S();
            await p.Click(Q("#resource-import"));await p.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
            async Task<string> Import(string name,byte[] bytes,int revision){
                string file=Path.Combine(tools.Root,name+".wav");HostTools.WriteFixture(file,bytes);
                await p.ChooseFile("#resource-file",file);await p.Wait(model+".resourceDraft!=null");
                var key=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(Q("#resource-import"));
                await p.Wait(model+".resources.revision==="+revision+"&&"+model+".resourceDraft===null");return key;
            }
            first=await Import("knock",Wave("knock"),2);second=await Import("bell",Wave("bell"),3);
            var bad=Wave("knock");bad[24]=0;unused=await Import("wrong-rate",bad,4);
            await p.Click(Q("#resource-close"));
            await Preview(p);
            await p.Click(Field("Primary","Sound"));
            await p.Wait(Inside("document.querySelectorAll('.picture-source-dialog [data-source-id]').length===2"));
            await p.Click(C(".picture-source-dialog [data-source-cancel]"));
            image=await ManagedPicture(p,Field("Start","Image"));That(Parse(image)["id"].S()==asset,"Wrong picture identity");
            // Ordinary object-field submissions must enforce the same constraints as the preview.
            foreach(var (key,value) in new[]{("Name"," ＢＡＣＫ "),("Image",J(new{id=asset,hash=new string('0',64)}))})
            {
                var blocked=await p.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::Start').fields.get("+J(key)+"),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+J(value)+"});return false}catch(e){return e.message.includes('위젯')}})()"));
                That(blocked!.GetValue<bool>()&&Frames(store).Count==0,"Invalid "+key+" escaped widget validation");
            }
            // Inset initially belongs to Left. Bypass the disabled option to
            // prove a direct field write cannot form a cycle or orphan.
            foreach(int badParent in new[]{3,999}){
                var blocked=await p.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::Left').fields.get('ParentId'),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+badParent+"});return false}catch(e){return e.message.includes('위젯')}})()"));
                That(blocked!.GetValue<bool>()&&Frames(store).Count==0,"Invalid panel parent escaped validation");
            }
            await Change(p,image);await p.Click(C("#layout-close"));await Preview(p);await CheckPreview(p);
            That(Frames(store).Count==0,"Preview or draft was published");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            async Task Save(int rev){
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+rev+"&&!"+C("#layout-undo")+".disabled");
            }
            await Save(1);await p.Click(C("#layout-undo"));
            await p.Wait(model+".info.revision===2&&"+Field("Start","Panel")+".value==="+J(ns+"Left")+"&&"+Field("Start","Image")+".value===''&&"+Field("Compact","Width")+".value==='300'");
            await p.Wait(Field("Right","ParentId")+".value==='0'&&"+Field("Inset","ParentId")+".value==='1'&&"+Field("Inset","Order")+".value==='0'&&"+Field("Left","AnchorMaxX")+".value==='-1'&&"+Field("Back","MarginRight")+".value==='0'");
            await Change(p,image);await Save(3);
            That(Frames(store).Count==3,"Expected one grouped revision per Save/Undo");
            await Bind(p);await Save(4);await p.Click(C("#layout-undo"));
            await p.Wait(model+".info.revision===5&&"+Field("Primary","KeyCode")+".value==='Enter'&&"+Field("Secondary","Volume")+".value==='100'");
            await Bind(p);await Save(6);
            That(Frames(store).Count==6,"Action and sound group was split");
            string remove=J(new{id=slot,revision=4,command=Guid.NewGuid().ToString("N"),operation="remove",resource=asset});
            var status=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(remove)+"});return r.status})()");
            That(status.I() is 400 or 409,"Referenced widget PNG was not protected: "+status);
            string retire=J(new{id=slot,revision=4,command=Guid.NewGuid().ToString("N"),operation="remove",resource=first});
            var waveStatus=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(retire)+"});return r.status})()");
            That(waveStatus.I() is 400 or 409,"Referenced sound removed");
            if(host.Trace is { } trace){
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Ordinary Save accessed original source/compiler/project DLL");
            }
        }
        // Save isolation is traced above. On restart only build and run the
        // approved snapshot, without tracing each child compiler process.
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Owner(host))
        {
            await Preview(p);await CheckPreview(p);await p.Wait(Field("Start","Name")+".value==='Play'&&"+Field("Start","Image")+".value==="+J(image));
            await p.Fill(Field("Compact","Width"),"350");await PickWidgetSource(p,Field("Start","Image"),"");
            await p.Wait(Field("Primary","KeyCode")+".value==='KeyA'&&"+Field("Primary","Sound")+".value==="+J(Sound(first,"knock")));
            await PickWidgetSource(p,Field("Primary","Sound"),Sound(second,"bell"));await p.Fill(Field("Primary","KeyCode"),"KeyB");
            await p.Fill(Field("Right","ParentId"),"0");
            await p.Fill(Field("Back","MarginLeft"),"90");
            await p.Wait(Inside("layoutDirty().length===6"));
            async Task<string> Job(bool run,bool separate=false){
                if(separate)await p.PointerClick(Q("#run"));
                else await p.Click(Q(run?"#run-preview":"#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["playerWindow"]!.GetValue<bool>()==separate&&review["revision"].I()==6&&review["resourceRevision"].I()==4,"Draft leaked into approval");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=run?"running":"completed";
                await p.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()==state,"Widget job failed: "+(await p.Eval(job+".message")).S()+" "+host.FailureReason(id));
                return id;
            }
            string build=await Job(false);var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build),"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            That(File.ReadAllBytes(Path.Combine(output,"assets",asset)).SequenceEqual(File.ReadAllBytes(path)),"Packaged image differs");
            That(!File.Exists(Path.Combine(output,"assets",unused))&&Directory.GetFiles(Path.Combine(output,"assets")).Length==3&&
                File.ReadAllBytes(Path.Combine(output,"assets",first)).SequenceEqual(Wave("knock"))&&File.ReadAllBytes(Path.Combine(output,"assets",second)).SequenceEqual(Wave("bell")),"Packaged audio set differs");
            built=Path.Combine(tools.Root,"detached");
            foreach(string file in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
                string copy=Path.Combine(built,Path.GetRelativePath(output,file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(file));
            }
            string run=await Job(true);
            const string canvas="document.querySelector('#run-surface')";
            async Task Frame(int w,int h){
                await p.Wait($"runOutput?.surfaceCursor&&{canvas}.width==={w}&&{canvas}.height==={h}&&{canvas}.getContext('2d').getImageData({w-60},{h/2},1,1).data.join(',')==='255,0,0,255'&&{canvas}.getContext('2d').getImageData(60,{h/2},1,1).data.join(',')==='49,76,104,255'",60);
            }
            await Frame(320,180);
            string job=model+".jobs.find(j=>j.id==="+J(run)+")";
            await p.Wait("runOutput.audioAvailable&&"+job+".frame.inputEnabled&&"+job+".frame.mode==='running'");
            That((await p.Eval("runOutput.context===null&&runOutput.samplesScheduled===0"))!.GetValue<bool>(),"Audio started without explicit user gesture");
            await p.Eval("window.stream=[];const start=AudioBufferSourceNode.prototype.start;AudioBufferSourceNode.prototype.start=function(...args){const b=this.buffer;if(b.sampleRate!==16000||b.numberOfChannels!==1)throw Error('format');window.stream.push(...b.getChannelData(0).map(x=>x*32768));return start.apply(this,args)}");
            await p.Eval("""
                (()=>{
                    const surface=document.getElementById('run-surface');
                    const events=window.outputEvents=[];
                    // Observe only receipt state. Never retain credentials, job IDs or payloads.
                    const receipts=window.inputReceipts=[],send=window.fetch;
                    window.fetch=(path,...args)=>{
                        const result=send(path,...args);
                        if(path==='/home/scene-input'){
                            const start=performance.now(),owner=runOutput;
                            result.then(response=>{
                                const elapsed=Math.round(performance.now()-start);
                                return response.clone().json().then(r=>receipts.push({
                                    at:Math.round(start),elapsed,status:response.status,
                                    sameOwner:owner===runOutput&&owner?.epoch===r.epoch,
                                    connected:r.connected,reason:r.reason,mode:r.mode,
                                    sequence:r.inputSequence,ack:r.inputAck,pending:r.inputPending,outcome:r.inputOutcome
                                }));
                            }).catch(()=>receipts.push({at:Math.round(start),unreadable:true}));
                        }
                        return result;
                    };
                    const record=event=>{
                        if(events.length===100)events.shift();
                        events.push([Math.round(performance.now()),event,document.activeElement.id,surface.checkVisibility(),
                            document.hasFocus(),document.visibilityState,runOutput?.inputs.length,runOutput?.sending,
                            Math.round(performance.now()-runOutput?.lastSurface),
                            document.getElementById('run-surface-status').textContent.slice(0,80),
                            document.getElementById('run-audio-status').textContent.slice(0,80)]);
                    };
                    for(const type of ['focus','blur'])surface.addEventListener(type,()=>record(type));
                    for(const type of ['focus','blur'])window.addEventListener(type,()=>record('window-'+type));
                    document.addEventListener('visibilitychange',()=>record('document'));
                    document.addEventListener('keydown',e=>{
                        if(!e.repeat&&['KeyA','Space'].includes(e.code))record(e.code);
                    },true);
                    new MutationObserver(()=>record('visibility')).observe(surface,{attributes:true,attributeFilter:['hidden']});
                })()
                """);
            try{
                await p.PointerClick(Q("#run-audio-toggle"));await p.Wait("runOutput?.context?.state==='running'&&!!runOutput.audioCursor");
                await p.Eval(canvas+".focus()");await p.Wait("document.activeElement==="+canvas+"&&"+job+".frame.tapEnabled");
                await p.KeyPress("b","KeyB",66);
                var wrong=await p.Eval("(async()=>{const f="+job+".frame;return (await fetch('/home/scene-input',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(run)+",key:'KeyB',epoch:f.epoch,sequence:f.inputSequence,ack:f.inputAck})})).status})()");
                That(wrong.I()==400,"Unconfirmed key reached runtime");
                async Task Press(string key,string code,int vk,int ack,int x,byte[] expected){
                    if(vk!=0)await p.KeyPress(key,code,vk);
                    try{await p.Wait(job+".frame.inputAck==="+ack+"&&"+job+".frame.inputOutcome==='applied'&&window.stream.length>="+expected.Length/2+"&&"+canvas+".getContext('2d').getImageData("+x+",0,1,1).data.join(',')==='32,208,112,255'",30);
                    }catch(TimeoutException){
                        var observed=await p.Eval("({events:window.outputEvents,ack:"+job+".frame.inputAck,mode:"+job+".frame.mode,samples:stream.length,scheduled:runOutput?.samplesScheduled,context:runOutput?.context?.state,label:document.querySelector('#run-audio-status').textContent})");
                        File.WriteAllText(Path.Combine(tools.Evidence,"widget-audio-timeout.json"),J(new{code,ack,expectedSamples=expected.Length/2,observed}));
                        throw;
                    }
                    var samples=(await p.Eval("window.stream.splice(0)"))!.AsArray();
                    That(samples.Count==expected.Length/2&&samples.Select((v,i)=>v!.GetValue<int>()==System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(expected.AsSpan(i*2,2))).All(x=>x),"Actual scheduled PCM differs from "+code);
                }
                await Press("a","KeyA",65,1,0,Expected("knock",100));
                await Press(" ","Space",32,2,6,Expected("bell",50));
                // Fit the compact and wide surfaces inside a square. A tap on the red
                // image must resolve the top button, even above the other button.
                await p.Eval("(()=>{const c="+canvas+";c.style.cssText='width:320px;height:320px;object-fit:contain';c.scrollIntoView({block:'center'});window.downId=0;c.addEventListener('pointerdown',e=>window.downId=e.pointerId)})()");
                var rect=await p.Eval("(()=>{const r="+canvas+".getBoundingClientRect();return {left:r.left,top:r.top,w:r.width,h:r.height}})()");
                That(rect!["w"].D()==320&&rect["h"].D()==320,"Expected scaled game viewport");
                // The authored start may be smaller than the native live resize minimum.
                await p.Wait("runOutput?.tapSend!=null&&runOutput.tapImage.width===320");
                await p.TouchContact(rect["left"].D()+216,rect["top"].D()+160);
                await Press("","compact stretch",0,3,12,Expected("bell",50));
                await p.Click("document.querySelector('[data-run-developer]')");
                await p.Fill(Q("[data-run-resolution]"),"custom");await p.Fill(Q("#run-width"),"480");await p.Fill(Q("#run-height"),"270");await p.Click(Q("#run-resize"));await Frame(480,270);
                await p.Wait("runOutput?.tapSend!=null&&runOutput.tapImage.width===480&&runOutput.resize.sequence===runOutput.resize.ack");
                await p.Eval(canvas+".scrollIntoView({block:'center'})");
                rect=await p.Eval("(()=>{const r="+canvas+".getBoundingClientRect();return {left:r.left,top:r.top,w:r.width,h:r.height}})()");
                That(rect!["w"].D()==320&&rect["h"].D()==320,"Expected scaled wide viewport");
                double X(int x)=>rect["left"].D()+x*320.0/480;
                double y=rect["top"].D()+160;
                await p.Wait("runOutput?.tapSend&&!!runOutput.tapImage");
                async Task<int> SubmitTap(string change){
                    var r=await p.Eval("(async()=>{const f="+job+".frame;return (await fetch('/home/scene-input',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(run)+",epoch:f.epoch,sequence:f.inputSequence,ack:f.inputAck,tap:{...runOutput.tapImage,x:420,y:135,upX:420,upY:135,"+change+"}})})).status})()");
                    return r.I();
                }
                That(await SubmitTap("x:480")==400&&await SubmitTap("publisher:'stale'")==409&&await SubmitTap("resize:0")==409&&await SubmitTap("layout:'stale'")==409&&await SubmitTap("sha256:'stale'")==409,"Invalid or stale surface accepted");
                await p.PointerClickAt(X(420),rect["top"].D()+15); // letterbox
                await p.MouseContact(X(420),y,true);
                await p.Wait(canvas+".hasPointerCapture(window.downId)&&document.activeElement==="+canvas);
                await p.Eval(canvas+".blur()");
                await p.MouseContact(X(420),y,false);
                await p.TouchContact(X(420),y,cancel:true);
                await p.Wait("!"+canvas+".hasPointerCapture(window.downId)");
                await p.PointerClickAt(X(420),y);
                await Press("","mouse on decoration",0,4,18,Expected("knock",100));
                await p.Wait("runOutput?.tapSend!=null");
                await p.TouchContact(X(380),y);
                await Press("","touch on exposed sibling",0,5,24,Expected("bell",50));
                await p.Wait("runOutput?.tapSend!=null");
                await p.PointerClickAt(X(460),y); // panel only
                await p.Wait(job+".frame.inputAck===6&&runOutput?.tapSend!=null");
                await p.MouseContact(X(380),y,true);
                await p.MouseContact(X(420),y,false);
                await p.Wait(job+".frame.inputAck===7&&runOutput?.tapSend!=null");
                await p.PointerClickAt(X(420),y);
                await Press("","after misses",0,8,30,Expected("knock",100));
                That((await p.Eval(canvas+".getContext('2d').getImageData(31,0,1,1).data[1]!==208&&"+job+".frame.inputSequence===8"))!.GetValue<bool>(),"Miss or compatibility click fired twice");
                await p.Wait("runOutput?.tapSend!=null");
                await p.PointerClickAt(X(387),y); // Inset occludes Back, below Start
                await p.Wait(job+".frame.inputAck===9&&runOutput?.tapSend!=null");
                await p.PointerClickAt(X(300),y); // stretched portion outside the old fixed button
                await Press("","wide stretch",0,10,36,Expected("bell",50));
                That((await p.Eval(canvas+".getContext('2d').getImageData(37,0,1,1).data[1]!==208"))!.GetValue<bool>(),"Covered button fired under child panel");
                // No receipt waits between the 16 physical down/up pairs. At this
                // point 10 receipts include three misses. Verify the actual +16
                // activations in the game output independently of transport ACK.
                That((await p.Eval("document.activeElement==="+canvas))!.GetValue<bool>(),"Pointer did not leave focus on the game");
                async Task Burst(int pairs=8){
                    for(int i=0;i<pairs;i++){
                        await p.PhysicalKey(true,"a","KeyA",65);
                        await p.PhysicalKey(true,"a","KeyA",65,autoRepeat:true);
                        await p.PhysicalKey(false,"a","KeyA",65);
                        await p.KeyPress(" ","Space",32);
                    }
                }
                async Task Count(int ack,int count){
                    try{
                        await p.Wait(job+".frame.inputAck==="+ack+"&&"+job+".frame.inputSequence==="+ack+
                            "&&"+job+".frame.inputOutcome==='applied'&&runOutput.inputs.length===0&&"+
                            "(()=>{const c="+canvas+".getContext('2d');return c.getImageData("+(6*((count-1)%32))+",0,2,1).data.join(',')==='32,208,112,255,22,33,45,255'})()",30);
                    }catch(TimeoutException){
                        var observed=await p.Eval("(()=>{const c="+canvas+",r=c.getBoundingClientRect(),row=c.getContext('2d').getImageData(0,0,c.width,1).data,f="+job+".frame;"+
                            "return {events:window.outputEvents,ack:f.inputAck,seq:f.inputSequence,outcome:f.inputOutcome,pending:f.inputPending,queued:runOutput?.inputs.length,warning:runOutput?.inputWarning,"+
                            "focused:document.activeElement===c,active:document.activeElement.tagName+'#'+document.activeElement.id,focus:document.hasFocus(),visible:c.checkVisibility(),left:r.left,top:r.top,bar:Array.from(row).findIndex((v,i)=>i%4===0&&v!==32)/4,contacts:window.contacts}})()");
                        File.WriteAllText(Path.Combine(tools.Evidence,"widget-input-timeout.json"),J(new{ack,count,observed}));
                        throw;
                    }
                }
                await Burst();await Count(26,23);
                await p.Eval("(()=>{const c="+canvas+";window.contacts=[];for(const type of ['pointerdown','pointerup','pointercancel'])"+
                    "document.addEventListener(type,e=>{const r=c.getBoundingClientRect();window.contacts.push([type,e.pointerType,e.target===c,e.clientX-r.left,e.clientY-r.top,!!runOutput?.tapSend,c.hasPointerCapture(e.pointerId)])},true)})()");
                for(int i=0;i<2;i++){
                    await p.PointerClickAt(X(420),y);
                    await p.TouchContact(X(380),y);
                }
                await Count(30,27);
                // Reproduce gate contention beyond the old hide timeout. Only the
                // surface read is unavailable. Keys, audio, ACKs and pixels stay real.
                await p.Eval("""
                    (async()=>{
                        const read=window.fetch;
                        try{
                            window.fetch=(url,...options)=>String(url).startsWith('/home/surface?')
                                ?Promise.resolve(Response.json({available:false,reason:'busy'})):read(url,...options);
                            await new Promise(resolve=>setTimeout(resolve,1200));
                        }finally{window.fetch=read}
                        if(document.activeElement!==document.getElementById('run-surface')||
                           !runOutput.surfaceCursor||performance.now()-runOutput.lastSurface<750)
                            throw Error('Busy surface did not retain frame and keyboard focus');
                    })()
                    """);
                // A longer burst after the pointer contacts, with no refocus. The counter bar wraps at 32.
                await Burst();await Burst(5);
                await Count(56,53);
                That((await p.Eval("document.activeElement==="+canvas))!.GetValue<bool>(),"Game lost focus during burst");
                await p.PointerClick(Q("#project-title"));
                await p.Wait("document.querySelector('#project-menu:popover-open')&&document.activeElement!=="+canvas);
                await p.KeyPress("a","KeyA",65);await p.Escape();
                await p.Wait("!document.querySelector('#project-menu:popover-open')");
                That((await p.Eval(job+".frame.inputSequence===56&&!runOutput.inputs.length&&document.activeElement!=="+canvas))!.GetValue<bool>(),"Project menu sent a game key or stole the return focus");
            }finally{
                File.WriteAllText(Path.Combine(tools.Evidence,"input-receipts.json"),J(await p.Eval("window.inputReceipts")));
                File.WriteAllText(Path.Combine(tools.Evidence,"home-focus.json"),J(await p.Eval("window.outputEvents")));
            }
            pass("16 alternating keys, consecutive mouse/touch and another 26 keys without refocusing commit exactly once");
            await p.Click(Q("#stop"));await p.Wait(model+".jobs.find(j=>j.id==="+J(run)+").state==='cancelled'",120);
            // Run opens the separately approved Play client. Leave the edited
            // KeyB, width and wave drafts in Home throughout this second run.
            await p.Eval("performance.clearResourceTimings()");
            string play=await Job(true,true),playerJob=model+".jobs.find(j=>j.id==="+J(play)+")";
            string? target=null;
            for(int i=0;i<100&&target is null;i++){
                var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
                target=targets.SingleOrDefault(row=>row!["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                    row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
                if(target is null)await Task.Delay(100);
            }
            That(target is not null,"No separate player window after approved Run");
            var session=(await browser.Send("Target.attachToTarget",new{targetId=target,flatten=true}))["sessionId"].S();
            await using var game=new Page(browser,session,null);
            await game.BringToFront();
            await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
                "&&runOutput?.surfaceCursor&&runOutput.video&&video?.readyState===1&&canvas.width===320&&job.frame.inputEnabled&&!listen.disabled");
            await game.PointerClick(Q("#listen"));
            await game.Wait("!!runOutput.audioCursor&&document.activeElement===canvas");
            await game.KeyPress("b","KeyB",66);
            await game.KeyPress("a","KeyA",65);
            await game.Wait("job.frame.inputAck===1&&runOutput.samplesScheduled===2048&&canvas.getContext('2d').getImageData(0,0,1,1).data.join(',')==='32,208,112,255'");
            That((await p.Eval("!runOutput&&"+playerJob+".frame===null&&"+playerJob+".gameKeys===null&&"+
                "!performance.getEntriesByType('resource').some(r=>/^[/]home[/](surface|scene-input|audio)/.test(new URL(r.name).pathname))"))!.GetValue<bool>(),
                "Editor relayed separate player I/O");
            await p.BringToFront();
            await p.Wait("document.hasFocus()");
            await p.PointerClick(Q("#project-title"));await p.Wait("document.querySelector('#project-menu:popover-open')");
            await p.KeyPress("a","KeyA",65);await p.Escape();
            await p.Wait("!document.querySelector('#project-menu:popover-open')");
            await game.BringToFront();
            await game.Wait("document.hasFocus()&&document.activeElement===canvas&&runOutput?.surfaceCursor&&job.frame.inputAck===1&&job.frame.inputSequence===1");
            Console.WriteLine("FOCUS editor menu held its key. Separate Play to Home menu to Play retained focus and receipt 1.");
            // Stop returning video credit. Input/Complete must not wait on
            // the browser reading the next image or on the editor heartbeat.
            await game.Eval("(()=>{const send=video.send.bind(video);video.send=x=>{window.releaseFrame=()=>{video.send=send;send(x)}}})()");
            await game.KeyPress(" ","Space",32);
            await game.Wait("job.frame.inputAck===2&&!!window.releaseFrame");
            for(int i=0;i<20;i++)await game.KeyPress("a","KeyA",65);
            await game.Wait("job.frame.inputAck===22&&runOutput.inputs.length===0");
            await game.Eval("window.releaseFrame()");
            await game.Wait("canvas.getContext('2d').getImageData(126,0,2,1).data.join(',')==='32,208,112,255,22,33,45,255'");
            pass("Play native stream credit stalled: ordered input completed independently and latest pixels resumed");
            await browser.Send("Target.closeTarget",new{targetId=target});
            await p.Wait(playerJob+".state==='completed'",35);
            pass("Run opens a separate player origin, confirmed-only keys, pixels and audio without Home relay, window close ends game");
        }
        Same(source,original);
        Directory.Move(source,source+"-offline");
        var proof=await tools.Command(tools.Dotnet,[Path.Combine(built,"Confectory.App.dll"),"--check-layout"],30,useTemp:true);
        That(proof.Code==0&&proof.Out.Contains("screen=320x180 hit=2,1")&&proof.Out.Contains("screen=480x270 hit=2,1")&&
            proof.Out.Split("center=255,0,0,255").Length==3,"Detached widget routing and pixels differ "+proof.Out+proof.Err);
        var keys=await tools.Command(tools.Dotnet,[Path.Combine(built,"Confectory.App.dll"),"--check-input","KeyA","Space"],30,useTemp:true);
        That(keys.Code==0&&keys.Out.Contains("key=KeyA button=2,1 value=1 pcm="+Hash(Expected("knock",100)))&&
            keys.Out.Contains("key=Space button=2,2 value=2 pcm="+Hash(Expected("bell",50))),"Detached Activate/PCM differs "+keys.Out+keys.Err);
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-input.txt"),keys.Out);
        var taps=await tools.Command(tools.Dotnet,[Path.Combine(built,"Confectory.App.dll"),"--check-tap","420,135,421,135","460,135,460,135","380,135,420,135","380,135,380,135"],30,useTemp:true);
        That(taps.Code==0&&taps.Out.Contains("tap=420,135,421,135 button=2,1 value=1 pcm="+Hash(Expected("knock",100)))&&
            taps.Out.Split("value=1 pcm=-").Length==3&&taps.Out.Contains("tap=380,135,380,135 button=2,2 value=2 pcm="+Hash(Expected("bell",50))),"Detached hit/action routing differs "+taps.Out+taps.Err);
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-taps.txt"),taps.Out);
        var nested=await tools.Command(tools.Dotnet,[Path.Combine(built,"Confectory.App.dll"),"--check-nested"],30,useTemp:true);
        foreach(int width in new[]{320,480}){
            int x=width/2+51;
            int y=width==320?90:135;
            That(nested.Out.Contains($"pixel={x},{y} rgb=80,120,154")&&nested.Out.Contains($"pixel={width-93},{y} rgb=49,76,104")&&
                nested.Out.Contains($"pixel={width-80},{y} rgb=255,0,0"),"Detached nested layer pixels differ "+nested.Out+nested.Err);
            That(nested.Code==0&&nested.Out.Contains($"nested={width} panel=2 back={x},{width/2-110} edge=2,2 covered=3,0 top=2,1"),"Detached nested geometry or routing differs "+nested.Out+nested.Err);
        }
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-nested.txt"),nested.Out);
        pass("Nested UIOrder panel reparent, mixed layer, stretch and margins, invalid cycle and orphan, atomic Undo, restart, mouse and emulated touch on two sizes, detached pixel/hit agreement");
        pass("scaled native UIOrder mouse + emulated touch, focus and capture cancellation, overlap/decoration, parent and cross-button misses, stale viewport rejection, exact PCM and detached taps");
        pass("focused KeyA/Space -> native Activate and RunSurface counter, exact WebAudio samples 2048+3520 at 100%/50%, approved media only, detached equality");
        pass("detached linked app without Home or original project: native UIOrder.Hit(2,1), both named screens and red image sample");
        pass("UIOrder named screens, stable hierarchy, NFKC uniqueness, grouped Undo, PNG reference + restart, approved native Build/Run, independent 320x180 and 480x270 RunSurface pixels");
    }
}
