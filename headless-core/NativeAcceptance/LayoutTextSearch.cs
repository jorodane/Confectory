using static Check;

sealed partial class Scenarios
{
    public async Task LayoutTextSearch()
    {
        const string ns="Sample.Screens::",menu="dialog.find-placement[open]",bar="#desk-find-hit";
        string source=Path.Combine(tools.Root,"find"),store=source+"-store",config=source+"-home.json";
        string sample=CopyWidgetProject(source);
        // The search needs UIOrder and Language. Keep the real declarations,
        // omit the frame renderer, sprite assets and unneeded device packs.
        void Filter(string file,params string[] skip){
            var path=Path.Combine(source,file);
            File.WriteAllLines(path,File.ReadAllLines(path).Where(line=>!skip.Any(line.StartsWith)).ToArray());
        }
        Filter("project.cproj","element Sprite","element Inset","element Wide","registry Confectory.FrameControl",
            "registry Confectory.RunSurface","registry Confectory.RunAudio","registry Confectory.RenderAuthoring");
        Filter("Main.celem","provide Confectory.RenderAuthoring");
        Write(source,"MainBody.celem","implementation Sample.Screens::MainBody for Sample.Screens::Main () -> int { import Confectory.UIOrder::Activate as Activate (int) -> int in Sample.Screens::Context; body common \"MainBody.csbody\"; }");
        Write(source,"MainBody.csbody","return Activate(0);");
        string settings=Path.Combine(source,"ContentLanguage.celem");
        File.WriteAllText(settings,File.ReadAllText(settings).Replace("\"ko\"","\"ja\""));
        foreach(string key in new[]{"Start","Back"}){
            string file=Path.Combine(source,key+".celem");
            File.WriteAllText(file,File.ReadAllText(file).Replace("data Text = \"\"","data Text = \"같은 버튼\""));
        }
        Append(source,"project.cproj","element Twin object \"Twin.celem\"; always Sample.Screens::Twin;");
        Write(source,"Twin.celem",File.ReadAllText(Path.Combine(source,"Guide.celem"))
            .Replace("::Guide","::Twin").Replace("안내자","").Replace("Name = \"\"","Name = \"두 번째 원본\"")
            .Replace("DefaultLocale = \"ko\"","DefaultLocale = \"en\""));
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Layout",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string C(string css)=>E(Q(css));
        string Line(string name)=>"[data-layout-properties='"+ns+name+"'] ";
        string Track(string name,string lane="Standard")=>Line(name)+"[data-caption-track="+lane+"Captions] ";
        string Hit(string name,string field)=>C(menu+" [data-find-layout='"+ns+name+"'][data-find-field='"+field+"']");
        await using var host=await StartHome(config);
        using(var client=new HttpClient()){
            client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token);
            async Task Post(string path,object data){
                using var response=await client.PostAsync(host.Url+path,new StringContent(J(data),System.Text.Encoding.UTF8,"application/json"));
                That(response.IsSuccessStatusCode,path+" "+response.StatusCode);
            }
            await Post("home/open",new{id="screens"});
            int revision=0;
            foreach(var name in new[]{"knock.wav","bell.wav"}){
                var bytes=File.ReadAllBytes(Path.Combine(sample,"sounds",name));
                string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
                var item=new{id=Guid.NewGuid().ToString("N"),name,type="audio/wav",size=bytes.Length,hash,modifiedAt=0,
                    data=Convert.ToBase64String(bytes).Replace('+','-').Replace('/','_')};
                await Post("home/resources/import",new{id="screens",revision,command=Guid.NewGuid().ToString("N"),item,parent=(string?)null});
                revision++;
            }
        }
        Console.WriteLine("Two fixtures on live Home");
        await using var p=await browser.NewPersistentPage(host.Url);
        await p.Viewport(1420,930);
        await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
        await p.Wait("!document.querySelector('#catalog').hidden");await p.Click(Q("#project-list [data-open-project=screens]"));
        await p.Wait("editors.get('screens')?.ready",55);
        foreach(var name in new[]{"Primary","Secondary","Left","Right"}){
            await p.Fill(C("#catalog-search"),ns+name);
            await p.Click(C("[data-select-id='"+ns+name+"']"));
        }
        await p.Fill(C("#catalog-search"),"");
        await p.Eval(E("window.addEventListener('unhandledrejection',e=>window.searchFail=String(e.reason?.stack||e.reason));window.addEventListener('error',e=>window.searchFail=String(e.error?.stack||e.message))"));
        // Use the same Home, project session and tab for language and UIOrder.
        await BrowseDefinition(p,C,ns+"Guide",pointer:true);
        async Task Stable()=>await p.Wait(E("!layoutState.scheduled&&!layoutState.loading"));
        foreach(var id in new[]{"Guide","Greeting"}){
            var check=C("[data-definition='"+ns+id+"']");
            await p.Wait(check);
            if(!(await p.Eval(check+".checked"))!.GetValue<bool>())await p.Click(check);
            await p.Wait(C(Line(id)+"[data-translation=En]"));await Stable();
            await p.Fill(C(Line(id)+"[data-translation=Name]"),"같은 이름");await Stable();
        }
        string guide=C(Line("Guide")+"[data-translation=En]"),plural=C(Line("Guide")+"[data-plural=En]");
        string Slot(string key)=>C("#sentence-words [data-"+key+"]");
        string Hello(string attr)=>C(Line("Greeting")+"[data-"+attr+"]");
        await p.Fill(plural,"Echo Echo");await Stable();
        await p.Fill(Hello("translation=En"),"Echo");await Stable();
        await p.Click(Hello("edit-words=Ko"));await p.Wait(Slot("literal"));
        await p.Fill(Slot("slot-type"),"number");await p.Fill(Slot("slot-name"),"count");
        await p.Eval(Slot("literal")+".setSelectionRange(0,0)");
        await p.Click(Slot("insert-slot"));await p.Click(Slot("apply"));await p.Wait("!"+C("#sentence-words"));
        var sampleInput=Hello("preview-slot");
        await p.Wait(sampleInput);await Stable();
        await p.Fill(sampleInput,"12500");await p.Fill(Hello("sample-language"),"ja");
        Console.WriteLine("Mounted translations "+await p.Eval(Hello("sample-output")+".textContent"));
        await p.Wait(Hello("sample-output")+".textContent.startsWith('12,500안녕')");
        async Task<string> LanguageState()=>(await p.Eval(E("JSON.stringify([currentSpace,workspaceMode,documentTab,[...documents.keys()],[...windows.keys()],"+
            "[...layoutState.selected],layoutDirty().map(f=>[f.row.id,f.name,draftCandidate(f)]),[...slotSamples],[...sentencePreviewLocales],contentLanguage(),helperAssignments.size])"))).S();
        var before=await LanguageState();
        async Task FromGuide(string term){
            await p.Eval(guide+".focus();"+guide+".setSelectionRange(1,3)");
            await p.KeyPress("f","KeyF",70,2);await p.Fill(C(menu+" input"),term);
        }
        async Task ReturnToGuide(){
            await p.KeyPress("Escape","Escape",27);
            await p.Wait("!"+C(bar)+"&&"+guide+".matches(':focus')&&"+guide+".selectionStart===1&&"+guide+".selectionEnd===3");
        }
        await FromGuide("같은 이름");
        await p.Wait(Hit("Guide","Name")+"&&"+Hit("Greeting","Name"));
        await ReturnToGuide();
        await FromGuide("Echo");
        await p.Wait(Hit("Greeting","En")+"&&"+Hit("Guide","En")+"?.dataset.findLanguage==='plural'");
        await p.Click(Hit("Guide","En"));
        await p.Wait(plural+".matches(':focus')&&"+plural+".selectionStart===0&&"+plural+".selectionEnd===4");
        await p.KeyPress("F3","F3",114);
        await p.Wait(plural+".selectionStart===5&&"+plural+".selectionEnd===9");
        await ReturnToGuide();
        var fallback=C(menu+" [data-find-layout='"+ns+"Greeting'][data-find-field=Ko][data-find-language=sample]");
        await FromGuide("12,500");
        await p.Wait(fallback+"?.textContent.includes('ja → ko')");
        await p.Click(fallback);
        await p.Wait(sampleInput+".matches(':focus')&&"+sampleInput+".selectionStart===0&&"+sampleInput+".selectionEnd===5");
        await ReturnToGuide();
        await FromGuide("안녕");await p.Click(fallback);
        await p.Wait(Hello("translation=Ko")+".matches(':focus')&&"+Hello("translation=Ko")+".selectionEnd===2");
        await ReturnToGuide();
        Console.WriteLine("Homonyms, repeated plural offsets, formatted slot, ja -> ko literal offsets, cancel and focus");
        foreach(var flag in new[]{"reconnectBlocked","deleted"}){
            await FromGuide("Echo");
            string prop="documents.get('Sample.Screens::Greeting')."+flag;
            await p.Eval(E(prop+"=true"));await p.Click(Hit("Greeting","En"));
            await p.Wait(C(bar)+"?.textContent.includes('다시 검색')");
            await p.Eval(E(prop+"=false"));await ReturnToGuide();
        }
        await FromGuide("12,500");await p.Fill(sampleInput,"12501");await p.Click(fallback);
        await p.Wait(C(bar)+"?.textContent.includes('다시 검색')");
        await p.Fill(sampleInput,"12500");await ReturnToGuide();
        That(before==await LanguageState()&&Frames(store).Count==0&&host.Results==0,"Search changed language, workspace, documents, drafts, clock or journal");
        Console.WriteLine("Blocked, deleted and changed slot rejected. No language, document, draft or job changes");
        // One word falls back to its Korean base, the other to a gendered
        // English plural. Unqualified visits use the first caret. Token visits restore the precise occurrence.
        string twin=C("[data-definition='"+ns+"Twin']");
        const string form="[data-locale=En][data-noun-form=femininePlural]";
        string Reference(string id)=>C(Line("Greeting")+"[data-translation-preview=De] ~ [data-word-open='"+ns+id+"']");
        await p.Click(twin);await p.Wait(C(Line("Twin")+form));await Stable();
        await p.Fill(C(Line("Twin")+"[data-translation=Name]"),"같은 이름");await Stable();
        await p.Click(C(Line("Twin")+"[data-variants=En] summary"));
        await p.Fill(C(Line("Twin")+form),"Echo Echo");await Stable();
        await p.Fill(Hello("translation=De"),"ABCD");await Stable();
        await p.Click(Hello("edit-words=De"));
        foreach(var (name,offset) in new[]{("Guide",1),("Twin",2),("Twin",4)}){
            await p.Fill(Slot("word"),ns+name);await p.Fill(Slot("number"),"plural");
            await p.Fill(Slot("gender"),"feminine");
            await p.Eval(Slot("literal")+$".setSelectionRange({offset},{offset})");
            await p.Click(Slot("add"));await p.Wait("!"+Slot("apply")+".disabled");
        }
        await p.Click(Slot("apply"));await p.Wait(Reference("Twin"));await Stable();
        var inserted=await LanguageState();
        await p.Wait(Hello("translation-preview=De")+".textContent==='A안내자BEcho EchoCDEcho Echo'");
        await p.Wait(Reference("Twin")+".textContent.includes('de → en')&&"+Reference("Guide")+".textContent.includes('de → ko')");
        string Selected(string n,int a,int b)=>n+".matches(':focus')&&"+n+".selectionStart==="+a+"&&"+n+".selectionEnd==="+b;
        await p.Click(Reference("Guide"));await p.Wait(Selected(C(Line("Guide")+"[data-translation=Ko]"),0,3));
        await p.KeyPress("Escape","Escape",27);await p.Wait(Selected(Hello("translation=De"),1,1));
        await p.Click(Reference("Twin"));await p.Wait(Selected(C(Line("Twin")+form),0,9));
        await p.Click(C("[data-word-return]"));await p.Wait(Selected(Hello("translation=De"),2,2));
        That(inserted==await LanguageState(),"Following word changed translation state");
        string Use(string locale,int index)=>C(Line("Greeting")+"[data-translation-preview="+locale+"] [data-word-use='"+index+"']");
        string Marked(string el)=>el+".getAttribute('aria-pressed')==='true'";
        var last=Use("De",2);
        await p.Click(last);await p.Wait(Marked(last));
        await p.Click(Reference("Twin"));await p.Wait(Selected(C(Line("Twin")+form),0,9));
        await p.KeyPress("Escape","Escape",27);
        await p.Wait(Selected(Hello("translation=De"),4,4)+"&&"+Marked(last));
        await p.KeyPress("Escape","Escape",27);await p.Wait("!("+Marked(last)+")");
        await p.Eval(last+".focus()");await p.KeyPress("Enter","Enter",13);await p.Wait(Marked(last));
        await p.Eval(last+".dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,isComposing:true}))");
        await p.Wait(Marked(last));
        await p.KeyPress("Escape","Escape",27);await p.Wait("!("+Marked(last)+")");
        That(inserted==await LanguageState(),"Occurrence navigation changed the draft");
        // Same spelling and offset, different definitions, repeated reference.
        await p.Click(Hello("edit-words=En"));await p.Wait(Slot("literal"));
        foreach(var name in new[]{"Guide","Twin","Twin"}){
            await p.Fill(Slot("word"),ns+name);await p.Fill(Slot("number"),"plural");
            await p.Fill(Slot("gender"),"feminine");
            await p.Eval(Slot("literal")+".setSelectionRange(1,1)");
            await p.Click(Slot("add"));await p.Wait("!"+Slot("apply")+".disabled");
        }
        await p.Click(Slot("apply"));await p.Wait(Use("En",2));await Stable();
        var repeats=await LanguageState();
        await p.Wait(Hello("translation-preview=En")+".textContent==='EEcho EchoEcho EchoEcho Echocho'");
        foreach(int idx in new[]{0,2,1}){
            var token=Use("En",idx);
            await p.Eval(token+".dispatchEvent(new MouseEvent('dblclick',{bubbles:true,cancelable:true}))");
            var target=C(Line("Greeting")+"[data-word-locale=en][data-word-open='"+ns+(idx==0?"Guide":"Twin")+"']");
            await p.Wait(Marked(token)+"&&"+target+".matches(':focus')");
            await p.Click(target);await p.Wait(Selected(idx==0?plural:C(Line("Twin")+form),0,9));
            await p.Click(C("[data-word-return]"));
            await p.Wait(Selected(Hello("translation=En"),1,1)+"&&"+Marked(token));
        }
        That(repeats==await LanguageState(),"Same-offset token changed draft or selection scope");
        Console.WriteLine("Precise occurrence, equal offsets and labels, IME guard, Esc and original form");
        await p.Click(Use("En",2));await p.Eval(Use("En",2)+".focus()");
        await p.KeyPress("Delete","Delete",46);await p.Wait(Slot("apply"));
        await p.KeyPress("Escape","Escape",27);
        await p.Wait("!"+C("#sentence-words")+"&&"+Marked(Use("En",2))+"&&"+Use("En",2)+".matches(':focus')");
        That(repeats==await LanguageState(),"Cancel changed language drafts or checked scope");
        await p.Click(Use("En",0));await p.Click(Hello("remove-word=En"));
        await p.Click(Slot("apply"));await p.Wait("!"+C("#sentence-words"));await Stable();
        await p.Wait(Hello("translation-preview=En")+".textContent==='EEcho EchoEcho Echocho'");
        await p.Wait(E("JSON.parse(layoutValue('Sample.Screens::Greeting',partsPrefix+'En')).parts.every(p=>p.at===1&&p.nounId==='Sample.Screens::Twin')"));
        That(Frames(store).Count==0,"Token removal saved the draft");
        Console.WriteLine("Canceled one reference and removed only Guide at the same position");

