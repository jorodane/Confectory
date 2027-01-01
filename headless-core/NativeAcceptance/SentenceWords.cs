using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task SentenceWords()=>SentenceWordFlow(false);
    public Task SentenceFragments()=>SentenceWordFlow(true);
    async Task SentenceWordFlow(bool fragments)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",key="$concept-labels";
        string source=Path.Combine(tools.Root,"words-source"),store=source+"-store",config=source+".json";
        CopyWidgetProject(source);
        Append(source,"project.cproj","""
            element Hostconcept concept "hostconcept.celem"; always Sample.Screens::Hostconcept;
            element Notice object "Notice.celem"; always Sample.Screens::Notice;
            element Twin object "Twin.celem"; always Sample.Screens::Twin;
            """);
        Write(source,"hostconcept.celem","concept Sample.Screens::Hostconcept { description \"Base description\"; }");
        Write(source,"Notice.celem",File.ReadAllText(Path.Combine(source,"Greeting.celem"))
            .Replace("::Greeting","::Notice").Replace("인사말","알림"));
        Write(source,"Twin.celem",File.ReadAllText(Path.Combine(source,"Guide.celem"))
            .Replace("::Guide","::Twin").Replace("Name = \"안내자","Name = \"안내자 보조"));

        // Identical English translations, distinct declaration names and IDs.
        That(File.ReadAllText(Path.Combine(source,"Twin.celem")).Contains("= \"Guide\""),"Twin translation fixture");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Binding",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string F(string name,string field)=>"documents.get("+J(ns+name)+")?.fields.get("+J(field)+")";
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2048,1080);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
            return p;
        }
        async Task Find(Page p,string name,bool select=false)
        {
            if((await p.Eval(E("#catalog-group")+".value")).S()=="info")await p.Click(E("#finder-areas [data-area='']"));
            await p.Fill(E("#catalog-search"),name);
            await p.Click(E("[data-"+(select?"select":"browse")+"-id='"+ns+name+"']"));
        }
        string field=F("Hostconcept",key);
        string Part(string part,string control)=>E("[data-label-slot="+part+"] "+control);
        string Name(string selector)=>Part("name",selector);
        string Desc(string selector)=>Part("description",selector);
        string Locale()=>E("[data-label-locale]");
        string Row(string owner,string column)=>E($"[data-layout-properties='{ns+owner}'] [data-translation={column}]");
        async Task Link(Page p,string slot,string name)
        {
            await p.Wait(Part(slot,"option[value='"+ns+name+"']"));
            await p.Fill(Part(slot,"select"),ns+name);await p.Click(Part(slot,"[data-link]"));
            await p.Wait(Part(slot,"[data-ref='"+ns+name+"']"));
        }
        async Task Shows(Page p,string name,string description)
        {
            await p.Wait(Name("output")+"?.textContent==="+J(name)+"&&"+Desc("output")+"?.textContent==="+J(description));
        }
        async Task Commit(Page p,int version,int revision,bool undo=false)
        {
            await p.Click(In(field+(undo?".dataUndo":".save")));
            await p.Wait(In(field+".saved.version==="+version+"&&!"+field+".dirty")+"&&"+model+".info.revision==="+revision);
            That(Frames(store).Count==revision,"Label group split into multiple revisions");
        }
        async Task Check(Page p,string owner)
        {
            string checkbox=E("[data-definition='"+ns+owner+"']");
            await p.Wait(checkbox);
            if(!(await p.Eval(checkbox+".checked"))!.GetValue<bool>())await p.Click(checkbox);
        }
        async Task Diagnostics(Page p)
        {
            Console.WriteLine("Order diagnostic "+await p.Eval(In("JSON.stringify({order:document.querySelector('[data-order]')?.innerText,preview:document.querySelector(\"[data-layout-properties='Sample.Screens::Notice'] [data-translation-preview=En]\")?.textContent,status:document.querySelector('#sentence-words [role=status]')?.innerText,dirty:layoutDirty().map(x=>x.name)})")));
            Console.WriteLine("Concept diagnostic "+await p.Eval(In("JSON.stringify({status:$('status')?.textContent,layout:$('layout-status')?.textContent,form:"+field+"?.section.innerText,revision:"+field+"?.saved.version,visible:!!"+field+"?.save.offsetParent,loaded:conceptState?.loaded})")));
        }
        const string plural="Guides <b>";
        string Tool(string owner,string attr)=>E($"[data-layout-properties='{ns+owner}'] [data-{attr}=En]");
        string Dialog(string name)=>E("#sentence-words [data-"+name+"]");
        async Task Save(Page p,int revision,bool undo=false)
        {
            string button=E(undo?"#layout-undo":"#layout-save");
            await p.Wait("!"+button+".disabled");
            await p.Click(button);
            await p.Wait(model+".info.revision==="+revision+"&&"+In("!tableGroup"));
            That(Frames(store).Count==revision,"Definition receipt split");
            Console.WriteLine($"Confirmed definition revision {revision}");
        }

        string edit=Tool("Greeting","edit-words"),preview=Tool("Greeting","translation-preview");
        async Task Insert(Page p,string word,string number,bool cancel=false)
        {
            await p.Wait(edit);await p.Click(edit);
            await p.Wait(Dialog("literal"));
            await p.Eval(Dialog("literal")+".setSelectionRange(6,6)");
            await p.Fill(Dialog("word"),ns+word);await p.Fill(Dialog("number"),number);
            await p.Click(Dialog("add"));await p.Wait("!"+Dialog("apply")+".disabled");
            await p.Click(Dialog(cancel?"cancel":"apply"));
            await p.Wait("!"+E("#sentence-words"));
        }
        string Context(string noun)=>E($"[data-noun-context='{ns+noun}']");
        string Picker(string css)=>E("#noun-contexts "+css);
        string Use(string sentence,string code,string child="")=>Picker($"[data-sentence='{ns+sentence}'][data-locale='{code}'] "+child);
        string filter=E("[data-language-search=browser]");
        string numericId="";
        string Greeting(string selector)=>E("[data-layout-properties='Sample.Screens::Greeting'] "+selector);
        string Numeric(string language)=>Greeting(".translation-row:has([data-translation="+language+"]) [data-preview-slot][inputmode=decimal]");
        string sampleLocale=Greeting("[data-sample-language]"),output=Greeting("[data-sample-output]");
        async Task OpenWords(Page p,string language)
        {
            await p.Click(Greeting("[data-edit-words="+language+"]"));
            await p.Wait(Dialog("literal"));
            await p.Eval(Dialog("literal")+".setSelectionRange(0,0)");
        }
        async Task Apply(Page p,bool cancel=false)
        {
            await p.Click(Dialog(cancel?"cancel":"apply"));await p.Wait("!"+E("#sentence-words"));
        }
        async Task AddCount(Page p,string language)
        {
            await OpenWords(p,language);
            if(numericId==""){
                await p.Fill(Dialog("slot-type"),"number");
                await p.Fill(Dialog("slot-name"),"count");
            }else await p.Fill(Dialog("slots"),numericId);
            await p.Click(Dialog("insert-slot"));
            if(language=="De"){
                await p.Eval(Dialog("literal")+".setSelectionRange(7,7)");
                await p.Fill(Dialog("word"),ns+"Guide");
                await p.Fill(Dialog("gender"),"feminine");
                await p.Fill(Dialog("number"),"plural");
                await p.Click(Dialog("add"));
            }
            await Apply(p);
            await p.Wait(Numeric(language));
            string token=(await p.Eval(Numeric(language)+".dataset.previewSlot")).S();
            if(numericId=="")numericId=token;
            That(token==numericId&&token.Length==32,"Number slot identity changed");
        }
        async Task RemoveCount(Page p,bool cancel)
        {
            await OpenWords(p,"De");await p.Fill(Dialog("slots"),numericId);
            await p.Wait(Dialog("usage")+".textContent.includes('3곳')");
            await p.Click(Dialog("remove-slot"));await Apply(p,cancel);
        }
        async Task ShowSample(Page p,string raw,string expected,bool invalid=false)
        {
            await p.Fill(Numeric("En"),raw);
            await p.Wait(output+".textContent==="+J(expected)+"&&"+Numeric("De")+".value==="+J(raw)+"&&"+
                         Numeric("En")+".getAttribute('aria-invalid')==="+J(invalid?"true":"false"));
        }
        if(fragments)
        {
            string area=Dialog("fragment"),status=E("#sentence-words [role=status]");
            string content=F("Greeting","$language-parts:En"),style=F("Greeting","$text-style:En");
            const string sample="１２,３４５.６７",noun="⟦Guide⟧",token="⟦#count⟧";
            string projection=token+"Hello "+noun+noun+noun;
            async Task OpenClip(Page page,string locale="En",string name="Greeting"){
                await page.Wait(In("!layoutState.scheduled"));
                await page.Click(E($"[data-layout-properties='{ns+name}'] [data-fragment-open={locale}]"));
                await page.Wait(area+"?.isConnected");
            }
            async Task Range(Page page,int from,int to){
                await page.Eval("((el)=>{el.focus();el.setSelectionRange("+from+","+to+")})("+area+")");
            }
            async Task<string> SnapshotWords(Page page)=>(await page.Eval(In("readSnapshot('Sample.Screens::Greeting').then(({fields})=>JSON.stringify(Object.keys(fields).sort().map(k=>[k,fields[k].value])))"))).S();
            string before,after;
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var p=await Open(host)){
                try{
                    await BrowseDefinition(p,E,ns+"Greeting");await Check(p,"Greeting");
                    await p.Fill(Row("Greeting","En"),"Hello ");
                    foreach(string word in new[]{"Guide","Twin","Guide"})await Insert(p,word,"singular");
                    await AddCount(p,"En");
                    await p.Eval(Row("Greeting","En")+".setSelectionRange(0,2)");
                    await p.Click(Tool("Greeting","edit-style"));await p.Click(E("#translation-style [data-format=bold]"));
                    await p.Click(E("#translation-style [data-style-apply]"));await p.Wait("!"+E("#translation-style"));
                    await Save(p,1);before=await SnapshotWords(p);
                    await p.Fill(Row("Greeting","Es"),"Private");
                    await p.Fill(Numeric("En"),sample);
                    await OpenClip(p);await p.Wait(area+".value==="+J(projection));
                    await Range(p,1,4);await p.Click(Dialog("cut"));
                    await p.Wait(status+".textContent.includes('일부')&&"+area+".value==="+J(projection));
                    int n=token.Length+6;
                    await Range(p,n+noun.Length,n+2*noun.Length);await p.KeyPress("x","KeyX",88,2);
                    await p.Wait(area+".value==="+J(token+"Hello "+noun+noun));
                    await Range(p,0,0);await p.KeyPress("v","KeyV",86,2);
                    await p.Wait(area+".value==="+J(noun+token+"Hello "+noun+noun));
                    await p.KeyPress("Escape","Escape",27);await p.Wait("!"+area);
                    await p.Wait(In("!"+content+".dirty&&layoutDirty().length===1"));
                    await OpenClip(p);await Range(p,0,n+noun.Length);
                    await p.KeyPress("c","KeyC",67,2);await p.Wait(status+".textContent.includes('복사했습니다')&&"+Dialog("apply")+".disabled");
                    await Apply(p,true);
                    await OpenClip(p,"Fr");await p.Click(Dialog("paste"));
                    await p.Wait(status+".textContent.includes('같은 프로젝트')&&"+Dialog("apply")+".disabled");
                    await Apply(p,true);
                    That(Frames(store).Count==1&&before==await SnapshotWords(p),"Copy, cancellation or language mismatch wrote data");
                    Console.WriteLine("FRAGMENT Ctrl+X/V exact middle token, Esc, partial token refusal, Ctrl+C and locale guard r1 PASS");

                    await OpenClip(p);
                    await p.Eval(In("window.fragmentEntry=catalogEntries.get('Sample.Screens::Guide');catalogEntries.delete('Sample.Screens::Guide')"));
                    await p.Click(Dialog("paste"));await p.Wait(status+".textContent.includes('권한')&&"+Dialog("apply")+".disabled");
                    await p.Eval(In("catalogEntries.set('Sample.Screens::Guide',window.fragmentEntry);delete window.fragmentEntry"));
                    await Apply(p,true);
                    await OpenClip(p);await Range(p,projection.Length,projection.Length);await p.Click(Dialog("paste"));
                    await p.Wait("!"+Dialog("apply")+".disabled");
                    await p.Eval(In("window.clipFetch=fetch;window.fetch=async(path,o)=>{if(path.endsWith('/api/read')&&JSON.parse(o.body).id==='Sample.Screens::Guide'){delete o.headers.Authorization;const r=await clipFetch(path,o);window.clipDenied=r.status;return r}return clipFetch(path,o)}"));
                    await p.Click(Dialog("apply"));await p.Wait(In("window.clipDenied===401")+"&&"+status+".textContent.includes('권한')");
                    await p.Eval(In("window.fetch=clipFetch;delete window.clipFetch"));
                    await Apply(p,true);
                    await OpenClip(p);await Range(p,projection.Length,projection.Length);await p.Click(Dialog("paste"));
                    await p.Eval("((x)=>{x.value='Newer';x.dispatchEvent(new Event('change',{bubbles:true}))})("+Row("Greeting","En")+")");
                    await p.Click(Dialog("apply"));await p.Wait(status+".textContent.includes('바뀌')");
                    await Apply(p,true);await p.Wait(Row("Greeting","En")+".value==='Newer'");
                    await p.Fill(Row("Greeting","En"),"Hello ");
                    await p.Wait(In("!"+content+".dirty&&!"+style+".dirty&&layoutDirty().length===1"));
                    Console.WriteLine("FRAGMENT catalog loss simulation, denied noun read 401, stale translation and unrelated draft protected PASS");

                    await OpenClip(p);await Range(p,projection.Length,projection.Length);
                    await p.KeyPress("v","KeyV",86,2);
                    await p.Wait(area+".value==="+J(projection+token+"Hello "+noun));
                    await Apply(p);
                    await p.Wait(In("((a,b)=>a.text==='Hello Hello '&&a.parts.length===6&&a.parts.map(x=>x.at).join(',')==='0,6,6,6,6,12'&&a.parts.map(x=>x.nounId?.split('::')[1]||x.slotId).join(',')==="+J(numericId+",Guide,Twin,Guide,"+numericId+",Guide")+"&&a.parts.filter(x=>x.type==='number'&&x.name==='count').length===2&&b.text===a.text&&b.runs.length===2&&b.runs.every((r,i)=>r.start===6*i&&r.end===6*i+2&&r.style.bold))(JSON.parse("+content+".input.value),JSON.parse("+style+".input.value))"));
                    await p.Wait(Row("Greeting","Es")+".value==='Private'&&"+Numeric("En")+".value==="+J(sample)+"&&"+preview+".textContent==='12,345.67Hello GuideGuideGuide12,345.67Hello Guide'");
                    That(before==await SnapshotWords(p)&&Frames(store).Count==1&&host.Results==0,"Fragment applied outside private draft");
                    await Check(p,"Notice");await OpenClip(p,"En","Notice");
                    await p.Eval(In("(()=>{const c=new DataTransfer();c.setData('application/x-confectory-language-fragment',JSON.stringify({...JSON.parse(sentenceClip.payload),projectId:'other'}));c.setData('text/plain','External');document.querySelector('[data-fragment]').dispatchEvent(new ClipboardEvent('paste',{bubbles:true,clipboardData:c}))})()"));
                    await p.Wait(status+".textContent.includes('같은 프로젝트')&&"+Dialog("apply")+".disabled");
                    await Range(p,5,5);await p.Click(Dialog("paste"));await Apply(p);
                    await p.Wait(In("JSON.parse("+F("Notice","$language-parts:En")+".input.value).parts[0].slotId==="+J(numericId)+"&&"+F("Notice","En")+".input.value==='HelloHello '"));
                    await p.Click(E("[data-definition='Sample.Screens::Notice']"));
                    await p.Click(Greeting("[data-translation-reset=Es]"));await p.Wait(In("layoutDirty().length===3"));
                    await Save(p,2);after=await SnapshotWords(p);
                    That(after!=before&&!after.Contains("Private")&&Frames(store)[1].Commit["Changes"]!.AsArray().Count==3,"Expected literal, parts and style in one group");
                    await Save(p,3,true);That(before==await SnapshotWords(p),"Undo changed other translations");
                    await Save(p,4,true);That(after==await SnapshotWords(p),"Restore lost fragment identity");
                    await OpenClip(p);int at=n+noun.Length;
                    await Range(p,at,at+noun.Length);await p.Wait(Dialog("identity")+".textContent.includes('Sample.Screens::Twin')");
                    await p.Click(Dialog("cut"));
                    await p.Eval(In("window.clipTwin=catalogEntries.get('Sample.Screens::Twin');catalogEntries.delete('Sample.Screens::Twin')"));
                    await p.Click(Dialog("apply"));await p.Wait(status+".textContent.includes('권한')&&"+In("!"+content+".dirty"));
                    await p.Eval(In("catalogEntries.set('Sample.Screens::Twin',window.clipTwin);delete window.clipTwin"));
                    await Apply(p,true);
                    await OpenClip(p);await Range(p,at,at+noun.Length);await p.Click(Dialog("cut"));await Apply(p);
                    await p.Wait(In("JSON.parse("+content+".input.value).parts.length===5&&!"+content+".input.value.includes('::Twin')&&!"+style+".dirty&&layoutDirty().length===1"));
                    await p.Click(Greeting("[data-translation=En]")+".closest('.translation-row').querySelector('button[data-edit-words]')");
                    await Apply(p,true);
                    That(Frames(store).Count==4&&after==await SnapshotWords(p)&&host.Results==0,"Cut saved without permission");
                    await p.Click(In("[...document.querySelectorAll(\"[data-layout-properties='Sample.Screens::Greeting'] .translation-row:has([data-translation=En]) button\")].find(b=>b.textContent==='단어 변경 취소')"));
                    await p.Wait(In("layoutDirty().length===0&&"+F("Notice","En")+".dirty&&"+F("Notice","En")+".saved.value==='Hello'"));
                    Console.WriteLine("FRAGMENT synthetic foreign payload blocked, compatible second sentence pasted and excluded from Save and Undo PASS");
                    Console.WriteLine("FRAGMENT exact repeated IDs, two number occurrences and bold ranges, private sample, three-field Save r2 Undo r3 restore r4, cut only Twin PASS");
                }catch{
                    Console.WriteLine("FRAGMENT diagnostic "+await p.Eval(In("JSON.stringify({status:$('layout-status').textContent,info:$('sentence-words')?.innerText,area:$('sentence-words')?.querySelector('textarea')?.value,parts:"+content+"?.input.value,style:"+style+"?.input.value})")));
                    await Diagnostics(p);throw;
                }
            }
            var second=source+"-fragment-peer";
            var db=second+"-store";
            CopyWidgetProject(second);
            var snapshot=Snapshot(second);
            var (approved,_)=await tools.Inspect(second,db);
            File.WriteAllText(config,J(new{projects=new[]{
                new{id="screens",label="Binding",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash},
                new{id="other",label="Other",root=second,store=db,projectFile=Path.Combine(second,"project.cproj"),approval=approved,collaborationOwnerHash=hash}
            }}));
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var p=await Open(host)){
                await BrowseDefinition(p,E,ns+"Greeting");await Check(p,"Greeting");
                await p.Wait(preview+"?.textContent==='Hello GuideGuideGuideHello Guide'&&"+Numeric("En")+".value===''");
                That(await SnapshotWords(p)==after&&Frames(store).Count==4&&host.Results==0,"Reopened fragment drifted");
                await OpenClip(p);await Range(p,0,token.Length+6+noun.Length);
                await p.KeyPress("c","KeyC",67,2);await p.Wait(status+".textContent.includes('복사했습니다')");
                await Apply(p,true);await p.Click(E("#layout-close"));
                await host.ParticipantReply("owner other "+secret,true);
                await p.Click(Q("#home-button"));await p.Click(Q("[data-open-project=other]"));await p.Wait("editors.get('other')?.ready");
                string OtherControl(string css)=>"editors.get('other').frame.contentWindow."+Q(css);
                await BrowseDefinition(p,OtherControl,ns+"Greeting");
                await p.Click(OtherControl("[data-layout-properties='Sample.Screens::Greeting'] [data-fragment-open=En]"));
                await p.Wait(OtherControl("[data-fragment]")+"?.value==='Hello'");
                await p.KeyPress("v","KeyV",86,2);
                await p.Wait(OtherControl("#sentence-words [role=status]")+".textContent.includes('같은 프로젝트')&&"+OtherControl("#sentence-words [data-apply]")+".disabled");
                That(Frames(db).Count==0&&Frames(store).Count==4&&host.Results==0,"Cross-project fragment committed");
                Same(source,original);Same(second,snapshot);
                Console.WriteLine("FRAGMENT second Home card same Greeting ID, Ctrl+V refused, unchanged journals and source snapshots PASS");
            }
            pass("Home sentence fragments clipboard, structured cut and paste, draft isolation and exact r4 restart");
            return;
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,"Hostconcept");await p.Wait(Locale());
                await Link(p,"name","Guide");await Link(p,"description","Greeting");await Commit(p,1,1);
                await p.Fill(Locale(),"en");await Shows(p,"Guide","Hello");
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Greeting");await Check(p,"Twin");
                await p.Wait(edit);await p.Fill(Row("Greeting","En"),"Hello ");
                await Insert(p,"Guide","singular",true);
                await p.Wait(preview+".textContent==='Hello '");
                await Insert(p,"Twin","singular");
                await Shows(p,"Guide","Hello Guide");
                await p.Fill(Row("Twin","En"),"Friend");
                await Shows(p,"Guide","Hello Friend");
                await p.Fill(Tool("Guide","plural"),plural);
                await Insert(p,"Guide","plural");
                const string combined="Hello Friend"+plural;
                await Shows(p,"Guide",combined);
                await p.Wait(preview+".textContent==="+J(combined)+"&&!"+Desc("output b"));
                await p.Click(edit);
                await p.Fill(Dialog("slot-name"),"player");
                await p.Eval(Dialog("literal")+".setSelectionRange(0,0)");
                await p.Click(Dialog("insert-slot"));await p.Wait("!"+Dialog("apply")+".disabled");
                await p.Click(Dialog("apply"));await p.Wait("!"+E("#sentence-words"));
                string sample=E("[data-layout-properties='Sample.Screens::Greeting'] [data-preview-slot]");
                await p.Wait(sample);
                await p.Fill(sample,"Local: ");
                await p.Wait(preview+".textContent==="+J("Local: "+combined));await Shows(p,"Guide",combined);
                await p.Click(E("#layout-close"));
                That((await p.Eval(In("readSnapshot('Sample.Screens::Greeting').then(s=>s.fields.En.value==='Hello'&&s.fields['$language-parts:En'].value==='')")))!.GetValue<bool>(),"Preview changed confirmed sentence");
                await p.Fill(Locale(),"es");await Shows(p,"안내자","안녕하세요");
                await p.Fill(Locale(),"en");await Shows(p,"Guide",combined);
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Greeting");await Check(p,"Twin");
                await p.Wait(sample+".value===''");
                await p.Eval(In("""
                    (()=>{const original=call;call=async function(path,body){
                      if(path==='/api/submit'&&body?.saveGroup){
                        call=original;
                        const word=body.saveGroup.find(c=>c.id==='Sample.Screens::Greeting'&&c.field==='$language-parts:En');
                        const data=JSON.parse(word.value);data.parts.find(item=>item.kind==='noun').nounId='Sample.Screens::Greeting';
                        word.value=JSON.stringify(data);if(word===body.saveGroup[0])body.value=word.value;
                      }
                      return original(path,body)
                    };return true})()
                    """));
                await p.Click(E("#layout-save"));
                await p.Wait(In("!tableGroup&&!$('layout-save').disabled&&layoutDirty().length>=4"));
                That(Frames(store).Count==1,"Wrong noun kind reached the journal");
                await Save(p,2);await Shows(p,"Guide",combined);
                await Save(p,3,true);await Shows(p,"Guide","Hello");
                await Save(p,4,true);await Shows(p,"Guide",combined);
                await p.Fill(Row("Greeting","En"),"Moved");
                await p.Wait(E(".translation-warning")+"&&"+E("#layout-save")+".disabled");
                await p.Fill(Row("Greeting","En"),"Hello ");
                await p.Fill(Row("Twin","En"),"");
                await Shows(p,"Guide","Hello 안내자"+plural);
                await Save(p,5);
                await p.Fill(Row("Greeting","De")," Hallo ");
                await p.Fill(Row("Guide","De"),"Führer");
                string variant=E("[data-layout-properties='Sample.Screens::Guide'] [data-variants=De]");
                await p.Click(E("[data-layout-properties='Sample.Screens::Guide'] [data-variants=De] summary"));
                await p.Wait(variant+".open");
                await p.Fill(E("[data-layout-properties='Sample.Screens::Guide'] [data-locale=De][data-noun-form=femininePlural]"),"Führerinnen");
                await AddCount(p,"En");await AddCount(p,"De");await AddCount(p,"Ko");
                await p.Fill(sampleLocale,"de");
                const string german=" Hallo Führerinnen";
                await ShowSample(p,"",german);
                await ShowSample(p,"0","0"+german);
                await ShowSample(p,"1,2",german,true);
                await ShowSample(p,"1e999",german,true);
                await ShowSample(p,"１２,３４５.６７","12.345,67"+german);
                await ShowSample(p,"-1.25e4","-12.500"+german);
                await p.Fill(sampleLocale,"es");
                await p.Wait(output+".textContent==='-12,500안녕하세요'&&"+Greeting("[data-sample-source]")+".textContent.includes('대체')");
                await p.Fill(sampleLocale,"en");
                await ShowSample(p,"12345.67","12,345.67Hello 안내자"+plural);
                await Shows(p,"Guide","Hello 안내자"+plural);
                await p.Click(Greeting("[data-reset-samples]"));
                await p.Wait(Numeric("En")+".value===''&&"+Numeric("Ko")+".value===''&&"+output+".textContent==="+J("Hello 안내자"+plural));
                await ShowSample(p,"70001","70,001Hello 안내자"+plural);
                await OpenWords(p,"De");
                await p.Fill(Dialog("slots"),numericId);
                foreach(string duplicate in new[]{"ＰＬＡＹＥＲ","führERinnen"}){
                    await p.Fill(Dialog("slot-name"),duplicate);await p.Click(Dialog("rename-slot"));
                    await p.Wait(E("#sentence-words p[role=status]")+".textContent.includes('이미 사용 중')");
                }
                await p.Fill(Dialog("slot-name"),"amount");
                await p.Click(Dialog("rename-slot"));await Apply(p);
                foreach(string code in new[]{"En","Ko","De"})
                    await p.Wait(Numeric(code)+".dataset.previewSlot==="+J(numericId)+"&&"+Numeric(code)+".parentElement.textContent.includes('amount')&&"+Numeric(code)+".value==='70001'");
                // The wire protocol must reject a conflicting type for the same ID.
                await p.Eval(In("""
                    (()=>{const original=call;call=async function(path,body){
                      if(path==='/api/submit'&&body?.saveGroup){
                        call=original;
                        const change=body.saveGroup.find(c=>c.id==='Sample.Screens::Greeting'&&c.field==='$language-parts:De');
                        const data=JSON.parse(change.value);delete data.parts.find(item=>item.type==='number').type;
                        change.value=JSON.stringify(data);if(change===body.saveGroup[0])body.value=change.value;
                      }
                      return original(path,body)
                    };return true})()
                    """));
                await p.Click(E("#layout-save"));
                await p.Wait(In("!tableGroup&&!$('layout-save').disabled&&layoutDirty().length>=5"));
                That(Frames(store).Count==5,"Conflicting slot types reached the journal");
                await Save(p,6);await Save(p,7,true);await p.Wait("!"+Numeric("En"));
                await Save(p,8,true);await p.Wait(Numeric("Ko"));
                await RemoveCount(p,true);
                await p.Wait(Numeric("De")+"&&"+E("#layout-save")+".disabled");
                await RemoveCount(p,false);
                await p.Wait("!"+Numeric("En")+"&&!"+Numeric("Ko")+"&&!"+Numeric("De"));
                await Save(p,9);await Save(p,10,true);
                await p.Wait(Numeric("De")+".dataset.previewSlot==="+J(numericId));
                Console.WriteLine("Number samples en 12,345.67 / de 12.345,67 / es fallback ko -12,500 / missing, zero, invalid; shared slot removal r9 restored r10");
                await p.Click(E("[data-protected-definition='Sample.Screens::Twin']"));
                await p.Wait(E("#layout-status")+".textContent.includes('문장의 단어')");
                await p.Click(E("#layout-close"));
                That(host.Results==0,"Language editing triggered a build");
                var invitation=await host.ParticipantReply("invite screens Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                    await guest.Fill(Q("#token"),invitation["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                    That((await guest.Eval("call('/api/reference-uses?kind=definition&source=Sample.Screens%3A%3AGuide').then(r=>!r.uses.some(u=>u.binding==='sentence'),e=>e.status===403)"))!.GetValue<bool>()&&
                        (await guest.Eval("!languageBrowser"))!.GetValue<bool>(),"Viewer gained sentence context");
                    That(await Api(guest,"/project/screens/api/propose",new{id=ns+"Greeting",field="$language-parts:En",version=3})==403&&
                         (await guest.Eval("readSnapshot('Sample.Screens::Greeting').then(s=>!s.fields['$language-parts:En'],()=>false)"))!.GetValue<bool>(),"Viewer gained word metadata");
                }
                Same(source,original);
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,"Hostconcept");await p.Wait(Locale());await p.Fill(Locale(),"en");
                await Shows(p,"Guide","Hello 안내자"+plural);
                await Find(p,"Twin");await p.Click(In("windows.get('Sample.Screens::Twin')?.menu"));
                await p.Click(E("[data-reference-owner='Sample.Screens::Twin']"));
                await p.Click(E("#reference-uses [data-consumer='Sample.Screens::Greeting'] button"));
                await p.Wait(In("document.activeElement.matches('[data-edit-words=En]')"));
                await p.Wait(preview+".textContent==="+J("Hello 안내자"+plural));
                await p.Wait(E("[data-preview-slot]")+".value===''");
                await p.Wait(Numeric("Ko")+".value===''&&"+Numeric("Ko")+".parentElement.textContent.includes('amount')&&"+Numeric("En")+".dataset.previewSlot==="+J(numericId));
                await p.Fill(sampleLocale,"de");
                await ShowSample(p,"80002","80.002 Hallo Führerinnen");
                await Check(p,"Twin");await p.Fill(Row("Twin","En"),"Private");
                await Shows(p,"Guide","Hello Private"+plural);
                await p.Click(Q("#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                var jobId=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(jobId);
                That(review["revision"].I()==10,"Wrong label revision in Build");
                await host.Command("approve "+jobId+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Label Build failed "+host.FailureReason(jobId));

                var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
                var linkage=Parse(File.ReadAllText(Path.Combine(receipt["report"]!["output"].S(),"public-linkage.json")));
                var data=linkage["elements"]!.AsArray().Single(o=>o!["id"].S()==ns+"Greeting")!["typedData"]!;
                string en=data["En"]!["scalar"].S(),ko=data["Ko"]!["scalar"].S();
                string de=data["De"]!["scalar"].S();
                That(de==" Hallo Führerinnen"&&en=="Hello 안내자"+plural&&ko=="안녕하세요","Wrong runtime projection "+en+" / "+ko);
                Console.WriteLine($"Confirmed Build r10 En={en} Ko={ko} De={de}");
                Same(source,original);That(Frames(store).Count==10,"Unexpected definition revision after replay");
            }catch{await Diagnostics(p);throw;}
        }
        // A single parts delta must use standalone Undo, even with slots shared
        // by several locales. Reopen the host to check both journal directions.
        for(int step=0;step<3;step++)
        {
            await using var host=await StartHome(config,traceLinux:false);
            await using var p=await Open(host);
            await BrowseDefinition(p,E,ns+"Greeting");await Check(p,"Greeting");
            var full=J("Hello 안내자"+plural);
            var shorter=J("Hello "+plural);
            await p.Wait(preview+".textContent==="+(step==1?shorter:full));
            await p.Wait(Numeric("En")+".dataset.previewSlot==="+J(numericId));
            if(step==0){
                await p.Click(Greeting("[data-translation-preview=En] [data-word-use]"));
                await p.Click(Tool("Greeting","remove-word"));await p.Click(Dialog("apply"));
                await p.Wait(preview+".textContent==="+shorter);
                That(Frames(store).Count==10,"Reference removal did not wait for Save");
                await Save(p,11);
            }else if(step==1){
                await Check(p,"Twin");await p.Click(Context("Twin"));
                await p.Wait(Picker("[role=status]")+".textContent.includes('없습니다')&&!"+Picker("article"));
                await p.Click(Picker("[data-close]"));
                Console.WriteLine("NOUN_CONTEXT confirmed reference removed r11, no fallback to same-text noun PASS");
                await p.Click(Tool("Greeting","word-undo"));await p.Wait(preview+".textContent==="+full);
                That(Frames(store).Count==11,"Reference Undo did not wait for Save");
                await Save(p,12);
            }
            Same(source,original);
            That(host.Results==0,"Reference edit invoked Build");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
                await p.Click(Tool("Notice","edit-words"));
                await p.Wait(Dialog("literal"));await p.Eval(Dialog("literal")+".setSelectionRange(5,5)");
                foreach(var name in new[]{"Guide","Twin","Guide"}){
                    await p.Fill(Dialog("word"),ns+name);await p.Click(Dialog("add"));
                    await p.Wait("!"+Dialog("apply")+".disabled");
                }
                await Apply(p);
                await p.Wait(Tool("Notice","translation-preview")+".textContent==='HelloGuide안내자Guide'");
                await Save(p,13);
                await p.Click(E("#layout-close"));
                await Find(p,"Hostconcept");await p.Wait(Locale());await p.Fill(Locale(),"en");
                await p.Click(Name("[data-label-translation=en]"));await p.Wait(Row("Guide","En"));
                await Check(p,"Twin");
                await p.Fill(Row("Guide","En"),"Private A");await p.Fill(Row("Twin","Fr"),"Private B");
                await p.Fill(filter,"안내");
                await p.Click(Context("Guide"));
                await p.Wait(Use("Greeting","de","mark")+"?.textContent==='Führerinnen'");
                await p.Wait(Use("Greeting","en","mark")+"?.textContent==="+J(plural)+"&&!"+Use("Greeting","en","mark b"));
                await p.Wait(Use("Notice","en","div")+".textContent==='HelloGuide안내자Guide'&&"+
                    Use("Notice","en")+".querySelectorAll('mark').length===2&&"+Use("Notice","en","b")+".textContent.includes('2회')");
                await p.Wait(In("layoutState.selected.size===2&&layoutDirty().length===2"));
                await p.Fill(Picker("input"),"없는 이름");
                await p.Wait("!"+Picker("article")+"&&"+Picker("[role=status]")+".textContent.includes('없습니다')");
                await p.Fill(Picker("input"),"알림");await p.Fill(Picker("select"),"en");
                await p.Wait(Use("Notice","en","button")+"&&!"+Use("Greeting","en"));
                That(Frames(store).Count==13,"Preview saved a draft");
                Console.WriteLine("NOUN_CONTEXT two sentences, plurals, same-offset repeated ID, distinct fallback, confirmed text and filters PASS");
                await p.Click(Use("Notice","en","button"));
                await p.Wait(In("document.activeElement")+"==="+Row("Notice","En")+"&&"+In("layoutState.selected.size===1&&layoutState.selected.has('Sample.Screens::Notice')"));
                await p.Wait(Tool("Notice","translation-preview")+".textContent==='HelloPrivate A안내자Private A'");
                await p.Fill(Row("Notice","Fr"),"Brouillon");
                await p.Click(E("[data-context-back]"));
                await p.Wait(In("document.activeElement")+"==="+Use("Notice","en","button")+"&&"+Picker("input")+".value==='알림'&&"+Picker("select")+".value==='en'");
                await p.Wait(In("layoutDirty().length===2&&layoutState.selected.has('Sample.Screens::Guide')&&layoutState.selected.has('Sample.Screens::Twin')"));
                await p.KeyPress("Escape","Escape",27);
                await p.Wait("!"+E("#noun-contexts")+"&&"+In("document.activeElement")+"==="+Context("Guide")+"&&"+filter+".value==='안내'");
                await p.Click(Context("Twin"));
                await p.Wait(Use("Notice","en","b")+"?.textContent.includes('en → ko')&&"+Use("Notice","en","mark")+".textContent==='안내자'&&"+
                    Use("Notice","en")+".querySelectorAll('mark').length===1");
                await p.Click(Use("Notice","en","button"));
                await p.Wait(Row("Notice","Fr")+"?.value==='Brouillon'&&"+In("document.activeElement")+"==="+Row("Notice","En"));
                await p.Fill(Row("Notice","Es"),"Hola");
                await Save(p,14);await Save(p,15,true);
                await p.Wait(Row("Notice","Fr")+".value===''&&"+Row("Notice","Es")+".value===''");
                await p.Fill(Row("Notice","Fr"),"Bonjour");await Save(p,16);
                await p.Click(E("#layout-close"));await p.Wait(Use("Notice","en","button"));
                await p.Click(Picker("[data-close]"));
                await p.Wait(Row("Guide","En")+".value==='Private A'&&"+Row("Twin","Fr")+".value==='Private B'&&"+filter+".value==='안내'");
                await p.Click(E("[data-concept-back]"));
                await p.Wait(In("document.activeElement")+"==="+Name("[data-label-translation=en]"));
                That(Frames(store).Count==16&&host.Results==0,"Comparison started a job or changed the revision");
                Console.WriteLine("NOUN_CONTEXT nested concept return, selected definitions and search, Esc, private drafts, grouped Save r14 Undo r15 single r16 PASS");
            }catch{await Diagnostics(p);throw;}
        }
        string other=source+"-peer",peerStore=other+"-store",pair=source+"-pair.json";
        CopyWidgetProject(other);
        var peerOriginal=Snapshot(other);
        var (peerApproval,_)=await tools.Inspect(other,peerStore);
        File.WriteAllText(pair,J(new{projects=new[]{
            new{id="screens",label="Binding",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash},
            new{id="other",label="Other",root=other,store=peerStore,projectFile=Path.Combine(other,"project.cproj"),approval=peerApproval,collaborationOwnerHash=hash}
        }}));
        await using(var host=await StartHome(pair,traceLinux:false))
        await using(var p=await Open(host))
        {
            await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");
            await p.Wait(Row("Guide","En")+"?.value==='Guide'");
            await p.Click(Context("Guide"));await p.Wait(Use("Notice","en","button"));
            await p.Click(Use("Notice","en","button"));await p.Wait(Row("Notice","Fr")+"?.value==='Bonjour'");
            await p.Click(E("[data-context-back]"));await p.Wait(Use("Notice","en","button"));
            await p.Eval("window.staleUse="+Use("Notice","en","button")+";void 0");
            await p.Eval(In("window.normalFetch=fetch;window.fetch=async(path,o)=>{if(path.includes('/api/reference-uses?')){delete o.headers.Authorization;const r=await normalFetch(path,o);window.useDenied=r.status;return r}return normalFetch(path,o)};void 0"));
            await p.Click(Use("Notice","en","button"));
            await p.Wait(In("window.useDenied===401&&!nounContexts.editing()&&layoutState.selected.has('Sample.Screens::Guide')")+"&&!"+Picker("article"));
            await p.Click(Picker("[data-close]"));
            await p.Eval(In("window.useDenied=0"));
            await p.Click(Context("Guide"));await p.Wait(In("window.useDenied===401")+"&&!"+Picker("article")+"&&"+Picker("[role=status]")+".textContent.includes('접근')");
            await p.Eval(In("window.fetch=normalFetch;void 0"));
            await p.Click(Picker("[data-close]"));
            await host.ParticipantReply("owner other "+secret,true);
            await p.Click(Q("#home-button"));await p.Click(Q("[data-open-project=other]"));await p.Wait("editors.get('other')?.ready");
            string Other(string css)=>"editors.get('other').frame.contentWindow."+Q(css);
            await BrowseDefinition(p,Other,ns+"Guide");
            await p.Click(Other("[data-noun-context='Sample.Screens::Guide']"));
            await p.Wait(Other("#noun-contexts [role=status]")+"?.textContent.includes('없습니다')");
            await p.Eval("staleUse.click();void 0");await p.Wait("!"+Other("#noun-contexts article")+"&&"+In("!nounContexts.editing()"));
            That(Frames(store).Count==16&&Frames(peerStore).Count==0,"Cross-project navigation saved changes");
            Same(source,original);Same(other,peerOriginal);
            Console.WriteLine("NOUN_CONTEXT fresh host r16, list and edit revalidation 401, independent same ID in other project, stale action PASS");
        }

        // Same utterance, same offset, same noun twice. The reference ordinal
        // and UTF-16 position must survive independently of the rendered words.
        string pieces=F("Notice","$language-parts:En"),notice=Tool("Notice","translation-preview");
        string Piece(int i)=>E("#sentence-words [data-piece='"+i+"']");
        string Atom(int i)=>E("#sentence-words [data-atom='"+i+"']");
        string Sample(string locale,bool number)=>E("[data-layout-properties='Sample.Screens::Notice'] .translation-row:has([data-translation="+locale+"]) [data-preview-slot]"+(number?"[inputmode=decimal]":":not([inputmode])"));
        string info=E("#sentence-words [role=status]");
        async Task OpenNotice(Page page,string locale="En"){
            await page.Click(E("[data-layout-properties='Sample.Screens::Notice'] [data-edit-words="+locale+"]"));
            await page.Wait(Piece(0)+"||"+Dialog("literal"));
            await page.Wait("!"+Dialog("apply")+".disabled");
        }
        async Task DragPiece(Page page,int from,string destination,bool right=false){
            await page.Eval(Dialog("order")+".scrollIntoView({block:'center'})");
            async Task<(double x,double y)> Point(string el,double side){
                var hit=await page.Eval("((el,f)=>{const a=f.getBoundingClientRect(),b=el.getBoundingClientRect(),x=b.x+b.width*"+J(side)+",y=b.y+b.height/2;return {x:a.x+f.clientLeft+x,y:a.y+f.clientTop+y,hit:el.ownerDocument.elementFromPoint(x,y)===el}})("+el+","+model+".frame)");
                That(hit!["hit"]!.GetValue<bool>(),"Order target not visible "+el);
                return(hit["x"].D(),hit["y"].D());
            }
            var start=await Point(Piece(from),.5);var end=await Point(destination,right?.8:.2);
            await page.HoverAt(start.x,start.y);await page.MouseContact(start.x,start.y,true);
            await page.MouseButtons("mouseMoved",end.x,end.y,"left",1);
            await page.MouseContact(end.x,end.y,false);
        }
        async Task<string> NoticeSaved(Page p,bool all=false)=> (await p.Eval(In("readSnapshot('Sample.Screens::Notice').then(({fields})=>JSON.stringify(Object.keys(fields).sort().filter(k=>"+(all?"true":"k!=='$language-parts:En'") +").map(k=>[k,fields[k].value])))"))).S();
        string baseline="",unchanged="",moved="",numberId="";
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
                await p.Wait(notice+"?.textContent==='HelloGuide안내자Guide'");
                await p.Eval(Row("Notice","En")+".setSelectionRange(0,2)");
                await p.Click(Tool("Notice","edit-style"));await p.Click(E("#translation-style [data-format=bold]"));
                await p.Click(E("#translation-style [data-style-apply]"));await p.Wait("!"+E("#translation-style"));
                await OpenNotice(p);
                foreach(var kind in new[]{"text","number"}){
                    await p.Eval(Dialog("literal")+".setSelectionRange(5,5)");
                    await p.Fill(Dialog("slots"),"");await p.Fill(Dialog("slot-type"),kind);
                    await p.Fill(Dialog("slot-name"),kind=="text"?"visitor":"total");
                    await p.Click(Dialog("insert-slot"));await p.Wait("!"+Dialog("apply")+".disabled");
                }
                await Apply(p);
                await p.Wait(Sample("En",true));numberId=(await p.Eval(Sample("En",true)+".dataset.previewSlot")).S();
                await OpenNotice(p,"Fr");await p.Fill(Dialog("slots"),numberId);
                await p.Eval(Dialog("literal")+".setSelectionRange(0,0)");
                await p.Click(Dialog("insert-slot"));await Apply(p);
                await Save(p,17);
                baseline=await NoticeSaved(p,true);unchanged=await NoticeSaved(p);
                await p.Wait(In(F("Notice","$text-style:En")+".saved.value.length>0"));
                await p.Fill(Sample("En",false),"Local");await p.Fill(Sample("En",true),"１２,３４５.６７");
                await p.Wait(notice+".textContent==='HelloGuide안내자GuideLocal12,345.67'");
                await OpenNotice(p);
                await DragPiece(p,2,Dialog("literal"));
                await p.Wait(Piece(2)+".dataset.atom==='7'");
                await DragPiece(p,2,Atom(0));await p.Wait(Piece(0)+".dataset.atom==='0'&&"+Piece(1)+".dataset.atom==='6'");
                await Apply(p,true);
                await p.Wait(In("!"+pieces+".dirty")+"&&"+notice+".textContent==='HelloGuide안내자GuideLocal12,345.67'");
                await OpenNotice(p);
                await p.Click(Piece(2));await p.Click(Dialog("earlier"));await p.Wait(Piece(2)+".textContent.includes('보조')");
                await p.Fill(Row("Notice","En"),"Newer");await p.Click(Dialog("apply"));
                await p.Wait(info+".textContent.includes('기준')&&"+In("!"+pieces+".dirty"));
                await Apply(p,true);await p.Wait(Row("Notice","En")+".value==='Newer'");
                await p.Fill(Row("Notice","En"),"Hello");
                await OpenNotice(p);await p.Click(Piece(4));await p.Click(Dialog("earlier"));
                await p.Eval(In("("+pieces+").input.disabled=true"));await p.Click(Dialog("apply"));
                await p.Wait(info+".textContent.includes('기준')&&"+In("!"+pieces+".dirty"));
                await p.Eval(In("("+pieces+").input.disabled=false"));await Apply(p,true);
                That(Frames(store).Count==17&&await NoticeSaved(p,true)==baseline,"Blocked or cancelled move changed a confirmed field");
                Console.WriteLine("MOVE invalid drop, drag then cancel, newer literal draft, simulated permission loss, r17 intact PASS");

                await p.Fill(Row("Notice","Es"),"Private edit");
                await OpenNotice(p);
                await DragPiece(p,2,Atom(0));await p.Wait(Piece(0)+".dataset.atom==='0'");
                await DragPiece(p,4,Piece(0));await p.Wait(Piece(0)+".textContent.includes('total')");
                await p.Click(Piece(4));await p.Click(Dialog("earlier"));await p.Wait(Piece(3)+".textContent.includes('visitor')");
                await p.Click(Dialog("later"));await p.Wait(Piece(4)+".textContent.includes('visitor')");
                await DragPiece(p,4,Piece(2),true);await p.Wait(Piece(3)+".textContent.includes('visitor')");
                await Apply(p);
                await p.Wait(notice+".textContent==='12,345.67GuideHelloGuideLocal안내자'&&"+Row("Notice","Es")+".value==='Private edit'");
                await p.Wait(Sample("Fr",true)+".value==='１２,３４５.６７'&&"+Sample("En",true)+".dataset.previewSlot==="+J(numberId));
                await p.Wait(In("((f)=>{const a=JSON.parse(f.saved.value),b=JSON.parse(f.input.value),[g,t,h,s,n]=a.parts;return JSON.stringify({...a,parts:[{...n,at:0},{...h,at:0},g,s,t]})===JSON.stringify(b)})("+pieces+")"));
                That(await NoticeSaved(p,true)==baseline&&Frames(store).Count==17,"Movement committed on Apply");
                await p.Click(E("[data-layout-properties='Sample.Screens::Notice'] [data-translation-reset=Es]"));
                await p.Wait(In("layoutDirty().length===1&&layoutDirty()[0]==="+pieces));
                await Save(p,18);moved=await NoticeSaved(p,true);
                That(moved!=baseline&&await NoticeSaved(p)==unchanged,"Move changed another translation, literal or format");
                await p.Click(Tool("Notice","word-undo"));
                await p.Wait(notice+".textContent==='HelloGuide안내자GuideLocal12,345.67'");
                That(await NoticeSaved(p,true)==moved,"Undo skipped explicit Save");
                await Save(p,19);That(await NoticeSaved(p,true)==baseline,"Undo changed other fields");
                await p.Click(Tool("Notice","word-undo"));await p.Wait(notice+".textContent==='12,345.67GuideHelloGuideLocal안내자'");
                await Save(p,20);That(await NoticeSaved(p,true)==moved&&host.Results==0,"Redo mismatch or automatic Build");
                Console.WriteLine("MOVE exact order, repeated reference, text and shared number, raw input, style, sibling drafts, Save r18 Undo r19 restore r20 PASS");
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
            await p.Wait(notice+"?.textContent==='GuideHelloGuide안내자'&&"+Sample("En",true)+".dataset.previewSlot==="+J(numberId));
            That(await NoticeSaved(p,true)==moved,"Reopened content drift");
            await Check(p,"Guide");await p.Click(Context("Guide"));
            await p.Wait(Use("Notice","en","div")+"?.textContent==='GuideHelloGuide안내자'&&"+Use("Notice","en")+".querySelectorAll('mark').length===2");
            await p.Click(Picker("[data-close]"));
            await p.Fill(Sample("En",true),"30000");
            await p.Click(Q("#build"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            var jobId=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(jobId);
            That(review["revision"].I()==20,"Build revision drift");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Move Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            var linkage=Parse(File.ReadAllText(Path.Combine(receipt["report"]!["output"].S(),"public-linkage.json")));
            var data=linkage["elements"]!.AsArray().Single(o=>o!["id"].S()==ns+"Notice")!["typedData"]!;
            That(data["En"]!["scalar"].S()=="GuideHelloGuide안내자"&&data["Fr"]!["scalar"].S()=="Bonjour","Runtime move projection or sample leaked");
            That(Frames(store).Count==20,"Reopen changed the journal");Same(source,original);
            Console.WriteLine("MOVE fresh host r20, confirmed context x2, approved Build En=GuideHelloGuide안내자 Fr=Bonjour, no sample PASS");
        }
        // At r20 the same Guide ID surrounds Hello and Twin follows a text slot.
        // Give both IDs identical English text and reuse Guide in the French field.
        string Inflect(string column)=>E("[data-layout-properties='Sample.Screens::Notice'] [data-edit-forms="+column+"]");
        string Variant(string form)=>E("[data-layout-properties='Sample.Screens::Guide'] [data-locale=En][data-noun-form="+form+"]");
        string french=E("[data-layout-properties='Sample.Screens::Notice'] [data-translation-preview=Fr]");
        async Task ChooseForm(Page page,string name="Guide"){
            await page.Click(Inflect("En"));await page.Fill(Dialog("used-noun"),ns+name);
            await page.Wait(Dialog("scope")+".textContent.includes('"+(name=="Guide"?"2곳":"1곳")+"')");
        }
        string formBefore="",formOthers="",formAfter="";
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Twin");await Check(p,"Notice");
                await p.Wait(notice+"?.textContent==='GuideHelloGuide안내자'");
                await p.Fill(Row("Twin","En"),"Guide");await p.Fill(Row("Guide","Fr"),"Guide");
                await p.Fill(Variant("masculineSingular"),"Guideman");await p.Fill(Variant("feminineSingular"),"Guidess");await p.Fill(Variant("femininePlural"),"Guidesses");
                await OpenNotice(p,"Fr");await p.Eval(Dialog("literal")+".setSelectionRange(7,7)");
                await p.Fill(Dialog("word"),ns+"Guide");await p.Click(Dialog("add"));await Apply(p);
                await p.Wait(french+".textContent==='BonjourGuide'&&"+notice+".textContent==='GuideHelloGuideGuide'");
                await Save(p,21);formBefore=await NoticeSaved(p,true);formOthers=await NoticeSaved(p);
                // One occurrence explicitly uses masculine singular. Changing just
                // number must not apply the general plural to any of the three.
                await OpenNotice(p);
                await p.Eval(Dialog("literal")+".setSelectionRange(5,5)");
                await p.Fill(Dialog("word"),ns+"Guide");await p.Fill(Dialog("gender"),"masculine");
                await p.Click(Dialog("add"));await Apply(p);
                await p.Wait(notice+".textContent==='GuideHelloGuideGuideGuideman'");
                var mixed=(await p.Eval(In(pieces+".input.value"))).S();
                await p.Click(Inflect("En"));await p.Fill(Dialog("used-noun"),ns+"Guide");
                await p.Wait(Dialog("scope")+".textContent.includes('3곳')");
                await p.Fill(Dialog("number"),"plural");
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('남성 복수형')");
                await Apply(p,true);
                That((await p.Eval(In(pieces+".input.value"))).S()==mixed&&await NoticeSaved(p,true)==formBefore,"Partial plural change");
                await p.Click("Array.from("+Row("Notice","En")+".closest('.translation-row').querySelectorAll('button')).find(b=>b.textContent==='단어 변경 취소')");
                await p.Wait(notice+".textContent==='GuideHelloGuideGuide'");
                Console.WriteLine("INFLECT mixed 3 references, final masculine plural missing, exact draft and saved value unchanged PASS");
                await p.Fill(Sample("En",true),"１２,３４５.６７");await p.Fill(Sample("En",false),"Local");
                await p.Fill(Row("Notice","Es"),"Unsaved");
                await ChooseForm(p,"Twin");await p.Fill(Dialog("number"),"plural");
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('복수형 표기가 없습니다')");
                await p.Fill(Dialog("used-noun"),ns+"Guide");await p.Fill(Dialog("number"),"plural");
                await p.Wait("!"+Dialog("apply")+".disabled&&"+E("#sentence-words output")+".textContent==='12,345.67Guides <b>HelloGuides <b>LocalGuide'&&!"+E("#sentence-words output b"));
                await p.Fill(Dialog("gender"),"masculine");
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('남성 복수형')&&!"+E("#sentence-words output")+".textContent");
                await p.Fill(Dialog("gender"),"feminine");await p.Fill(Dialog("number"),"singular");
                await p.Wait(E("#sentence-words output")+".textContent==='12,345.67GuidessHelloGuidessLocalGuide'");
                await Apply(p,true);
                await p.Wait(In("!"+pieces+".dirty")+"&&"+Row("Notice","Es")+".value==='Unsaved'");
                await ChooseForm(p);await p.Fill(Dialog("gender"),"feminine");await p.Fill(Dialog("number"),"plural");
                await p.Eval(In("("+pieces+").input.disabled=true"));await p.Click(Dialog("apply"));
                await p.Wait(info+".textContent.includes('권한')&&"+Dialog("apply")+".disabled");
                await p.Eval(In("("+pieces+").input.disabled=false"));await Apply(p,true);
                await ChooseForm(p);await p.Fill(Dialog("number"),"plural");
                await p.Fill(Row("Notice","En"),"Newer");await p.Click(Dialog("apply"));
                await p.Wait(info+".textContent.includes('기준')&&"+In("!"+pieces+".dirty"));
                await Apply(p,true);await p.Wait(Row("Notice","En")+".value==='Newer'");
                await p.Fill(Row("Notice","En"),"Hello");
                await p.Fill(Variant("femininePlural"),"Draft only");
                await ChooseForm(p);await p.Fill(Dialog("gender"),"feminine");await p.Fill(Dialog("number"),"plural");
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('확정 표기')");
                await Apply(p,true);await p.Fill(Variant("femininePlural"),"Guidesses");
                That(Frames(store).Count==21&&await NoticeSaved(p,true)==formBefore,"Refused form changed saved data");
                Console.WriteLine("INFLECT same spelling, missing number, missing explicit gender despite general plural, cancel, newer literal, simulated lock and private noun blocked r21 PASS");

                await ChooseForm(p);await p.Fill(Dialog("number"),"plural");await p.Fill(Dialog("gender"),"feminine");await Apply(p);
                await p.Wait(notice+".textContent==='12,345.67GuidessesHelloGuidessesLocalGuide'&&"+Row("Notice","Es")+".value==='Unsaved'");
                await p.Wait(In("((f)=>{const a=JSON.parse(f.saved.value),b=JSON.parse(f.input.value);return a.parts.filter(p=>p.nounId==='Sample.Screens::Guide').length===2&&JSON.stringify({...a,parts:a.parts.map(p=>p.nounId==='Sample.Screens::Guide'?{...p,number:'plural',gender:'feminine'}:p)})===JSON.stringify(b)})("+pieces+")"));
                await p.Wait(Sample("Fr",true)+".value==='１２,３４５.６７'&&"+Sample("En",true)+".dataset.previewSlot==="+J(numberId));
                await p.Fill(Variant("femininePlural"),"");
                await p.Wait(E("#layout-save")+".disabled&&"+E("[data-layout-properties='Sample.Screens::Notice'] .translation-warning")+"?.textContent.includes('여성 복수형')");
                await p.Fill(Variant("femininePlural"),"Guidesses");
                That(Frames(store).Count==21&&await NoticeSaved(p,true)==formBefore,"Form preview saved a draft");
                await p.Click(E("[data-layout-properties='Sample.Screens::Notice'] [data-translation-reset=Es]"));
                await p.Wait(In("layoutDirty().length===1&&layoutDirty()[0]==="+pieces));
                await Save(p,22);formAfter=await NoticeSaved(p,true);
                That(formBefore!=formAfter&&await NoticeSaved(p)==formOthers,"Inflection changed literal, style, slot, or another language");
                await p.Click(Tool("Notice","word-undo"));await p.Wait(notice+".textContent==='12,345.67GuideHelloGuideLocalGuide'");
                That(await NoticeSaved(p,true)==formAfter,"Form Undo committed early");
                await Save(p,23);That(await NoticeSaved(p,true)==formBefore,"Incorrect restored forms");
                await p.Click(Tool("Notice","word-undo"));await Save(p,24);
                That(await NoticeSaved(p,true)==formAfter&&host.Results==0,"Form restoration mismatch or automatic Build");
                Console.WriteLine("INFLECT two Guide tokens only, Twin, other languages, UTF-16 positions, raw number, text slot, style, sibling draft, Save r22 Undo r23 restore r24 PASS");
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
            await p.Wait(notice+"?.textContent==='GuidessesHelloGuidessesGuide'&&"+french+".textContent==='BonjourGuide'");
            That(await NoticeSaved(p,true)==formAfter,"Restart changed inflection data");
            await Check(p,"Guide");await p.Click(Context("Guide"));
            await p.Wait(Use("Notice","en")+"?.querySelectorAll('mark').length===2&&"+Use("Notice","en","mark")+".textContent==='Guidesses'&&"+Use("Notice","fr","mark")+".textContent==='Guide'");
            await p.Click(Picker("[data-close]"));
            await ChooseForm(p);await p.Fill(Dialog("number"),"singular");await Apply(p);
            await p.Wait(notice+".textContent==='GuidessHelloGuidessGuide'");
            await ChooseForm(p);await p.Fill(Dialog("gender"),"");await Apply(p);
            await p.Wait(notice+".textContent==='GuideHelloGuideGuide'&&"+In("JSON.parse("+pieces+".input.value).parts.every(x=>!x.gender)"));
            await p.Click(Q("#build"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            var jobId=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(jobId);
            That(review["revision"].I()==24,"Draft entered Build");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Form Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            var linkage=Parse(File.ReadAllText(Path.Combine(receipt["report"]!["output"].S(),"public-linkage.json")));
            var data=linkage["elements"]!.AsArray().Single(o=>o!["id"].S()==ns+"Notice")!["typedData"]!;
            That(data["En"]!["scalar"].S()=="GuidessesHelloGuidessesGuide"&&data["Fr"]!["scalar"].S()=="BonjourGuide","Form projection drift");
            That(Frames(store).Count==24,"Form reopen changed journal");Same(source,original);
            Console.WriteLine("INFLECT fresh host r24, context En x2 Fr x1, singular and default draft, approved Build En=GuidessesHelloGuidessesGuide Fr=BonjourGuide PASS");
        }
        string search=Dialog("language-search=Noun"),options=E("#sentence-options"),hint=E("#sentence-hint");
        string Suggest(string name)=>E("#sentence-options [data-noun='"+ns+name+"']");
        string Slot(string token)=>E("#sentence-options [data-slot='"+token+"']");
        async Task Search(Page p,string text,string target){
            await p.Eval(search+".focus()");await p.Fill(search,text);await p.Wait(target);
        }
        async Task PickMouse(Page p,string target){
            await p.Eval(target+".scrollIntoView({block:'center'})");
            var xy=await p.Eval("((el,f)=>{const a=f.getBoundingClientRect(),b=el.getBoundingClientRect();return [a.x+f.clientLeft+b.x+b.width/2,a.y+f.clientTop+b.y+b.height/2]})("+target+","+model+".frame)");
            await p.PointerClickAt(xy![0].D(),xy[1].D());
        }
        string completed="";
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
                await p.Wait(notice+"?.textContent==='GuidessesHelloGuidessesGuide'");
                await p.Fill(Row("Notice","Es"),"Private");
                await p.Fill(Sample("En",true),"１２,３４５.６７");await p.Fill(Sample("En",false),"Local");
                var visitor=(await p.Eval(Sample("En",false)+".dataset.previewSlot")).S();
                await OpenNotice(p,"Fr");
                await p.Eval(search+".focus()");
                await p.Eval(search+".dispatchEvent(new CompositionEvent('compositionstart',{bubbles:true}))");
                await p.Fill(search,"안내자");
                await p.Eval(search+".dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',isComposing:true,bubbles:true}))");
                await p.Wait(options+".hidden&&!"+Piece(2));
                await p.Eval(search+".dispatchEvent(new CompositionEvent('compositionend',{bubbles:true}))");
                await p.Wait(Suggest("Twin")+"?.textContent.includes('fr → ko 대체')&&"+Suggest("Twin")+".textContent.includes('안내자')");
                await p.KeyPress("Escape","Escape",27);
                await p.Wait(options+".hidden&&"+In("document.activeElement.hasAttribute('data-literal')"));
                await p.KeyPress(".","Period",190,2);await p.Wait(Suggest("Twin"));
                await PickMouse(p,Suggest("Twin"));await p.Wait(Piece(2)+"&&!"+Dialog("apply")+".disabled");
                await p.Wait(E("#sentence-words output")+".textContent.includes('안내자')");
                await Apply(p,true);
                await p.Wait(french+".textContent==='12 345,67BonjourGuide'");
                Console.WriteLine("COMPLETION Fr to Ko, composition guard, Esc, Ctrl+., mouse, cancel PASS");

                await OpenNotice(p);await p.Eval(Dialog("literal")+".setSelectionRange(1,1)");
                await Search(p,"Guidesses",Suggest("Guide")+"?.textContent.includes('검색 표기 Guidesses')");
                await p.Wait("!"+Suggest("Twin")+"&&"+Dialog("number")+".value==='singular'&&"+Dialog("gender")+".value===''");
                await Search(p,"Gu",Suggest("Twin"));await p.Eval("window.oldOption="+Suggest("Twin")+";void 0");
                await Search(p,"total",Slot(numberId));await p.Eval("oldOption.click()");
                await p.Wait("!"+Piece(5)+"&&"+Slot(numberId));
                await p.Eval(Dialog("literal")+".setSelectionRange(2,2)");await p.Click(Slot(numberId));
                await p.Wait(hint+".textContent.includes('위치')&&!"+Piece(5));
                await Search(p,"안내자 보조",Suggest("Twin"));
                await p.Eval(In("window.originalRead=fetch;window.fetch=async(path,o)=>{if(path.endsWith('/api/read')&&JSON.parse(o.body).id==='Sample.Screens::Twin'){delete o.headers.Authorization;const r=await originalRead(path,o);window.deniedPick=r.status;return r}return originalRead(path,o)};void 0"));
                await p.Click(Suggest("Twin"));await p.Wait(In("window.deniedPick===401")+"&&"+hint+".textContent.includes('권한')&&!"+Piece(5));
                await p.Eval(In("window.fetch=originalRead;void 0"));
                await Search(p,"Guide",Suggest("Twin"));
                await p.Eval(In("window.fetch=async(path,o)=>{const r=await originalRead(path,o);if(path.endsWith('/api/read')&&JSON.parse(o.body).id==='Sample.Screens::Twin'){await new Promise(ok=>window.finishRead=ok);window.lateDone=true}return r};void 0"));
                await p.Click(Suggest("Twin"));await p.Wait(In("!!window.finishRead"));
                await Search(p,"visitor",Slot(visitor));await p.Eval(In("window.fetch=originalRead;finishRead();void 0"));
                await p.Wait(In("window.lateDone")+"&&"+Slot(visitor)+"&&!"+Piece(5));
                await Search(p,"not-found",hint+".textContent.includes('없습니다')");
                await p.Wait(options+".hidden&&!"+Piece(5));
                Console.WriteLine("COMPLETION alternate form lookup, unchanged number and gender, stale option, caret moved, actual 401, delayed response superseded by slot search, no matches PASS");

                await p.Eval(Dialog("literal")+".setSelectionRange(1,1)");
                await Search(p,"Ｇｕｉｄｅ",Suggest("Twin")+"&&"+Suggest("Guide"));
                await p.KeyPress("ArrowDown","ArrowDown",40);
                if((await p.Eval(Suggest("Twin")+".getAttribute('aria-selected')")).S()!="true")await p.KeyPress("ArrowDown","ArrowDown",40);
                await p.Wait(Suggest("Twin")+".getAttribute('aria-selected')==='true'");
                await p.KeyPress("Enter","Enter",13);
                await p.Wait(Piece(5)+"&&!"+Dialog("apply")+".disabled");
                await Search(p,"Local",Slot(visitor));await PickMouse(p,Slot(visitor));
                await p.Wait(Piece(6)+"&&!"+Dialog("apply")+".disabled");
                await Search(p,"12,345",Slot(numberId));await p.KeyPress("Tab","Tab",9);
                await p.Wait(Piece(7)+"&&!"+Dialog("apply")+".disabled");
                That((await p.Eval(In("!"+pieces+".dirty")))!.GetValue<bool>(),"Completion applied before confirmation");
                await Apply(p);
                await p.Wait(notice+".textContent==='12,345.67GuidessesHGuideLocal12,345.67elloGuidessesLocalGuide'");
                await p.Wait(Row("Notice","Es")+".value==='Private'&&"+Sample("Fr",true)+".value==='１２,３４５.６７'");
                await p.Wait(In("((f)=>{const a=JSON.parse(f.saved.value),b=JSON.parse(f.input.value),n=b.parts.filter(t=>t.at===1);return n.length===3&&n[0].nounId==='Sample.Screens::Twin'&&n[1].slotId==="+J(visitor)+"&&n[2].slotId==="+J(numberId)+"&&n[2].type==='number'&&!f.input.value.includes('Local')&&!f.input.value.includes('１２')&&JSON.stringify(a.parts)===JSON.stringify(b.parts.filter(t=>t.at!==1))})("+pieces+")"));
                That(Frames(store).Count==24&&await NoticeSaved(p,true)==formAfter,"Completion wrote before Save");
                await p.Click(E("[data-layout-properties='Sample.Screens::Notice'] [data-translation-reset=Es]"));
                await p.Wait(In("layoutDirty().length===1&&layoutDirty()[0]==="+pieces));
                await Save(p,25);completed=await NoticeSaved(p,true);
                That(completed!=formAfter&&await NoticeSaved(p)==formOthers,"Completion modified other fields");
                await p.Click(Tool("Notice","word-undo"));await p.Wait(notice+".textContent==='12,345.67GuidessesHelloGuidessesLocalGuide'");
                That(await NoticeSaved(p,true)==completed,"Undo auto-saved");
                await Save(p,26);That(await NoticeSaved(p,true)==formAfter,"Undo mismatch");
                await p.Click(Tool("Notice","word-undo"));await Save(p,27);
                That(await NoticeSaved(p,true)==completed&&host.Results==0,"Restore or isolation");
                Console.WriteLine("COMPLETION equal Guide display, exact Twin ID, arrow Enter, mouse text, Tab number, same offset order, sibling draft, raw samples, styles, explicit Save r25 Undo r26 restore r27 PASS");
            }catch{
                Console.WriteLine("Completion diagnostic "+await p.Eval(In("JSON.stringify({results:$('sentence-options')?.textContent,hint:$('sentence-hint')?.textContent,query:document.querySelector('#sentence-words input[type=search]')?.value,focus:document.activeElement.tagName})")));
                await Diagnostics(p);throw;
            }
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
            await p.Wait(notice+"?.textContent==='GuidessesHGuideelloGuidessesGuide'&&"+french+".textContent==='BonjourGuide'");
            That(await NoticeSaved(p,true)==completed&&Frames(store).Count==27,"Restart changed inserted parts");
            Same(source,original);Console.WriteLine("COMPLETION fresh Home host r27, no sample leakage, unchanged source PASS");
        }
        string PromoteButton(string locale)=>E($"[data-layout-properties='{ns}Notice'] [data-promote-slot={locale}]");
        string Translation(string locale)=>E($"[data-layout-properties='{ns}Notice'] [data-translation-preview={locale}]");
        async Task Promote(Page p,string locale,int start,int end,bool number=false){
            await p.Wait(In("!layoutState.scheduled"));
            await p.Eval(Row("Notice",locale)+".setSelectionRange("+start+","+end+")");
            await p.Click(PromoteButton(locale));await p.Wait(Dialog("slot-type"));
            if(number)await p.Fill(Dialog("slot-type"),"number");
        }
        string restored="",textToken="",amountToken="";
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            try{
                await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
                await p.Wait(notice+"?.textContent==='GuidessesHGuideelloGuidessesGuide'");
                await p.Fill(Row("Notice","Es"),"Private");
                await Promote(p,"En",0,2);
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('가로지르는')");
                await Apply(p,true);
                await Promote(p,"En",1,2);
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('서식')");
                await Apply(p,true);
                await Promote(p,"En",2,5);
                await p.Wait("!"+Dialog("apply")+".disabled&&"+E("#sentence-words strong")+".textContent.includes('llo')");
                await p.KeyPress("Escape","Escape",27);await p.Wait("!"+E("#sentence-words"));
                await p.Wait(In("layoutDirty().length===1&&!"+pieces+".dirty"));
                await Promote(p,"En",2,5);
                // Interleave a lock between preview and the click in one task.
                // A queued selection event may otherwise disable the button sooner.
                await p.Wait("!"+Dialog("apply")+".disabled");
                await p.Eval(In("("+pieces+").input.disabled=true;$('sentence-words').querySelector('[data-apply]').click()"));
                await p.Wait(info+".textContent.includes('권한')&&"+Row("Notice","En")+".value==='Hello'");
                await p.Eval(In("("+pieces+").input.disabled=false"));await Apply(p,true);
                await Promote(p,"En",2,5);await p.Wait("!"+Dialog("apply")+".disabled");
                await p.Eval("((input,button)=>{input.value='Newer';input.dispatchEvent(new Event('change',{bubbles:true}));button.click()})("+Row("Notice","En")+","+Dialog("apply")+")");
                await p.Wait(info+".textContent.includes('바뀌')&&"+In("!"+pieces+".dirty"));
                await Apply(p,true);await p.Wait(Row("Notice","En")+".value==='Newer'");
                await p.Fill(Row("Notice","En"),"Hello");
                await p.Wait(notice+".textContent==='GuidessesHGuideelloGuidessesGuide'");
                That(await NoticeSaved(p,true)==completed&&Frames(store).Count==27,"Promotion cancellation or rejection mutated journal");
                Console.WriteLine("PROMOTE mixed and styled selection refused, Esc, simulated field lock, newer draft preserved r27 PASS");

                await Promote(p,"En",2,5);await Apply(p);
                await p.Wait(notice+".textContent==='GuidessesHGuideeGuidessesGuide'&&"+Row("Notice","En")+".value==='He'");
                await p.Wait(Row("Notice","Es")+".value==='Private'&&"+french+".textContent==='BonjourGuide'");
                await p.Wait(In("((f)=>{const a=JSON.parse(f.saved.value),b=JSON.parse(f.input.value),i=b.parts.findIndex(t=>t.name==='llo');return i===5&&b.text==='He'&&b.parts[i].at===2&&!b.parts[i].type&&JSON.stringify(b.parts.filter((p,j)=>j!==i))===JSON.stringify(a.parts.map(p=>p.at===5?{...p,at:2}:p))})("+pieces+")"));
                textToken=(await p.Eval(In("JSON.parse("+pieces+".input.value).parts[5].slotId"))).S();
                string PreviewSlot(string locale,string token)=>E($"[data-layout-properties='{ns}Notice'] .translation-row:has([data-translation={locale}]) [data-preview-slot='{token}']");
                await p.Fill(PreviewSlot("En",textToken),"Example");
                await p.Wait(notice+".textContent==='GuidessesHGuideeExampleGuidessesGuide'");
                That(await NoticeSaved(p,true)==completed&&Frames(store).Count==27,"Text conversion auto-saved");
                await p.Click(E("[data-layout-properties='Sample.Screens::Notice'] [data-translation-reset=Es]"));
                await p.Wait(In("layoutDirty().length===3"));
                await Save(p,28);var afterText=await NoticeSaved(p,true);
                await Save(p,29,true);That(await NoticeSaved(p,true)==completed,"Text group Undo lost references or styles");
                await Save(p,30,true);That(await NoticeSaved(p,true)==afterText,"Text group replay changed ID");
                Console.WriteLine("PROMOTE text He + slot, same-offset order, style, other draft, sample only, grouped r28 Undo r29 restore r30 PASS");

                foreach(var raw in new[]{"1,234","1.2.3","9007199254740993","1e3"}){
                    await p.Fill(Row("Notice","De"),"A "+raw+" tail");
                    await Promote(p,"De",2,2+raw.Length,true);
                    await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('숫자 전체')");
                    await Apply(p,true);
                }
                await p.Fill(Row("Notice","De"),"Guide tail");
                await Promote(p,"De",0,5);
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('명사')");
                await Apply(p,true);
                await p.Fill(Row("Notice","De"),"A 1234.50 tail");
                await Promote(p,"De",3,9,true);
                await p.Wait(Dialog("apply")+".disabled&&"+info+".textContent.includes('숫자 전체')");
                await Apply(p,true);
                await p.Eval(Row("Notice","De")+".setSelectionRange(10,14)");
                await p.Click(E("[data-layout-properties='Sample.Screens::Notice'] [data-edit-style=De]"));
                await p.Click(E("#translation-style [data-format=bold]"));await p.Click(E("#translation-style [data-style-apply]"));await p.Wait("!"+E("#translation-style"));
                await Save(p,31);var beforeNumber=await NoticeSaved(p,true);
                await Promote(p,"De",2,9,true);
                await p.Wait(E("#sentence-words strong")+".textContent.includes('1234.50')&&"+E("#sentence-words output")+".textContent==='A  tail'");
                await Apply(p,true);That(await NoticeSaved(p,true)==beforeNumber,"Number cancel changed source");
                await Promote(p,"De",2,9,true);await Apply(p);
                await p.Wait(Translation("De")+".textContent==='A  tail'&&"+Sample("De",true));
                amountToken=(await p.Eval(Sample("De",true)+".dataset.previewSlot")).S();
                await p.Fill(Sample("De",true),"１２３４.５０");
                await p.Wait(Translation("De")+".textContent==='A 1.234,5 tail'&&"+Translation("De")+".querySelector('.language-text-run')?.textContent==='tail'");
                await p.Wait(In("(()=>{const f=JSON.parse("+F("Notice","$text-style:De")+".input.value),n=JSON.parse("+F("Notice","$language-parts:De")+".input.value);return f.text===n.text&&f.runs[0].start===3&&f.runs[0].end===7&&f.runs[0].style.bold&&n.parts.length===1&&n.parts[0].at===2&&n.parts[0].type==='number'&&n.parts[0].name==='1234.50'&&n.parts[0].slotId==="+J(amountToken)+"})()"));
                That(await NoticeSaved(p,true)==beforeNumber&&amountToken!=textToken&&amountToken!=numberId,"Numeric conversion overwrote a slot");
                await Save(p,32);restored=await NoticeSaved(p,true);
                await Save(p,33,true);That(await NoticeSaved(p,true)==beforeNumber,"Number Undo lost style");
                await Save(p,34,true);That(await NoticeSaved(p,true)==restored&&host.Results==0,"Number restore lost ID or ran Build");
                Console.WriteLine("PROMOTE ambiguous number, partial, precision, noun collision refused, De 1234.50, raw sample, trailing style, cancel, r32 Undo r33 restore r34 PASS");
            }catch{
                Console.WriteLine("Promotion diagnostic "+await p.Eval(In("JSON.stringify({slot:$('sentence-words')?.innerText,parts:"+pieces+"?.input.value,style:"+F("Notice","$text-style:En")+"?.input.value})")));
                await Diagnostics(p);throw;
            }
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await BrowseDefinition(p,E,ns+"Notice");await Check(p,"Notice");
            await p.Wait(notice+"?.textContent==='GuidessesHGuideeGuidessesGuide'&&"+french+".textContent==='BonjourGuide'&&"+Translation("De")+".textContent==='A  tail'");
            That(await NoticeSaved(p,true)==restored&&Frames(store).Count==34,"Reopen changed slot data");
            await OpenNotice(p);await Search(p,"1234.50",Slot(amountToken));await Search(p,"llo",Slot(textToken));await Apply(p,true);
            That(await NoticeSaved(p,true)==restored&&Frames(store).Count==34,"Completion lookup wrote changes");
            Same(source,original);Console.WriteLine("PROMOTE fresh Home r34, exact IDs in completion, no sample leakage, original files preserved PASS");
        }
        pass("Home sentence noun ID, identical text, explicit plural, explicit feminine plural, text and number preview privacy, slot rename and conflicts, cross-language type refusal, slot removal and undo, wrong kind rejected, fallback, closed drafts, safe text, group Undo, protection, viewer isolation, restart, usage navigation and confirmed Build linkage");
    }
}
