using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task LanguageStyles()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",key="$concept-labels";
        string source=Path.Combine(tools.Root,"styles-source"),store=source+"-store",config=source+".json";
        CopyWidgetProject(source);
        Append(source,"project.cproj","""
            element Hostconcept concept "hostconcept.celem"; always Sample.Screens::Hostconcept;
            element Twin object "Twin.celem"; always Sample.Screens::Twin;
            """);
        Write(source,"hostconcept.celem","concept Sample.Screens::Hostconcept { description \"Base description\"; }");
        Write(source,"Twin.celem",File.ReadAllText(Path.Combine(source,"Guide.celem"))
            .Replace("::Guide","::Twin").Replace("Name = \"안내자","Name = \"안내자 보조").Replace("= \"Guide","= \"Second"));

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
            Console.WriteLine("Concept diagnostic "+await p.Eval(In("JSON.stringify({status:$('status')?.textContent,layout:$('layout-status')?.textContent,form:"+field+"?.section.innerText,revision:"+field+"?.saved.version,visible:!!"+field+"?.save.offsetParent,loaded:conceptState?.loaded})")));
        }
        const string hostile="Hello <img src=x onerror=alert(1)>";
        string Tool(string owner,string attr)=>E($"[data-layout-properties='{ns+owner}'] [data-{attr}=En]");
        string Dialog(string name)=>E("#translation-style [data-"+name+"]");
        async Task Save(Page p,int revision,bool undo=false)
        {
            string button=E(undo?"#layout-undo":"#layout-save");
            await p.Wait("!"+button+".disabled");
            await p.Click(button);
            await p.Wait(model+".info.revision==="+revision+"&&"+In("!tableGroup"));
            That(Frames(store).Count==revision,"Definition receipt split");
            Console.WriteLine($"Confirmed definition revision {revision}");
        }
        async Task Styled(Page p)
        {
            await Shows(p,"Guide",hostile);
            await p.Wait(Name("output span")+"?.style.color==='rgb(17, 170, 51)'&&"+
                Desc("output span")+"?.textContent==='Hello'&&"+Desc("output span")+".style.fontWeight==='700'&&!"+Desc("output img"));
        }
        string preset=Dialog("style-preset=main-text"),search=Dialog("style-search"),compare=Dialog("style-before");
        string savedMain="",baseline="",cyan=Dialog("color-swatch='#00ccff'");
        // Compare actual persisted values. Revision counters legitimately change on Undo.
        async Task<string> Values(Page page,bool omitEnglish=false)
        {
            string test=omitEnglish?"k!=='$text-style:En'":"true";
            return (await page.Eval(In("Promise.all(['Guide','Greeting'].map(async n=>{const {fields}=await readSnapshot('Sample.Screens::'+n);return Object.keys(fields).sort().filter(k=>"+test+"&&(k==='Name'||k==='DefaultLocale'||/^[A-Z][a-z]$/.test(k)||k.startsWith('$text-style:')||k.startsWith('$language-parts:'))).map(k=>[k,fields[k].value])})).then(rows=>JSON.stringify([...rows,"+field+".saved.value]))"))).S();
        }
        async Task MainPreview(Page page)
        {
            await Shows(page,"Guide",hostile);
            await page.Wait(Name("output span")+"?.style.color==='rgb(0, 204, 255)'&&"+Name("output span")+".style.fontStyle==='normal'");
            await page.Wait(Desc("output span")+"?.textContent==='H'&&"+Desc("output span")+".style.fontWeight==='700'&&"+
                Desc("output span:nth-child(2)")+"?.textContent==='ell'&&"+Desc("output span:nth-child(2)")+".style.color==='rgb(255, 255, 255)'&&"+
                Desc("output span:nth-child(2)")+".style.fontWeight==='400'&&"+Desc("output span:nth-child(2)")+".style.textShadow===''&&"+
                Desc("output span:nth-child(3)")+"?.textContent==='o'&&"+Desc("output span:nth-child(3)")+".style.textDecoration==='underline'&&!"+Desc("output img"));
        }
        string savedDetails="";
        string Detail(string name)=>E("dialog[open] [data-detail-value="+name+"]");
        string OpenDetail(string name)=>Dialog("style-detail="+name);
        string confirm=E("[data-detail][open] [data-detail-confirm]"),cancel=E("[data-detail][open] [data-detail-cancel]");
        string middle="span:nth-child(2)",sample=E("[data-detail][open] [data-detail-preview] "+middle);
        async Task Reject(Page page,string name,string value)
        {
            await page.Fill(Detail(name),value);
            await page.Wait(Detail(name)+".getAttribute('aria-invalid')==='true'&&"+confirm+".disabled");
        }
        async Task Confirm(Page page)
        {
            await page.Click(confirm);await page.Wait("!"+E("dialog[data-detail]"));
        }
        async Task DetailsPreview(Page page)
        {
            await Shows(page,"Guide",hostile);
            string ell=Desc("output "+middle);
            await page.Wait(Name("output span")+"?.style.color==='rgba(17, 34, 51, 0.8)'&&"+
                ell+"?.textContent==='ell'&&"+ell+".style.webkitTextStrokeWidth==='8px'&&"+ell+".style.textShadow.includes('-24px 24px 24px')&&"+
                ell+".style.color==='rgb(255, 255, 255)'&&!"+Desc("output img"));
            await page.Wait(Desc("output span")+".textContent==='H'&&"+Desc("output span")+".style.fontWeight==='700'&&"+
                Desc("output span:nth-child(3)")+".textContent==='o'&&"+Desc("output span:nth-child(3)")+".style.textDecoration==='underline'");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,"Hostconcept");await p.Wait(Locale());
                await Link(p,"name","Guide");await Link(p,"description","Greeting");await Commit(p,1,1);
                await p.Fill(Locale(),"en");await Shows(p,"Guide","Hello");
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Greeting");
                await p.Wait(Tool("Guide","edit-style"));
                await p.Click(Tool("Guide","edit-style"));
                await p.Fill(Dialog("format=color"),"red;foo");
                await p.Wait(Dialog("style-apply")+".disabled");await p.Click(Dialog("style-cancel"));
                await p.Wait("!"+E("#translation-style"));
                await p.Wait(E("#layout-save")+".disabled");
                await p.Click(Tool("Guide","edit-style"));await p.Fill(Dialog("format=color"),"#1a3");
                await p.Click(Dialog("format=italic"));await p.Click(Dialog("style-apply"));
                await p.Fill(Row("Guide","DefaultLocale"),"en");
                await p.Fill(Row("Greeting","En"),hostile);
                await p.Wait(Tool("Greeting","translation-preview")+".textContent==="+J(hostile));
                await p.Eval(Row("Greeting","En")+".setSelectionRange(0,5)");
                await p.Click(Tool("Greeting","edit-style"));
                await p.Click(Dialog("format=bold"));await p.Click(Dialog("format=underline"));
                await p.Wait(E("#translation-style output span")+"?.textContent==='Hello'&&!"+E("#translation-style img"));
                await p.Click(Dialog("style-apply"));await Styled(p);
                await p.Wait(Tool("Greeting","translation-preview")+".firstChild.style.textDecoration==='underline'");
                await p.Wait("!"+E("#translation-style"));
                await p.Click(Tool("Greeting","edit-style"));
                await p.Fill(Dialog("format=color"),"#89abcd");
                await p.Fill(Dialog("format=fontScale"),"1.25");
                await p.Click(Dialog("format=outline"));await p.Click(Dialog("format=shadow"));
                await p.Click(Dialog("style-apply"));await Styled(p);
                await p.Wait(Tool("Greeting","translation-preview")+".childElementCount===2&&"+
                    Desc("output span")+".style.color==='rgb(137, 171, 205)'&&"+Desc("output span")+".style.textShadow!==''&&"+
                    Desc("output span")+".style.webkitTextStrokeWidth==='2px'&&"+
                    Tool("Greeting","translation-preview")+".firstChild.style.cssText==="+Desc("output span")+".style.cssText");
                await p.Click(E("#layout-close"));
                That((await p.Eval(In("readSnapshot("+J(ns+"Greeting")+").then(s=>s.fields.En.value==='Hello'&&s.fields['$text-style:En'].value==='')")))!.GetValue<bool>()&&Frames(store).Count==1,"Draft published");
                await p.Fill(Locale(),"es");await Shows(p,"Guide","안녕하세요");
                await p.Wait(Name("output span")+"?.style.fontStyle==='italic'&&!"+Desc("output span"));
                await p.Wait(Name("small")+".textContent.includes('es → en')");
                await p.Fill(Locale(),"en");await Styled(p);
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Greeting");
                await Save(p,2);await Styled(p);
                await p.Click(Tool("Guide","style-undo"));
                await p.Wait(E("#layout-status")+".textContent.includes('독립적으로')");
                await p.Fill(Row("Greeting","En"),"Changed");
                await p.Wait(E(".translation-warning")+"&&"+E("#layout-save")+".disabled");
                await p.Fill(Row("Greeting","En"),hostile);await Styled(p);
                await Save(p,3,true);await Shows(p,"Guide","Hello");await p.Wait("!"+Name("output span"));
                await Save(p,4,true);await Styled(p);
                foreach(string name in new[]{"Guide","Greeting"}){
                    await p.Click(Tool(name,"edit-style"));await p.Click(Dialog("style-reset"));await p.Click(Dialog("style-apply"));
                    await p.Wait("!"+E("#translation-style"));
                }
                await Save(p,5);await p.Wait("!"+Name("output span")+"&&!"+Desc("output span"));
                await Save(p,6,true);await Styled(p);
                await p.Click(Tool("Greeting","edit-style"));await p.Click(Dialog("style-reset"));await p.Click(Dialog("style-apply"));
                await Save(p,7);await p.Wait("!"+Desc("output span"));
                await p.Click(Tool("Greeting","style-undo"));await Styled(p);await Save(p,8);
                That(host.Results==0,"Style editing triggered a build");
                var invitation=await host.ParticipantReply("invite screens Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                    await guest.Fill(Q("#token"),invitation["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                    That(await Api(guest,"/project/screens/api/propose",new{id=ns+"Greeting",field="$text-style:En",version=7})==403&&
                         (await guest.Eval("readSnapshot('Sample.Screens::Greeting').then(s=>!s.fields['$text-style:En'],()=>false)"))!.GetValue<bool>(),"Viewer gained style metadata");
                }
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,"Hostconcept");await p.Wait(Locale());await p.Fill(Locale(),"en");await Styled(p);
                await p.Click(Q("#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                var jobId=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(jobId);
                That(review["revision"].I()==8,"Wrong label revision in Build");
                await host.Command("approve "+jobId+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Label Build failed "+host.FailureReason(jobId));
                Same(source,original);That(Frames(store).Count==8,"Unexpected label revision after replay");
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Greeting");
                await p.Wait(Tool("Guide","edit-style"));
                string previous=await Values(p);
                baseline=await Values(p,true);
                await p.Click(Tool("Guide","edit-style"));
                await p.Wait(In("document.querySelectorAll('#translation-style [data-color-swatch]').length===8"));
                await p.Click(cyan);
                await p.Wait(E("#translation-style output span")+".style.fontStyle==='italic'&&"+E("#translation-style output span")+".style.color==='rgb(0, 204, 255)'");
                await p.Fill(Dialog("format=color"),"#ff2233");
                await p.Fill(search,"unknown");await p.Wait(preset+".hidden");
                await p.Fill(search,"mAiN");await p.Click(preset);
                await p.Wait(compare+".querySelector('span').style.fontStyle==='italic'&&"+E("#translation-style output span")+".style.fontStyle==='normal'");
                await p.Click(Dialog("style-restore"));await p.Wait(Dialog("format=color")+".value==='#ff2233'&&"+Dialog("format=italic")+".checked");
                await p.Fill(search,"메인");await p.Wait(In("document.activeElement")+"==="+search);
                await p.KeyPress("Enter","Enter",13);
                await p.Wait(preset+".getAttribute('aria-pressed')==='true'&&"+search+".value==='메인'");
                await p.Escape();
                await p.Wait("!"+E("#translation-style"));await p.Wait(E("#layout-save")+".disabled");
                await Styled(p);
                That(await Values(p)==previous&&Frames(store).Count==8,"Preset lookup or cancel wrote a style");
                Console.WriteLine("MAIN_STYLE eight swatches, color only preserved italic, search, manual restore, Enter and Esc retained r8 PASS");
                await p.Click(Tool("Guide","edit-style"));await p.Click(preset);await p.Click(cyan);await p.Click(Dialog("style-apply"));
                await p.Wait("!"+E("#translation-style"));
                await p.Eval(Row("Greeting","En")+".setSelectionRange(1,4)");
                await p.Click(Tool("Greeting","edit-style"));await p.Click(preset);
                await p.Wait(E("#translation-style output span:nth-child(2)")+"?.textContent==='ell'&&!"+E("#translation-style img"));
                await p.Click(Dialog("style-apply"));await MainPreview(p);
                await p.Wait(In("layoutDirty().length===2&&layoutDirty().every(f=>f.name==='$text-style:En')"));
                That(await Values(p)==previous&&Frames(store).Count==8,"Preset drafts were published");
                await p.Click(E("#layout-close"));await p.Fill(Locale(),"ko");await Shows(p,"안내자","안녕하세요");
                await p.Wait("!"+Name("output span")+"&&!"+Desc("output span"));
                await p.Fill(Locale(),"en");await MainPreview(p);
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Greeting");
                await Save(p,9);await MainPreview(p);
                savedMain=await Values(p);
                That(savedMain!=previous&&await Values(p,true)==baseline&&!savedMain.Contains("main-text")&&!savedMain.Contains("preset"),"Leaked preset link, edited other slots or references");
                await Save(p,10,true);await Styled(p);
                That(await Values(p)==previous,"Group Undo failed to restore exact original ranges");
                await Save(p,11,true);await MainPreview(p);
                That(await Values(p)==savedMain,"Group Redo did not restore styles");
                Console.WriteLine("MAIN_STYLE two English slots only, whole noun and ell span, untouched Ko and labels, draft isolation, group r9 Undo r10 Redo r11 PASS");
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,"Hostconcept");await p.Wait(Locale());await p.Fill(Locale(),"en");await MainPreview(p);
            That(await Values(p)==savedMain&&await Values(p,true)==baseline&&Frames(store).Count==11,"Style replay changed persisted values");
            Same(source,original);
            Console.WriteLine("MAIN_STYLE r11 server restart, exact persisted values, concept preview and source snapshot PASS");
            await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");await Check(p,"Greeting");
            await p.Click(Tool("Guide","edit-style"));await p.Click(OpenDetail("color"));
            await Reject(p,"color","");await Reject(p,"color","#12458");await Reject(p,"color","red;foo");
            string alpha=E("[data-color-alpha-value]"),plane=E("[data-color-plane]");
            await p.Fill(Detail("color"),"#ff0000");await p.Fill(E("[data-color-hue]"),"120");
            await p.Wait(Detail("color")+".value==='#00ff00'");
            foreach(string wrong in new[]{"","-0.1","100.1"}){
                await p.Fill(alpha,wrong);await p.Wait(alpha+".getAttribute('aria-invalid')==='true'&&"+confirm+".disabled");
            }
            await p.Fill(alpha,"0");await p.Wait(Detail("color")+".value==='#00ff0000'&&!"+confirm+".disabled");
            await p.Fill(alpha,"100");await p.Wait(Detail("color")+".value==='#00ff00'");
            await p.Fill(E("[data-color-alpha]"),"50");await p.Wait(Detail("color")+".value==='#00ff0080'");
            await p.Eval(plane+".focus()");await p.KeyPress("ArrowLeft","ArrowLeft",37);
            await p.Wait(Detail("color")+".value==='#03ff0380'&&"+plane+".getAttribute('aria-valuenow')==='99'");
            await p.KeyPress("ArrowDown","ArrowDown",40);await p.Wait(Detail("color")+".value==='#03fc0380'");
            Console.WriteLine("DETAIL_STYLE HSV hue, keyboard saturation/brightness, opacity rejects, 0/50/100 percent PASS");
            await p.Fill(Detail("color"),"#abcd");
            await p.Wait(E("[data-detail-preview] span")+".style.color==='rgba(170, 187, 204, 0.867)'");
            await p.Wait(In("document.activeElement")+"==="+plane);
            await p.Escape();await p.Wait("!"+E("dialog[data-detail]"));
            await p.Wait(E("#translation-style")+".open&&"+In("document.activeElement")+"==="+OpenDetail("color"));
            await p.Wait(Dialog("format=color")+".value==='#00ccff'&&"+Dialog("style-apply")+".disabled");
            await p.Click(OpenDetail("color"));await p.Fill(Detail("color"),"#112233cc");await Confirm(p);
            await p.Wait(E("#translation-style > output span")+".style.color==='rgba(17, 34, 51, 0.8)'");
            await MainPreview(p);await p.Click(Dialog("style-cancel"));await p.Wait("!"+E("#translation-style"));
            await p.Wait(E("#layout-save")+".disabled");
            await p.Click(Tool("Guide","edit-style"));await p.Click(OpenDetail("color"));
            await p.Fill(Detail("color"),"#112233cc");await p.KeyPress("Enter","Enter",13);
            await p.Wait("!"+E("dialog[data-detail]"));await p.Click(Dialog("style-apply"));
            await p.Wait("!"+E("#translation-style"));
            Console.WriteLine("DETAIL_STYLE empty and invalid color, 4/8 digit alpha, Esc focus, parent cancel, Enter PASS");
            await p.Eval(Row("Greeting","En")+".setSelectionRange(1,4)");await p.Click(Tool("Greeting","edit-style"));
            await p.Click(OpenDetail("outline"));await p.Wait(Detail("outlineWidth")+".closest('fieldset').disabled");
            await p.Click(Detail("outline"));await Reject(p,"outlineWidth","");await Reject(p,"outlineWidth","0.24");await Reject(p,"outlineWidth","8.01");
            await p.Fill(Detail("outlineWidth"),"0.25");await p.Wait(sample+".style.webkitTextStrokeWidth==='0.5px'");
            await p.Fill(Detail("outlineStyle"),"center");await p.Fill(Detail("outlineWidth"),"8");
            await Reject(p,"outlineColor","#1");await p.Fill(Detail("outlineColor"),"#ff4444");
            await p.Wait(sample+".style.webkitTextStrokeWidth==='8px'&&"+sample+".style.webkitTextStrokeColor==='rgb(255, 68, 68)'");
            await Confirm(p);await p.Click(OpenDetail("shadow"));await p.Click(Detail("shadow"));
            await p.Fill(Detail("shadowSize"),"0");await p.Wait("!"+confirm+".disabled");
            await Reject(p,"shadowSize","24.01");await p.Fill(Detail("shadowSize"),"24");
            await Reject(p,"shadowX","-25");await p.Fill(Detail("shadowX"),"-24");
            await Reject(p,"shadowY","25");await p.Fill(Detail("shadowY"),"24");
            await Reject(p,"shadowSpread","16.01");await p.Fill(Detail("shadowSpread"),"16");
            await p.Fill(Detail("shadowStyle"),"glow");
            await p.Wait(Detail("shadowX")+".parentElement.hidden&&"+Detail("shadowSpread")+".parentElement.hidden&&"+sample+".style.textShadow.includes('48px')");
            await p.Click(cancel);await p.Wait("!"+E("dialog[data-detail]")+"&&!"+Dialog("format=shadow")+".checked&&"+Dialog("format=outline")+".checked");
            await p.Click(OpenDetail("shadow"));await p.Click(Detail("shadow"));await p.Fill(Detail("shadowStyle"),"drop");
            await p.Wait("!"+Detail("shadowX")+".parentElement.hidden&&"+Detail("shadowSpread")+".parentElement.hidden");
            await p.Fill(Detail("shadowStyle"),"soft");await p.Fill(Detail("shadowSpread"),"16");
            await p.Fill(Detail("shadowSize"),"24");await p.Fill(Detail("shadowX"),"-24");await p.Fill(Detail("shadowY"),"24");
            await p.Fill(Detail("shadowColor"),"#33cc88");
            await p.Wait(sample+".style.textShadow.includes('-24px 24px 24px')&&"+sample+".style.textShadow.includes('-40px 24px 24px')");
            await Confirm(p);await p.Click(Dialog("style-apply"));await DetailsPreview(p);
            await p.Wait(In("layoutDirty().length===2&&layoutDirty().every(f=>f.name==='$text-style:En')"));
            That(Frames(store).Count==11&&await Values(p)==savedMain,"Detail preview published before save");
            Console.WriteLine("DETAIL_STYLE outside/center, glow/drop/soft, bounds, nested cancel kept outline, two English drafts only PASS");
            await Save(p,12);await DetailsPreview(p);savedDetails=await Values(p);
            That(savedDetails!=savedMain&&await Values(p,true)==baseline,"Other languages or references changed");
            await Save(p,13,true);await MainPreview(p);That(await Values(p)==savedMain,"Details group Undo mismatch");
            await Save(p,14,true);await DetailsPreview(p);That(await Values(p)==savedDetails,"Details group Redo mismatch");
            Console.WriteLine("DETAIL_STYLE group Save r12, exact Undo r13 and Redo r14, other languages and links unchanged PASS");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,"Hostconcept");await p.Wait(Locale());await p.Fill(Locale(),"en");await DetailsPreview(p);
            That(await Values(p)==savedDetails&&await Values(p,true)==baseline&&Frames(store).Count==14,"Effect restart mismatch");
            Same(source,original);
            Console.WriteLine("DETAIL_STYLE r14 fresh host, exact values and styled English concept, original files unchanged PASS");
        }
        pass("Home language styles: noun and sentence, literal markup, range, preview, fallback, cancel, group save, reset, stale span guard, grouped and single Undo, viewer restriction, restart, Build");
    }
}
