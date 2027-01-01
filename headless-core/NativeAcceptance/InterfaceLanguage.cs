using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task InterfaceLanguage()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",id=ns+"Hostconcept",key="$concept-labels";
        string source=Path.Combine(tools.Root,"interface-source"),store=source+"-store",config=source+".json";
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
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="검색",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string F(string name,string field)=>"documents.get("+J(ns+name)+")?.fields.get("+J(field)+")";
        string Flag(string code)=>Q("[data-language-option="+code+"]");
        string Finder(string selector)=>E("[data-browse-id='"+id+"'] "+selector);
        async Task Choose(Page p,string choice,bool opened=true)
        {
            await p.Click(Q("#app-language"));
            await p.Click(Flag(choice));await p.Wait(Flag(choice)+".checked");
            await p.Click(Q("#language-preferences button"));
            if(choice=="auto"){
                await p.Wait("document.documentElement.lang===([...navigator.languages,navigator.language].map(t=>t.toLowerCase().split(/[-_]/)[0]).find(t=>['ko','en','es','fr','de','it','pt','ru','ja','zh'].includes(t))||'en')");
            }else await p.Wait("document.documentElement.lang==="+J(choice));
            if(opened)await p.Wait(In("document.documentElement.lang")+"===document.documentElement.lang");
        }
        async Task Open(Page p,HomeHost host,string code)
        {
            await host.ParticipantReply("owner screens "+secret,true);
            await p.Viewport(2048,1080);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Wait(Q("#catalog h2")+".textContent==="+J(code=="en"?"Project Home":"프로젝트 홈"));
            await p.Wait(Q("#project-list [data-project-id=screens] strong")+".textContent==='검색'");
            await p.Click(Q("[data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            await p.Wait(In("document.documentElement.lang==="+J(code)));
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
            await p.Wait(E("#finder h2")+".textContent==="+J(code=="en"?"Project Browser":"프로젝트 탐색"));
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

        string profile=Path.Combine(tools.Root,"interface-profile");
        string value=F("Guide","En");
        string style=F("Guide","$text-style:En");
        string Tool(string lang)=>E("[data-layout-properties='"+ns+"Guide'] [data-edit-style="+lang+"]");
        string format=E("#translation-style [data-format=color]");
        string result=Finder("[data-concept-display]");
        async Task Tint(Page p,string lang,string color){
            await p.Click(Tool(lang));await p.Fill(format,color);
            await p.Click(E("#translation-style [data-style-apply]"));await p.Wait("!"+E("#translation-style"));
        }
        async Task ExpectLabel(Page p,string title,string text,string color){
            await Shows(p,title,text);
            await p.Wait(Name("output span")+"?.style.color==="+J(color)+"&&"+result+"?.querySelector('.language-text-run')?.style.color==="+J(color));
            await p.Wait(Finder("strong")+".textContent==='Hostconcept'&&"+result+".textContent.includes("+J(title)+")");
        }
        int port;
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            port=host.Port;
            await p.Wait(Flag("auto")+".checked");
            await Choose(p,"ko",false);
            await Open(p,host,"ko");
            try{
                await Find(p,"Hostconcept");await p.Wait(Locale()+"?.value==='app'");
                await Link(p,"name","Guide");await Link(p,"description","Greeting");
                await Shows(p,"안내자","안녕하세요");await Commit(p,1,1);
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");
                await Tint(p,"En","#123456");await Tint(p,"Ko","#ab3456");
                await p.Click(E("#layout-save"));
                await p.Wait(model+".info.revision===2&&"+In("!tableGroup&&!"+style+".dirty"));
                await p.Click(E("#layout-close"));
                await p.Click(E("#finder-areas [data-area='']"));
                const string en="rgb(18, 52, 86)",ko="rgb(171, 52, 86)";
                await ExpectLabel(p,"안내자","안녕하세요",ko);
                var target=(await p.Eval(Q("#run-target")+".value")).S();
                var identity=(await p.Eval(In(field+".saved.value"))).S();
                await Choose(p,"en");await ExpectLabel(p,"Guide","Hello",en);
                await p.Wait(E("#finder h2")+".textContent==='Project Browser'&&"+Q("#home-button")+".textContent==='Project Home'");
                await p.Wait(E("[data-area=concept]")+".textContent==='Concepts'");
                await p.Wait(E("[data-localized-name]")+".textContent.includes('Guide')");
                await p.Fill(Locale(),"ko");await Shows(p,"안내자","안녕하세요");
                await p.Wait(result+".textContent.includes('Guide')");
                await Choose(p,"es");await Shows(p,"안내자","안녕하세요");
                await p.Wait(Locale()+"?.value==='ko'");
                await p.Fill(Locale(),"app");await ExpectLabel(p,"안내자","안녕하세요",ko);
                await p.Wait(Name("small")+".textContent.includes('es → ko')");
                await Choose(p,"en");await ExpectLabel(p,"Guide","Hello",en);
                await p.Fill(Locale(),"");await Shows(p,"안내자","안녕하세요");
                await p.Fill(Locale(),"app");await Shows(p,"Guide","Hello");
                await BrowseDefinition(p,E,ns+"Guide");await Check(p,"Guide");
                await p.Fill(Row("Guide","En"),"Guide private");await Shows(p,"Guide private","Hello");
                await p.Click(E("#layout-close"));
                await p.Click(E("[data-id='"+id+"'] .panel-actions button:last-child"));
                await p.Wait(In("!windows.has("+J(id)+")&&!windows.has("+J(ns+"Guide")+")&&"+value+".dirty"));
                await p.Click(E("#finder-areas [data-area='']"));
                await p.Fill(E("#catalog-search"),"Guide private");await p.Wait(result+"?.textContent.includes('Guide private')");
                await Choose(p,"ko");await p.Wait("!"+result);
                await Choose(p,"en");await p.Wait(result+"?.textContent.includes('Guide private')");
                await Find(p,"Hostconcept");await ExpectLabel(p,"Guide private","Hello",en);
                await p.Wait(In(value+".dirty&&"+value+".saved.value==='Guide'&&"+field+".saved.value==="+J(identity)+"&&"+field+".saved.version===1&&layoutValue(conceptState.settings,'DefaultContentLanguage')==='ko'"));
                That((await p.Eval(In("readSnapshot("+J(ns+"Guide")+").then(r=>r.fields.En.value==='Guide')")))!.GetValue<bool>()&&
                     (await p.Eval(Q("#run-target")+".value")).S()==target&&Frames(store).Count==2&&host.Results==0,"Language switch submitted content, changed target or built");
                await Choose(p,"auto");
                foreach(string code in new[]{"fr","de","it","pt","ru","ja","zh","en"})await Choose(p,code);
                await ExpectLabel(p,"Guide private","Hello",en);
                await using var guest=await browser.NewPage(host.Url);
                await guest.Wait(Flag("auto")+".checked");
                That(Frames(store).Count==2,"Personal preferences wrote a revision");
                Same(source,original);
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,port,traceLinux:false))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            await p.Wait(Flag("en")+".checked");await Open(p,host,"en");
            try{
                // The same participant and profile restore their private Save.
                // Both the confirmed field and a fresh server read must stay unchanged.
                await Find(p,"Hostconcept");await ExpectLabel(p,"Guide private","Hello","rgb(18, 52, 86)");
                await p.Wait(In(value+".dirty&&"+value+".saved.value==='Guide'"));
                That((await p.Eval(In("readSnapshot("+J(ns+"Guide")+").then(r=>r.fields.En.value==='Guide')")))!.GetValue<bool>(),
                    "Private translation reached the confirmed snapshot on restart");
                await p.Wait(In("layoutValue(conceptState.settings,'DefaultContentLanguage')==='ko'&&JSON.parse("+field+".saved.value).displayNameRefs[0].id==="+J(ns+"Guide")));
                That(Frames(store).Count==2&&host.Results==0,"Restart committed a draft or ran a build");Same(source,original);
            }catch{await Diagnostics(p);throw;}
        }
        pass("Home display language: automatic and ten explicit choices, app vs manual preview, localized Finder queries and styled fallback, closed draft, no writes or target change, clean profile, private draft restored separately from the confirmed translation on host/browser restart");
    }
}
