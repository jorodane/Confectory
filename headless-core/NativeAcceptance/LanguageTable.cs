using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    static async Task DefinitionArea(Page page,Func<string,string> find)
    {
        if((await page.Eval(find("#finder")+".hidden"))!.GetValue<bool>())await page.Click(find("#finder-toggle"));
        await page.Click(find("#finder-areas [data-area=info]"));
    }

    async Task BrowseDefinition(Page page,Func<string,string> find,string id,bool pointer=false)
    {
        await DefinitionArea(page,find);
        await page.Fill(find("#catalog-search"),id.Split("::").Last());
        var entry=find("[data-browse-id='"+id+"']");
        if(pointer){
            await page.Wait(entry+"?.isConnected");
            await page.Eval(entry+".scrollIntoView({block:'center'})");
            await page.Capture(Path.Combine(tools.Evidence,"definition-finder.png"));
            await FlowPointer(page,entry,"open translation from Finder");
        }else await page.Click(entry);
        await page.Wait(find("[data-definition='"+id+"']")+"?.checked===true&&"+find("[data-finder-definition-back]"));
        if(pointer)await page.Capture(Path.Combine(tools.Evidence,"definition-editor.png"));
    }

    public async Task LanguageTable()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"language-table-source"),store=source+"-store",config=source+".json";
        CopyWidgetProject(source);
        Append(source,"project.cproj","""
            element Hostconcept concept "hostconcept.celem"; always Sample.Screens::Hostconcept;
            element Twin object "Twin.celem"; always Sample.Screens::Twin;
            element EmptyText object "EmptyText.celem"; always Sample.Screens::EmptyText;
            """);
        Write(source,"hostconcept.celem","concept Sample.Screens::Hostconcept {}");
        Write(source,"Twin.celem",File.ReadAllText(Path.Combine(source,"Guide.celem"))
            .Replace("::Guide","::Twin").Replace("Name = \"안내자","Name = \"안내자 보조"));

        Write(source,"EmptyText.celem",File.ReadAllText(Path.Combine(source,"Guide.celem"))
            .Replace("::Guide","::EmptyText").Replace("Name = \"안내자\"","Name = \"빈 단어\"")
            .Replace("Ko = \"안내자\"","Ko = \"\"").Replace("En = \"Guide\"","En = \"\""));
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
        const string filter=".sheet-body input[type=search]";
        string Cell(string name,string code)=>E($"[data-table-language-object='{ns+name}'][data-table-language-locale={code}]");
        string Input(string name,string key,string attr="translation")=>E($"[data-layout-properties='{ns+name}'] [data-{attr}={key}]");
        string Focus(string expr)=>In("document.activeElement")+"==="+expr;
        async Task Sheet(Page p)
        {
            foreach(string n in new[]{"Guide","Twin","Greeting"})await Find(p,n,true);
            await p.Click(E("#sheet-new"));
            await p.Wait(Cell("Guide","en")+"?.textContent==='Guide'&&"+Cell("Twin","en")+"?.textContent==='Guide'");
            await p.Wait(In("document.querySelectorAll('[data-table-language-header]').length===10"));
            await p.Wait(Cell("Guide","fr")+".dataset.empty==='true'&&"+Cell("Greeting","ko")+".textContent==='안녕하세요'");
        }
        async Task Visit(Page p,string name,string code,string value)
        {
            string key=char.ToUpperInvariant(code[0])+code[1..],input=Input(name,key);
            await p.Click(Cell(name,code));
            await p.Wait(Focus(input)+"&&"+input+"?.value==="+J(value));
            await p.Wait(In("layoutState.selected.size===1&&layoutState.selected.has("+J(ns+name)+")"));
        }
        async Task Back(Page p,string name,string code,bool close=false)
        {
            await p.Click(E(close?"#layout-close":"[data-sheet-back]"));
            await p.Wait(Focus(Cell(name,code))+"&&"+In("!layoutState.open"));
        }
        async Task Save(Page p,int revision,bool undo=false)
        {
            string button=E(undo?"#layout-undo":"#layout-save");
            await p.Wait("!"+button+".disabled");
            await p.Click(button);
            await p.Wait(model+".info.revision==="+revision+"&&"+In("!tableGroup"));
            That(Frames(store).Count==revision,"Definition receipt split");
            Console.WriteLine($"Confirmed definition revision {revision}");
        }
        string Review(string name)=>Q($"[data-language-review='{ns+name}']");
        string language=Q("#language-locale"),query=Q("#language-query"),missing=Q("#language-missing"),back=E("[data-settings-language-back]");
        async Task ReviewTab(Page p,string code)
        {
            await p.Click(Q("#settings-toggle"));await p.Click(Q("#settings-languages"));
            await p.Wait(language+".options.length===10");
            await p.Fill(language,code);await p.Wait(language+".value==="+J(code));
        }
        async Task ReviewCell(Page p,string name,string code)
        {
            await p.Click(Review(name));
            await p.Wait(Q("#project-settings")+".hidden&&"+Focus(Cell(name,code))+"&&"+back);
        }
        async Task Report(Page p)
        {
            Console.WriteLine(await p.Eval("JSON.stringify(["+Q("#language-status")+".textContent,"+Q("#language-rows")+".textContent,"+language+".value])"));
            Console.WriteLine(await p.Eval(In("JSON.stringify({connected,language:!languageBrowser,status:$('layout-status').textContent,active:document.activeElement.dataset,selection:[...layoutState.selected],schema:catalogEntries.get('Sample.Screens::Guide')?.schema,rows:[...document.querySelectorAll('[data-sheet-object]')].map(n=>n.textContent),en:[...document.querySelectorAll('[data-table-language-locale=en]')].map(n=>n.textContent)})")));
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            try{
                string locale=(await p.Eval(In("appUI.locale"))).S();
                await p.Click(Q("#settings-toggle"));await p.Click(Q("#settings-languages"));
                await p.Wait(language+".options.length===10&&"+language+".value==="+J(locale));
                await p.Fill(language,"fr");await p.Wait(language+".value==='fr'&&"+Review("EmptyText")+"?.textContent.includes('미번역 · 대체 없음')");
                await p.Wait(missing+".checked&&"+Review("Guide")+"?.textContent.includes('미번역 · 대체 ko · 안내자')&&"+Review("Twin")+"&&"+Review("Greeting")+"?.textContent.includes('안녕하세요')");
                await p.Wait(In("!documents.has('Sample.Screens::Guide')&&!documents.has('Sample.Screens::Greeting')&&!layoutState.open"));
                await p.Fill(query,"Twin");await p.Wait("!"+Review("Guide"));
                await ReviewCell(p,"Twin","fr");
                await Visit(p,"Twin","fr","");
                await p.Fill(Input("Twin","Fr"),"Draft");await p.Click(Input("Twin","Fr","translation-reset"));
                await Back(p,"Twin","fr");
                await p.Click(back);await p.Wait("document.activeElement==="+Review("Twin")+"&&"+language+".value==='fr'&&"+query+".value==='Twin'");
                await p.Click(Q("#resolution-close"));await p.Click(E("[data-sheet] .panel-actions button:last-child"));
                await p.Wait("!"+E("[data-sheet]")+"&&"+In("appUI.locale")+"==="+J(locale));
                That(Frames(store).Count==0,"Review/cancel wrote a definition");
                Console.WriteLine("LANGUAGE_REVIEW snapshot only, app locale, no fallback vs fr empty with ko fallback, exact Twin cell, cancel, search and focus PASS");
                await p.Click(E("#finder-new"));
                await p.Click(E(".finder-groups [data-area=info]"));
                string treeSearch=E("[data-finder-window] input[type=search]");
                string Listing(string name)=>E($"[data-finder-open='{ns+name}']");
                string Branch(string name)=>E($"[data-finder-node='{ns+name}']");
                await p.Fill(E("[data-finder-kind]"),"Noun");
                await p.Fill(treeSearch,"Guide");
                await p.Wait(Listing("Guide")+"&&!"+Listing("Twin")+"&&"+Branch("Twin")+"&&"+Branch("Greeting"));
                await p.Click(Branch("Twin"));
                await p.Wait(Focus(Listing("Twin"))+"&&"+treeSearch+".value===''");
                await p.Fill(treeSearch,"Twin");await p.Click(Listing("Twin"));
                await p.Wait(In("layoutState.selected.has('Sample.Screens::Twin')&&!layoutState.selected.has('Sample.Screens::Guide')"));
                await p.Fill(Input("Twin","Fr"),"Temporary");
                await p.Click(E("[data-finder-definition-back]"));
                await p.Wait(Focus(Listing("Twin"))+"&&"+treeSearch+".value==='Twin'&&"+In(F("Twin","Fr")+".dirty"));
                await p.Click(Listing("Twin"));await p.Wait(Input("Twin","Fr")+"?.value==='Temporary'");
                await p.Click(Input("Twin","Fr","translation-reset"));await p.Wait(Input("Twin","Fr")+".value===''");
                await p.Click(E("#layout-close"));await p.Wait(Focus(Listing("Twin")));
                await p.Fill(E("[data-finder-kind]"),"Sentence");
                await p.Click(Branch("Greeting"));await p.Wait(Focus(Listing("Greeting")));
                await p.Click(Listing("Greeting"));await p.Wait(Input("Greeting","En")+"?.value==='Hello'");
                await p.Click(E("[data-finder-definition-back]"));await p.Wait(Focus(Listing("Greeting")));
                That(Frames(store).Count==0,"Finder definition visit confirmed a change");
                await p.Click(E("[data-finder-window] .panel-actions button:last-child"));
                Console.WriteLine("PASS Home Finder definitions: noun and sentence exact IDs, search focus, draft and cancel");
                await Sheet(p);
                await Visit(p,"Twin","fr","");
                await p.Fill(Input("Twin","Name"),"안내자");
                await p.Fill(Input("Twin","Fr"),"Privé");
                await Back(p,"Twin","fr",true);
                await p.Wait(Cell("Twin","fr")+".textContent==='Privé'&&"+Cell("Guide","fr")+".textContent==='—'");
                foreach(string n in new[]{"Guide","Twin"})await p.Wait(E($"[data-sheet-object='{ns+n}']")+".textContent.startsWith('안내자 · ')");
                await Visit(p,"Greeting","en","Hello");
                await p.Fill(Input("Greeting","En"),"Canceled");
                await p.Wait(Input("Greeting","En","translation-reset"));
                await p.Click(Input("Greeting","En","translation-reset"));
                await p.Wait(Input("Greeting","En")+"?.value==='Hello'");
                await Back(p,"Greeting","en");
                That(Frames(store).Count==0,"Navigation or cancel saved");
                Console.WriteLine("LANGUAGE_TABLE distinct identities, missing locale, draft, cancel PASS");
                await p.Fill(E(filter),"Guide");
                await p.Click(E("[data-sheet-sort='translation:en']"));
                await ReviewTab(p,"fr");
                await p.Wait(query+".value==='Twin'&&!"+Review("Twin"));
                await p.Click(missing);
                await p.Wait(Review("Twin")+"?.textContent.includes('Privé')&&"+Review("Twin")+".textContent.includes('초안')");
                await p.Fill(query,"Guide");await p.Fill(language,"en");
                await p.Wait(Review("Twin")+"?.textContent.includes('직접 번역')&&"+Review("Guide")+"?.textContent.includes('직접 번역')");
                await ReviewCell(p,"Guide","en");
                await p.Wait(In("document.querySelectorAll('[data-sheet]').length===1"));
                await Visit(p,"Guide","en","Guide");
                await p.Fill(Input("Guide","En"),"Guide <b>");
                await p.Fill(Input("Guide","En","plural"),"Guides");
                await Save(p,1);await Save(p,2,true);
                await p.Wait(Input("Guide","En")+".value==='Guide'&&"+Input("Guide","En","plural")+".value===''");
                await p.Fill(Input("Guide","En"),"Guide <b>");
                await p.Fill(Input("Guide","En","plural"),"Guides");
                await Save(p,3);
                await Back(p,"Guide","en");
                await p.Wait(E(filter)+".value==='Guide'&&"+E("#catalog-search")+".value==='Greeting'&&"+E("[data-table-language-header=en]")+".getAttribute('aria-sort')==='ascending'");
                await p.Wait(Cell("Guide","en")+".textContent==='Guide <b> / Guides'&&!"+Cell("Guide","en")+".querySelector('b')&&"+Cell("Twin","en")+".textContent==='Guide'");
                await p.Wait(In(F("Twin","Fr")+".dirty&&"+F("Twin","Fr")+".saved.value===''"));
                await p.Click(back);
                await p.Wait("document.activeElement==="+Review("Guide")+"&&"+Review("Guide")+".textContent.includes('Guide <b>')&&!"+Review("Guide")+".querySelector('b')&&"+query+".value==='Guide'&&!"+missing+".checked");
                await p.Click(Q("#resolution-close"));
                await p.Wait(E(filter)+".value==='Guide'&&"+E("#catalog-search")+".value==='Greeting'&&"+In(F("Twin","Fr")+".dirty&&appUI.locale==="+J(locale)));
                Console.WriteLine("LANGUAGE_REVIEW same visible name and English text, exact Guide en, existing filtered sheet, saved r1 Undo r2 r3, unrelated Twin draft PASS");
                await ReviewTab(p,"fr");await p.Fill(query,"Greeting");await p.Click(missing);
                await p.Wait(Review("Greeting")+"?.textContent.includes('미번역')");
                await p.Click(Review("Greeting"));
                string extra=back+".closest('[data-sheet]')";
                await p.Wait(back+"&&"+In("document.querySelectorAll('[data-sheet]').length===2&&document.activeElement.dataset.tableLanguageObject==='Sample.Screens::Greeting'&&document.activeElement.dataset.tableLanguageLocale==='fr'"));
                await p.Wait(E(filter)+".value==='Guide'&&"+extra+".querySelector('input[type=search]').value===''");
                await p.Click(extra+".querySelector('.panel-actions button:last-child')");
                await p.Wait(In("document.querySelectorAll('[data-sheet]').length===1")+"&&"+E(filter)+".value==='Guide'");
                That(Frames(store).Count==3,"Filtered cell navigation wrote a journal");
                Console.WriteLine("LANGUAGE_REVIEW filtered-out Greeting fr in separate sheet, prior filter retained PASS");
                await p.Fill(E(filter),"Hello");
                await Visit(p,"Greeting","en","Hello");
                await p.Fill(Input("Greeting","En"),"Welcome");
                await Save(p,4);
                await p.Click(E("[data-sheet-back]"));
                await p.Wait(Focus(E(filter))+"&&"+E(filter)+".value==='Hello'");
                await p.Fill(E(filter),"");
                await p.Wait(Cell("Greeting","en")+".textContent==='Welcome'");
                Console.WriteLine("LANGUAGE_TABLE filter, sort, focused return, filtered-out return, grouped Undo and isolated save PASS");
                await Visit(p,"Greeting","fr","");
                await p.Fill(Input("Greeting","Fr"),"Salut!");
                await p.Wait(Input("Greeting","Fr","translation-preview")+"?.textContent==='Salut!'");
                await p.Click(Input("Greeting","Fr","edit-style"));
                await p.Click(E("#translation-style [data-format=bold]"));
                await p.Click(E("#translation-style [data-style-apply]"));
                await p.Wait(Input("Greeting","Fr","translation-preview")+"?.querySelector('span')?.style.fontWeight");
                await p.Click(Input("Greeting","Fr","edit-words"));
                await p.Wait(E("#sentence-words [data-literal]"));
                await p.Eval(E("#sentence-words [data-literal]")+".setSelectionRange(6,6)");
                await p.Fill(E("#sentence-words [data-word]"),ns+"Guide");
                await p.Click(E("#sentence-words [data-add]"));await p.Click(E("#sentence-words [data-apply]"));
                await p.Wait("!"+E("#sentence-words"));
                await Save(p,5);
                string parts=F("Greeting","$language-parts:Fr"),style=F("Greeting","$text-style:Fr");
                var before=(await p.Eval(In(parts+".saved.value"))).S();
                await p.Eval(Input("Greeting","Fr")+".setSelectionRange(0,6)");
                await p.Click(Input("Greeting","Fr","edit-style"));
                await p.Click(E("#translation-style [data-style-preset=main-text]"));
                await p.Click(E("#translation-style [data-style-apply]"));
                await p.Wait(Input("Greeting","Fr","translation-preview")+".textContent==='Salut!안내자'&&"+In(style+".dirty&&!"+parts+".dirty&&"+parts+".input.value==="+J(before)));
                string literal=Input("Greeting","Fr","translation-preview")+".querySelector('span:not([data-word-use]) > span')";
                await p.Wait(literal+"?.textContent==='Salut!'&&"+literal+".style.fontWeight==='400'");
                await p.Click(Input("Greeting","Fr","style-revert"));
                await p.Wait(In("!"+style+".dirty&&!"+parts+".dirty"));
                await p.Wait(literal+"?.textContent==='Salut!'&&"+literal+".style.fontWeight==='700'&&"+
                    Input("Greeting","Fr","translation-preview")+".querySelector('[data-word-use]')?.textContent==='안내자'");
                That(Frames(store).Count==5,"Preset cancellation changed sentence");
                Console.WriteLine("MAIN_STYLE French sentence, literal preset with same reference and fallback noun, revert r5 PASS");
                await p.Eval(Input("Greeting","Fr")+".setSelectionRange(0,6)");
                await p.Click(Input("Greeting","Fr","edit-style"));
                await p.Click(E("#translation-style [data-style-detail=color]"));
                await p.Click(E("[data-detail=color] [data-color-swatch='#33cc88']"));
                await p.Click(E("[data-detail-confirm]"));
                await p.Click(E("#translation-style [data-style-apply]"));
                await p.Wait(literal+"?.style.color==='rgb(51, 204, 136)'&&"+literal+".style.fontWeight==='700'&&"+
                    Input("Greeting","Fr","translation-preview")+".querySelector('[data-word-use]')?.textContent==='안내자'&&"+
                    In(style+".dirty&&!"+parts+".dirty&&"+parts+".input.value==="+J(before)));
                await p.Click(Input("Greeting","Fr","style-revert"));
                await p.Wait(In("!"+style+".dirty&&!"+parts+".dirty")+"&&"+literal+"?.style.color===''");
                That(Frames(store).Count==5,"Detail color changed linked French sentence");
                Console.WriteLine("DETAIL_STYLE French foreground only, bold and ko fallback noun preserved, exact reference, reverted r5 PASS");
                await Back(p,"Greeting","fr");
                await p.Wait(Cell("Greeting","fr")+".textContent==='Salut!안내자'&&"+Cell("Greeting","fr")+".parentElement.querySelector('small').textContent.includes('ko')");
                Console.WriteLine("LANGUAGE_TABLE exact locale sentence, fallback noun and source locale PASS");
                var invitation=await host.ParticipantReply("invite screens Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                    await guest.Fill(Q("#token"),invitation["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                    await guest.Wait("!languageBrowser&&!sheetLanguageKind('Sample.Screens::Guide')&&!homeLanguageAccess('screens')");
                    That(await Api(guest,"/project/screens/api/propose",new{id=ns+"Greeting",field="$language-parts:En",version=0})==403,"Viewer gained edit access");
                }
                Same(source,original);
            }catch{await Report(p);throw;}
        }
        // The other project deliberately uses the same namespace and definition IDs.
        string other=source+"-peer",peerStore=other+"-store",pair=source+"-pair.json";
        CopyWidgetProject(other);
        var peerInput=Snapshot(other);
        var (peerApproval,_)=await tools.Inspect(other,peerStore);
        File.WriteAllText(pair,J(new{projects=new[]{
            new{id="screens",label="Binding",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash},
            new{id="other",label="Other",root=other,store=peerStore,projectFile=Path.Combine(other,"project.cproj"),approval=peerApproval,collaborationOwnerHash=hash}
        }}));
        await using(var host=await StartHome(pair,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await ReviewTab(p,"fr");
                await p.Wait(Review("Guide")+"&&!"+Review("Greeting"));
                await p.Click(missing);
                await p.Wait(Review("Greeting")+"?.textContent.includes('직접 번역 · Salut!안내자')&&"+Review("Greeting")+".textContent.includes('ko')");
                await p.Wait(In("!homeLanguageAccess('other')&&!documents.has('Sample.Screens::Greeting')"));
                await p.Eval("window.staleReview="+Review("Guide")+";void 0");
                await p.Eval(In("window.normalRead=fetch;window.fetch=async(path,o)=>{if(path.endsWith('/api/read')&&JSON.parse(o.body).id==='Sample.Screens::Guide'){delete o.headers.Authorization;const r=await normalRead(path,o);window.readDenied=r.status;return r}return normalRead(path,o)};void 0"));
                await p.Click(Q("#language-check"));await p.Wait(Q("#language-status")+".textContent.includes('권한')&&!"+Q("#language-rows")+".children.length");
                await p.Eval("staleReview.click();void 0");await p.Wait(In("!document.querySelector('[data-sheet]')&&!layoutState.open"));
                await p.Wait(In("window.readDenied===401"));
                await p.Eval(In("window.fetch=normalRead;void 0"));
                await p.Click(Q("#language-check"));await p.Wait(Review("Greeting")+"?.textContent.includes('Salut!안내자')");
                await p.Fill(query,"Greeting");
                await host.ParticipantReply("owner other "+secret,true);
                await p.Click(Q("#home-button"));await p.Click(Q("[data-open-project=other]"));
                await p.Wait("editors.get('other')?.ready");
                await ReviewTab(p,"en");await p.Wait(missing+".checked&&!"+Review("Greeting")+"&&"+query+".value===''");
                await p.Click(missing);
                await p.Wait(Review("Greeting")+"?.textContent.includes('직접 번역 · Hello')&&!"+Review("Twin"));
                await p.Eval("window.oldLanguageRow="+Review("Greeting")+";void 0");
                await p.Click(Q("#project-tabs [data-editor=screens]"));
                await p.Wait(language+".value==='fr'&&"+query+".value==='Greeting'&&"+Review("Greeting")+"?.textContent.includes('Salut!안내자')");
                await p.Eval("oldLanguageRow.click();void 0");
                await p.Wait(In("!document.querySelector('[data-sheet]')")+"&&"+Q("#project-settings")+".hidden===false");
                await p.Click(Q("#project-tabs [data-editor=other]"));
                await p.Wait(language+".value==='en'&&"+Review("Greeting")+"?.textContent.includes('직접 번역 · Hello')");
                await p.Click(Review("Greeting"));
                string child="editors.get('other').frame.contentWindow";
                await p.Wait(child+".document.activeElement.dataset.tableLanguageLocale==='en'&&"+child+".document.activeElement.textContent==='Hello'");
                await p.Click(child+".document.querySelector('[data-settings-language-back]')");
                await p.Wait("document.activeElement==="+Review("Greeting"));
                await p.Click(Q("#project-tabs [data-editor=screens]"));
                await p.Wait(language+".value==='fr'&&"+Review("Greeting")+"?.textContent.includes('Salut!안내자')");
                await p.Click(Q("#resolution-close"));
                That(Frames(store).Count==5&&Frames(peerStore).Count==0,"Cross-project review changed a journal");
                Same(other,peerInput);
                Console.WriteLine("LANGUAGE_REVIEW two live projects, same namespace and IDs, independent languages and filters, stale button, peer sheet and focus PASS");
                Console.WriteLine("LANGUAGE_REVIEW restart r5 French direct sentence, ko embedded noun, wrong project, server 401 and stale row PASS");
                await Find(p,"Hostconcept");
                await p.Fill(E("[data-label-locale]"),"fr");
                await p.Fill(E("[data-label-slot=description] input[type=search]"),"Salut!안내자");
                await p.Wait(E("[data-label-slot=description] option[value='Sample.Screens::Greeting']")+"?.textContent.includes('Salut!안내자')");
                await p.Wait(In("!documents.has('Sample.Screens::Guide')&&!documents.has('Sample.Screens::Greeting')&&!layoutState.open"));
                await p.Click(E("[data-id='Sample.Screens::Hostconcept'] .panel-actions button:last-child"));
                await p.Wait(In("!windows.has('Sample.Screens::Hostconcept')"));
                Console.WriteLine("LABEL_SEARCH unopened French sentence with Korean fallback noun by composed display PASS");
                await Find(p,"Greeting",true);await p.Click(E("#sheet-new"));
                await p.Wait(Cell("Greeting","fr")+"?.textContent==='Salut!안내자'");
                await p.Wait(Cell("Greeting","fr")+".querySelector('span')?.style.fontWeight");
                await p.Click(E("#selection-clear"));await Find(p,"Guide",true);
                await p.Click(E("[data-sheet-add]"));
                await p.Wait(Cell("Guide","en")+"?.textContent==='Guide <b> / Guides'&&"+Cell("Greeting","en")+"?.textContent==='Welcome'");
                await p.Click(E("[data-sheet-flip]"));
                await Visit(p,"Greeting","en","Welcome");await Back(p,"Greeting","en");
                await p.Wait(E("[data-sheet-flip]")+".getAttribute('aria-pressed')==='true'");
                await Visit(p,"Guide","fr","");
                await p.Eval(In("window.staleLanguageCell=document.querySelector('[data-table-language-object]');void 0"));
                await p.Eval(In("$('disconnect').onclick()"));
                await p.Wait(In("!connected&&!sheetLanguageDocument('Sample.Screens::Guide')&&!document.querySelector('[data-table-language-object]')"));
                await p.Eval(In("staleLanguageCell.click()"));
                await p.Wait(In("!layoutState.open&&!definitionVisit&&!$('layout-properties').children.length"));
                That(Frames(store).Count==5,"Restart/navigation changed definitions");
                Same(source,original);
                Console.WriteLine("LANGUAGE_TABLE viewer, restart and disconnected session PASS");
            }catch{await Report(p);throw;}
        }
        pass("Home Finder language sheet: stable IDs and locales, exact/missing translations, styled sentence with fallback noun, return focus, filters and transpose, isolated cancel and save, grouped Undo, viewer, restart and stale disconnected cell");
    }
}
