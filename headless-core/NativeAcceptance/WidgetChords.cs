using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task WidgetChords()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",frame="document.querySelector('iframe[data-project=screens]')";
        const string first="Ctrl+Shift+KeyA",second="Shift+KeyA";
        string source=Path.Combine(tools.Root,"chords"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Press",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        string Inside(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string C(string css)=>Inside("document.querySelector("+J(css)+")");
        string Key(string name)=>C($"[data-layout-properties='{ns+name}'] [data-layout-field='KeyCode']");
        string a=Key("Primary"),b=Key("Secondary");
        string dialog="[data-press-dialog][open]",list=C(dialog+" select"),apply=C(dialog+" button"),note=C(dialog+" p");
        string undo=C("[data-press-undo='"+ns+"Primary']");
        async Task<Page> Open(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=screens]')");
            await p.Wait(model+"?.ready===true");await p.Fill("document.querySelector('#run-target')",OperatingSystem.IsLinux()?"linux":"windows");
            await p.Eval(Inside("finderSelection.clear();for(const name of ['Primary','Secondary','Left','Right'])finderSelection.add('Sample.Screens::'+name);renderSelection()"));
            await p.Click(C("#layout-open"));
            await p.Wait(Inside("!layoutState.loading&&layoutState.bindings.length===2")+"&&"+a+"&&"+b);
            return p;
        }
        async Task Capture(Page p,string name="Primary"){
            await p.Click(C("[data-press-capture='"+ns+name+"']"));
            await p.Wait(Inside("document.hasFocus()&&document.activeElement.matches('[data-press-dialog] [tabindex]')"));
        }
        async Task Save(Page p,int revision){
            await p.Click(C("#layout-save"));
            await p.Wait(model+".info.revision==="+revision+"&&"+Inside("!tableGroup&&!layoutDirty().length")+"&&"+C("#layout-save")+".disabled");
            That(Frames(store).Count==revision,"Expected one revision per explicit save");
        }
        async Task Pair(Page p){
            await Capture(p);
            await p.PhysicalKey(true,"Shift","ShiftLeft",16,8);
            await p.PhysicalKey(true,"Control","ControlLeft",17,10);
            await p.KeyPress("A","KeyA",65,10);
            await p.PhysicalKey(false,"Control","ControlLeft",17,8);
            await p.KeyPress("A","KeyA",65,8);await p.Shift(false);
            await p.Wait(list+".options.length===2&&"+list+".value==="+J(second));
            await p.Fill(list,first);await p.Click(apply);
            await p.Wait(a+".value==="+J(first));
            await Capture(p,"Secondary");
            await p.KeyPress("A","KeyA",65,10);
            await p.Wait(apply+".disabled&&"+note+".textContent.includes('이미')");
            await p.Click(C(dialog+" input[value=Ctrl]"));
            await p.Wait(note+".textContent==="+J(second));await p.Click(apply);
            await p.Wait(b+".value==="+J(second)+"&&"+Inside("layoutDirty().length===2"));
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host)){
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Eval(Inside("window.leakedPress=[];document.addEventListener('keydown',e=>leakedPress.push(e.code))"));
            await Capture(p);
            await p.KeyPress("Escape","Escape",27);await p.KeyPress("z","KeyZ",90,2);await p.KeyPress("z","KeyZ",90,2);
            await p.PhysicalKey(true,"B","KeyB",66,8,true);await p.PhysicalKey(false,"B","KeyB",66,8);
            await p.Wait(list+".options.length===2&&"+list+".options[0].value==='Escape'&&"+list+".value==='Ctrl+KeyZ'&&"+Inside("leakedPress.length===0"));
            await p.Click(C(dialog+" button:last-child"));await p.Wait(a+".value==='Enter'&&"+Inside("layoutDirty().length===0"));
            await Capture(p);await p.KeyPress("A","KeyA",65,15);
            await p.Wait(note+".textContent==='Ctrl+Alt+Shift+Meta+KeyA'");
            await p.Click(apply);await Save(p,1);
            await p.Click(undo);await p.Wait(a+".value==='Enter'&&"+Inside("layoutDirty().length===1"));
            That(Frames(store).Count==1,"Undo draft submitted before Save");await Save(p,2);
            await Pair(p);await Save(p,3);
            await p.Click(undo);await p.Wait(C("#layout-status")+".textContent.includes('독립')");
            await p.Click(C("#layout-undo"));await p.Wait(model+".info.revision===4&&"+a+".value==='Enter'&&"+b+".value==='Space'");
            await Pair(p);await Save(p,5);
            foreach(var bad in new[]{second,"Shift+Ctrl+KeyA","Ctrl+Ctrl+KeyA","Ctrl+","Ctrl+Mouse5","Ctrl+Mouse00"}){
                var refused=await p.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::Primary').fields.get('KeyCode'),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+J(bad)+"});return false}catch(e){return e.message.includes('위젯')}})()"));
                That(refused!.GetValue<bool>()&&Frames(store).Count==5,"Invalid or duplicate input accepted: "+bad);
            }
            if(host.Trace is { } trace){
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Save touched source/compiler/project DLL");
            }
        }
        pass("Keyboard candidates, Esc and Ctrl+Z isolation, repeat, cancellation, exact modifiers, duplicate and invalid refusal, single and atomic grouped Undo");
        string build;
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await p.Wait(a+".value==="+J(first)+"&&"+b+".value==="+J(second));
            await p.Fill(a,"KeyB");await p.Wait(Inside("layoutDirty().length===1"));
            async Task<string> Job(bool run){
                await p.Click("document.querySelector('"+(run?"#run-preview":"#build")+"')");
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);That(review["revision"].I()==5,"Unconfirmed input in snapshot");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=run?"running":"completed";
                await p.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()==state,"Chord job failed "+host.FailureReason(id));return id;
            }
            var buildReceipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(await Job(false)),"reconstruction-receipt.json")));
            var output=buildReceipt["report"]!["output"].S();
            build=Path.Combine(tools.Root,"detached-chords");
            foreach(string path in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
                string copy=Path.Combine(build,Path.GetRelativePath(output,path));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(path));
            }
            string run=await Job(true),job=model+".jobs.find(j=>j.id==="+J(run)+")",receipt=job+".frame";
            const string canvas="document.querySelector('#run-surface')";
            await p.Wait("runOutput?.surfaceCursor&&"+receipt+".inputEnabled&&"+receipt+".mode==='running'&&"+canvas+".width===300",60);
            await p.Eval(canvas+".focus()");
            await p.Wait("document.activeElement==="+canvas+"&&"+job+".gameKeys.join(',')==="+J(first+","+second));
            await p.PhysicalKey(true,"Control","ControlLeft",17,2);
            await p.Eval(canvas+".blur()");await p.KeyPress("A","KeyA",65,10);
            await p.PhysicalKey(false,"Control","ControlLeft",17,0);
            await p.Eval(canvas+".focus()");
            await p.KeyPress("b","KeyB",66);await p.KeyPress("a","KeyA",65);
            await p.KeyPress("a","KeyA",65,2);await p.KeyPress("A","KeyA",65,11);
            string Pixel(int x,int y)=>canvas+".getContext('2d').getImageData("+x+","+y+",1,1).data.join(',')";
            var observed=new List<System.Text.Json.Nodes.JsonNode?>();
            async Task State(int ack,int x){
                await p.Wait(receipt+".inputAck==="+ack+"&&"+receipt+".inputSequence==="+ack+"&&!"+model+".sceneInputSending&&"+
                    Pixel(x,90)+"==='32,208,112,255'&&"+Pixel(300-x,90)+"==='80,120,154,255'&&"+
                    Pixel(6*(ack-1),0)+"==='32,208,112,255'&&"+Pixel(6*(ack-1)+1,0)+"!=='32,208,112,255'");
                observed.Add(await p.Eval("({ack:"+receipt+".inputAck,left:"+Pixel(60,90)+",right:"+Pixel(240,90)+",bar:"+Pixel(6*(ack-1),0)+",next:"+Pixel(6*(ack-1)+1,0)+"})"));
            }
            await p.Shift(true);await p.PhysicalKey(true,"A","KeyA",65,8);await State(1,240);
            await p.PhysicalKey(true,"A","KeyA",65,8,true);await p.PhysicalKey(false,"A","KeyA",65,8);
            await p.PhysicalKey(true,"Control","ControlRight",17,10);await p.KeyPress("A","KeyA",65,10);await State(2,60);
            await p.PhysicalKey(false,"Control","ControlRight",17,8);await p.KeyPress("A","KeyA",65,8);await p.Shift(false);await State(3,240);
            File.WriteAllText(Path.Combine(tools.Evidence,"widget-chord-pixels.json"),J(observed));
            await p.Click("document.querySelector('#stop')");await p.Wait(job+".state==='cancelled'",120);
        }
        Same(source,original);Directory.Move(source,source+"-offline");
        var proof=await tools.Command(tools.Dotnet,[Path.Combine(build,"Confectory.App.dll"),"--check-input",second,first,second],30,useTemp:true);
        That(proof.Code==0&&proof.Out.Contains("key="+second+" button=2,2 value=1")&&proof.Out.Contains("key="+first+" button=1,1 value=2")&&
            proof.Out.Contains("key="+second+" button=2,2 value=3"),"Detached chord routing differs "+proof.Out+proof.Err);
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-chords.txt"),proof.Out);
        pass("Restart, draft exclusion, focus loss, unmatched and extra modifiers, repeat suppression and Shift+A / Ctrl+Shift+A exact RunSurface pixels and detached Activate results");
    }
}
