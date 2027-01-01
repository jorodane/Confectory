using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ConceptLabels()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",id=ns+"Hostconcept",key="$concept-labels";
        string source=Path.Combine(tools.Root,"labels-source"),store=source+"-store",config=source+".json";
        CopyWidgetProject(source);
        Append(source,"project.cproj","""
            element Books category "Books.celem"; always Sample.Screens::Books;
            element Lines category "Lines.celem"; always Sample.Screens::Lines;
            element Notice object "Notice.celem"; always Sample.Screens::Notice;
            registry Sample.Other "other/pack.cpack"; dependency Sample.Other version "1"; always Sample.Other::Books;
            element Cast category "Cast.celem"; always Sample.Screens::Cast;
            element Hostconcept concept "hostconcept.celem"; always Sample.Screens::Hostconcept;
            element Twin object "Twin.celem"; always Sample.Screens::Twin;
            """);
        Write(source,"hostconcept.celem","concept Sample.Screens::Hostconcept { description \"Base description\"; }");
        Write(source,"Twin.celem",File.ReadAllText(Path.Combine(source,"Guide.celem"))
            .Replace("::Guide","::Twin").Replace("Name = \"안내자","Name = \"안내자 보조").Replace("= \"Guide","= \"Second"));

        Write(source,"Books.celem","category Sample.Screens::Books {}");
        Write(source,"Cast.celem","category Sample.Screens::Cast { value editorFolder = \"Sample.Screens::Books\"; }");
        Append(source,"Twin.celem","value editorFolder = \"Sample.Screens::Cast\";");
        Write(source,"Lines.celem","category Sample.Screens::Lines { value editorFolder = \"Sample.Screens::Books\"; }");
        Write(source,"Notice.celem",File.ReadAllText(Path.Combine(source,"Greeting.celem"))
            .Replace("::Greeting","::Notice").Replace("인사말","알림").Replace("안녕하세요","확인하세요").Replace("Hello","Check"));
        Append(source,"Notice.celem","value editorFolder = \"Sample.Screens::Lines\";");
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
        string Folder(string name)=>"[data-label-folder='"+ns+name+"']";
        string PathAt(string name)=>"[data-label-path='"+(name==""?"":ns+name)+"']";
        string Locale()=>E("[data-label-locale]");
        string Row(string owner,string column)=>E($"[data-layout-properties='{ns+owner}'] [data-translation={column}]");
        async Task Link(Page p,string slot,string name)
        {
            await p.Wait(Part(slot,"option[value='"+ns+name+"']"));
            await p.Fill(Part(slot,"select"),ns+name);await p.Click(Part(slot,"[data-link]"));
            await p.Wait(Part(slot,"[data-ref='"+ns+name+"']"));
        }
        string Picked(string name)=>Name("[data-label-pick-id='"+ns+name+"']");
        async Task Pick(Page p,string name,string query)
        {
            await p.Fill(Name("input"),query);
            await p.Wait(Name("option[value='"+ns+name+"']"));
            await p.Fill(Name("select"),ns+name);
            await p.Click(Name("[data-label-pick]"));
            await p.Wait(Picked(name)+"&&"+Name("[data-label-pick]")+".disabled");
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
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host,"ko"))
        {
            try{
                await Find(p,"Hostconcept");
                await p.Wait(Locale());
                await p.Fill(Locale(),"en");
                await p.Fill(Desc("textarea"),"Local only");
                await p.Wait(Name(Folder("Books"))+"&&"+Desc(Folder("Books")));
                await p.Wait(In("catalogEntries.has('Sample.Other::Books')&&!document.querySelector(\"[data-label-folder='Sample.Other::Books']\")"));
                await p.Wait(Name("select")+".options.length===3&&"+Desc("select")+".options.length===2");
                await p.Click(Name(Folder("Books")));
                await p.Wait(Name(PathAt("Books"))+"&&"+Name(Folder("Cast"))+"&&"+Name("select")+".options.length===1&&"+Desc(PathAt("")));
                await p.Click(Name(Folder("Cast")));
                await p.Wait(Name(PathAt("Cast"))+"&&"+Name("select")+".options.length===2&&"+Name("[data-label-up]")+".textContent.includes('Books/Cast')");
                await p.Click(Desc(Folder("Books")));
                await p.Wait(Desc(Folder("Lines"))+"&&!"+Desc(Folder("Cast")));
                await p.Click(Desc(Folder("Lines")));
                await p.Wait(Desc(PathAt("Lines"))+"&&"+Desc("select")+".options.length===2&&"+Name(PathAt("Cast")));
                await p.Wait(In("!documents.has('Sample.Screens::Notice')&&!documents.has('Sample.Screens::Twin')&&!layoutState.open"));
                await p.Fill(Desc("select"),ns+"Notice");await p.Click(Desc("[data-label-source]"));
                await p.Wait(In("document.activeElement")+"==="+Row("Notice","En")+"&&"+Row("Notice","En")+".value==='Check'");
                await p.Click(E("[data-concept-back]"));
                await p.Wait(Desc(PathAt("Lines"))+"&&"+Desc("select")+".value==="+J(ns+"Notice")+"&&"+Name(PathAt("Cast")));
                await p.Fill(Desc("input"),"hello");
                await p.Wait(Desc("option[value='"+ns+"Greeting']")+"&&!"+Desc("option[value='"+ns+"Notice']"));
                await p.Click(Desc("[data-label-up]"));
                await p.Wait(Desc(PathAt("Books"))+"&&"+Desc("input")+".value==='hello'&&"+Desc("option[value='"+ns+"Greeting']"));
                await p.Click(Desc("[data-label-root]"));
                await p.Wait(Desc(PathAt(""))+"&&!"+Desc("input")+".value&&"+Desc("textarea")+".value==='Local only'&&"+Name(PathAt("Cast")));
                That(Frames(store).Count==0,"Browsing folders changed the journal");
                Console.WriteLine("LABEL_FOLDERS same-name category in another pack excluded, independent paths, scoped lists, global query, up/root and sentence source PASS");
                await p.Fill(Name("input"),"ecoNd");
                await p.Wait(Name("option[value='"+ns+"Twin']")+"?.textContent.includes('Books/Cast/')");
                await p.Wait(In("!documents.has('Sample.Screens::Twin')&&!layoutState.open"));
                await p.Fill(Name("select"),ns+"Twin");
                await p.Wait(Name("[data-label-preview]")+".textContent.includes('Second')");
                await p.Click(Name("[data-label-source]"));
                await p.Wait(In("document.activeElement")+"==="+Row("Twin","En")+"&&"+Row("Twin","En")+"?.value==='Second'");
                await p.Wait(In("layoutState.selected.size===1&&layoutState.selected.has('Sample.Screens::Twin')"));
                await p.Fill(Row("Twin","Name"),"안내자");
                await p.Click(E("[data-concept-back]"));
                await p.Wait(In("document.activeElement")+"==="+Name("[data-label-source]")+"&&"+Name("input")+".value==='ecoNd'&&"+Name("select")+".value==="+J(ns+"Twin"));
                await p.Wait(Desc("textarea")+".value==='Local only'&&!"+Name("[data-ref]"));
                await p.Fill(Name("input"),"");
                await p.Wait(Name(PathAt("Cast"))+"&&"+Name("select")+".value==="+J(ns+"Twin"));
                await p.Click(Name("[data-label-up]"));await p.Wait(Name(PathAt("Books"))+"&&!"+Name("select")+".value");
                await p.Click(Name("[data-label-up]"));await p.Wait(Name(PathAt(""))+"&&"+Name(Folder("Books")));
                await p.Fill(Name("input"),"books/cast");
                await p.Fill(Name("select"),ns+"Twin");
                await p.Wait(Name("select")+".options.length===2&&"+Name("select")+".value==="+J(ns+"Twin"));
                await p.Fill(Locale(),"es");await p.Wait(Name("[data-label-preview]")+".textContent.includes('es → ko')");
                await p.Click(Name("[data-label-source]"));
                await p.Wait(In("document.activeElement")+"==="+Row("Twin","Ko"));
                await p.Click(E("#layout-close"));
                await p.Wait(In("document.activeElement")+"==="+Name("[data-label-source]"));
                await p.Fill(Name("input"),"안내자");
                await p.Wait(Name("select")+".options.length===3&&"+Name("select")+".value==="+J(ns+"Twin"));
                await p.Click(Name("[data-link]"));
                await p.Wait(Name("[data-ref]")+"?.dataset.ref==="+J(ns+"Twin"));
                await p.Click(Name("[data-label-linked-source]"));
                await p.Wait(In("document.activeElement")+"==="+Row("Twin","Ko"));
                await p.Click(E("[data-concept-back]"));
                await p.Wait(In("document.activeElement")+"==="+Name("[data-label-linked-source]"));
                await p.Click(In(field+".reset"));await p.Wait(In("!"+field+".dirty"));
                await p.Fill(Name("input"),"");await p.Fill(Locale(),"en");
                await p.Fill(Desc("input"),"Second");
                await p.Wait(Desc("select")+".options.length===1&&"+Desc("[data-label-source]")+".disabled");
                await p.Fill(Desc("input"),"hello");await p.Wait(Desc("option[value='"+ns+"Greeting']"));
                await p.Fill(Desc("select"),ns+"Greeting");await p.Click(Desc("[data-label-source]"));
                await p.Wait(In("document.activeElement")+"==="+Row("Greeting","En"));
                await p.Click(E("[data-concept-back]"));
                await p.Wait(Desc("input")+".value==='hello'&&"+Desc("select")+".value==="+J(ns+"Greeting"));
                await p.Fill(Desc("input"),"");await p.Fill(Locale(),"ko");
                That(Frames(store).Count==0,"Search, source navigation or canceled link saved");
                Console.WriteLine("LABEL_SEARCH path, exact English, fallback Spanish to Korean, duplicate names, source return, slot filter and canceled link PASS");
                await Link(p,"name","Greeting");await Shows(p,"안녕하세요","Base description");
                await p.Click(In(field+".reset"));await p.Wait(In("!"+field+".dirty"));
                await Pick(p,"Greeting","안녕하세요");
                await Pick(p,"Twin","Books/Cast");
                await p.Click(Picked("Greeting")+".querySelector('button')");
                await p.Wait("!"+Picked("Greeting")+"&&"+Picked("Twin"));
                await p.Eval(Name("input")+".focus()");await p.Escape();
                await p.Wait(Name("[data-label-picks]")+".hidden&&"+In("!"+field+".dirty"));
                // Delay a real authorized reply while the user edits the same concept.
                await Pick(p,"Guide","안내자");await Pick(p,"Greeting","인사말");
                await p.Eval(In("""
                    (()=>{const post=call;call=async function(path,body){
                      if(path!=='/api/layout-hierarchy'||!body.definitionsOnly)return post(path,body);
                      call=post;
                      const reply=await post(path,body);
                      await new Promise(done=>window.resumeNames=done);return reply;
                    };return true})()
                    """));
                await p.Click(Name("[data-label-apply]"));await p.Wait(In("!!window.resumeNames"));
                await p.Fill(Desc("textarea"),"Later draft");await p.Eval(In("resumeNames()"));
                await p.Wait("!"+Picked("Guide")+".querySelector('button').disabled&&"+Name("[data-label-apply]")+".disabled");
                await p.Wait("!"+Name("[data-ref]")+"&&"+Desc("textarea")+".value==='Later draft'");
                await p.Click(Name("[data-label-cancel]"));await p.Wait(Desc("textarea")+".value==='Later draft'");
                await p.Click(In(field+".reset"));await p.Wait(In("!"+field+".dirty"));
                That(Frames(store).Count==0,"Picking or an obsolete reply changed confirmed labels");
                Console.WriteLine("LABEL_PICKS mixed candidates, removal, Esc and in-flight edit preserved newer draft PASS");

                await Pick(p,"Guide","안내자");
                await p.Click(Name("[data-label-root]"));await p.Click(Name(Folder("Books")));
                await p.Click(Name(Folder("Cast")));await p.Wait(Picked("Guide")+"&&"+Name(PathAt("Cast")));
                await p.Fill(Locale(),"en");await Pick(p,"Twin","Second");
                await p.Fill(Name("input"),"No match xyz");
                await p.Wait(Name("select")+".options.length===1&&"+Picked("Guide")+".textContent.includes('Guide')&&"+Picked("Twin")+".textContent.includes('Second')");
                await p.Fill(Name("input"),"Books/Cast");
                await p.Fill(Name("select"),ns+"Twin");await p.Click(Name("[data-label-source]"));
                await p.Wait(In("document.activeElement")+"==="+Row("Twin","En"));
                await p.Click(E("[data-concept-back]"));
                await p.Wait(Picked("Guide")+"&&"+Picked("Twin")+"&&"+Name("[data-label-pick]")+".disabled");
                await p.Wait(Name(PathAt("Cast")));await p.Click(Name("[data-label-root]"));
                await p.Wait(Name(PathAt(""))+"&&!"+Name("input")+".value&&"+Picked("Guide")+"&&"+Picked("Twin"));
                Console.WriteLine("LABEL_FOLDERS picked IDs retained across root, child, filtered source visit and return PASS");
                await p.Fill(Locale(),"ko");
                await p.Wait(In("!"+field+".dirty"));
                await p.Click(Name("[data-label-apply]"));
                await p.Wait(Name("[data-label-picks]")+".hidden&&"+Name("[data-label-pick]")+".disabled");
                await p.Wait(In("JSON.parse("+field+".input.value).displayNameRefs.map(r=>r.id).join(',')==="+J(ns+"Guide,"+ns+"Twin")));
                await Link(p,"description","Greeting");
                await Shows(p,"안내자","안녕하세요");
                That((await p.Eval("!"+Desc("option[value='"+ns+"Guide']")))!.GetValue<bool>(),"Noun allowed for description");
                await p.Fill(Locale(),"en");await Shows(p,"Guide","Hello");
                await p.Click(Name("[data-primary]"));await Shows(p,"Second","Hello");
                await p.Click(Name(Folder("Books")));await p.Click(Name(Folder("Cast")));
                await p.Wait(Name(PathAt("Cast"))+"&&"+Name("[data-ref]")+".dataset.ref==="+J(ns+"Twin"));
                await p.Fill(Locale(),"es");await Shows(p,"안내자","안녕하세요");
                await p.Wait(Name("small")+".textContent.includes('es → ko')");
                await p.Fill(Locale(),"en");
                await p.Click(E("[data-id='"+id+"'] .panel-actions button:last-child"));
                await p.Wait(In("!windows.has("+J(id)+")"));
                await Find(p,"Hostconcept");await Shows(p,"Second","Hello");
                That((await p.Eval(In("readSnapshot("+J(id)+").then(r=>r.fields[conceptTarget].value)"))).S()==""&&Frames(store).Count==0,"Draft sent on close or language switch");
                await Commit(p,1,1);
                await p.Wait(In("JSON.parse("+field+".saved.value).displayNameRefs.map(r=>r.id).join(',')==="+J(ns+"Twin,"+ns+"Guide")));
                Console.WriteLine("LABEL_PICKS same-name IDs, filters, source round-trip, primary ordering and one explicit Save PASS");
                await p.Wait(In(F("Twin","Name")+".dirty&&"+F("Twin","Name")+".saved.value==='안내자 보조'"));
                await Commit(p,2,2,true);
                await p.Wait(In(field+".saved.value===''"));
                await Commit(p,3,3,true);await Shows(p,"Second","Hello");
                var invitation=await host.ParticipantReply("invite screens Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                    await guest.Fill(Q("#token"),invitation["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                    That(await Api(guest,"/project/screens/api/layout-hierarchy",new{panels=Array.Empty<string>(),definitionsOnly=true})==403&&
                        await Api(guest,"/project/screens/api/propose",new{id,field=key,version=3})==403&&
                        (await guest.Eval("!catalogEntries.get("+J(id)+")?.conceptLabels"))!.GetValue<bool>(),"Viewer gained language authorship or label projection");
                }
                await DefinitionArea(p,E);
                foreach(var folder in new[]{"Books","Cast"})
                    await p.Click(E("[data-browse-id='"+ns+folder+"']"));
                await BrowseDefinition(p,E,ns+"Twin");await Check(p,"ContentLanguage");await Check(p,"Twin");
                await p.Click(E("[data-protected-definition='"+ns+"Twin']"));await p.Wait(E("#layout-status")+".textContent.includes('개념의 표시 이름')");
                That((await p.Eval(In("call('/api/propose',{id:'Sample.Screens::Twin',field:'$semantic-presence',version:0}).then(()=>false,e=>e.code==='protected_definition'&&e.message.includes('개념의 표시 이름'))")))!.GetValue<bool>(),"Protected reference removal reached proposal");
                await p.Fill(Row("ContentLanguage","DefaultContentLanguage"),"en");
                await p.Fill(Row("Twin","En"),"Second draft");
                await p.Wait(Name("output")+".textContent==='Second draft'");
                await p.Fill(Row("Twin","Name"),"보조 안내");
                await p.Click(E("#layout-save"));await p.Wait(model+".info.revision===4");
                await p.Click(E("#layout-close"));
                await p.Fill(Locale(),"");await Shows(p,"Second draft","Hello");
                await p.Click(Name("[data-unlink]"));await Shows(p,"Guide","Hello");
                await p.Click(Name("[data-unlink]"));await p.Click(Desc("[data-unlink]"));
                await p.Wait(Name("textarea")+".value==='Guide'&&"+Desc("textarea")+".value==='Hello'");
                await Commit(p,4,5);
                await p.Fill(Locale(),"ko");await Shows(p,"Guide","Hello");
                await Commit(p,5,6,true);
                await Shows(p,"안내자","안녕하세요");
                That(host.Results==0,"Saving concept labels started a build");
                // End the server session without using the UI close action. The
                // existing poll must revoke the open controls without writing.
                await p.Click(Name("[data-label-root]"));await p.Click(Name(Folder("Books")));
                await p.Click(Name(Folder("Lines")));await p.Fill(Name("select"),ns+"Notice");
                await p.Click(Name("[data-label-pick]"));await p.Wait(Picked("Notice"));
                await p.Eval(In("call('/api/disconnect',{})"));
                await p.Wait(In("!connected")+"&&"+Name("[data-label-up]")+".disabled&&"+Name("[data-label-root]")+".disabled");
                await p.Wait(Name("select")+".options.length===1&&!"+Picked("Notice")+"&&!"+Name(Folder("Books")));
                await p.Wait(In("!"+field+".dirty&&"+field+".saved.version===5"));
                That(Frames(store).Count==6,"Session loss committed a link");
                Console.WriteLine("LABEL_FOLDERS server session ended while browsing, pick cleared, navigation disabled, no extra revision PASS");
            }catch{await Diagnostics(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host,"en"))
        {
            try{
                await p.Click(E("#finder-areas [data-area='']"));
                await p.Fill(E("#catalog-search"),"Second draft");
                await p.Wait(E("[data-browse-id='"+id+"'] [data-concept-display]")+"?.textContent.includes('Hello')");
                await Find(p,"Hostconcept");await Shows(p,"Second draft","Hello");
                await p.Wait(E("[data-browse-id='"+id+"'] strong")+".textContent==='Hostconcept'");
                await p.Wait(Name("[data-ref='"+ns+"Twin'] button")+".textContent==='보조 안내'");
                That((await p.Eval(In("catalogEntries.get("+J(id)+").id==="+J(id)+"&&JSON.parse("+field+".saved.value).displayNameRefs[0].id==="+J(ns+"Twin"))))!.GetValue<bool>(),"Stable identity changed");
                await p.Fill(Name("input"),"second draft");await p.Wait(Name("option[value='"+ns+"Twin']"));
                await p.Fill(Name("select"),ns+"Twin");await p.Click(Name("[data-label-source]"));
                await p.Wait(Row("Twin","En")+"?.value==='Second draft'");
                await p.Click(E("[data-concept-back]"));
                await p.Wait(Name("select")+".value==="+J(ns+"Twin")+"&&"+Name("input")+".value==='second draft'");
                That(Frames(store).Count==6,"Restored lookup wrote a revision");
                Console.WriteLine("LABEL_SEARCH closed unrelated draft, explicit Save and Undo, restart and exact source PASS");
                await Find(p,"Twin");await p.Click(In("windows.get("+J(ns+"Twin")+")?.menu"));
                await p.Click(E("[data-reference-owner='"+ns+"Twin']"));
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
                await p.Click(Name("[data-label-root]"));await p.Click(Name(Folder("Books")));
                await p.Click(Name(Folder("Lines")));await p.Wait(Name(PathAt("Lines")));
                await Pick(p,"Greeting","Hello");
                await p.Eval(In("window.oldLabelUp=document.querySelector('[data-label-up]');window.oldNamesApply=document.querySelector('[data-label-apply]');$('disconnect').onclick()"));
                await p.Wait(In("!connected&&!session"));await p.Eval(In("oldLabelUp.click();oldNamesApply.click()"));
                That(Frames(store).Count==6,"Disconnected picker changed labels");
                Console.WriteLine("LABEL_PICKS undo, restart, confirmed Build and disconnected picker PASS");
            }catch{await Diagnostics(p);throw;}
        }
        await Limit();
        async Task Limit()
        {
            string root=source+"-limit",ledger=root+"-store",file=root+".json";
            CopyWidgetProject(root);
            Append(root,"project.cproj","element Hostconcept concept \"hostconcept.celem\"; always Sample.Screens::Hostconcept;");
            Write(root,"hostconcept.celem","concept Sample.Screens::Hostconcept {}");
            string template=File.ReadAllText(Path.Combine(root,"Guide.celem"));
            for(int i=0;i<63;i++){
                string name="Alias"+i;
                Append(root,"project.cproj",$"element {name} object \"{name}.celem\"; always {ns}{name};");
                Write(root,name+".celem",template.Replace("::Guide","::"+name).Replace("안내자","안내자"+i));
            }
            var (digest,_)=await tools.Inspect(root,ledger);
            File.WriteAllText(file,J(new{projects=new[]{new{id="screens",label="Limit",root,store=ledger,projectFile=Path.Combine(root,"project.cproj"),approval=digest,collaborationOwnerHash=hash}}}));
            await using var host=await StartHome(file,traceLinux:false);
            await using var p=await Open(host,"ko");await Find(p,"Hostconcept");
            await p.Wait(Name("select")+"?.options.length===66");
            await p.Eval(In("""
                (()=>{
                  const group=document.querySelector('[data-label-slot=name]');
                  const select=group.querySelector('select'),button=group.querySelector('[data-label-pick]');
                  for(const id of [...select.options].map(o=>o.value).filter(id=>id&&!id.endsWith('::Greeting')).slice(0,64)){
                    select.value=id;select.dispatchEvent(new Event('change'));button.click();
                  }
                  return true;
                })()
                """));
            await p.Fill(Name("select"),ns+"Greeting");
            await p.Wait(In("document.querySelectorAll('[data-label-pick-id]').length===64")+"&&"+Name("[data-label-pick]")+".disabled&&!"+Name("[data-label-apply]")+".disabled");
            await p.Click(Name("[data-label-cancel]"));
            await p.Wait("!"+Name("[data-label-pick]")+".disabled&&"+In("!"+field+".dirty"));
            That(Frames(ledger).Count==0,"Limit check wrote a revision");
            Console.WriteLine("LABEL_PICKS 64 allowed in selection, 65th refused, cancel with zero writes PASS");
        }
        pass("Home concept labels: ordered same-display variants, sentence description, locale fallback, closed draft, viewer isolation, reverse lookup, unlink/Undo, restart and approved Build");
    }
}
