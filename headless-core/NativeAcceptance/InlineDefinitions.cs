using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task InlineDefinitions()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",id=ns+"Hostconcept",key="$concept-labels";
        string source=Path.Combine(tools.Root,"inline-source"),store=source+"-store",config=source+".json";
        CopyWidgetProject(source);
        Append(source,"project.cproj","""
            element Hostconcept concept "hostconcept.celem"; always Sample.Screens::Hostconcept;
            element Twin object "Twin.celem"; always Sample.Screens::Twin;
            element Books category "Books.celem"; always Sample.Screens::Books;
            element Cast category "Cast.celem"; always Sample.Screens::Cast;
            element Lines category "Lines.celem"; always Sample.Screens::Lines;
            element Schemas category "Schemas.celem"; always Sample.Screens::Schemas;
            registry Sample.Other "other/pack.cpack"; dependency Sample.Other version "1"; always Sample.Other::Books;
            """);
        Write(source,"hostconcept.celem","concept Sample.Screens::Hostconcept { description \"Base description\"; }");
        Write(source,"Twin.celem",File.ReadAllText(Path.Combine(source,"Guide.celem"))
            .Replace("::Guide","::Twin").Replace("Name = \"안내자","Name = \"안내자 보조").Replace("= \"Guide","= \"Second"));

        Write(source,"Books.celem","category Sample.Screens::Books {}");
        Write(source,"Cast.celem","category Sample.Screens::Cast { value editorFolder = \"Sample.Screens::Books\"; }");
        Write(source,"Lines.celem","category Sample.Screens::Lines { value editorFolder = \"Sample.Screens::Books\"; }");
        Write(source,"Schemas.celem","category Sample.Screens::Schemas { value editorBrowserGroup = \"info\"; }");
        Directory.CreateDirectory(Path.Combine(source,"other"));
        Write(source,"other/pack.cpack","pack Sample.Other version \"1\" { element Books category \"Books.celem\"; }");
        Write(source,"other/Books.celem","category Sample.Other::Books {}");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Binding",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string F(string name,string field)=>"documents.get("+J(ns+name)+")?.fields.get("+J(field)+")";
        async Task<Page> Open(HomeHost host,string locale)
        {
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2048,1080);
            await p.Click(Q("#app-language"));await p.Click(Q("[data-language-option="+locale+"]"));
            await p.Click(Q("#language-preferences button"));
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
        async Task Shows(Page p,string name,string description)
        {
            await p.Wait(Name("output")+"?.textContent==="+J(name)+"&&"+Desc("output")+"?.textContent==="+J(description));
        }
        async Task Check(Page p,string owner)
        {
            string checkbox=E("[data-definition='"+ns+owner+"']");
            await p.Wait(checkbox);
            if(!(await p.Eval(checkbox+".checked"))!.GetValue<bool>())await p.Click(checkbox);
        }
        string Dialog(string selector)=>E("#create-linked-definition "+selector);
        async Task New(Page p,string slot,string kind,string content,string name)
        {
            var open=Part(slot,"[data-inline-new]");
            await p.Wait(open+"&&!"+open+".hidden");
            await p.Click(open);
            await p.Wait(Dialog("textarea"));
            if(slot=="description")await p.Wait(Dialog("select")+".options.length===1&&"+Dialog("select")+".value==='Sentence'");
            else await p.Fill(Dialog("select"),kind);
            await p.Fill(Dialog("textarea"),content);await p.Click(Dialog("[data-next]"));
            await p.Fill(Dialog("input"),name);
        }
        string folders=Dialog("[data-location] select"),location=Dialog("[data-destination]"),query=Dialog("[data-location] input");
        async Task Place(Page p,string folder)
        {
            await p.Wait(Dialog("[data-location] option[value='"+ns+folder+"']"));
            await p.Fill(folders,ns+folder);
            await p.Wait(location+".textContent.includes('Sample.Screens / Books / "+folder+"')&&!"+Dialog("[data-commit]")+".disabled");
        }
        async Task Classified(Page p,string created,string folder)
        {
            await p.Wait(In("catalogEntries.get("+J(created)+")?.folder==="+J(ns+folder)));
            That((await p.Eval(In("readSnapshot("+J(ns+folder)+").then(r=>r.navigation.some(e=>e.id==="+J(created)+"&&e.relationKind==='classified-member'))")))!.GetValue<bool>(),"Reverse classification missing");
        }
        async Task<string> Save(Page p,int revision,string slot)
        {
            That(Frames(store).Count==revision-1,"Implicit definition write");
            await p.Click(Dialog("[data-commit]"));
            await p.Wait("!"+E("#create-linked-definition")+"||!"+Dialog("[data-commit]")+"?.disabled");
            That(!(await p.Eval("!!"+E("#create-linked-definition")))!.GetValue<bool>(),"Inline save failed "+(await p.Eval(Dialog("p")+"?.textContent")));
            await p.Wait(model+".info.revision==="+revision+"&&"+In(field+".saved.version==="+revision+"&&conceptState.undo?.revision==="+revision));
            await p.Wait(Part(slot,"[data-ref]"));
            var created=(await p.Eval(Part(slot,"[data-ref]:last-of-type")+".dataset.ref")).S();
            That(created.StartsWith(ns,StringComparison.Ordinal)&&Frames(store).Count==revision,"Wrong owner or split commit");
            await p.Wait(In("conceptState.choices.has("+J(created)+")&&catalogEntries.has("+J(created)+")"));
            return created;
        }
        string Translation(string target,string code)=>E($"[data-ref='{target}'] [data-label-translation='{code}']");
        async Task Edit(Page p,string target,string column,string value)
        {
            var edit=Translation(target,column.ToLowerInvariant());
            await p.Wait(edit+"&&!"+edit+".disabled");await p.Click(edit);
            var input=Row(target[ns.Length..],column);
            await p.Wait(In("document.activeElement")+"==="+input+"&&"+input+"?.value==="+J(value));
            await p.Wait(In("definitionVisit?.id==="+J(target)+"&&layoutState.selected.size===1&&layoutState.selected.has("+J(target)+")"));
        }
        async Task Back(Page p,string target,string code,bool close=false)
        {
            await p.Click(E(close?"#layout-close":"[data-concept-back]"));
            await p.Wait(In("!layoutState.open")+"&&"+In("document.activeElement")+"==="+Translation(target,code));
        }
        async Task Diagnostics(Page p)
        {
            Console.WriteLine("Link diagnostic "+await p.Eval(In("JSON.stringify({panel:document.querySelector('#create-linked-definition')?.innerText,settings:conceptState.settings,labels:"+field+"?.section.innerText,version:"+field+"?.saved.version,undo:conceptState.undo,active:document.activeElement.dataset,visit:definitionVisit?.id,ids:[...layoutState.selected],homeActive,layout:$('layout-status').textContent,status:$('status').textContent})")));
        }
        string noun,sentence,second;
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host,"en"))
        {
            try{
                await Find(p,"Hostconcept");await p.Wait(Locale());
                await New(p,"name","Noun","안내인","취소");
                await p.Wait(Dialog("[data-commit]")+".textContent==='Save new definition and link'");
                await p.Wait(In("catalogEntries.has('Sample.Other::Books')")+"&&"+folders+".options.length===4");
                await p.Wait("!"+Dialog("option[value='Sample.Other::Books']")+"&&!"+Dialog("option[value='"+ns+"Schemas']"));
                await p.Fill(query,"caST");await Place(p,"Cast");
                await p.Fill(query,"unknown");await p.Wait(folders+".options.length===0&&"+location+".textContent.includes('Cast')");
                await p.Click(Dialog("[data-back]"));await p.Wait(Dialog("textarea")+".value==='안내인'");
                await p.Click(Dialog("[data-next]"));await p.Wait(location+".textContent.includes('Cast')&&"+Dialog("input")+".value==='취소'");
                // Deliver catalog loss to this disposable page without deleting real declarations.
                await p.Eval(In("(()=>{const id='Sample.Screens::Cast';window.originalFolder=catalogEntries.get(id);handle({kind:'catalog-entry',id,entry:{...originalFolder,canWrite:false}});return true})()"));
                await p.Wait(Dialog("[data-commit]")+".disabled&&"+location+".textContent.includes('권한')&&"+Dialog("input")+".value==='취소'");
                await p.Eval(In("handle({kind:'catalog-entry',id:originalFolder.id,entry:originalFolder})"));
                await p.Fill(query,"");await Place(p,"Cast");
                await p.Eval(In("handle({kind:'object-removed',id:originalFolder.id})"));
                await p.Wait(Dialog("[data-commit]")+".disabled&&"+folders+".selectedIndex===-1&&"+Dialog("input")+".value==='취소'");
                await p.Eval(In("handle({kind:'catalog-entry',id:originalFolder.id,entry:originalFolder})"));
                await p.Wait(Dialog("[data-commit]")+".disabled&&"+Dialog("option[value='"+ns+"Cast']"));
                await p.Click(Dialog("[data-cancel]"));
                await p.Wait(In("document.activeElement")+"==="+Name("[data-inline-new]"));
                await p.Wait("!"+E("[data-label-translation]")+"&&"+In("!layoutState.open"));
                That(Frames(store).Count==0,"Folder browsing saved something");
                Console.WriteLine("INLINE_FOLDER same-name external pack and info schema category excluded, search, back, cancel and focus PASS");
                await p.Fill(Name("textarea"),"내 초안");await p.Click(Name("[data-inline-new]"));
                await p.Wait("!"+E("#create-linked-definition")+"&&"+In(field+".dirty")+"&&"+Name("textarea")+".value==='내 초안'");
                await p.Click(In(field+".reset"));
                await New(p,"name","Noun","안내인","안내자");
                await p.Click(Dialog("[data-commit]"));await p.Wait(Dialog("p")+".textContent.includes('already has this name')");
                await p.Fill(Dialog("input"),"안내 명사");
                await Place(p,"Cast");
                foreach(var invalid in new[]{"Sample.Other::Books",ns+"Schemas",ns+"Missing","stale"}){
                    await p.Eval(In("(()=>{const post=call;call=async function(path,body){if(path==='/api/propose'){call=post;body=structuredClone(body);"+
                        (invalid=="stale"?"body.basis[2].version++;":"body.basis[1].id="+J(invalid)+";body.basis.length=2;")+
                        "}return post(path,body)};return true})()"));
                    await p.Click(Dialog("[data-commit]"));
                    await p.Wait(Dialog("p")+".textContent.includes('stale_revision')&&!"+Dialog("[data-commit]")+".disabled");
                    That(Frames(store).Count==0,"Invalid destination wrote a receipt");
                }
                Console.WriteLine("INLINE_FOLDER foreign, incompatible, missing and stale ancestor proposals refused with no write PASS");
                // Corrupt only the submitted reference after the real preflight. The
                // server must reject the entire creation and leave the dialog usable.
                await p.Eval(In("""
                    (()=>{const post=call;call=async function(path,body){
                      if(path==='/api/submit'&&body?.saveGroup?.[0].field===conceptTarget){
                        call=post;const value=JSON.parse(body.value);
                        window.invalidInlineId=value.displayNameRefs[0].id;
                        value.displayNameRefs[0].kind='Sentence';
                        body.value=body.saveGroup[0].value=JSON.stringify(value);
                      }
                      return post(path,body);
                    };return true})()
                    """));
                await p.Click(Dialog("[data-commit]"));await p.Wait(Dialog("p")+".textContent.includes('definition_invalid')");
                await p.Wait(Dialog("input")+".value==='안내 명사'&&"+In("!catalogEntries.has(invalidInlineId)&&!tableGroup"));
                await p.Wait(In(field+".saved.version===0&&!"+field+".dirty"));
                await p.Wait("!"+E("[data-label-translation]")+"&&"+In("!layoutState.open"));
                noun=await Save(p,1,"name");
                await Classified(p,noun,"Cast");
                Console.WriteLine("INLINE_FOLDER noun and link r1 with exact nested path and inverse navigation PASS");
                await Shows(p,"안내인","Base description");
                await p.Wait(Name("small")+".textContent.includes('en → ko')");
                await p.Fill(Name("input"),"안내자");await p.Wait(Name("option[value='"+ns+"Guide']"));
                await p.Fill(Name("select"),ns+"Guide");
                await p.Click(Name("[data-label-linked-source]"));
                await p.Wait(In("document.activeElement")+"==="+Row(noun[ns.Length..],"Ko"));
                await p.Click(E("[data-concept-back]"));
                await Edit(p,noun,"En","");
                await p.Wait(Row(noun[ns.Length..],"Ko")+"?.value==='안내인'");
                await p.Fill(Row(noun[ns.Length..],"En"),"Private");
                await Shows(p,"Private","Base description");await Back(p,noun,"en");
                await p.Wait(Name("input")+".value==='안내자'&&"+Name("select")+".value==="+J(ns+"Guide")+"&&"+
                    E("#catalog-search")+".value==='Hostconcept'&&"+Locale()+".value==='app'");
                Console.WriteLine("CREATED_EDIT en blank versus ko source, exact ID, search, draft and focus PASS");
                await p.Click(E("[data-inline-undo]"));await p.Wait(In(field+".state.textContent.includes('초안')"));
                That(Frames(store).Count==1,"Undo overwrote a closed draft");
                await Edit(p,noun,"En","Private");
                await p.Click(E("[data-layout-properties='"+noun+"'] [data-translation-reset=En]"));
                await p.Wait(Row(noun[ns.Length..],"En")+".value===''");
                await Back(p,noun,"en",true);
                await Shows(p,"안내인","Base description");
                await BrowseDefinition(p,E,ns+"Twin");await Check(p,"Twin");await p.Fill(Row("Twin","En"),"Private other");
                await p.Click(E("#layout-close"));
                await New(p,"description","Sentence","설명입니다","안내 문장");
                await Place(p,"Lines");
                sentence=await Save(p,2,"description");await Classified(p,sentence,"Lines");await Shows(p,"안내인","설명입니다");
                await p.Fill(Locale(),"fr");await Edit(p,sentence,"Fr","");
                await p.Wait(Row(sentence[ns.Length..],"Ko")+".value==='설명입니다'");
                await Back(p,sentence,"fr");
                That(Frames(store).Count==2,"Viewing the created sentence wrote a revision");
                Console.WriteLine("CREATED_EDIT new sentence exact fr, close without writes PASS");
                await p.Wait(In(F("Twin","En")+".dirty&&layoutValue('Sample.Screens::Twin','En')==='Private other'"));
                That(host.Results==0,"A definition write launched a build");
                Console.WriteLine("INLINE_FOLDER simulated write loss/removal blocked, unrelated closed English draft preserved after r2 PASS");
                Same(source,original);
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host,"ko"))
        {
            try{
                await Find(p,"Hostconcept");await Shows(p,"안내인","설명입니다");
                await p.Wait(Desc("[data-ref]")+".dataset.ref==="+J(sentence));
                await Classified(p,noun,"Cast");await Classified(p,sentence,"Lines");
                await p.Wait(Name("option[value='"+ns+"Guide']"));
                await p.Fill(Name("select"),ns+"Guide");await p.Click(Name("[data-label-pick]"));
                await p.Fill(Name("input"),"안내 문장");await p.Wait(Name("option[value='"+sentence+"']"));
                await p.Fill(Name("select"),sentence);await p.Click(Name("[data-label-pick]"));
                await p.Wait("!"+Name("[data-label-apply]")+".disabled");
                await p.Fill(Desc("input"),"안내 문장");
                await p.Fill(Desc("select"),sentence);
                await p.Wait("!"+Desc("[data-label-source]")+".disabled");
                await p.Wait(Translation(sentence,"ko"));
                await p.Eval("window.oldTranslation="+Translation(sentence,"ko")+";void 0");
                await p.Click(E("[data-inline-undo]"));
                await p.Wait(model+".info.revision===3&&"+In("!catalogEntries.has("+J(sentence)+")&&!conceptState.choices.has("+J(sentence)+")"));
                await Shows(p,"안내인","Base description");
                await p.Wait(Desc("select")+".value===''&&"+Desc("[data-label-source]")+".disabled&&"+Desc("[data-link]")+".disabled");
                await New(p,"description","Sentence","새 설명입니다","안내 문장");
                That((await p.Eval(In("readSnapshot('Sample.Screens::Lines').then(r=>!r.navigation.some(e=>e.id==="+J(sentence)+"))")))!.GetValue<bool>(),"Undo left reverse classification");
                await Place(p,"Lines");
                var next=await Save(p,4,"description");await Classified(p,next,"Lines");
                Console.WriteLine("INLINE_FOLDER restart, exact removal of classification with grouped Undo r3, replacement r4 PASS");
                That(next!=sentence,"Retired ID was reused");
                await p.Wait("!"+Translation(sentence,"ko")+"&&"+Translation(next,"ko"));
                await p.Eval("oldTranslation.click();void 0");
                await p.Wait(In("!layoutState.open"));sentence=next;
                await Edit(p,sentence,"Ko","새 설명입니다");await Back(p,sentence,"ko");
                await p.Wait(Desc("input")+".value==='안내 문장'&&"+Name("input")+".value==='안내 문장'");
                Console.WriteLine("CREATED_EDIT retired button cannot retarget same-name replacement, picks and filters preserved PASS");
                await Shows(p,"안내인","새 설명입니다");
                await p.Wait(Desc("option[value='"+sentence+"']")+"&&"+Desc("select")+".value===''&&"+Desc("[data-label-source]")+".disabled");
                await p.Wait(Name("[data-label-apply]")+".disabled&&"+Name("[data-label-pick-id='"+sentence+"']")+"===null");
                await p.Wait(In("document.querySelectorAll('[data-label-pick-id]').length===2&&!"+field+".dirty"));
                await p.Click(Name("[data-label-cancel]"));
                await p.Wait(In("JSON.parse("+field+".saved.value).displayNameRefs.length===1")+"&&"+Name("[data-ref]")+".dataset.ref==="+J(noun));
                That(Frames(store).Count==4,"A deleted target left a partial link");
                Console.WriteLine("LABEL_PICKS retired ID plus same-name replacement cannot apply valid subset PASS");
                Console.WriteLine("LABEL_SEARCH removed selection and same-name replacement require fresh selection PASS");
                var owner=(await p.Eval(In("schemaEditBootstrap.get('Confectory.Language/Noun').owner"))).S();
                int schemaVersion=(await p.Eval(In("schemaEditBootstrap.get('Confectory.Language/Noun').version"))).I();
                var invitation=await host.ParticipantReply("invite screens Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                    await guest.Fill(Q("#token"),invitation["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                    int refused=await Api(guest,"/project/screens/api/propose",new{id,field=key,version=4,
                        saveGroup=new[]{new{id,field=key,version=4},new{id=owner,field="reuse:create:Confectory.Language/Noun:Nounxyz",version=schemaVersion}},
                        basis=new[]{new{id=ns+"ContentLanguage",field="DefaultContentLanguage",version=0}}});
                    That(refused==403,"Viewer group authorization returned "+refused);
                    That(await Api(guest,"/project/screens/api/layout-hierarchy",new{panels=Array.Empty<string>(),definitionsOnly=true})==403&&
                        await Api(guest,"/project/screens/api/propose",new{id,field=key,version=4})==403&&
                        (await guest.Eval("!catalogEntries.get("+J(id)+")?.conceptLabels"))!.GetValue<bool>(),"Viewer gained language authorship or label projection");
                }
                await New(p,"name","Sentence","두 번째 이름","보조 이름");
                var alternate=await Save(p,5,"name");
                That(alternate!=noun&&alternate!=sentence,"Secondary name replaced a reference");
                await Shows(p,"안내인","새 설명입니다");
                await Edit(p,alternate,"Ko","두 번째 이름");await Back(p,alternate,"ko");
                That(Frames(store).Count==5,"Opening secondary definition edited the concept");
                await p.Click(E("[data-inline-undo]"));
                await p.Wait(model+".info.revision===6&&"+In("!catalogEntries.has("+J(alternate)+")&&!conceptState.choices.has("+J(alternate)+")"));
                await p.Wait(Name("[data-ref]")+".dataset.ref==="+J(noun));
                Same(source,original);
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host,"ko"))
        {
            try{
                await Find(p,"Hostconcept");await Shows(p,"안내인","새 설명입니다");
                await p.Wait(Name("[data-ref]")+".dataset.ref==="+J(noun)+"&&"+Desc("[data-ref]")+".dataset.ref==="+J(sentence));
                await Classified(p,noun,"Cast");await Classified(p,sentence,"Lines");
                await p.Click(Name("[data-ref] button"));
                await p.Click(In("windows.get("+J(noun)+")?.menu"));
                await p.Click(E("[data-reference-owner='"+noun+"']"));
                await p.Click(E("#reference-uses [data-consumer='"+id+"'] button"));
                await p.Wait(In("document.activeElement.matches('[data-label-locale]')"));
                await p.Click(Q("#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                var jobId=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(jobId);
                That(review["revision"].I()==6,"Wrong label revision in Build");
                await host.Command("approve "+jobId+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Label Build failed "+host.FailureReason(jobId));
                Same(source,original);That(Frames(store).Count==6,"Unexpected label revision after replay");
                await New(p,"name","Noun","세션 시험","남긴 입력");
                await Place(p,"Cast");
                await p.Eval(In("call('/api/disconnect',{})"));
                await p.Wait(In("!connected")+"&&"+Dialog("[data-commit]")+".disabled&&"+folders+".options.length===0&&"+
                    folders+".disabled&&"+Dialog("input")+".value==='남긴 입력'");
                await p.Click(Dialog("[data-cancel]"));await p.Wait("!"+E("#create-linked-definition"));
                That(Frames(store).Count==6,"Session loss saved a declaration");
                Console.WriteLine("INLINE_FOLDER server session ended with selected path, choices cleared, input kept until cancel, r6 unchanged PASS");
            }catch{await Diagnostics(p);throw;}
        }
        string other=source+"-other",peerStore=other+"-store",pair=source+"-pair.json";
        CopyWidgetProject(other);
        var peerInput=Snapshot(other);
        var (peerApproval,_)=await tools.Inspect(other,peerStore);
        File.WriteAllText(pair,J(new{projects=new[]{
            new{id="screens",label="Binding",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash},
            new{id="other",label="Other",root=other,store=peerStore,projectFile=Path.Combine(other,"project.cproj"),approval=peerApproval,collaborationOwnerHash=hash}
        }}));
        await using(var host=await StartHome(pair,traceLinux:false))
        await using(var p=await Open(host,"en"))
        {
            try{
                await Find(p,"Hostconcept");await Shows(p,"안내인","새 설명입니다");
                await p.Wait(Translation(noun,"en"));
                await host.ParticipantReply("owner other "+secret,true);
                await p.Click(Q("#home-button"));await p.Click(Q("[data-open-project=other]"));
                await p.Wait("editors.get('other')?.ready&&"+In("!homeActive"));
                await p.Eval(Translation(noun,"en")+".click();void 0");
                await p.Wait(In("!layoutState.open")+"&&!editors.get('other').frame.contentWindow.eval('layoutState.open')");
                await p.Click(Q("#project-tabs [data-editor=screens]"));await p.Wait(In("homeActive"));
                await p.Eval(In("window.origFetch=fetch;window.fetch=async(path,o)=>{if(path.endsWith('/api/layout-hierarchy')){delete o.headers.Authorization;const r=await origFetch(path,o);window.scopeDenied=r.status;return r}return origFetch(path,o)};void 0"));
                await p.Click(Translation(noun,"en"));await p.Wait(In("window.scopeDenied===401&&!layoutState.open"));
                await p.Eval(In("window.fetch=origFetch;void 0"));
                That(Frames(store).Count==6&&Frames(peerStore).Count==0,"Inactive or denied translation wrote data");
                Console.WriteLine("CREATED_EDIT inactive project, real hierarchy 401, no cross-project edit PASS");
                await New(p,"name","Noun","안내인","같은 표기");
                second=await Save(p,7,"name");
                await Edit(p,second,"En","");
                string name=second[ns.Length..];
                await p.Fill(Row(name,"En"),"Guide B");await p.Fill(Row(name,"Fr"),"Guide FR");
                await p.Wait(In("layoutDirty().length===2"));
                await Back(p,second,"en");await Edit(p,second,"En","Guide B");
                That(Frames(store).Count==7,"Draft implicitly committed");
                async Task SaveTranslation(int r,bool undo=false){
                    var command=E(undo?"#layout-undo":"#layout-save");
                    await p.Wait("!"+command+".disabled");await p.Click(command);
                    await p.Wait(model+".info.revision==="+r+"&&"+In("!tableGroup&&!layoutDirty().length"));
                    That(Frames(store).Count==r,"Translation split or implicit revision");
                }
                await SaveTranslation(8);await SaveTranslation(9,true);
                await p.Wait(Row(name,"En")+".value===''&&"+Row(name,"Fr")+".value===''");
                await p.Fill(Row(name,"En"),"Guide B");await SaveTranslation(10);
                await Back(p,second,"en");
                await p.Wait(In("!conceptState.undo&&layoutValue("+J(noun)+",'En')===''&&"+F(name,"En")+".saved.value==='Guide B'"));
                await Shows(p,"안내인","새 설명입니다");
                That(Frames(peerStore).Count==0&&host.Results==0,"Ordinary edit affected a peer or started a job");
                Same(source,original);Same(other,peerInput);
                Console.WriteLine("CREATED_EDIT same visible noun, second ID only, grouped translation r8 Undo r9 single save r10 PASS");
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host,"en"))
        {
            await Find(p,"Hostconcept");await Shows(p,"안내인","새 설명입니다");
            await p.Wait(In("JSON.parse("+field+".saved.value).displayNameRefs[1].id==="+J(second)));
            await Edit(p,second,"En","Guide B");await Back(p,second,"en");
            That(Frames(store).Count==10,"Reopening changed journal");
            Console.WriteLine("CREATED_EDIT fresh host r10 secondary translation and original primary PASS");
            // The live server protects linked definitions. Model a removal notice
            // in this disposable view only, including an unsaved translation.
            await p.Fill(Name("input"),"안내자");await p.Wait(Name("option[value='"+ns+"Guide']"));
            await p.Fill(Name("select"),ns+"Guide");
            await Edit(p,second,"En","Guide B");
            await p.Fill(Row(second[ns.Length..],"En"),"Private B");
            var target=F(second[ns.Length..],"En");
            await p.Wait(In(target+".dirty"));
            await p.Eval(In("handle({kind:'object-removed',id:"+J(second)+"})"));
            await p.Wait(In("!layoutState.open&&!definitionVisit&&"+target+".input.value==='Private B'&&"+target+".saved.value==='Guide B'")+
                "&&"+In("document.activeElement")+"==="+Name("input")+"&&"+Name("input")+".value==='안내자'&&"+
                Name("select")+".value==="+J(ns+"Guide")+"&&!"+Translation(second,"en")+"&&"+Translation(noun,"en"));
            That(Frames(store).Count==10,"Removal event wrote a revision");
            Console.WriteLine("CREATED_EDIT simulated target removal during visit, return to search and keep separate private draft PASS");
        }
        pass("Home inline classified Noun and Sentence, hierarchy, reverse navigation, stale location, cancel, duplicate name, invalid submit, alternate name, draft collision, closed definition, restart, group Undo, fresh ID, viewer refusal, reverse link and approved Build");
    }
}
