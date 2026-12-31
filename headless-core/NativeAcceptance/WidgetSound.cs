using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task WidgetSound()=>WidgetSound(false);
    public Task LanguageAuthoring()=>WidgetSound(true);
    public Task LanguageScope()=>WidgetSound(true,true);
    async Task WidgetSound(bool author,bool scope=false)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",frame="document.querySelector('iframe[data-project=screens]')";
        string sentence=author?"Welcome":"Greeting",noun=author?"Keeper":"Guide";
        int created=author?2:0,final=author?8:3;
        string evidence=author?Path.Combine(tools.Evidence,scope?"language-scope":"language-authoring"):tools.Evidence;
        Directory.CreateDirectory(evidence);
        string source=Path.Combine(tools.Root,scope?"scoped-clips":author?"named-clips":"clips"),store=source+"-store",config=source+"-home.json";
        string sample=CopyWidgetProject(source);
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        string? secret=scope?Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant():null;
        string? collaborationOwnerHash=secret is null?null:Hash(Encoding.ASCII.GetBytes(secret));
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Sound",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=!scope,collaborationOwnerHash}}}));
        string Inside(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Field(string name,string key)=>C($"[data-layout-properties='{ns+name}'] [data-layout-field='{key}']");
        string A(string field)=>Field("Primary",field);
        string B(string field)=>Field("Secondary",field);
        async Task<Page> Open(HomeHost host)
        {
            if(secret!=null)await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click(Q("#project-list [data-open-project=screens]"));
            await p.Wait(model+"?.ready===true");if(!scope)await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            return p;
        }
        async Task Preview(Page p){
            await p.Eval(Inside("finderSelection.clear();for(const name of ['Primary','Secondary','Left','Right'])finderSelection.add('Sample.Screens::'+name);renderSelection()"));
            await p.Click(C("#layout-open"));await p.Wait(Inside("!layoutState.loading&&layoutState.waves.length===2&&layoutState.bindings.length===2"));
        }
        async Task Listen(Page p,string name){
            string button=C("[data-wave-preview='"+ns+name+"']");
            await p.Wait(button+"&&!"+button+".disabled");
            var pos=await p.Eval("(()=>{const f="+frame+",b="+button+";b.scrollIntoView({block:'center'});const r=b.getBoundingClientRect(),a=f.getBoundingClientRect();return [a.x+f.clientLeft+r.x+r.width/2,a.y+f.clientTop+r.y+r.height/2]})()");
            await p.PointerClickAt(pos![0].D(),pos[1].D());
        }
        byte[] Wave(string name)=>File.ReadAllBytes(Path.Combine(sample,"sounds",name+".wav"));
        string Hash(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        int[] Slice(string name,int start,int end,int volume){
            var bytes=Wave(name);
            return Enumerable.Range(start,end-start).Select(i=>BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(44+2*i,2))*volume/100).ToArray();
        }
        string Digest(int[] values)=>Hash(values.SelectMany(n=>new[]{(byte)n,(byte)(n>>8)}).ToArray());
        int[] first=Slice("knock",200,976,75),second=Slice("bell",360,3520,40);
        string fileA="",fileB="";
        string Track(string part,string child,string binding="Primary")=>C($"[data-layout-properties='{ns+binding}'] [data-caption-track='{part}Captions'] "+child);
        string Mode(string part)=>Track(part,"select");
        string Cue(int i,string field)=>Track("Standard",$"div:nth-of-type({i}) [data-caption-part={field}]");
        const string overlap="[문: 탁] · 나: Ahead · 끝 · 옆";
        string Definition(string id,string key)=>C($"[data-layout-properties='{ns+id}'] [data-translation={key}]");
        string Sentence()=>Track("Standard","div:nth-of-type(2) [data-caption-reference=Sentence]");
        string Noun()=>Track("Closed","[data-caption-reference=Noun]");
        async Task IncludeDefinitions(Page p){
            foreach(string name in new[]{"ContentLanguage",sentence,noun}){
                var check=C($"[data-definition='{ns+name}']");
                await p.Wait(check+"!=null");
                if(!(await p.Eval(check+".checked"))!.GetValue<bool>())await p.Click(check);
                await p.Wait(Definition(name,name=="ContentLanguage"?"DefaultContentLanguage":"En")+"!=null");
            }
        }
        async Task CreateDefinitions(Page p){
            await p.Click(C("#language-open"));
            await p.Wait(Inside("layoutState.definitionsOnly&&!layoutState.loading&&layoutState.ids.size===0&&layoutState.waves.length===0"));
            foreach(var (kind,id,name,ko,en,count) in new[]{
                ("Sentence",sentence,"시작 문장","어서 오세요","Hello",1),("Noun",noun,"문지기","관리자","Guide",2)}){
                string form="documents.get(schemaEditBootstrap.get('Confectory.Language/"+kind+"').owner)?.fields.get('object:new')";
                string Initial(string key)=>Inside(form+".objectForm.values.get('"+key+"')?.control");
                try{
                    await p.Click(C("[data-new-definition="+kind+"]"));
                    await p.Wait(Inside(form+"?.objectForm?.schemaName.value==='Confectory.Language/"+kind+"'"));
                    var generated=(await p.Eval(Inside(form+".objectForm.name.value"))).S();
                    That(generated.StartsWith(kind,StringComparison.Ordinal)&&generated.Length>kind.Length,"Missing generated identity");
                    await p.Fill(Inside(form+".objectForm.name"),id);
                    await p.Fill(Initial("Name"),name);
                    await p.Fill(Initial("DefaultLocale"),"ko");
                    await p.Fill(Initial("Ko"),ko);
                    await p.Fill(Initial("En"),en);
                    That(Frames(store).Count==count-1,"Creation draft reached journal");
                    await p.Click(Inside(form+".save"));
                    await p.Wait(model+".info.revision==="+count+"&&"+C($"[data-definition='{ns+id}']")+"!=null");
                    await p.Wait(Inside("catalogEntries.get('"+ns+id+"')?.displayName==="+J(name)));
                    await p.Eval(Inside("hideRow("+form+".row)"));
                }catch{
                    File.WriteAllText(Path.Combine(evidence,"definition-failure.json"),J(await p.Eval(Inside("({status:$('layout-status').textContent,schemas:[...schemaEditBootstrap.keys()],items:layoutState.language,form:[...documents.values()].map(row=>row.fields.get('object:new')).filter(Boolean).map(f=>[f.state.textContent,objectTarget(f),f.dirty,f.save.disabled,f.save.offsetParent!==null])})"))));throw;
                }
            }
            var search=C("[data-language-search=browser]");
            await p.Fill(search,"문지기");
            await p.Wait(C($"[data-definition='{ns+noun}']")+".offsetParent!==null&&"+C($"[data-definition='{ns+sentence}']")+".offsetParent===null");
            await p.Click(C("#layout-close"));
            pass("Project definition browser creates named Sentence and Noun through two native object transactions and filters by title");
        }
        string Edit(int i)=>Track("Standard",$"div:nth-of-type({i}) [data-edit-cue]");
        string Dialog(string selector="")=>C("dialog[data-cue-edit][open] "+selector);
        string Input(string part)=>Dialog("[data-caption-part="+part+"]");
        string Apply()=>Dialog("[data-cue-apply]");
        const string rawTrack="layoutValue('Sample.Screens::Primary','StandardCaptions')";
        async Task EditRow(Page page,int index){
            await page.Wait(Inside("!cueSession&&!layoutState.scheduled"));
            await page.Click(Edit(index));
            await page.Wait(Dialog()+"?.dataset.cueEdit==="+Inside("JSON.parse("+rawTrack+").cues["+(index-1)+"].id"));
        }
        async Task DirectCue(Page page)
        {
            string context="JSON.stringify([layoutValue('Sample.Screens::Primary','Sound'),layoutValue('Sample.Screens::Primary','ClosedCaptions'),layoutValue('Sample.Screens::Secondary','ClosedCaptions'),JSON.parse("+rawTrack+").cues.filter((_,i)=>i!==1)])";
            var before=(await page.Eval(Inside(context))).S();
            string initial=(await page.Eval(Inside(rawTrack))).S();
            await EditRow(page,2);
            await page.Fill(Input("end"),"");
            await page.Wait(Apply()+".disabled&&"+Input("end")+".getAttribute('aria-invalid')==='true'");
            await page.Fill(Input("start"),"0.118");await page.Fill(Input("end"),"0.1280625");
            await page.Wait(Apply()+".disabled");
            await page.Fill(Input("end"),"0.128");await page.Wait("!"+Apply()+".disabled&&"+Dialog("output")+".textContent.includes('재생 구간 밖')");
            await page.Fill(Input("start"),"0.1180625");await page.Wait(Apply()+".disabled");
            await page.Fill(Input("start"),"0");await page.Wait("!"+Apply()+".disabled&&"+Dialog("output")+".textContent.includes('[200, 976)')");
            await page.Fill(Input("text"),new string('a',1025));await page.Wait(Apply()+".disabled&&"+Dialog("[role=status]")+".textContent.includes('1024')");
            await page.KeyPress("Escape","Escape",27);
            await page.Wait(Inside("!cueSession&&"+rawTrack+"==="+J(initial))+"&&"+Edit(2)+".matches(':focus')");
            await EditRow(page,2);
            await page.Fill(Input("text"),"임시");
            // Simulate another view changing this exact track before Apply.
            await page.Eval(Inside("layoutSet('Sample.Screens::Primary','StandardCaptions',"+rawTrack+".replace('옆','별도'))"));
            await page.Wait(Apply()+".disabled&&"+Dialog("[role=status]")+".textContent.includes('바뀌었습니다')");
            await page.Click(Dialog("[data-cue-cancel]"));
            await page.Wait(Cue(3,"text")+".value==='별도'&&"+Cue(2,"text")+".value==='준비'");
            await page.Fill(Cue(3,"text"),"옆");
            await EditRow(page,2);
            await page.Fill(Input("speaker"),"나");await page.Fill(Input("text"),"앞");
            await page.Fill(Input("start"),"0.01");await page.Fill(Input("end"),"0.04");
            await page.Wait(Dialog("output")+".textContent.includes('나: 앞')&&"+Dialog("output")+".textContent.includes('[200, 640)')");
            await page.Wait(Inside(rawTrack+"==="+J(initial)));
            await page.Click(Apply());
            await page.Wait(Cue(2,"text")+".value==='앞'&&"+Cue(2,"speaker")+".value==='나'&&"+Cue(2,"start")+".value==='0.01'");
            await page.Wait(Inside(context+"==="+J(before)+"&&JSON.parse("+rawTrack+").cues[1].id==="+J(Parse(initial)["cues"]![1]!["id"].S())));
            Console.WriteLine("CUE_PAIR Home: 2048 samples, EOF+1 rejected, exact 160 accepted, 159 rejected, empty vs zero, Esc and stale same-track guard, projected [200,640), audio and sibling IDs intact");
        }
        async Task Arrange(Page p){
            await p.Fill(A("Sound"),fileA);await p.Fill(A("TrimStartSample"),"0.0125");await p.Fill(A("TrimEndSample"),"0.061");
            await p.Fill(A("Volume"),"75");await p.Click(A("Loop"));
            await p.Fill(B("Sound"),fileB);await p.Fill(B("TrimStartSample"),"0.0225");await p.Fill(B("Volume"),"40");
            await p.Fill(Mode("Closed"),"single");
            await p.Fill(Track("Closed","[data-caption-part=text]"),"[탁]");
            await p.Fill(Track("Closed","[data-caption-part=speaker]"),"직접 화자");
            await p.Fill(Mode("Standard"),"segments");
            // Author out of order. Overlaps sort by source time, ties by insertion.
            async Task Add(int i,string start,string end,string text){
                await p.Click(Track("Standard","[data-add-cue]"));
                await p.Fill(Cue(i,"end"),end);
                await p.Fill(Cue(i,"start"),start);
                await p.Fill(Cue(i,"text"),text);
            }
            await Add(1,"0.025","0.055","끝");
            await Add(2,"0.011","0.04","준비");
            await Add(3,"0.025","0.055","옆");
            var lastValid=(await p.Eval(Inside(rawTrack))).S();
            await p.Fill(Cue(3,"end"),"0.026");await p.Wait(C("#layout-save")+".disabled");
            await p.Wait(Inside(rawTrack+"==="+J(lastValid))+"&&"+Cue(3,"end")+".getAttribute('aria-invalid')==='true'");
            await p.Eval(Cue(3,"end")+".focus()");await p.KeyPress("Escape","Escape",27);
            await p.Wait(Cue(3,"end")+"?.value==='0.055'&&"+Inside(rawTrack+"==="+J(lastValid)));
            await p.Fill(Cue(3,"end"),"0.055");
            await p.Fill(Mode("Standard"),"none");await p.Wait("!"+Cue(1,"text"));
            await p.Fill(C($"[data-layout-properties='{ns}Primary'] [data-sound-seek]"),"0.02");
            await p.Click(C($"[data-layout-properties='{ns}Primary'] [data-sound-add-caption]"));
            await p.Wait(C("dialog[open] [data-sound-add-track=standard]")+".disabled&&"+C("dialog[open] [data-sound-add-track=closed]")+".disabled");
            await p.Click(C("dialog[open] [data-sound-add-cancel]"));
            await p.Fill(Mode("Standard"),"segments");await p.Wait(Cue(3,"text")+"?.value==='옆'");
            await p.Fill(Track("Closed","select","Secondary"),"single");
            await p.Fill(Track("Closed","[data-caption-part=text]","Secondary"),"벨");
            await p.Wait(Inside("layoutDirty().length===11&&!$('layout-save').disabled"));
            await DirectCue(p);
            await IncludeDefinitions(p);
            await p.Fill(Definition("ContentLanguage","DefaultContentLanguage"),"en");
            await p.Fill(Definition(sentence,"En"),"Ahead");
            await p.Fill(Definition(noun,"Ko"),"문");
            await p.Fill(Definition(noun,"En"),"");
            if(author){
                await p.Fill(Track("Standard","div:nth-of-type(2) [data-language-search=Sentence]"),"시작 문장");
                await p.Wait(Sentence()+".querySelector('option[value=\"Sample.Screens::Greeting\"]').hidden");
            }
            await p.Fill(Sentence(),ns+sentence);
            await p.Wait("!"+Cue(2,"text"));
            await p.Fill(Sentence(),"");
            await p.Wait(Cue(2,"text")+"?.value==='앞'");
            await EditRow(p,2);
            await p.Fill(Dialog("[data-caption-reference=Sentence]"),ns+sentence);
            await p.Wait(Dialog("output")+".textContent.includes('나: Ahead')");
            await p.Click(Apply());await p.Wait(Sentence()+".value==="+J(ns+sentence));
            if(author){
                await p.Fill(Track("Closed","[data-language-search=Noun]"),"문지기");
                await p.Wait(Noun()+".querySelector('option[value=\"Sample.Screens::Guide\"]').hidden");
            }
            await p.Wait(Inside("!cueSession&&!layoutState.scheduled"));
            await p.Click(Track("Closed","[data-edit-cue]"));
            await p.Fill(Dialog("[data-caption-reference=Noun]"),ns+noun);
            await p.Wait(Dialog("output")+".textContent.includes('[문: 탁]')");await p.Click(Apply());
            await p.Wait(Track("Closed","[data-resolved=Noun]")+"?.textContent==='문 · ko (대체)'");
            await p.Wait(Inside("layoutDirty().length===15&&!$('layout-save').disabled"));
        }
        void Equal(JsonNode? actual,int[] expected,string where){
            var values=actual!.AsArray().Select(n=>n!.GetValue<int>()).ToArray();
            That(values.SequenceEqual(expected),where+" mismatch "+values.Length+" samples, expected "+expected.Length);
        }
        const string capture="""
            (()=>{
              window.audioLog=[];window.stoppedSources=new Set();
              const stop=AudioBufferSourceNode.prototype.stop;
              AudioBufferSourceNode.prototype.stop=function(...args){stoppedSources.add(this);return stop.apply(this,args)};
              const start=AudioBufferSourceNode.prototype.start;
              AudioBufferSourceNode.prototype.start=function(...args){
                const b=this.buffer;
                if(b.sampleRate!==16000||b.numberOfChannels!==1)throw Error('Unexpected format');
                audioLog.push({when:args[0]??0,loop:this.loop,seconds:b.duration,samples:Array.from(b.getChannelData(0),x=>x*32768),node:this});
                return start.apply(this,args)
              }
            })()
            """;
        if(scope){
            await using var shared=await StartHome(config);
            await using var owner=await Open(shared);
            async Task<Page> Join(string options){
                var invite=await shared.ParticipantReply("invite screens "+options,true);
                var peer=await browser.NewPage(shared.Url+"project/screens/");
                await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));
                await peer.Wait("connected===true");return peer;
            }
            await using var observer=await Join("Reader scoped-viewer "+ns+"Greeting");
            await using var editor=await Join("Editor editor");
            await CreateDefinitions(owner);
            string id=ns+sentence;
            await editor.Wait("catalogEntries.get("+J(id)+")?.displayName==='시작 문장'");
            await editor.Open(id);await editor.Confirm(id,"En","Hello");
            await editor.Input(id,"En","peer private");await editor.Close(id);
            const string path="/project/screens/api/";
            foreach(var peer in new[]{observer,editor})
                That(await Api(peer,path+"propose",new{id=ns+"Primary",field="StandardCaptions",version=0})==403,"Participant proposed a caption");
            Console.WriteLine("CUE_SCOPE: scoped viewer and guest editor denied 403");
            var query=new{panels=Array.Empty<string>(),definitionsOnly=true};
            var anchor=(await owner.Eval(Inside("schemaEditBootstrap.get('Confectory.Language/Sentence').owner"))).S();
            var spriteQuery=new{panels=Array.Empty<string>(),spritesOnly=true};
            That(await Api(observer,path+"layout-hierarchy",spriteQuery)==403&&await Api(editor,path+"layout-hierarchy",spriteQuery)==403&&
                await Api(editor,path+"propose",new{id=anchor,field="reuse:create:Confectory.RenderAuthoring/Sprite:Other",version=0})==403&&
                (await editor.Eval("$('sprite-open').hidden"))!.GetValue<bool>(),"Sprite authoring escaped the owner scope");
            That(await Api(observer,path+"read",new{id})==403&&await Api(observer,path+"layout-hierarchy",query)==403&&
                await Api(editor,path+"layout-hierarchy",query)==403&&await Api(editor,path+"propose",new{id=anchor,field="reuse:create:Confectory.Language/Sentence:Extra",version=1})==403&&
                (await observer.Eval("catalogEntries.size===1&&$('language-open').hidden&&!catalogEntries.has("+J(id)+")"))!.GetValue<bool>(),"Definition leaked outside participant scope");
            await owner.Eval(Inside("openObject("+J(id)+")"));
            string State(string key)=>Inside(Page.State(id,key));
            await owner.Fill(State("Ko")+".input","환영합니다");await owner.Click(State("Ko")+".save");
            await owner.Wait(State("Ko")+".saved.value==='환영합니다'&&!"+State("Ko")+".pending");
            await owner.Fill(State("En")+".input","owner private");await owner.Click(State("En")+".save");
            await editor.Wait("documents.get("+J(id)+").fields.get('En').incoming?.needsDecision===true");
            await editor.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await owner.Wait("!"+State("En")+".pending&&"+State("En")+".dirty");
            await editor.Open(id);await editor.Confirm(id,"Ko","환영합니다");await editor.Confirm(id,"En","Hello");
            That((await editor.Eval(Page.State(id,"En")+".input.value==='peer private'"))!.GetValue<bool>()&&
                (await owner.Eval(State("En")+".input.value==='owner private'"))!.GetValue<bool>()&&Frames(store).Count==3,"Rebuttal changed revisions or either local draft");
            await owner.Fill(State("Name")+".input","문지기");await owner.Click(State("Name")+".save");
            await owner.Wait("!"+State("Name")+".pending&&"+State("Name")+".state.textContent.includes('정의 이름')");
            That(Frames(store).Count==3&&(await owner.Eval(State("Name")+".dirty"))!.GetValue<bool>(),"Conflicting name lost or committed");
            Same(source,original);
            pass("Creator and two guest contexts: scoped read refusal, protected creation, disjoint translation, closed editor rebuttal preserves both drafts and duplicate name rejected");
            return;
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host)){
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");
            async Task<string> Import(string name,int rev){
                string path=Path.Combine(tools.Root,(author?"named-":"")+name+".wav");HostTools.WriteFixture(path,Wave(name));
                await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
                var id=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(Q("#resource-import"));
                await p.Wait(model+".resources.revision==="+rev+"&&"+model+".resourceDraft===null");
                return J(new{id,hash=Hash(Wave(name))});
            }
            fileA=await Import("knock",1);fileB=await Import("bell",2);
            await p.Click(Q("#resource-close"));
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            if(author)await CreateDefinitions(p);
            await Preview(p);
            await Arrange(p);
            string Cut(string key)=>Inside("layoutValue('Sample.Screens::Primary','Trim"+key+"Sample')");
            await p.Fill(A("TrimEndSample"),"0.013");await p.Wait(C("#layout-save")+".disabled&&"+Cut("End")+"===976");
            await p.Fill(A("TrimEndSample"),"0.0224375");await p.Wait(A("TrimEndSample")+".getAttribute('aria-invalid')==='true'&&"+Cut("End")+"===976");
            await p.Fill(A("TrimEndSample"),"0.0225");await p.Wait(Cut("End")+"===360");
            await p.Fill(A("TrimEndSample"),"");await p.Wait(Cut("End")+"===0");
            foreach(var invalid in new[]{"","0.128"}){
                await p.Fill(A("TrimStartSample"),invalid);
                await p.Wait(A("TrimStartSample")+".getAttribute('aria-invalid')==='true'&&"+Cut("Start")+"===200");
                await p.Eval(A("TrimStartSample")+".focus()");await p.KeyPress("Escape","Escape",27);
                await p.Wait(A("TrimStartSample")+".value==='0.0125'&&"+Inside("!layoutState.scheduled"));
            }
            await p.Fill(A("TrimStartSample"),"0");await p.Wait(Cut("Start")+"===0");
            await p.Fill(A("TrimStartSample"),"0.0125");await p.Fill(A("TrimEndSample"),"0.061");
            Console.WriteLine("CUE_TRIM: exact 159 rejected and 160 accepted, blank end EOF, blank start and EOF start rejected, Esc and explicit zero preserved");
            await p.Click(C("#layout-close"));await Preview(p);
            await p.Wait(A("Loop")+".checked&&"+A("TrimStartSample")+".value==='0.0125'&&"+B("TrimEndSample")+".value===''");
            string PreviewControl(string part)=>C($"[data-layout-properties='{ns}Primary'] "+part);
            var lane=PreviewControl("[data-sound-cue-lane=standard]");
            await p.Wait("Array.from("+lane+".children,b=>b.textContent+'@'+b.style.top).join('|')==='Ahead@0px|끝@26px|옆@52px'");
            string Pop(string selector="")=>C("[data-sound-caption-editor]:popover-open "+selector);
            string Part(string name)=>Pop("[data-caption-part="+name+"]");
            string Prop(string name,string selector)=>C($"[data-layout-properties='{ns+name}'] "+selector);
            string Active()=>frame+".contentDocument.activeElement";
            async Task ClickReal(string selector){
                var pt=await p.Eval("(()=>{const f="+frame+",b="+selector+";b.scrollIntoView({block:'center',inline:'nearest'});const r=b.getBoundingClientRect(),a=f.getBoundingClientRect();return [a.x+f.clientLeft+r.x+r.width/2,a.y+f.clientTop+r.y+r.height/2]})()");
                await p.PointerClickAt(pt![0].D(),pt[1].D());
            }
            async Task EscapeTo(string target){
                await p.KeyPress("Escape","Escape",27);
                await p.Wait("!"+Pop()+"&&"+Active()+"==="+target);
            }
            await ClickReal(lane+".children[2]");
            await p.Wait(Pop()+"&&"+Active()+"==="+Pop()+"&&"+Part("text")+".value==='옆'");
            var box=await p.Eval(Inside("(()=>{const r=document.querySelector('[data-sound-caption-editor]').getBoundingClientRect();return [r.x,r.y,innerWidth-r.right,innerHeight-r.bottom]})()"));
            That(box!.AsArray().All(x=>x.D()>=7),"Cue panel outside viewport "+box);
            await p.Fill(Part("end"),"0.027");
            await p.Wait(Part("end")+".getAttribute('aria-invalid')==='true'&&"+Part("end")+".value==='0.055'&&"+Cue(3,"end")+".value==='0.055'");
            await p.Fill(Part("start"),"0.026");await p.Wait(Cue(3,"start")+".value==='0.026'");
            await p.Click(Pop("[data-sound-cue-seek]"));await p.Wait(PreviewControl("[data-sound-seek]")+".valueAsNumber===0.026");
            await p.Fill(Part("start"),"0.025");
            await p.Fill(Part("text"),"옆 편집");await p.Wait(Cue(3,"text")+".value==='옆 편집'&&"+Cue(1,"text")+".value==='끝'");
            await p.Eval(Part("text")+".focus()");await EscapeTo(lane+".children[2]");
            await p.Click(lane+".children[2]");await p.Fill(Part("text"),"옆");
            await p.Wait(lane+".children[2].textContent==='옆'");
            var closed=PreviewControl("[data-sound-cue-lane=closed] button");
            await p.Click(closed);
            await p.Wait(Pop()+"?.dataset.soundCaptionEditor==='closed'&&"+Pop("[data-caption-reference=Noun]")+".value==="+J(ns+noun));
            await p.Click(Pop("[data-sound-caption-close]"));await p.Wait(Active()+"==="+closed);
            await p.Click(lane+".children[0]");
            await p.Wait(Pop("[data-caption-reference=Sentence]")+".value==="+J(ns+sentence));
            await p.Fill(Pop("[data-caption-reference=Sentence]"),"");await p.Wait(Part("text")+"?.value==='앞'");
            await p.Fill(Pop("[data-caption-reference=Sentence]"),ns+sentence);
            await p.Wait(Sentence()+".value==="+J(ns+sentence)+"&&"+Pop("[data-resolved=Sentence]")+"?.textContent.includes('Ahead')");
            var wave=PreviewControl("canvas[data-sound-waveform]");
            await p.Eval(wave+".scrollIntoView({block:'center'})");
            // The floating editor can cover the transport. Hit a visible piece of the waveform.
            await p.Wait(Inside("!layoutState.scheduled"));
            var outside=await p.Eval("(()=>{const f="+frame+",c="+wave+",r=c.getBoundingClientRect(),a=f.getBoundingClientRect();"+
                "for(let i=1;i<20;i++){const x=r.x+r.width*i/20,y=r.y+r.height/2;if(f.contentDocument.elementFromPoint(x,y)===c)"+
                "return [a.x+f.clientLeft+x,a.y+f.clientTop+y,i/20]}throw Error('No exposed waveform')})()");
            await p.PointerClickAt(outside![0].D(),outside[1].D());
            await p.Wait("!"+Pop()+"&&Math.abs("+PreviewControl("[data-sound-seek]")+".valueAsNumber/"+PreviewControl("[data-sound-seek]")+".max-"+J(outside[2].D())+")<0.01");
            // Exercise conversion and deletion on the second action without altering
            // the first action, including a nonempty dormant track.
            string Tail(string selector)=>Prop("Secondary",selector);
            string tailLane=Tail("[data-sound-cue-lane=closed]"),tailAdd=Tail("[data-sound-add-caption]");
            var tailMode=Track("Closed","select","Secondary");
            var tailText=Track("Closed","[data-caption-part=text]","Secondary");
            var trail=new List<string>();
            await p.Click(tailLane+".firstElementChild");
            await p.Fill(Part("start"),"0.04");
            await p.Wait(tailMode+".value==='segments'&&"+tailLane+".firstElementChild.dataset.soundCueBlock!=='single'&&"+Part("text")+".value==='벨'");
            await p.Fill(Part("end"),"0.08");await p.Fill(Part("text"),"구간");
            await p.Wait(tailText+".value==='구간'");
            await p.Click(Pop("[data-sound-caption-close]"));
            await p.Fill(tailMode,"single");await p.Wait(tailText+".value==='벨'");
            await p.Click(tailLane+".firstElementChild");await p.Fill(Part("start"),"0.05");
            await p.Wait(Part("start")+".value==='0'&&"+Pop("[role=status]")+".textContent.includes('보관')");
            await p.Click(Pop("[data-sound-cue-delete]"));
            await p.Wait(tailMode+".value==='none'&&"+Active()+"==="+tailAdd);
            await p.Fill(tailMode,"segments");await p.Wait(tailText+"?.value==='구간'");
            foreach(var (at,label) in new[]{("0.1","뒤"),("0.025","앞")}){
                await p.Fill(Tail("[data-sound-seek]"),at);await p.Click(tailAdd);
                await p.Click(C("dialog[open] [data-sound-add-track=closed]"));
                await p.Wait(Part("start")+"?.value==="+J(at));
                await p.Fill(Part("text"),label);
                await p.Wait("Array.from("+tailLane+".children).some(b=>b.textContent==="+J(label)+")");
                await p.Click(Pop("[data-sound-caption-close]"));
            }
            await p.Wait("Array.from("+tailLane+".children,b=>b.textContent).join('|')==='앞|구간|뒤'");
            foreach(var (index,next) in new[]{(1,"뒤"),(1,"앞"),(0,"")}){
                await p.Click(tailLane+".children["+index+"]");
                await p.Click(Pop("[data-sound-cue-delete]"));
                if(next=="")await p.Wait(Active()+"==="+tailAdd+"&&"+tailMode+".value==='none'");
                else await p.Wait(Active()+".dataset.soundCueBlock&&"+Active()+".textContent==="+J(next)+"&&"+tailLane+".contains("+Active()+")");
                trail.Add((await p.Eval(Active()+".textContent")).S());
            }
            await p.Fill(tailMode,"single");await p.Fill(tailText,"벨");
            await p.Wait(Inside("layoutDirty().length===11&&!layoutState.scheduled"));
            await IncludeDefinitions(p);
            await p.Wait(Inside("layoutDirty().length===15&&!$('layout-save').disabled"));
            That(Frames(store).Count==created,"Cue popup or delete committed a draft");
            File.WriteAllText(Path.Combine(evidence,"cue-editor.json"),J(new{box,trail,outside,beforeSave=Frames(store).Count,
                names=await p.Eval("Array.from("+lane+".children,b=>b.textContent)"),closedName=await p.Eval(closed+".textContent")}));
            await p.Fill(PreviewControl("[data-sound-seek]"),"0.03");
            foreach(var (mode,expectedText) in new[]{("standard","나: Ahead · 끝 · 옆"),("closed","[문: 탁]"),("both",overlap)}){
                await p.Click(PreviewControl("[data-sound-preview-mode="+mode+"]"));
                await p.Wait(PreviewControl("[data-caption-preview]")+".textContent==="+J(expectedText));
            }
            await p.Click(PreviewControl("[data-sound-nav=start]"));
            await p.Eval(Inside(capture));
            await Listen(p,"Primary");
            await p.Wait(Inside("audioLog.length===1&&audioLog[0].loop&&audioLog[0].seconds===776/16000&&wavePreview?.context.state==='running'"));
            await p.Wait(Inside("wavePreview?.output?.textContent==="+J(overlap)));
            Equal(await p.Eval(Inside("audioLog[0].samples")),first,"loop preview");
            await Listen(p,"Secondary");
            await p.Wait(Inside("audioLog.length===2&&audioLog[0].node.context.state==='closed'&&!audioLog[1].loop&&audioLog[1].seconds===3160/16000"));
            Equal(await p.Eval(Inside("audioLog[1].samples")),second,"tail preview");
            await p.Wait(Inside("wavePreview===null"));
            await Listen(p,"Primary");await p.Wait(Inside("audioLog.length===3"));
            await Listen(p,"Primary");await p.Wait(Inside("!wavePreview&&audioLog[2].node.context.state==='closed'"));
            await Listen(p,"Primary");await p.Wait(Inside("audioLog.length===4"));
            await p.Click(C("#layout-close"));await p.Wait(Inside("!wavePreview&&audioLog[3].node.context.state==='closed'"));
            await Preview(p);
            await IncludeDefinitions(p);
            await p.Wait(Definition(sentence,"En")+".value==='Ahead'&&"+Sentence()+".value==="+J(ns+sentence));
            That((await p.Eval(Inside("documents.get('Sample.Screens::"+sentence+"').fields.get('En').saved.value"))).S()=="Hello","Draft reached confirmed state");
            That((await p.Eval(Inside("readSnapshot('Sample.Screens::"+sentence+"').then(row=>row.fields.En.value)"))).S()=="Hello","Unconfirmed translation visible on server");
            That(Frames(store).Count==created,"Listening or closing published a draft");
            async Task Save(int revision){
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+revision+"&&!"+C("#layout-undo")+".disabled");
            }
            await Save(created+1);await p.Click(C("#layout-undo"));
            await p.Wait(model+".info.revision==="+(created+2)+"&&!"+A("Loop")+".checked&&"+A("Sound")+".value===''&&"+A("TrimEndSample")+".value===''&&"+B("Volume")+".value==='100'");
            await p.Wait(Mode("Standard")+".value==='none'&&"+Mode("Closed")+".value==='none'");
            await p.Wait(Definition(sentence,"En")+".value==='Hello'&&"+Definition(noun,"En")+".value==='Guide'&&"+Definition("ContentLanguage","DefaultContentLanguage")+".value==='ko'");
            await Arrange(p);await Save(created+3);
            await p.Wait(Inside("layoutDirty().length===0"));
            var journal=Frames(store).Skip(created).Select(f=>f.Commit["Changes"]!.AsArray().ToDictionary(
                c=>c!["Target"]!["ObjectId"].S()+"."+c["Target"]!["FieldId"].S(),c=>c!["Value"])).ToArray();
            That(journal.Length==3&&journal.All(r=>r.Count==15&&r.Keys.ToHashSet().SetEquals(journal[0].Keys))&&
                journal[1].Where(pair=>pair.Key.EndsWith("Captions",StringComparison.Ordinal)).All(pair=>pair.Value.S()==""),
                "Caption and region edit did not round-trip together");
            File.WriteAllText(Path.Combine(evidence,"caption-groups.json"),J(journal));
            if(author){
                async Task Rename(){
                    await p.Fill(Definition(sentence,"Name"),"출발 알림");
                    await p.Fill(Definition(noun,"Name"),"입구 관리인");
                    await p.Wait(Inside("layoutDirty().length===2&&!$('layout-save').disabled"));
                }
                await Rename();await Save(6);
                await p.Wait(Sentence()+".selectedOptions[0].textContent.includes('출발 알림')&&"+Noun()+".selectedOptions[0].textContent.includes('입구 관리인')");
                await p.Click(C("#layout-undo"));
                await p.Wait(model+".info.revision===7&&"+Definition(sentence,"Name")+".value==='시작 문장'&&"+Definition(noun,"Name")+".value==='문지기'");
                await Rename();await Save(8);
                await p.Wait(Inside("layoutDirty().length===0"));
                var records=Frames(store).Select(f=>f.Commit["Changes"]).ToArray();
                That(records.Length==8&&records.Take(2).All(row=>row!.AsArray().Count==15)&&
                    records.Skip(5).All(row=>row!.AsArray().Count==2&&row.AsArray().All(c=>c!["Target"]!["FieldId"].S()=="Name")),"Definition save or rename group split");
                File.WriteAllText(Path.Combine(evidence,"definition-groups.json"),J(records));
                foreach(var id in new[]{sentence,noun}){
                    await p.Click(C($"[data-protected-definition='{ns+id}']"));
                    await p.Wait(C("#layout-status")+".textContent.includes('사용 중')&&"+C("#layout-status")+".textContent.includes("+J(id==sentence?"출발 알림":"입구 관리인")+")");
                    var blockedDelete=await p.Eval(Inside("(async()=>{try{await call('/api/propose',{id:"+J(ns+id)+",field:'$semantic-presence',version:0});return false}catch(e){return e.code==='protected_definition'&&e.message.includes('사용 중')}})()"));
                    That(blockedDelete!.GetValue<bool>()&&Frames(store).Count==final,"Bound language definition retirement allowed");
                }
                pass("Rename both linked definitions in one group, Undo and reapply without rewriting captions; bound definitions protected");
            }
            var badTrack=await p.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::Primary').fields.get('StandardCaptions'),v=JSON.parse(f.saved.value);v.cues[1].id=v.cues[0].id;const t=target(f,f.saved.version),r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:JSON.stringify(v)});return false}catch(e){return e.message.includes('위젯')}})()"));
            That(badTrack!.GetValue<bool>()&&Frames(store).Count==final,"Duplicate cue identity accepted");
            foreach(string wrong in new[]{ns+noun,"Other.Pack::Greeting"}){
                string invalid="(async()=>{const f=documents.get('Sample.Screens::Primary').fields.get('StandardCaptions'),v=JSON.parse(f.saved.value);v.cues[1].sentenceId="+J(wrong)+";const t=target(f,f.saved.version),r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:JSON.stringify(v)});return false}catch(e){return e.message.includes('위젯')}})()";
                That((await p.Eval(Inside(invalid)))!.GetValue<bool>()&&Frames(store).Count==final,"Wrong caption reference accepted");
            }
            // Validate the effective duration even for direct object saves.
            var blocked=await p.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::Secondary').fields.get('TrimStartSample'),t=target(f,f.saved.version),r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:3520});return false}catch(e){return e.message.includes('위젯')}})()"));
            That(blocked!.GetValue<bool>()&&Frames(store).Count==final,"Empty region accepted or Save split");
            if(host.Trace is {} trace){
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Source, compiler or project assembly used during sound Save");
            }
            pass("Widget WAV owner preview, exact source ranges, switch / stop / close, invalid region refused, atomic Save and Undo");
        }
        string detached=Path.Combine(tools.Root,author?"named-sound-detached":"sound-detached");
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            if(author){
                // The editor locale must not override confirmed game/clip language.
                await p.Click(Q("#app-language"));await p.Click(Q("[data-language-option=ja]"));
                await p.Click(Q("#language-preferences button"));
                await p.Wait(Inside("document.documentElement.lang==='ja'"));
            }
            await Preview(p);
            await p.Wait(A("Loop")+".checked&&"+A("TrimEndSample")+".value==='0.061'&&"+B("TrimStartSample")+".value==='0.0225'");
            await EditRow(p,2);
            await p.Fill(Input("speaker"),"다른 화자");await p.Fill(Input("end"),"0.06");await p.Click(Apply());
            await p.Wait(Cue(2,"speaker")+".value==='다른 화자'");
            await EditRow(p,2);await p.Click(Dialog("[data-cue-restore]"));
            await p.Wait(Input("speaker")+".value==='나'&&"+Input("end")+".value==='0.04'&&"+Cue(2,"speaker")+".value==='다른 화자'");
            await p.Click(Apply());await p.Wait(Inside("!cueSession&&layoutDirty().length===0"));
            That(Frames(store).Count==final,"Restoring the confirmed cue wrote data");
            Console.WriteLine("CUE_RESTORE: exact ID reload and draft-only restore, journal unchanged");
            await p.Click(A("Loop"));await p.Fill(A("TrimEndSample"),"0.095");await p.Fill(B("Volume"),"10");
            await p.Wait(Cue(2,"speaker")+".value==='나'&&"+Cue(2,"start")+".value==='0.01'");
            await IncludeDefinitions(p);
            await p.Wait(Sentence()+".value==="+J(ns+sentence)+"&&"+Noun()+".value==="+J(ns+noun)+"&&"+Definition(sentence,"En")+".value==='Ahead'");
            if(author)await p.Wait(Definition(sentence,"Name")+".value==='출발 알림'&&"+Definition(noun,"Name")+".value==='입구 관리인'");
            await p.Fill(Definition(sentence,"En"),"미저장");
            await p.Wait(Track("Standard","[data-resolved=Sentence]")+".textContent==='미저장 · en'");
            await p.Wait(Inside("layoutDirty().length===4"));
            That((await p.Eval(Inside("readSnapshot('Sample.Screens::"+sentence+"').then(row=>row.fields.En.value)"))).S()=="Ahead","Unconfirmed edit leaked to Build source");
            async Task<string> Job(bool run){
                await p.Click(Q(run?"#run-preview":"#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["revision"].I()==final&&review["resourceRevision"].I()==2,"Unconfirmed sound settings in approval");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=run?"running":"completed";
                await p.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()==state,"Sound job failed "+host.FailureReason(id));return id;
            }
            string build=await Job(false);
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build),"reconstruction-receipt.json")));
            foreach(string file in Directory.GetFiles(receipt["report"]!["output"].S(),"*",SearchOption.AllDirectories)){
                string copy=Path.Combine(detached,Path.GetRelativePath(receipt["report"]!["output"].S(),file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(file));
            }
            string run=await Job(true),job=model+".jobs.find(j=>j.id==="+J(run)+")",canvas=Q("#run-surface");
            await p.Wait("runOutput?.audioAvailable&&"+job+".frame.inputEnabled&&"+job+".frame.mode==='running'");
            await p.Eval(capture);
            await p.PointerClick(Q("#run-audio-toggle"));await p.Wait("runOutput?.context?.state==='running'&&!!runOutput.audioCursor&&"+Inside("gameAudioOn"));
            async Task Key(bool loop){
                // Audio and surface have independent cursors. A hidden canvas
                // cannot acquire focus before the first verified frame.
                await p.Wait("runOutput?.surfaceCursor&&!"+canvas+".hidden&&"+canvas+".offsetWidth>0");
                await p.Eval(canvas+".focus()");await p.Wait("document.activeElement==="+canvas);
                if(loop)await p.KeyPress("Enter","Enter",13);else await p.KeyPress(" ","Space",32);
            }
            string output=Q("#run-captions"),selector=Q("#run-caption-mode");
            await p.Eval("""
                (()=>{
                  const node=document.querySelector('#run-captions');
                  window.captionLog=[];window.captionOverflow=false;
                  new MutationObserver(()=>{
                    if(captionLog.length>=8192){window.captionOverflow=true;return}
                    captionLog.push({text:node.textContent,time:runOutput?.context?.currentTime??null,mode:document.querySelector('#run-caption-mode').value});
                  }).observe(node,{childList:true})
                })()
                """);
            // Postpone one subsequent Home read. No fake clock, synthesized
            // packets or substitute playback: observe the native PCM stream.
            bool delayed=!author;
            if(delayed)await p.Eval("""
                (()=>{
                  const consume=consumeRunAudio;
                  window.audioStall=null;
                  consumeRunAudio=async function(state,packet,generation){
                    await consume(state,packet,generation);
                    if(!audioStall&&state.context&&packet.chunks?.some(c=>c.replace)){
                      const t=state.context.currentTime;
                      window.audioStall={at:t,queued:state.next-t,count:audioLog.length};
                      await new Promise(resolve=>setTimeout(resolve,265));
                      audioStall.elapsed=state.context?.currentTime-t;
                    }
                  };
                })()
                """);
            try{
                await Key(true);await p.Wait(job+".frame.inputAck===1&&audioLog.length>="+(delayed?10:5));
                Equal(await p.Eval("audioLog.slice(0,5).flatMap(x=>x.samples)"),Enumerable.Range(0,6000).Select(i=>first[i%first.Length]).ToArray(),"game loop");
                var clock=await p.Eval("audioLog.slice(0,5).map(x=>({when:x.when,seconds:x.seconds}))");
                File.WriteAllText(Path.Combine(evidence,"sound-clock.json"),J(clock));
                if(delayed){
                    var probe=await p.Eval("({stall:audioStall,times:audioLog.slice(0,10).map(x=>x.when)})");
                    File.WriteAllText(Path.Combine(evidence,"sound-delay.json"),J(probe));
                    That(probe!["stall"]!["elapsed"].D()>=0.24&&probe["stall"]!["count"].I()<10,"No observable delayed read");
                    Equal(await p.Eval("audioLog.slice(0,10).flatMap(x=>x.samples)"),Enumerable.Range(0,12000).Select(i=>first[i%first.Length]).ToArray(),"delayed reader PCM");
                    for(int n=1;n<10;n++)
                        That(Math.Abs(probe["times"]![n].D()-probe["times"]![0].D()-n*.075)<1e-6,"Delayed read interrupted playback: "+J(probe));
                }
                for(int i=0;i<5;i++){
                    var t=clock![i]!;
                    That(Math.Abs(t["seconds"].D()-0.075)<1e-9&&Math.Abs(t["when"].D()-clock[0]!["when"].D()-i*0.075)<1e-6,
                        "Loop discontinuity at WebAudio block "+i+": "+J(clock));
                }
                await p.Wait("captionLog.filter(x=>x.text==="+J(overlap)+").length>=2&&captionLog.some(x=>x.text==='[문: 탁]')");
                await p.Fill(selector,"closed");await p.Wait(output+".textContent==='[문: 탁]'");
                await p.Fill(selector,"standard");await p.Wait(output+".textContent==='나: Ahead · 끝 · 옆'");
                await p.Fill(selector,"off");await p.Wait(output+".hidden&&!"+output+".textContent");
                await p.Fill(selector,"both");await p.Wait(output+".textContent.includes('탁')");
                // Mode-selection and polling can outlast the initial queue. Start a
                // fresh loop with real input, then switch while it is still queued.
                await p.Eval("window.priorCount=audioLog.length");
                await Key(true);
                await p.Wait("audioLog.length>=priorCount+3&&runOutput.captionBlocks.some(b=>b.offset===0&&b.frames===776&&b.start>=audioLog[priorCount].when)");
                // Preview receives its own acknowledgement. sceneInputSending
                // belongs to the separate A/B experiment controls. Only ask
                // Home for a fresh read when the preview still needs one.
                await p.Wait("runOutput&&!runOutput.sending&&!runOutput.inputs.length");
                if((await p.Eval(job+".frame.inputPending||"+job+".frame.inputAck!==2"))!.GetValue<bool>())
                    await p.Eval("clearTimeout(statusTimer);refreshStatus(selected,statusEpoch)");
                await p.Wait(job+".frame.inputAck===2&&!"+job+".frame.inputPending&&document.activeElement==="+canvas);
                var queued=await p.Eval("(()=>{window.firstNodes=new Set(runOutput.sources);stoppedSources.clear();return {count:firstNodes.size,remaining:runOutput.next-runOutput.context.currentTime}})()");
                That(queued!["count"].I()>0&&queued["remaining"].D()>0,"Replacement precondition requires a live queue");
                await p.KeyPress(" ","Space",32);
                await p.Wait(job+".frame.inputAck===3&&audioLog.at(-1).samples.length===760");
                await p.Wait("![...runOutput.sources].some(n=>firstNodes.has(n))");
                var retired=await p.Eval("[...firstNodes].filter(n=>stoppedSources.has(n)).length");
                File.WriteAllText(Path.Combine(evidence,"replacement.json"),J(new{queued,retired}));
                That(retired.I()>0,"No scheduled loop voice retired on replacement");
                await p.Wait("captionLog.some(x=>x.text==='(벨)')&&runOutput.sources.size===0&&"+output+".hidden&&!"+output+".textContent");
                That((await p.Eval("captionLog.slice(captionLog.findIndex(x=>x.text==='(벨)')).every(x=>!x.text||x.text==='(벨)')&&!captionLog.some(x=>x.text.includes('미저장'))"))!.GetValue<bool>(),"Stale or private caption played");
                Equal(await p.Eval("audioLog.slice(-3).flatMap(x=>x.samples)"),second,"game tail");
                await p.Wait("audioLog.slice(-3).reduce((s,x)=>s+x.samples.length,0)===3160");
                int quiet=(await p.Eval("audioLog.length")).I();
                await Key(true);await p.Wait(job+".frame.inputAck===4&&audioLog.length>="+(quiet+2));
                Equal(await p.Eval("audioLog.slice("+quiet+","+(quiet+2)+").flatMap(x=>x.samples)"),Enumerable.Range(0,2400).Select(i=>first[i%first.Length]).ToArray(),"loop restart");
                await p.Wait(output+".textContent.includes('탁')");
                That((await p.Eval("!captionOverflow"))!.GetValue<bool>(),"Caption evidence saturated");
                File.WriteAllText(Path.Combine(evidence,"captions.json"),J(await p.Eval("captionLog")));
                await p.Eval("window.retired=runOutput;window.retiredContext=runOutput.context");
                await p.Click(Q("#stop"));await p.Wait(job+".state==='cancelled'&&!runOutput&&!retired.sources.size&&retiredContext.state==='closed'&&"+Inside("!gameAudioOn"),120);
                await p.Wait(output+".hidden&&!"+output+".textContent");
            }catch{
                await File.WriteAllTextAsync(Path.Combine(evidence,"caption-failure.json"),J(await p.Eval("captionLog")));
                var observed=await p.Eval("({ack:"+job+".frame?.inputAck,pending:"+job+".frame?.inputPending,sending:runOutput?.sending,focus:document.activeElement?.id,focused:document.hasFocus(),context:runOutput?.context?.state,scheduled:runOutput?.samplesScheduled,label:document.querySelector('#run-audio-status').textContent,chunks:audioLog.slice(-20).map(x=>x.samples.length)})");
                File.WriteAllText(Path.Combine(evidence,"sound-failure.json"),J(observed));throw;
            }
        }
        Same(source,original);Directory.Move(source,source+"-offline");
        var result=await tools.Command(tools.Dotnet,[Path.Combine(detached,"Confectory.App.dll"),"--check-input","Enter","Space"],30,useTemp:true);
        File.WriteAllText(Path.Combine(evidence,"sound-detached.txt"),result.Out);
        That(result.Code==0&&result.Out.Contains("value=1 pcm="+Digest(first))&&result.Out.Contains("value=2 pcm="+Digest(second)),"Detached ranges differ "+result.Err+result.Out);
        var lines=result.Out.Split('\n').Where(r=>r.StartsWith("captions=",StringComparison.Ordinal)).Select(r=>Parse(r[9..].Trim()).AsArray()).ToArray();
        var expected=new[]{("closed",0,776,"[문: 탁]"),("standard",0,440,"나: Ahead"),("standard",200,680,"끝"),("standard",200,680,"옆"),("closed",0,3160,"(벨)")};
        That(lines.Length==2&&lines[0].Count==4&&lines[1].Count==1&&lines.SelectMany(arr=>arr).Select(row=>
            (row!["track"].S(),row["start"].I(),row["end"].I(),row["text"].S())).SequenceEqual(expected),"Detached caption ranges differ "+result.Out);
        foreach(var (locale,expectedText) in new[]{("ja",author?"나: 어서 오세요":"나: 안녕하세요"),("en-GB","나: Ahead")}){
            var local=await tools.Command(tools.Dotnet,[Path.Combine(detached,"Confectory.App.dll"),"--language="+locale,"--check-input","Enter"],30,useTemp:true);
            File.WriteAllText(Path.Combine(evidence,"detached-"+locale+".txt"),local.Out);
            var resolved=Parse(local.Out.Split('\n').Single(line=>line.StartsWith("captions=",StringComparison.Ordinal))[9..].Trim()).AsArray();
            That(local.Code==0&&local.Out.Contains("value=1 pcm="+Digest(first))&&resolved[0]!["text"].S()=="[문: 탁]"&&resolved[1]!["text"].S()==expectedText,"Locale selection or fallback failed "+local.Out);
        }
        pass("Project Sentence and Noun IDs, explicit authoring, group Undo, stale draft isolation, wrong kind and pack rejected, live English with Korean speaker fallback, detached ja and en-GB");
        pass("WAV captions, owner direct text and fixed speakers, off and re-enable, source overlap order, loop, switch, release, confirmed-only game and detached sample boundaries");
        pass($"Confirmed revision {final}, two native WAV ranges at 16 kHz, continuous loop across chunks, interruption, restart, Run stop, detached game hashes without Home or source");
    }
}
