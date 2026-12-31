using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task EditorGuide()
    {
        string source=Path.Combine(tools.Root,"guide-source"),closed=source+"-closed",store=source+"-store",closedStore=closed+"-store",config=source+"-home.json";
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element External object "local.celem";
            element Guide concept "guide.celem";
            element Further concept "further.celem";
            always Integrated.App::External;
            always Integrated.App::Guide;
            """);
        string guide=Id("Guide"),further=Id("Further"),first=Id("External"),second="Integrated.Lib::External",empty=W("Removed");
        const string draft="UpdatedGuidePrivate",original="ConfirmedGuideOnly";
        Write(source,"local.celem","object Integrated.App::External { use schema Integrated.App::PairSchema; data Count = 123; }");
        Write(source,"guide.celem",$"concept {guide} {{ description \"{original}\"; use concept {further}; }}");
        Write(source,"further.celem",$"concept {further} {{ description \"Related <em>literal</em>\"; }}");
        await LegacyFixture(closed,closed:true);
        Append(closed,"project.cproj","""element Removed category "removed.celem";""");
        Write(closed,"removed.celem",$"category {empty} {{ description \"SecondProjectOnly\"; }}");
        var before=Snapshot(source);var secondBefore=Snapshot(closed);
        var (approval,_)=await tools.Inspect(source,store);
        var (closedApproval,_)=await tools.Inspect(closed,closedStore,["--integrated-data-only"]);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{
            new{id="shared",label="Guide A",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,closedDataOnly=false,collaborationOwnerHash=hash},
            new{id="archive",label="Guide B",root=closed,store=closedStore,projectFile=Path.Combine(closed,"project.cproj"),approval=closedApproval,closedDataOnly=true,collaborationOwnerHash=hash}
        }}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string active="shared";
        string In(string js)=>"document.querySelector('iframe[data-project="+active+"]').contentWindow.eval("+J(js)+")";
        string E(string css)=>In(Q(css));
        string Doc(string id)=>"[data-guide-document='"+id+"']";
        string Jump(string id)=>"[data-guide-jump='"+id+"']";
        const string search="[data-glossary-search]",docs="[data-guide-project]",article="[data-glossary-article]",close="[data-guide-close]";
        string Field(string id,string name)=>In(Page.State(id,name));
        // These assertions compare Korean UI strings, independent of the CI machine locale.
        static Task Korean(Page page)=>page.Eval("(()=>{const key='confectory.display-language.v1';localStorage.setItem(key,'ko');window.dispatchEvent(new StorageEvent('storage',{key}));return true})()");
        async Task<Page> Home(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var page=await browser.NewPage(host.Url);await page.Viewport(1550,935);
            await Korean(page);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));await page.Wait("!"+Q("#catalog")+".hidden");
            return page;
        }
        async Task Enter(Page page,string name)
        {
            active=name;await page.Click(Q("#project-list [data-open-project="+name+"]"));
            await page.Wait("editors.get('"+name+"')?.ready===true&&"+In("homeActive&&connected"));
        }
        async Task Browse(Page page,string query)
        {
            await page.Click(Q("#home-guide"));await page.Click(E(docs));await page.Fill(E(search),query);
        }
        async Task<Page> Reader(HomeHost host,string name,string role)
        {
            var invite=await host.ParticipantReply("invite "+name+" "+role,true);
            var page=await browser.NewPage(host.Url+"project/"+name+"/");
            await Korean(page);
            await page.Fill(Q("#token"),invite["invitation"].S());await page.Click(Q("#join"));await page.Wait("connected");
            await page.Click(Q("#project-guide"));await page.Click(Q(docs));
            return page;
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Home(host);
            await p.Click(Q("#home-guide"));
            await p.Wait("document.querySelectorAll('[data-glossary-term]').length===117&&!"+Q(docs));
            await p.Fill(Q(search),"입력값");
            await p.Wait(Q("[data-glossary-term=input][aria-current=true]")+"!==null");
            await p.Fill(Q(search),"메시");
            await p.Wait(Q("[data-glossary-term=Mesh]")+"&&"+Q("[data-glossary-term=mesh]")+"&&!"+Q("[data-glossary-term][aria-current=true]"));
            await p.Fill(Q(search),"Class");
            await p.Wait(Q("[data-glossary-term=Concept][aria-current=true]")+"&&"+Q(article+" pre")+".textContent.includes('public class Monster')");
            await p.Click(Q("[data-glossary-related=Feature]"));
            await p.Wait(Q(article+" h2")+".textContent.includes('기능')&&"+Q(search)+".value===''");
            await p.Click(Q("[data-guide-back]"));await p.Wait(Q(search)+".value==='Class'");
            await p.Fill(Q(search),"없는검색어XYZ");await p.Wait(Q("[data-glossary-list]")+".textContent.includes('검색 결과가 없습니다')");
            await p.Fill(Q(search),"객체");await p.Click(Q("[data-glossary-term=Concept]"));
            await p.Eval(Q("[data-glossary-term=Concept]")+".focus()");await p.KeyPress("End","End",35);
            await p.Wait("document.activeElement.dataset.glossaryTerm!=='Concept'&&document.activeElement.getAttribute('aria-current')==='true'");
            await p.Click(Q(close));await Enter(p,"shared");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
            await p.Click(E("#browser-options"));
            const string kindLink="#finder [data-ui=종류] [data-editor-term=Enum]";
            await p.Wait(E(kindLink)+"!==null");await p.Eval(E(kindLink)+".focus()");await p.KeyPress("Enter","Enter",13);
            await p.Wait(E("[data-glossary-term=Enum][aria-current=true]")+"!==null");
            await p.Click(E(close));await p.Wait(In("document.activeElement.dataset.editorTerm==='Enum'"));
            That(Frames(store).Count==0,"Reading a term must not commit a change");
            await p.Click(E("#finder-help"));await p.Wait(E("[data-glossary-term=browser][aria-current=true]"));await p.Click(E(close));
            foreach(var id in new[]{first,second})
            {
                await Browse(p,"External");
                await p.Wait(In("[...document.querySelectorAll('[data-guide-document]')].filter(b=>b.firstChild.textContent==='External').length===2"));
                That((await p.Eval(E(Doc(id))+".textContent.includes("+J(id.Split("::")[0])+")"))!.GetValue<bool>(),"Source pack omitted from duplicate name");
                await p.Click(E(Doc(id)));await p.Click(E(Jump(id)));
                await p.Wait(In("activePanel==="+J(id)+"&&"+Page.State(id,"Count")+"?.saved.value==="+(id==first?123:9)));
                await p.Click(E("#guide-return button:last-child"));
            }
            await Browse(p,"Guide");await p.Click(E(Doc(guide)));await p.Click(E(Jump(guide)));
            string description=Field(guide,"$description");
            await p.Wait(description+"?.saved.value==="+J(original));
            await p.Fill(description+".input",draft);
            await p.Eval(description+".input.focus()");await p.Eval(description+".input.setSelectionRange(2,6)");
            await Browse(p,draft);await p.Click(E("[data-guide-find]"));
            await p.Wait(E(".editor-guide [role=status]")+".textContent.includes('0개 선언')");
            await p.Fill(E(search),original);await p.Click(E("[data-guide-find]"));await p.Click(E(Doc(guide)));
            await p.Wait(E(article)+".textContent.includes("+J(original)+")&&!"+E(article)+".textContent.includes("+J(draft)+")");
            await p.Click(E("[data-guide-related='"+further+"']"));await p.Wait(E(Jump(further)));
            That((await p.Eval(E(article)+".textContent.includes('<em>literal</em>')&&!"+E(article+" em")))!.GetValue<bool>(),"Document markup became active");
            await p.Click(E("[data-guide-back]"));await p.Wait(E(search)+".value==="+J(original)+"&&"+E(Jump(guide)));
            await p.Click(E("[data-guide-related='"+further+"']"));await p.Click(E(Jump(further)));await p.Wait(In("activePanel==="+J(further)));
            await p.Click(E("#guide-return button:first-child"));
            await p.Wait(In("activePanel==="+J(guide)+"&&document.activeElement.selectionStart===2&&document.activeElement.selectionEnd===6")+"&&"+description+".input.value==="+J(draft));
            await p.Click(In("windows.get("+J(guide)+").menu"));await p.Click(E("[data-guide-owner='"+guide+"']"));await p.Wait(E(Jump(guide)));await p.Click(E(close));
            await using var scoped=await Reader(host,"shared","Observer scoped-viewer "+Id("Other"));
            await scoped.Wait("document.querySelectorAll('[data-guide-document]').length===1&&"+Q(Doc(Id("Other"))));
            await scoped.Fill(Q(search),original);await scoped.Click(Q("[data-guide-find]"));await scoped.Wait(Q(".editor-guide [role=status]")+".textContent.includes('0개 선언')");
            That(await Api(scoped,"/project/shared/api/read",new{id=guide})==403,"Scoped read widened");
            await using var reader=await Reader(host,"shared","Viewer viewer");
            await reader.Click(Q(Doc(guide)));await reader.Wait(Q(article)+".textContent.includes("+J(original)+")");
            await reader.Click(Q(Jump(guide)));await reader.Wait(Page.State(guide,"$description")+"?.input.disabled");
            That(Frames(store).Count==0,"Navigation or draft caused a commit");
            await p.Click(description+".save");await reader.Confirm(guide,"$description",draft);
            await reader.Click(Q("#project-guide"));await reader.Click(Q(docs));await reader.Fill(Q(search),draft);
            await reader.Click(Q("[data-guide-find]"));await reader.Click(Q(Doc(guide)));await reader.Wait(Q(article)+".textContent.includes("+J(draft)+")");
            await p.Click(Q("#home-button"));await host.ParticipantReply("owner archive "+secret,true);await Enter(p,"archive");
            await Browse(p,"Guide");await p.Wait("!"+E(Doc(guide)));await p.Fill(E(search),"Removed");
            await p.Click(E(Doc(empty)));await p.Click(E(Jump(empty)));
            await using var observer=await Reader(host,"archive","Another viewer");
            await observer.Click(Q(Doc(empty)));await observer.Wait(Q(article)+".textContent.includes('SecondProjectOnly')");
            string present=Field(empty,"$semantic-presence");
            await p.Wait(present+"?.saved.value===true");
            await p.Fill(present+".input","false");await p.Click(present+".save");
            await observer.Wait(Q(article)+".textContent.includes('찾을 수 없')&&!"+Q(Jump(empty))+"&&!"+Q(Doc(empty)));
            That(Frames(store).Count==1&&Frames(closedStore).Count==1,"Unexpected revisions");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Home(host);await Enter(p,"shared");
            await Browse(p,draft);await p.Click(E("[data-guide-find]"));await p.Click(E(Doc(guide)));
            await p.Wait(E(article)+".textContent.includes("+J(draft)+")");
            That(Frames(store).Count==1,"Restart changed journal");
        }
        Same(source,before);Same(closed,secondBefore);
        pass("Home editor encyclopedia: 117 terms, search, keyboard and related examples, project links by owner and semantic ID, back and caret, scoped and read-only sessions, stale removal, direct Save and restart");
    }
}
