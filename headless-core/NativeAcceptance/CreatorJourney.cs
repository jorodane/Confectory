using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    // Exercise long, non-ASCII application base paths for both managed resource consumers.
    static string LongRuntimePath(string root)
    {
        while(root.Length<300)root=Path.Combine(root,"게임 자료 "+new string('x',48));
        return root;
    }
    public Task CreatorJourney()=>CreatorJourney(false);
    public Task CreatorLogic()=>CreatorJourney(true);
    async Task CreatorJourney(bool logic)
    {
        const string ns="Sample.Screens::", model="editors.get('screens')", chord="Ctrl+Shift+KeyA", caption="불이 켜졌습니다";
        string source=Path.Combine(tools.Root,"creator"),store=source+"-store",prior=source+"-empty.json",catalog=source+"-catalog";
        string sample=CopyWidgetProject(source);
        var original=Snapshot(source);
        HostTools.WriteFixtureText(prior,J(new{projects=Array.Empty<object>()}));
        string[] args=[prior,source,store,"screens","작은 게임",catalog];
        var plain=await tools.Probe(["--inspect-home-registration",..args]);
        var frame=await tools.Probe(["--inspect-home-registration",..args,"--frame-runtime"]);
        That(!plain["frameRuntime"]!.GetValue<bool>()&&frame["frameRuntime"]!.GetValue<bool>()&&plain["approval"].S()!=frame["approval"].S(),"Mode omitted from host review");
        await tools.Refuse(["--register-home-project",..args,plain["approval"].S(),"--frame-runtime"]);
        That(!Directory.Exists(catalog)&&!Directory.Exists(store),"Refused mode switch wrote data");
        var link=await tools.Probe(["--register-home-project",..args,frame["approval"].S(),"--frame-runtime"]);
        That(link["registered"]!.GetValue<bool>()&&!link["compiled"]!.GetValue<bool>()&&!link["executed"]!.GetValue<bool>()&&!Directory.Exists(store),"Registration performed an editor or game operation");
        string config=link["catalog"].S();
        pass("Home registration of the isolated native game binds frame mode to exact host approval without opening or executing it");

        string Q(string css)=>"document.querySelector("+J(css)+")";
        string Inside(string expr)=>Q("iframe[data-project=screens]")+".contentWindow.eval("+J(expr)+")";
        string C(string css)=>Inside(Q(css));
        string F(string name,string key)=>C($"[data-layout-properties='{ns+name}'] [data-layout-field='{key}']");
        string Track(string child)=>C($"[data-layout-properties='{ns}Primary'] [data-caption-track='StandardCaptions'] "+child);
        string HashBytes(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string Ref(string id,byte[] bytes)=>J(new{id,hash=HashBytes(bytes)});
        byte[] atlas=SpriteAtlas(),wav=File.ReadAllBytes(Path.Combine(sample,"sounds","bell.wav"));
        string atlasId="",wavId="",sprite="",detached=LongRuntimePath(source+"-game");
        var runs=new List<object>();
        async Task<string> Import(Page page,string name,byte[] data,int revision){
            string path=Path.Combine(tools.Root,name);
            HostTools.WriteFixture(path,data);
            await page.ChooseFile("#resource-file",path);await page.Wait(model+".resourceDraft!=null");
            var id=(await page.Eval(model+".resourceDraft.id")).S();
            await page.Click(Q("#resource-import"));await page.Wait(model+".resources.revision==="+revision+"&&"+model+".resourceDraft===null");
            return id;
        }
        async Task OpenLayout(Page page){
            foreach(var name in new[]{"Start","Primary"}){
                await page.Fill(C("#catalog-search"),ns+name);
                var select=C($"[data-select-id='{ns+name}']");
                await page.Wait(select+"!=null");
                if(!(await page.Eval(select+".checked"))!.GetValue<bool>())await page.Click(select);
            }
            await page.Fill(C("#catalog-search"),"");
            await page.Click(C("#layout-open"));
            await page.Wait(Inside("!layoutState.loading&&layoutState.bindings.length===2&&layoutState.sprites.length===3"));
            await page.Click(C($"[data-layout-select='{ns+sprite}']"));
            await page.Wait(F(sprite,"Name")+".value==='등불'&&"+F(sprite,"SourceImage")+".value==="+J(Ref(atlasId,atlas)));
        }
        foreach(bool restart in new[]{false,true}){
            await using var host=await StartHome(config,traceLinux:!restart);
            await using var p=await browser.NewPage(host.Url);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click(Q("#project-list [data-open-project=screens]"));
            await p.Wait(model+"?.ready===true");await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if(!restart){
                await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");
                atlasId=await Import(p,"atlas.png",atlas,1);
                wavId=await Import(p,"bell.wav",wav,2);
                await p.Click(Q("#resource-close"));
                await p.Click(C("#sprite-open"));await p.Wait(Inside("layoutState.spritesOnly&&!layoutState.loading"));
                await p.Click(C("[data-sprite-new]"));await p.Fill(C("[data-sprite-source]"),atlasId);
                await p.Wait(C("[data-sprite-dialog] img")+".naturalWidth===32");
                await p.Fill(C("[data-sprite-name]"),"등불");await p.Click(C("[data-sprite-confirm]"));
                await p.Wait(Inside("layoutState.sprites.length===3&&layoutState.selected.size===1"));
                string id=(await p.Eval(Inside("[...layoutState.selected][0]"))).S();
                That(id.StartsWith(ns+"Sprite",StringComparison.Ordinal),"Unexpected sprite owner");
                sprite=id[ns.Length..];
                await p.Click(C("#layout-close"));
            }
            await OpenLayout(p);
            if(!restart){
                long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
                foreach(var (key,value) in new[]{("Width","12"),("Height","8"),("X","2"),("Y","2"),("PivotX","0.25"),("PivotY","0.25")})
                    await p.Fill(F(sprite,key),value);
                await p.Fill(C("[data-query-key='image-Sample.Screens::Start']"),"등불");
                await p.Fill(F("Start","Image"),"sprite:"+ns+sprite);
                await p.Click(C($"[data-press-capture='{ns}Primary']"));
                await p.Wait(Inside("document.hasFocus()&&document.activeElement.matches('[data-press-dialog] [tabindex]')"));
                await p.KeyPress("A","KeyA",65,10);
                await p.Wait(C("[data-press-dialog][open] p")+".textContent==="+J(chord));
                await p.Click(C("[data-press-dialog][open] button"));
                await p.Fill(F("Primary","Sound"),Ref(wavId,wav));await p.Click(F("Primary","Loop"));
                await p.Fill(Track("select"),"single");await p.Fill(Track("[data-caption-part=text]"),caption);
                That(Frames(store).Count==1,"Draft changes committed before Save");
                await p.Click(C("#layout-save"));
                await p.Wait(model+".info.revision===2&&"+Inside("!tableGroup&&!layoutDirty().length"));
                if(host.Trace is { } trace){
                    string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                    That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                        !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Save touched source/compiler/project DLL");
                }
                pass("Home import, new Sprite, Finder selection, crop, pivot, widget, captured chord, WAV loop and standard caption in one layout Save");
            }
            await p.Wait(F("Start","Image")+".value==="+J("sprite:"+ns+sprite)+"&&"+F("Primary","Sound")+".value==="+J(Ref(wavId,wav))+"&&"+
                F("Primary","KeyCode")+".value==="+J(chord)+"&&"+F("Primary","Loop")+".checked&&"+Track("[data-caption-part=text]")+".value==="+J(caption));
            That(Frames(store).Count==2,"Expected only Sprite creation and one explicit grouped layout save");
            if(logic){
                if(!restart)continue;
                await ExerciseAction(host,p,source,store,detached);
                continue;
            }
            if(!restart){
                await p.Fill(Track("[data-caption-part=text]"),"미저장");
                await p.Wait(Inside("layoutDirty().length===1"));
            }
            await p.Click(C("#layout-close"));
            async Task<string> Job(bool execute){
                await p.Click(Q(execute?"#run-preview":"#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["revision"].I()==2&&review["resourceRevision"].I()==2&&!review["includeResources"]!.GetValue<bool>()&&review["frameRuntime"]!.GetValue<bool>()==execute,"Unexpected snapshot or execution permission");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=execute?"running":"completed";
                await p.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()==state,"Game job failed "+host.FailureReason(id));
                return id;
            }
            if(!restart){
                var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(await Job(false)),"reconstruction-receipt.json")));
                string output=receipt["report"]!["output"].S(),assets=Path.Combine(output,"assets");
                That(Directory.GetFiles(assets).Length==2&&File.ReadAllBytes(Path.Combine(assets,atlasId)).SequenceEqual(atlas)&&File.ReadAllBytes(Path.Combine(assets,wavId)).SequenceEqual(wav),"Unexpected runtime assets");
                foreach(string path in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
                    string copy=Path.Combine(detached,Path.GetRelativePath(output,path));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(path));
                }
            }
            string game=model+".jobs.find(j=>j.id==="+J(await Job(true))+")",canvas=Q("#run-surface"),label=Q("#run-captions");
            string Pixel(int x,int y)=>canvas+".getContext('2d').getImageData("+x+","+y+",1,1).data.join(',')";
            await p.Wait("runOutput?.audioAvailable&&"+game+".frame.inputEnabled&&"+game+".frame.mode==='running'&&"+canvas+".width===300&&"+Pixel(57,84)+"==='12,32,150,255'",60);
            var before=await p.Eval(Pixel(75,90));
            That(before.S()=="80,120,154,255"&&(await p.Eval(Pixel(68,91))).S()=="23,39,150,255","Wrong button or atlas crop");
            await p.Eval("""
                (()=>{window.samples=[];
                  const start=AudioBufferSourceNode.prototype.start;
                  AudioBufferSourceNode.prototype.start=function(...args){
                    const b=this.buffer;
                    if(b.numberOfChannels!==1||b.sampleRate!==16000)throw Error('Unexpected game audio format');
                    if(samples.length<3520)samples.push(...Array.from(b.getChannelData(0),x=>32768*x));
                    return start.apply(this,args)
                  }
                })()
                """);
            await p.PointerClick(Q("#run-audio-toggle"));
            await p.Wait("runOutput?.context?.state==='running'&&!!runOutput.audioCursor&&!!runOutput.surfaceCursor&&!"+canvas+".hidden");
            await p.Eval(canvas+".focus()");await p.Wait("document.activeElement==="+canvas);
            await p.KeyPress("A","KeyA",65,10);
            await p.Wait(game+".frame.inputAck===1&&"+Pixel(75,90)+"==='32,208,112,255'&&"+Pixel(0,0)+"==='32,208,112,255'&&samples.length>=3520&&"+label+".textContent==="+J(caption)+"&&!"+label+".hidden");
            var actual=(await p.Eval("samples.slice(0,3520)"))!.AsArray().Select(v=>v.I()).ToArray();
            That(actual.Length*2==wav.Length-44&&actual.Select((v,i)=>v==BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44+2*i,2))).All(ok=>ok),"Game PCM differs from imported WAV");
            runs.Add(new{restart,before,after=await p.Eval(Pixel(75,90)),spriteTopLeft=await p.Eval(Pixel(57,84)),caption=await p.Eval(label+".textContent"),samples=actual.Length,ack=await p.Eval(game+".frame.inputAck")});
            await p.Click(Q("#stop"));await p.Wait(game+".state==='cancelled'&&!runOutput&&"+label+".hidden",120);
            That(Frames(store).Count==2,"Build or Run changed the project");
            pass((restart?"After restart":"First run")+": confirmed game activation, visible Sprite, button and counter, WAV samples and caption");
        }
        Same(source,original);Directory.Move(source,source+"-offline");
        if(logic){
            var isolated=await CheckAction(detached,3);
            File.WriteAllText(Path.Combine(tools.Evidence,"creator-logic-offline.txt"),isolated);
            pass("The independently copied +3 game still runs after Stop, Undo, failed compilation, another build and source isolation");
            return;
        }
        var proof=await tools.Command(tools.Dotnet,[Path.Combine(detached,"Confectory.App.dll"),"--check-input",chord,chord],30,useTemp:true);
        That(proof.Code==0&&proof.Out.Contains("key="+chord+" button=1,1 value=1")&&proof.Out.Contains("key="+chord+" button=1,1 value=2"),"Detached input mismatch "+proof.Out+proof.Err);
        File.WriteAllText(Path.Combine(tools.Evidence,"creator-journey.json"),J(new{sprite=ns+sprite,atlasId,wavId,atlasHash=HashBytes(atlas),wavHash=HashBytes(wav),chord,runs,detached=proof.Out}));
        pass("Detached build with source offline runs the same Activate function twice");
    }
}
