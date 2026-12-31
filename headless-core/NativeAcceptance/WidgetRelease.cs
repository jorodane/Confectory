using System.Text;
using static Check;

sealed partial class Scenarios
{
    enum EdgeCase { Release, Mouse, Bindings, Keycaps, Gamepad }
    public Task WidgetRelease()=>WidgetEdges(EdgeCase.Release);
    public Task WidgetMouse()=>WidgetEdges(EdgeCase.Mouse);
    public Task WidgetBindings()=>WidgetEdges(EdgeCase.Bindings);
    public Task WidgetKeycaps()=>WidgetEdges(EdgeCase.Keycaps);

    async Task WidgetEdges(EdgeCase scenario)
    {
        bool padCase=scenario==EdgeCase.Gamepad,mouse=scenario==EdgeCase.Mouse,multiple=scenario==EdgeCase.Bindings,caps=scenario==EdgeCase.Keycaps;
        const string ns="Sample.Screens::",model="editors.get('screens')",frame="document.querySelector('iframe[data-project=screens]')";
        string chord=padCase?"GamepadButton0":mouse?"Shift+Mouse0":"Shift+KeyA",release="released:"+chord;
        int revisionCount=multiple?5:3;
        string? approvedBindings=null;
        string source=Path.Combine(tools.Root,padCase?"gamepad":caps?"keycaps":multiple?"bindings":mouse?"mouse":"release"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string? collaborationOwnerHash=(scenario==EdgeCase.Release||padCase)?Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant():null;
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Release",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,collaborationOwnerHash}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string Inside(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string C(string css)=>Inside(Q(css));
        string phase=C($"[data-press-trigger='{ns}Primary']"),key=C($"[data-layout-properties='{ns}Primary'] [data-layout-field='KeyCode']");
        string undo=C($"[data-press-undo='{ns}Primary']"),apply=C("[data-press-dialog][open] button");
        async Task Open(Page p,string hostToken){
            await p.Fill(Q("#home-token"),hostToken);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click(Q("#project-list [data-open-project=screens]"));
            await p.Wait(model+"?.ready===true");await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            foreach(var name in new[]{"Primary","Secondary","Left","Right"}){
                await p.Fill(C("#catalog-search"),ns+name);
                var select=C($"[data-select-id='{ns+name}']");
                await p.Wait(select+"!=null");
                if(!(await p.Eval(select+".checked"))!.GetValue<bool>())await p.Click(select);
            }
            await p.Fill(C("#catalog-search"),"");
            await p.Click(C("#layout-open"));
            await p.Wait(Inside("!layoutState.loading&&layoutState.bindings.length===2")+"&&"+phase);
        }
        async Task Save(Page p,int revision){
            await p.Wait("!"+C("#layout-save")+".disabled");await p.Click(C("#layout-save"));
            await p.Wait(model+".info.revision==="+revision+"&&"+Inside("!layoutDirty().length"));
            That(Frames(store).Count==revision,"Expected one confirmed change per explicit Save");
        }
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage(host.Url)){
            if((scenario==EdgeCase.Release||padCase))await host.ParticipantReply("owner screens "+secret,true);
            await Open(p,host.Token);await p.Wait(phase+".value==='pressed'&&"+key+".value==='Enter'");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            if(padCase)await CaptureGamepad(p,C,Inside,phase,key,Save);
            else if(caps)approvedBindings=await CaptureKeycaps(p,C,Inside,phase,key,Save);
            else if(multiple)approvedBindings=await CaptureBindings(p,frame,C,Inside,phase,key,Save);
            else if(mouse)await CaptureMouse(p,frame,C,Inside,phase,key,Save);
            else{
                await p.Fill(phase,"released");await p.Wait(Inside("layoutDirty().length===1"));
                await p.Click(C($"[data-press-capture='{ns}Primary']"));
                await p.Wait(Inside("document.activeElement.matches('[data-press-dialog] [tabindex]')&&document.activeElement.parentElement.textContent.includes('Enter 뗄 때')"));
                // Inject only the browser API, not project state or actions.
                await p.Eval(Inside("""
                    window.padCalls=0;window.testPad={connected:true,id:'fixture',index:0,buttons:[{pressed:false,value:0}],axes:[0]};
                    Object.defineProperty(navigator,'getGamepads',{configurable:true,value:()=>{padCalls++;return [testPad,null]}});
                    true
                    """));
                string pad=C("[data-pad-monitor] div"),keyState=C("[data-capture-held]");
                await p.Eval(C("[data-pad-monitor] summary")+".focus()");
                await p.Enter(); // Native summary activation includes the Enter character.
                await p.Wait(pad+".textContent.includes('대기')");
                await p.Eval(Inside("testPad.buttons[0].value=.65;testPad.axes[0]=-.65"));
                await p.Wait(pad+".textContent.includes('GamepadButton0')&&"+pad+".textContent.includes('GamepadAxis0Negative')");
                await p.Eval(Inside("testPad.buttons[0].value=.45;testPad.axes[0]=.7"));
                await p.Wait(pad+".textContent.includes('GamepadButton0')&&"+pad+".textContent.includes('GamepadAxis0Positive')&&!"+pad+".textContent.includes('Negative')");
                await p.Eval(Inside("testPad.buttons[0].value=.44;testPad.axes[0]=.44"));
                await p.Wait(pad+".textContent.includes('대기')");
                await p.Eval(Inside("testPad.buttons[0].pressed=true"));await p.Wait(pad+".textContent.includes('GamepadButton0')");
                await p.Eval(Inside("testPad.connected=false"));await p.Wait(pad+".textContent.includes('없습니다')&&"+apply+".disabled");
                await p.Click(C("[data-pad-monitor] summary"));
                await p.Wait(pad+".textContent===''");
                await p.Eval(Inside("window.stopCount=padCalls;document.querySelector('[data-press-dialog] [tabindex]').focus()"));
                await p.PhysicalKey(true,"A","KeyA",65,8);await p.PhysicalKey(true,"a","KeyA",65,0,true);
                await p.Wait(keyState+".textContent.includes('Shift+KeyA')&&"+C("[data-press-dialog] select")+".options.length===1");
                await p.PhysicalKey(false,"a","KeyA",65);
                await p.Wait("!"+keyState+".textContent.includes('KeyA')&&"+key+".value==='Enter'&&"+Inside("stopCount===padCalls"));
                string swap=C("[data-press-dialog] [data-press-mode]"),picked=C("[data-press-choice]");
                await p.Click(swap);
                await p.Wait(C("[data-press-device]")+".value==='keyboard'&&"+C("[data-key-cap=KeyA]")+".getAttribute('aria-pressed')==='true'&&"+C("[data-press-dialog] input[value=Shift]")+".checked");
                await p.Click(C("[data-press-dialog] input[value=Ctrl]"));
                await p.Wait(picked+".textContent==='Ctrl+Shift+KeyA'");
                await p.Click(swap);
                await p.Wait(Inside("document.activeElement.matches('[data-press-dialog] [tabindex]')")+"&&"+C("[data-press-dialog] select")+".value==='Ctrl+Shift+KeyA'");
                await p.KeyPress("B","KeyB",66);
                await p.Wait(picked+".textContent==='KeyB'&&"+Inside("stopCount===padCalls"));
                Console.WriteLine("MAP_SWITCH capture Shift+A, manual Ctrl, return to capture and pick B without applying");
                await p.Click(C("[data-press-dialog] > button:last-child"));
                await p.Wait("!"+C("[data-press-dialog][open]")+"&&"+key+".value==='Enter'&&"+Inside("layoutDirty().length===1"));
                await p.Eval(Inside("delete navigator.getGamepads"));
                Console.WriteLine("I03_CAPTURE: pad observer .65/.45/.44, both directions, pressed, disconnect, stop; Shift+A held, repeat, release, cancel, no assignment");
                await p.Click(C($"[data-press-capture='{ns}Primary']"));
                await p.Wait(Inside("document.activeElement.matches('[data-press-dialog] [tabindex]')"));
                await p.KeyPress(" ","Space",32);await p.Wait(apply+".disabled&&"+C("[data-press-dialog] p")+".textContent.includes('이미')");
                await p.KeyPress("A","KeyA",65,8);await p.Click(apply);
                string changed=phase+".value==='released'&&"+key+".value==="+J(chord);
                await p.Wait(changed);
                await p.Click(C("#layout-close"));await p.Click(C("#layout-open"));
                await p.Wait(Inside("!layoutState.loading&&layoutDirty().length===1")+"&&"+changed);
                That(Frames(store).Count==0,"Changing phase submitted a draft");
                await Save(p,1);
                await p.Click(undo);await p.Wait(phase+".value==='pressed'&&"+key+".value==='Enter'");
                That(Frames(store).Count==1,"Undo submitted a draft");await Save(p,2);
                await p.Click(undo);await p.Wait(changed);await Save(p,3);
            }
            string InvalidLinks(string id,string code)=>J(new{v=1,trigger="released",bindings=new[]{new{id="primary",code="KeyX"},new{id,code}}});
            string InvalidLayout(string layout,string code)=>J(new{v=1,trigger="pressed",bindings=new[]{new{id="primary",layout,code}}});
            foreach(var bad in new[]{InvalidLayout("unknown","KeyQ"),InvalidLayout("fr","Mouse0"),InvalidLayout("ko",mouse?"Ctrl+Mouse2":"Space"),InvalidLinks("primary","KeyY"),InvalidLinks(new string('b',32),"KeyX"),InvalidLinks("bad","KeyY"),mouse?"released:Ctrl+Mouse2":"released:Space","released:","released:released:KeyA","released:Shift+","held:held:KeyA","held:released:GamepadButton0","Ctrl+GamepadButton0","GamepadButton00","GamepadButton17","GamepadButton-1","released:GamepadButton99","GamepadAxis4Negative","GamepadAxis0","held:Ctrl+GamepadAxis0Positive",InvalidLayout("us","GamepadButton0"),"Mouse5","Alt+Ctrl+Mouse1"}){
                var refused=await p.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::Primary').fields.get('KeyCode'),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+J(bad)+"});return false}catch(e){return e.message.includes('위젯')}})()"));
                That(refused!.GetValue<bool>()&&Frames(store).Count==revisionCount,"Invalid or conflicting phase accepted: "+bad);
            }
            if(host.Trace is { } trace){
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Save touched source/compiler/project DLL");
            }
            if((scenario==EdgeCase.Release||padCase)){
                var ticket=await host.ParticipantReply("invite screens Reader viewer",true);
                await using var guest=await browser.NewPage(host.Url+"project/screens/");
                await guest.Fill(Q("#token"),ticket["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                if((await guest.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await guest.Click(Q("#finder-toggle"));
                await guest.Fill(Q("#catalog-search"),ns+"Primary");await guest.Click(Q("[data-select-id='"+ns+"Primary']"));
                await guest.Click(Q("#layout-open"));
                await guest.Wait("!layoutState.loading&&"+Q("[data-press-trigger='"+ns+"Primary']")+"?.disabled&&"+Q("[data-press-capture='"+ns+"Primary']")+"?.disabled");
                await guest.Wait(Q("[data-press-edit]")+"?.disabled&&"+Q("[data-press-manual]")+"?.disabled");
                That(await Api(guest,"/project/screens/api/propose",new{id=ns+"Primary",field="KeyCode",version=3})==403&&Frames(store).Count==3,"Viewer input write");
                Console.WriteLine("I03_READER: direct edit/add and capture/phase disabled and proposal 403 at r3");
            }
        }
        pass(padCase?"Home standard gamepad capture, map, permissions and grouped Undo":caps?"Home key maps, physical capture, label-only changes, app language isolation, duplicate refusal and group Undo":multiple?"Home add, edit, remove and cancel, stable binding IDs, duplicate guards, action group Undo and standalone restore":mouse?"Home mouse capture, modifiers, cancellation, duplicate refusal, two-action Save and grouped Undo":"Home Finder keyboard phase and capture share one draft and revision, duplicate/invalid refusal, close/reopen and explicit Undo");
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await browser.NewPage(host.Url)){
            if((scenario==EdgeCase.Release||padCase))await host.ParticipantReply("owner screens "+secret,true);
            await Open(p,host.Token);await p.Wait(phase+".value==='released'&&"+key+".value==="+J(chord));
            if(caps||multiple)await p.Wait(Inside("layoutValue('Sample.Screens::Primary','KeyCode')==="+J(approvedBindings)));
            await p.Fill(phase,"pressed");await p.Wait(Inside("layoutDirty().length===1"));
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
            await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
                "&&runOutput?.surfaceCursor&&runOutput.video&&canvas.width===300&&job.frame.inputEnabled&&document.activeElement===canvas&&job.gameKeys.includes("+J(release)+")",45);
            // Observe the real Play requests and the native counter painted into the canvas.
            await game.Eval("""
                (()=>{window.sent=[];window.events=[];window.painted=[];
                  const send=window.fetch.bind(window);
                  window.fetch=(path,opt)=>{if(path==='/play/scene-input')sent.push([JSON.parse(opt.body).key??'tap',performance.now()]);return send(path,opt)};
                  for(const type of ['keydown','keyup'])canvas.addEventListener(type,e=>events.push([type,e.code,e.repeat,performance.now()]),true);
                  function sample(){
                    const pixels=canvas.getContext('2d').getImageData(0,0,180,1).data;
                    let width=0;while(width<180&&pixels[width*4]===32&&pixels[width*4+1]===208)width++;
                    if(!painted.length||painted.at(-1)[0]!==width)painted.push([width,performance.now()]);
                    requestAnimationFrame(sample);
                  }
                  sample();
                })()
                """);
            async Task State(int n,int x){
                string Color(int pos)=>"canvas.getContext('2d').getImageData("+pos+",90,1,1).data.join(',')";
                try{
                    await game.Wait("job.frame.inputAck==="+n+"&&job.frame.inputSequence==="+n+"&&job.frame.inputOutcome==='applied'&&runOutput.inputs.length===0&&"+
                        "painted.at(-1)[0]==="+(6*(n-1)+1)+"&&"+Color(x)+"==='32,208,112,255'&&"+Color(300-x)+"==='80,120,154,255'",30);
                }catch(TimeoutException){
                    Console.WriteLine("I03_TIMEOUT "+J(await game.Eval("({sent,events,painted,warning:runOutput.inputWarning,ack:job.frame.inputAck,seq:job.frame.inputSequence,outcome:job.frame.inputOutcome,pending:job.frame.inputPending,queued:runOutput.inputs,held:Array.from(runOutput.keyboard.routes()),focus:document.hasFocus(),active:document.activeElement.id,mode:job.frame.mode})")));
                    throw;
                }
            }
            if(padCase)await PlayGamepad(game,State);
            else if(caps)await PlayKeycaps(game,State);
            else if(multiple)await PlayBindings(game,State);
            else if(mouse)await PlayMouse(game,session,State);
            else{
                await game.PhysicalKey(false,"A","KeyA",65,8);
                await game.KeyPress("a","KeyA",65);await game.KeyPress("A","KeyA",65,10);
                await game.PhysicalKey(true,"A","KeyA",65,8);
                await game.Eval("$('quit').focus()");await game.Wait("document.activeElement===$('quit')&&!$('run-keys').querySelector('[data-held]')");
                await game.Eval("canvas.focus()");
                await game.PhysicalKey(false,"A","KeyA",65,8);
                await game.PhysicalKey(true,"A","KeyA",65,8,true);await game.PhysicalKey(false,"A","KeyA",65,8);
                await game.Shift(true);await game.PhysicalKey(true,"A","KeyA",65,8);await game.PhysicalKey(true,"A","KeyA",65,8,true);
                await game.PhysicalKey(false,"b","KeyB",66,8);await game.Shift(false);
                That((await game.Eval("sent.length===0&&job.frame.inputSequence===0&&painted.at(-1)[0]===0"))!.GetValue<bool>(),"Unarmed, repeated or premature release");
                await game.PhysicalKey(false,"a","KeyA",65);await State(1,60);
                await game.PhysicalKey(false,"A","KeyA",65,8);
                await game.PhysicalKey(true," ","Space",32);await State(2,240);
                await game.PhysicalKey(true," ","Space",32,autoRepeat:true);await game.PhysicalKey(false," ","Space",32);
                pass("Restart and confirmed Build/Run in separate Play: blur, orphan up, modifiers, repeats and wrong chord ignored, release once and legacy press on down");
                for(int i=0;i<8;i++){
                    await game.PhysicalKey(true,"A","KeyA",65,8);
                    await game.PhysicalKey(true,"A","KeyA",65,8,true);
                    await game.PhysicalKey(false,"A","KeyA",65,8);
                    await game.KeyPress(" ","Space",32);
                }
                await State(18,240);
                // A paced series for event-to-canvas observations. Keep the
                // burst above independent of the host's presentation cadence.
                for(int i=0;i<4;i++){
                    await Task.Delay(100);await game.KeyPress("A","KeyA",65,8);
                    await Task.Delay(100);await game.KeyPress(" ","Space",32);
                }
                await State(26,240);
                Console.WriteLine("I03_ORDER "+J(await game.Eval("({order:sent.map(([k])=>k),warning:runOutput.inputWarning,ack:job.frame.inputAck,outcome:job.frame.inputOutcome,counter:painted.at(-1)[0]})")));
                That((await game.Eval("sent.length===26&&sent.every(([key],i)=>key===(i%2?'Space':"+J(release)+"))&&!runOutput.inputWarning"))!.GetValue<bool>(),"Missing, duplicated or reordered Play requests");
                // Delay only the browser receipt, while observing unmodified
                // native frame numbers on the standalone player's own socket.
                await game.Eval("""
                    (()=>{
                      window.framesWhileWaiting=[];
                      const send=window.fetch;
                      window.gate=new Promise(resolve=>window.resumeReceipt=resolve);
                      window.fetch=async(path,opt)=>{
                        const result=await send(path,opt);
                        if(path==='/play/scene-input'&&sent.length===27){
                          window.waiting=true;await gate;
                        }
                        return result;
                      };
                      socket.addEventListener('message',e=>{
                        if(window.waiting)framesWhileWaiting.push(JSON.parse(e.data).frame.frame);
                      });
                    })()
                    """);
                string keysDown="Array.from($('run-keys').querySelectorAll('[data-held]'),n=>n.dataset.route).sort().join(',')";
                await game.PhysicalKey(true,"A","KeyA",65,8);
                await game.PhysicalKey(true," ","Space",32);
                await game.PhysicalKey(true," ","Space",32);
                await game.PhysicalKey(true,"a","KeyA",65,0,true);
                await game.Wait(keysDown+"==="+J("Space,"+release)+"&&window.waiting");
                await game.PhysicalKey(false,"a","KeyA",65);
                await game.PhysicalKey(false,"a","KeyA",65);
                await game.Wait(keysDown+"==='Space'&&runOutput.inputs.length===1&&sent.length===27&&new Set(framesWhileWaiting).size>=3",8);
                await game.PhysicalKey(false," ","Space",32);
                await game.Wait(keysDown+"===''");
                await game.Eval("window.waiting=false;resumeReceipt()");
                await State(28,60);
                That((await game.Eval("sent.length===28&&sent[26][0]==='Space'&&sent[27][0]==="+J(release)+"&&!runOutput.inputWarning"))!.GetValue<bool>(),"Held chord switched or duplicate event");
                Console.WriteLine("I03_HELD: 26 ordered actions plus overlap, duplicate down/up, held while waiting, ACK 28, counter 163, live frames "+(await game.Eval("framesWhileWaiting.join(',')")).S());
                File.WriteAllText(Path.Combine(tools.Evidence,"widget-release.json"),J(await game.Eval("({framesWhileWaiting,sent,events,painted,ack:job.frame.inputAck,sequence:job.frame.inputSequence})")));
            }
            That((await p.Eval("!runOutput&&"+playerJob+".frame===null&&"+playerJob+".gameKeys===null"))!.GetValue<bool>(),"Editor relayed game input");
            await browser.Send("Target.closeTarget",new{targetId=target});
            await p.Wait(playerJob+".state==='completed'",35);
            await p.Click(C("#layout-open"));await p.Wait(Inside("!layoutState.loading&&layoutDirty().length===1")+"&&"+phase+".value==='pressed'");
            That(Frames(store).Count==revisionCount,"Run saved an unconfirmed phase");
        }
        Same(source,original);
        pass(padCase?"Restart and approved independent gamepad Play with confirmed routes and isolated draft":caps?"Restart and approved Play retain FR KeyA and DE KeyY independent of typed glyph, closed draft and editor language":multiple?"Restart, approved Build and separate Play use only confirmed aliases, one action per event and regular widget clicks":mouse?"Separate Play mouse routes, ordinary UIOrder clicks and touch, exact receipts and pixels, editor draft intact":"16 alternating Shift+A releases and Space presses without waiting for ACK, then 8 paced inputs, exact wire order and +24 canvas counter, editor draft intact");
    }
}