        await p.Click(twin);await Stable();
        var uncheckedState=await LanguageState();
        await p.Click(Reference("Twin"));await p.Wait(Selected(C("[data-word-source='"+ns+"Twin'] "+form),0,9)+"&&!"+twin+".checked");
        await p.KeyPress("Escape","Escape",27);await p.Wait(Selected(Hello("translation=De"),2,2)+"&&!"+C("[data-word-source]"));
        foreach(var flag in new[]{"deleted","reconnectBlocked"}){
            var prop="documents.get('Sample.Screens::Twin')."+flag;
            await p.Eval(E(prop+"=true"));await p.Click(Reference("Twin"));
            await p.Wait("!"+C("[data-word-source]")+"&&!"+C("[data-word-return]")+"&&"+C("#layout-status")+".textContent.includes('읽을 수 없습니다')");
            await p.Eval(E(prop+"=false"));
        }
        That(uncheckedState==await LanguageState()&&Frames(store).Count==0&&host.Results==0,"Word visit changed scope or data");
        Console.WriteLine("Reference identity, locale, exact form, first insertion, unselected source, denied and deleted");
        That((await p.Eval(E("window.searchFail||''"))).S().Length==0,"Browser exception in language search");
        await p.Click(C("#layout-close"));
        await p.Click(C("#layout-open"));
        await p.Wait(E("!layoutState.loading&&layoutState.bindings.length===2&&layoutState.waves.length===2"),40);
        Console.WriteLine("Home Finder + UIOrder mounted");
        string Cue(string name,string key)=>C(Track(name)+"[data-cue] [data-caption-part="+key+"]");
        string Seek(string name)=>C(Line(name)+"[data-sound-seek]");
        string Sound(string name)=>C(Line(name)+"[data-layout-field=Sound]");
        foreach(var name in new[]{"Primary","Secondary"}){
            string file=name=="Primary"?"knock":"bell";
            await PickWidgetSource(p,Sound(name),(await p.Eval(E("soundValue(layoutState.waves.find(w=>w.name.includes("+J(file)+")))"))).S());
            await p.Fill(C(Track(name)+"select"),"segments");
            await p.Click(C(Track(name)+"[data-add-cue]"));
            await p.Fill(Cue(name,"end"),"0.08");await p.Fill(Cue(name,"start"),name=="Primary"?"0.02":"0.04");
            await p.Fill(Cue(name,"text"),"같은 소리");
            await p.Fill(Seek(name),"0.01");
        }
        await p.Fill(C(Track("Primary","Closed")+"select"),"single");
        await p.Fill(C(Track("Primary","Closed")+"[data-caption-reference=Sentence]"),ns+"Greeting");
        await p.Wait(C(Track("Primary","Closed")+"[data-resolved=Sentence]")+"?.textContent.includes('안녕하세요')");
        string origin=C("[data-widget-move='"+ns+"Left']");
        await p.Eval(origin+".focus()");
        string snapshot="[currentSpace,documentTab,workspaceMode,$('workspace-surface').scrollLeft,$('workspace-surface').scrollTop,"+
            "[...layoutState.selected],layoutDirty().map(f=>[f.row.id,f.name,draftCandidate(f)]),[...documents.keys()],[...windows.keys()],helperAssignments.size,officeState.observation]";
        async Task<string> State()=>(await p.Eval(E("JSON.stringify("+snapshot+")"))).S();
        var initial=await State();
        async Task Search(string term){
            await p.Click(C("#find-placement"));await p.Fill(C(menu+" select"),"text");await p.Fill(C(menu+" input"),term);
        }
        async Task Back(bool escape=true){
            await p.Wait(C(bar)+"!=null");
            if(escape)await p.KeyPress("Escape","Escape",27);
            else await p.Click(E("[...$('desk-find-hit').querySelectorAll('button')].find(b=>b.textContent==='원래 위치')"));
            await p.Wait("!"+C(bar)+"&&"+E("document.activeElement.dataset.widgetMove==='Sample.Screens::Left'&&layoutState.referenceId==='Sample.Screens::Left'"));
        }
        async Task Check(bool condition,string label){That(condition&&await State()==initial,label);}
        await Search("같은 버튼");
        await Check((await p.Eval(Hit("Start","Text")+".textContent.includes('Left')&&"+Hit("Back","Text")+".textContent.includes('Right')"))!.GetValue<bool>(),"Hierarchy ambiguity");
        await p.Click(Hit("Back","Text"));await p.Wait(E("document.activeElement.dataset.widgetMove==='Sample.Screens::Back'"));
        await p.KeyPress("F3","F3",114);await p.Wait(E("document.activeElement.dataset.widgetMove==='Sample.Screens::Start'"));
        await Back();
        Console.WriteLine("Both widget paths and F3 + Esc");
        await Search("같은 소리");
        string a=Hit("Primary","StandardCaptions"),b=Hit("Secondary","StandardCaptions");
        await Check((await p.Eval(a+".textContent.includes('knock')&&"+b+".textContent.includes('bell')&&"+Seek("Secondary")+".value==='0.01'"))!.GetValue<bool>(),"Search changed a cursor or file");
        var cue=(await p.Eval(b+".dataset.findCue")).S();
        await p.Click(b);
        await p.Wait(Seek("Secondary")+".value==='0.04'&&"+Seek("Primary")+".value==='0.01'&&"+
            E("document.activeElement.closest('[data-cue]')?.dataset.cue==="+J(cue)));
        await Back(false);await p.Wait(Seek("Secondary")+".value==='0.01'");
        await Search("안녕");
        var linked=Hit("Primary","ClosedCaptions");
        await p.Wait(linked+"?.textContent.includes('ja → ko')");await p.Click(linked);
        await p.Wait(C(Track("Primary","Closed")+"[data-resolved=Sentence].desk-match")+"!=null");
        await Back();
        Console.WriteLine("Local draft cues, file, clock, linked Korean and return");
        await p.Eval(Cue("Primary","text")+".focus();"+Cue("Primary","text")+".setSelectionRange(1,3)");
        await p.KeyPress("f","KeyF",70,2);
        await p.Fill(C(menu+" input"),"같은 소리");
        await p.Click(b);
        await p.Wait(Seek("Secondary")+".value==='0.04'&&"+C(bar)+"!=null");
        await p.KeyPress("Escape","Escape",27);
        await p.Wait(Seek("Secondary")+".value==='0.01'&&"+E("document.activeElement.selectionStart===1&&document.activeElement.selectionEnd===3"));
        await p.Eval(origin+".focus()");
        // Simulate a stale result between listing and following a link.
        await Search("같은 소리");
        await p.Eval(E("documents.get('Sample.Screens::Secondary').reconnectBlocked=true"));
        await p.Click(b);await p.Wait(C(bar)+"?.textContent.includes('다시 검색')");
        await p.Eval(E("documents.get('Sample.Screens::Secondary').reconnectBlocked=false"));
        await Back();
        await Search("같은 소리");
        var sound=(await p.Eval(Sound("Secondary")+".value")).S();
        await PickWidgetSource(p,Sound("Secondary"),(await p.Eval(Sound("Primary")+".value")).S());
        await p.Click(b);await p.Wait(C(bar)+"?.textContent.includes('다시 검색')");
        await PickWidgetSource(p,Sound("Secondary"),sound);await p.Wait(E("!layoutState.scheduled"));
        await p.Fill(Seek("Secondary"),"0.01");await p.Eval(origin+".focus()");
        await Search("같은 소리");
        await p.Fill(Cue("Secondary","start"),"0.05");await p.Click(b);
        await p.Wait(C(bar)+"?.textContent.includes('다시 검색')&&"+Seek("Secondary")+".value==='0.01'");
        await p.Fill(Cue("Secondary","start"),"0.04");await p.Wait(E("!layoutState.scheduled"));
        await Check(Frames(store).Count==0&&host.Results==0,"Workspace, drafts, jobs or journal changed");
        var failure=(await p.Eval(E("window.searchFail||''"))).S();
        That(failure.Length==0,"Uncaught browser exception "+failure);
        Console.WriteLine("Inputs restored, stale file, time and blocked access rejected. Same Home, no editor errors or commits.");
        await host.GracefulQuit();
        Same(source,original);
        pass("Home open text: language, tree and timed caption identity, draft/locale/file, F3, Esc/return, stale and inaccessible results");
    }
}
