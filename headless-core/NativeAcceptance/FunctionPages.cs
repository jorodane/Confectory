using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task FunctionPages()
    {
        string source=Path.Combine(tools.Root,"function-pages"),store=source+"-store",config=source+".json";
        await tools.Emit(source,"--emit-overlay-plain-io-fixture");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string graph=Id("FirstBody"),second=Id("SecondBody");
        const string model="editors.get('shared')",edited="return x + 9;",draft="return x + 42;";
        string Row(string id)=>"windows.get("+J(id)+")";
        string Card(string id)=>Row(id)+"?.card";
        string primary=Card(graph),mirror="document.querySelector('[data-property-placement]')",other=Card(second);
        string Part(string card,string css)=>In(card+"?.querySelector("+J(css)+")");
        string Tab(string card,string key)=>Part(card,"[data-document-section="+key+"]");
        string Panel(string card,string key)=>Part(card,"[data-document-panel="+key+"]");
        string Field(string id,string name)=>Page.State(id,name);
        string input=In(Field(graph,"node:seed")+".input"),copy=Part(mirror,"[data-mirror-field='node:seed'] textarea");
        string Body(string card)=>Part(card,".panel-body");
        string Browse(string id)=>E("[data-browse-id='"+id+"']");
        string Preview(string card)=>Part(card,"[data-logic-open]");
        string dialog=E("dialog[data-logic-preview]");
        string Step(string key)=>E("[data-logic-step='"+key+"']");
        async Task Outline(Page page,string card)
        {
            await page.Click(Preview(card));await page.Wait(dialog+"?.open");
            That((await page.Eval(E("[data-logic-error]")+"===null"))!.GetValue<bool>(),"Unexpected outline error "+await page.Eval(dialog+".textContent"));
        }
        string InspectFlow(string card)=>Part(card,"[data-logic-check]");
        string Issue(string key)=>E("[data-logic-issue='"+key+"']");
        async Task InspectPaths(Page page,string card)
        {
            await page.Click(InspectFlow(card));await page.Wait(dialog+"?.open");
            That((await page.Eval(E("[data-logic-status]")+"!==null"))!.GetValue<bool>(),"Inspection failed "+await page.Eval(dialog+".textContent"));
        }
        string query=E("dialog.cell-find input"),matchCount=E("dialog.cell-find [data-find-count]"),hitText=E("dialog.cell-find [data-find-result]");
        string Hit(string card,string cell)=>Part(card,"[data-cell-id='"+cell+"'].cell-find-match");
        string Toggle(string card,string id)=>Part(card,"[data-cell-collapse='"+id+"']");
        string Folded(string card,string id)=>Toggle(card,id)+".getAttribute('aria-expanded')==='false'";
        string FindButton(string card)=>Part(card,"[data-cell-find]");
        async Task Locate(Page p,string term,string expected)
        {
            await p.Fill(query,term);
            That((await p.Eval(matchCount+".textContent")).S()==expected,"Unexpected cell count "+term+" "+await p.Eval(matchCount+".textContent")+" "+await p.Eval(hitText+".textContent"));
        }
        string outputCheck=Part(primary,"[data-output-check]");
        string outputAgain=Part(primary,"[data-output-again]");
        string outputClose=E("[data-logic-close]");
        string RootIssue()=>E("[data-output-scope=''] [data-output-missing=return]");
        string Argument(string id)=>Part(primary,"[data-argument-sites='"+id+"']");
        string ReadAt(string cell,string port)=>E("[data-argument-cell='"+cell+"'][data-argument-port='"+port+"']");
        async Task Reads(Page p,string expected)
        {
            await p.Click(Argument("n"));
            await p.Wait(dialog+"?.open&&"+dialog+".textContent.includes('미저장 초안 제외')");
            var actual=(await p.Eval(In("[...document.querySelectorAll('[data-argument-cell]')].map(el=>el.dataset.argumentCell+'/'+el.dataset.argumentPort).join(',')"))).S();
            That(actual==expected,"Unexpected argument use order "+actual+" expected "+expected);
        }
        string JumpLocal(string key)=>Part(primary,"[data-local-declaration='"+key+"']");
        string BackLocal()=>Part(primary,"[data-local-return]");
        string Local(string id)=>Part(primary,"[data-local-sites='"+id+"']");
        string Use(string kind,string key)=>E("[data-local-use='"+kind+"'][data-local-cell='"+key+"']");
        async Task Locals(Page p,string id,int count)
        {
            await p.Click(Local(id));await p.Wait(dialog+"?.open&&"+dialog+".textContent.includes('미저장 초안 제외')");
            That((await p.Eval(In("document.querySelectorAll('[data-local-use]').length")))!.I()==count,"Unexpected uses "+await p.Eval(dialog+".innerText"));
        }
        string Sites(string name)=>Part(primary,"[data-export-sites='"+name+"']");
        string Export(string id)=>E("[data-output-export='"+id+"']");
        async Task Outputs(Page page,string control)
        {
            await page.Click(control);await page.Wait(dialog+"?.dataset.outputsReady==='true'");
            That((await page.Eval(E("[data-logic-error]")+"===null"))!.GetValue<bool>(),"Output inspection failed "+await page.Eval(dialog+".innerText"));
        }
        async Task Enter(HomeHost host,Page p)
        {
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=shared]"));await p.Wait(model+"?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
        }
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2200,1160);await Enter(host,p);return p;
        }
        async Task Find(Page p,string id)
        {
            await p.Fill(E("#catalog-search"),id.Split("::")[1]);await p.Click(Browse(id));
            await p.Wait(Tab(Card(id),"flow"));
        }
        async Task Select(Page p,string row,string key)
        {
            await p.Click(Tab(row,key));await p.Wait(Body(row)+".dataset.functionPage==="+J(key));
        }
        async Task Saved(Page p,int n)
        {
            await p.Wait(model+".info.revision==="+n);
            That(Frames(store).Count==n,"Expected one confirmed transaction for revision "+n);
            Console.WriteLine("Function pages confirmed r"+n);
        }
        async Task Diagnostic(Page p)
        {
            Console.WriteLine("Document state "+await p.Eval(In("JSON.stringify({status:$('status').textContent,windows:[...windows.values()].map(r=>[r.id,r.entry?.kind,r.pages?.current,r.body.scrollTop,r.body.scrollHeight,r.pages?.panel.innerText?.slice(0,220),r.fields.get('node:seed')?.state.textContent])})")));
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            try{
                await Find(p,graph);
                await p.Wait(Part(primary,"[data-cell-id=seed] [data-input-pin=x]")+"&&!"+Part(primary,"[data-source-of]"));
                Console.WriteLine("SOURCE no direct source offered for local, alias or constant");
                await Outputs(p,outputCheck);
                await p.Wait(E("[data-output-scope=''] [data-output-name=total]")+"&&"+E("[data-output-scope=''] [data-output-name=return]")+"&&!"+E("[data-output-missing]"));
                await p.Click(E("[data-output-export=out_total]"));
                await p.Wait(Part(primary,"[data-cell-select=out_total]")+".matches(':focus')");
                await p.Click(Part(primary,"[data-output-back]"));
                That(Frames(store).Count==0&&host.Results==0,"Normal output inspection mutated data");
                Console.WriteLine("OUTPUT assigned return + out total, exact out_total jump, no save or Build");
                await p.Click(Part(primary,"[data-cell-select=seed]"));await p.Fill(input,edited);
                await p.Eval(In("window.held="+Field(graph,"node:seed")+".input"));
                await p.Eval(In("held.focus();held.setSelectionRange(2,6);window.logicPosts=[];window.logicFetch=window.fetch;window.fetch=(path,options)=>{if(String(path).includes('/api/preview')||String(options?.body).includes('return x + 9;'))logicPosts.push(String(path));return logicFetch(path,options)}"));
                // Real Chromium pointer down transfers focus before click. Preserve
                // both the editor identity and its selection across the fold.
                var seedToggle=Toggle(primary,"seed");
                await p.Eval(seedToggle+".scrollIntoView({block:'center',inline:'nearest'})");
                var seedTop=seedToggle+".getBoundingClientRect().top";
                var headerY=await p.Eval(seedTop);
                await p.ProjectPointer(seedToggle,seedToggle);
                await p.Wait(Folded(primary,"seed")+"&&!"+input+".offsetParent&&"+seedToggle+".matches(':focus')&&"+Part(primary,"[data-cell-select=seed]")+".offsetParent&&"+Part(primary,"[data-cell-select=assign]")+".offsetParent");
                That((await p.Eval("Math.abs("+seedTop+"-"+headerY+")<1"))!.GetValue<bool>(),"Seed heading moved");
                await p.Enter();
                Console.WriteLine("CELL Enter "+await p.Eval(In("JSON.stringify([held===document.activeElement,held.selectionStart,held.selectionEnd,logicPosts,held.value])")));
                await p.Wait(In("held===document.activeElement&&held.selectionStart===2&&held.selectionEnd===6&&logicPosts.length===0")+"&&"+input+".value==="+J(edited));
                var kind=Part(primary,"[data-cell-id=seed] .blueprint-kind");
                await p.Click(kind);await p.Wait(Folded(primary,"seed"));
                await p.Click(Part(primary,"[data-cell-select=seed]"));await p.Wait(Folded(primary,"seed"));
                await p.Click(Part(primary,"[data-cell-id=seed]"));
                await p.Wait(input+".offsetParent&&"+input+".matches(':focus')");
                Console.WriteLine("CELL pointer fold seed, Enter, heading toggle, interactive title excluded, same editor selection 2..6, stable Y "+headerY);
                await p.Eval(Body(primary)+".scrollTop=183");
                await Outline(p,primary);
                await p.Wait(In("[...document.querySelectorAll('[data-logic-step]')].map(e=>e.dataset.logicStep).join(',')==='seed,assign,out_total'&&!document.querySelector('[data-logic-preview] :is(textarea,input,select)')&&logicPosts.length===0")+"&&"+Step("seed")+".textContent.includes("+J(edited)+")");
                await p.KeyPress("Escape","Escape",27,0);
                await p.Wait("!"+dialog+"&&"+Body(primary)+".scrollTop===183&&"+In("held===document.activeElement&&held.selectionStart===2&&held.selectionEnd===6&&logicPosts.length===0"));
                await p.Click(Part(primary,"[data-generated-preview]"));
                await p.Wait(Part(primary,".generated-preview pre")+".textContent.length>0&&"+In("logicPosts.length===1&&!document.querySelector('.generated-preview pre').textContent.includes('return x + 9;')"));
                await p.Click(Part(primary,"[data-generated-preview]"));
                await p.Eval(In("window.fetch=logicFetch"));
                await p.Fill(input,"");await Outline(p,primary);
                await p.Wait(Step("seed")+".textContent.includes('빈 본문')");await p.Click(E("[data-logic-close]"));
                await p.Fill(input,"\uFEFFreturn x;");await p.Click(Preview(primary));
                await p.Wait(E("[data-logic-error]")+"&&!"+Step("seed"));await p.Click(E("[data-logic-close]"));
                await p.Wait(input+".value==="+J("\uFEFFreturn x;"));
                await p.Fill(input,edited);await p.Eval(Body(primary)+".scrollTop=183");
                Console.WriteLine("LOGIC outline ordered seed/assign/out_total, local draft versus confirmed C#, no preview POST, Escape caret and offset, empty draft preserved, BOM refused");
                await Select(p,primary,"settings");
                await p.Wait(Part(primary,"[data-open-implementation=common]")+".offsetParent");
                await Select(p,primary,"inputs");
                await p.Wait(Panel(primary,"inputs")+".textContent.includes('ref int')&&!"+Panel(primary,"inputs")+".textContent.includes('total')");
                await Reads(p,""); // n is only the source of the alias borrowed.
                await p.Wait(dialog+".innerText.includes('없습니다')&&!"+Argument("total"));
                await p.KeyPress("Escape","Escape",27,0);
                await p.Wait("!"+dialog+"&&"+Argument("n")+".matches(':focus')&&"+input+".value==="+J(edited));
                Console.WriteLine("ARGUMENT alias-only n is not directly read, out excluded, Escape returns to n");
                await Select(p,primary,"outputs");
                await p.Wait(Panel(primary,"outputs")+".textContent.includes('total')&&"+Panel(primary,"outputs")+".textContent.includes('ref int')");
                await p.Wait(In(primary+".querySelectorAll('[data-export-sites]').length===2"));
                // Exercise a short panel without changing the saved window geometry.
                await p.Eval(Body(primary)+".style.maxHeight='148px'");await p.Eval(Body(primary)+".scrollTop=41");
                await Outputs(p,Sites("total"));
                Console.WriteLine("SITES total "+await p.Eval(dialog+".innerText"));
                await p.Wait(E("[data-output-name=total]")+"&&!"+E("[data-output-name=return]")+"&&"+E("[data-site-path='시작점부터 직렬 경로']"));
                await p.Click(Export("out_total"));
                await p.Wait(Part(primary,"[data-cell-select=out_total]")+".matches(':focus')&&"+Body(primary)+".dataset.functionPage==='flow'");
                await p.Click(Part(primary,"[data-output-back]"));
                await p.Wait(Sites("total")+".matches(':focus')&&"+Body(primary)+".scrollTop===41&&"+input+".value==="+J(edited));
                await p.Eval(Body(primary)+".style.maxHeight=''");
                await Outputs(p,Sites("return"));await p.Wait(dialog+".textContent.includes('별도 내보내기 셀 없음')&&!"+E("[data-output-export]"));
                await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+dialog+"&&"+Sites("return")+".matches(':focus')");
                That(Frames(store).Count==0&&host.Results==0,"Output tab navigation wrote data");
                Console.WriteLine("SITES named total, return without export, ref excluded, Escape, draft, focus and scroll 41 restored");
                await Select(p,primary,"locals");
                await p.Wait(Part(primary,"[data-document-target='$local-binding:counter']"));
                await Select(p,primary,"flow");
                await p.Wait(Body(primary)+".scrollTop===183&&"+Part(primary,"[data-cell-id=seed]")+".dataset.selected==='true'&&"+In("held==="+Field(graph,"node:seed")+".input"));
                await Select(p,primary,"locals");await p.Click(Part(primary,"[data-document-target='$local-binding:counter']"));
                await p.Wait(Body(primary)+".dataset.functionPage==='flow'&&"+In(Page.Field(graph,"$local-binding:counter")+".contains(document.activeElement)"));
                Console.WriteLine("Document pages, ref/out, exact local and selected cell restored");
                await p.ProjectPointer(Browse(graph),E("#workspace-surface"));
                await p.Wait(copy+"?.value==="+J(edited));
                var mirrorPin=Part(mirror,"[data-cell-id=seed] [data-output-pin=return]");
                await p.Click(mirrorPin);
                await p.Wait(dialog+"?.innerText.includes('직접 연결된 입력 0개')&&!"+E("[data-input-consumer]"));
                await p.Click(outputClose);await p.Wait(mirrorPin+".matches(':focus')&&"+input+".value==="+J(edited));
                Console.WriteLine("USES independent placement excludes terminal binding, input draft retained");
                await p.Click(Part(mirror,"[data-cell-select=assign]"));await p.Fill(copy,draft);
                await p.Wait(input+".value==="+J(draft));
                await Outline(p,mirror);
                await p.Wait(Step("seed")+".textContent.includes("+J(draft)+")");await p.Click(E("[data-logic-cell=assign]"));
                await p.Wait("!"+dialog+"&&"+Part(mirror,"[data-cell-select=assign]")+".matches(':focus')&&"+Part(primary,"[data-cell-id=seed]")+".dataset.selected==='true'&&"+input+".value==="+J(draft));
                await p.Fill(input,edited);await p.Wait(copy+".value==="+J(edited));
                await p.Click(Toggle(mirror,"seed"));
                await p.Wait(Folded(mirror,"seed")+"&&!"+copy+".offsetParent&&"+input+".offsetParent");
                await p.Eval(Body(mirror)+".scrollTop=121");await Select(p,mirror,"outputs");
                await p.Eval(Body(primary)+".scrollTop=171");await Select(p,primary,"inputs");
                await p.Wait(In("!closeNeedsWarning()"));
                That(Frames(store).Count==0&&host.Results==0,"View operation wrote to project or invoked compiler");
                await p.Navigate(host.Url);await Enter(host,p);
                await p.Wait(Panel(mirror,"outputs")+"&&"+Panel(primary,"inputs"));
                await Select(p,mirror,"flow");await Select(p,primary,"flow");
                await p.Wait(Body(primary)+".scrollTop===171&&"+Body(mirror)+".scrollTop===121");
                await p.Wait(Part(primary,"[data-cell-id=seed]")+".dataset.selected==='true'&&"+Part(mirror,"[data-cell-id=assign]")+".dataset.selected==='true'");
                await p.Wait(copy+"?.value==="+J(edited)+"&&"+input+".value==="+J(edited));
                await p.Wait(Folded(mirror,"seed")+"&&!"+copy+".offsetParent&&"+input+".offsetParent");
                await p.Eval(Toggle(mirror,"seed")+".focus({preventScroll:true})");
                await p.KeyPress("f","KeyF",70,2);await p.Wait(query+"?.matches(':focus')");
                await Locate(p,edited,"1 / 1");
                await p.Wait(Hit(mirror,"seed")+"&&"+copy+".offsetParent&&!"+Hit(primary,"seed"));
                await p.Click(E("dialog.cell-find [data-find-back]"));
                await p.Wait(Folded(mirror,"seed")+"&&"+Toggle(mirror,"seed")+".matches(':focus')&&"+Body(mirror)+".scrollTop===121&&"+Body(primary)+".scrollTop===171&&"+input+".value==="+J(edited));
                await p.Click(Toggle(mirror,"seed"));
                Console.WriteLine("CELL two placements reloaded, mirror search revealed private body and returned to toggle at 121, other remained 171");
                // Scope stays on this placement, including the visible private body.
                await p.Eval(input+".focus({preventScroll:true})");await p.Eval(input+".setSelectionRange(2,6)");
                await p.KeyPress("f","KeyF",70,2);await p.Wait(query+"?.matches(':focus')");
                await Locate(p,"return x;","0 / 0");
                await p.Wait(E("dialog.cell-find [data-find-next]")+".disabled&&"+Body(primary)+".scrollTop===171");
                await Locate(p,"X + 9","1 / 1");
                await p.Wait(Hit(primary,"seed")+"&&"+hitText+".innerText.includes('내 초안 본문')&&"+hitText+".querySelector('mark').textContent==='x + 9'&&!"+Hit(mirror,"seed"));
                await Locate(p,"x : int","1 / 1");await p.Wait(hitText+".innerText.includes('입력 핀')");
                await Locate(p,"반환 : int","1 / 1");await p.Wait(hitText+".innerText.includes('출력 핀')");
                await Locate(p,"set BORROWED","1 / 1");await p.Wait(Hit(primary,"assign"));
                await p.KeyPress("Escape","Escape",27);
                await p.Wait("!"+query+"&&!"+Hit(primary,"assign")+"&&"+Part(primary,"[data-cell-select=assign]")+".matches(':focus')");
                await p.Wait(Body(mirror)+".scrollTop===121&&"+Part(mirror,"[data-cell-id=assign]")+".dataset.selected==='true'&&"+copy+".value==="+J(edited)+"&&"+input+".selectionStart===2&&"+input+".selectionEnd===6");
                await p.Click(FindButton(mirror));await Locate(p,edited,"1 / 1");
                await p.Wait(Hit(mirror,"seed")+"&&!"+Hit(primary,"seed")+"&&"+Part(primary,"[data-cell-id=assign]")+".dataset.selected==='true'");
                await p.Click(E("dialog.cell-find [data-find-close]"));
                await p.Wait("!"+query+"&&"+Part(mirror,"[data-cell-select=seed]")+".matches(':focus')");
                await p.Click(Part(mirror,"[data-cell-select=assign]"));await p.Eval(Body(mirror)+".scrollTop=121");
                That(Frames(store).Count==0&&host.Results==0,"Cell lookup wrote to project or invoked compiler");
                Console.WriteLine("FIND Ctrl+F, input/output pins, title, private body only, literal snippet, two placements, caret, scroll and Escape, zero writes");
                // Find text while this placement's cell body is hidden on another page.
                await Select(p,mirror,"outputs");
                await p.Click(E("#find-placement"));
                await p.Fill(E("dialog.find-placement select"),"text");
                await p.Fill(E("dialog.find-placement input"),edited);
                await p.Wait(E("dialog.find-placement small")+".textContent.includes('2개 결과')");
                await p.Click(E("dialog.find-placement>div button"));
                await p.Wait(Body(mirror)+".dataset.functionPage==='flow'&&"+Part(mirror,"[data-cell-id=seed]")+".dataset.selected==='true'");
                await p.Click(E("#desk-find-hit button:nth-last-child(2)"));
                await p.Wait(Panel(mirror,"outputs")+"&&"+Part(mirror,"[data-cell-id=assign]")+".dataset.selected==='true'");
                await Select(p,mirror,"flow");
                await p.Wait(Body(mirror)+".scrollTop===121&&"+copy+".value==="+J(edited));
                Console.WriteLine("Workspace search reached the hidden draft and restored the selected placement, section, cell and scroll");
                await p.Click(Part(primary,".panel-actions button:last-child"));
                await p.Wait(In("!windows.has("+J(graph)+")"));
                await p.Fill(copy,draft);await p.Click(Part(mirror,".panel-actions button:last-child"));
                await p.Wait("!"+In(mirror));
                await Find(p,graph);await p.Wait(input+".value==="+J(draft));
                That(Frames(store).Count==0,"Closed draft escaped");
                await p.Fill(input,edited);await p.Click(In(Field(graph,"node:seed")+".save"));await Saved(p,1);
                await Find(p,second);
                string slot="insert:after:exit:return";
                string Kind(string key)=>Part(other,"[data-field='"+slot+"'] [data-part="+key+"]");
                await p.Fill(Kind("insert-kind"),"branch");await p.Fill(Kind("compound-first"),"return true;");
                await p.Fill(Kind("compound-second"),LogBody("yes"));await p.Fill(Kind("branch-false"),LogBody("no"));
                await p.Click(Preview(other));await p.Wait(E("[data-logic-error]")+"&&!"+Step("after"));
                await p.Click(E("[data-logic-close]"));await p.Wait(Kind("branch-false")+".value==="+J(LogBody("no")));
                await p.Click(In(Field(second,slot)+".save"));await Saved(p,2);
                await p.Wait(Part(other,"[data-branch-port=false]"));
                await Select(p,other,"branches");await p.Click(Part(other,"[data-document-branch=false]"));
                await p.Wait(Part(other,"[data-branch-port=false]")+".getAttribute('aria-selected')==='true'");
                string path=(await p.Eval(Part(other,"[data-branch-scope]")+".dataset.branchScope")).S();
                await p.Wait(Part(other,"[data-cell-id='"+path+"/no']")+".dataset.selected==='true'");
                await Select(p,other,"flow");
                await p.Click(Toggle(other,path+"/no"));
                await p.Click(Part(other,"[data-branch-port=true]"));await p.Click(Part(other,"[data-cell-collapse='"+path+"']"));
                await Outline(p,other);
                await p.Wait(Step(path+"/no")+".textContent.includes("+J(path+"/no")+")&&"+Step(path+"/yes")+"&&"+dialog+".textContent.includes('false')&&"+dialog+".textContent.includes('true')");
                await p.Click(E("[data-logic-cell='"+path+"/no']"));
                await p.Wait("!"+dialog+"&&"+Part(other,"[data-cell-select='"+path+"/no']")+".matches(':focus')&&"+Part(other,"[data-branch-port=false]")+".getAttribute('aria-selected')==='true'&&"+Part(other,"[data-cell-id='"+path+"']")+".dataset.collapsed==='false'");
                await p.Wait(Toggle(other,path+"/no")+".getAttribute('aria-expanded')==='true'");
                await p.Click(Part(other,"[data-logic-back]"));
                await p.Wait(Folded(other,path+"/no")+"&&"+Folded(other,path)+"&&"+Part(other,"[data-branch-port=true]")+".getAttribute('aria-selected')==='true'");
                Console.WriteLine("CELL nested code and composite restored with active true after outline false jump");
                That(Frames(store).Count==2&&host.Results==0,"Navigation performed a write or build");
                Console.WriteLine("LOGIC duplicate placement, unsupported pending insertion preserved, nested branch path selected and revealed "+path+"/no");
                string presence=Field(second,"cell:presence:"+path);
                foreach(bool included in new[]{false,true}){
                    await p.Fill(In(presence+".input"),included?"true":"false");await p.Click(In(presence+".save"));await Saved(p,included?4:3);
                    await p.Wait((included?"":"!")+Part(other,"[data-branch-port=false]"));
                }
                That(host.Results==0,"Normal saves built code");
                Same(source,original);
            }catch{await Diagnostic(p);throw;}
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await p.Wait(input+".value==="+J(edited));await p.Fill(input,draft);
            await Find(p,second);await Select(p,other,"branches");
            await p.Wait(Part(other,"[data-document-branch=true]")+"&&"+Part(other,"[data-document-branch=false]"));
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==4,"Build received wrong revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(output,"Confectory.App.dll")],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Contains("plain=8,12,8"),"Runtime used wrong source "+proof.Out+proof.Err);
            Console.WriteLine("Approved r4 "+proof.Out.Trim());
            Same(source,original);That(Frames(store).Count==4,"Unapproved save");
            // A direct reference to the alias is distinct from its source n.
            // The editor's pending binding must not replace the confirmed one.
            await Find(p,graph);await Select(p,primary,"flow");
            const string totalField="$output-binding:total";
            string total=Field(graph,totalField),choice=In(total+".bindingForm.choice");
            await p.Fill(choice,"local:counter");await p.Wait(In(total+".dirty&&"+total+".saved.value.local==='borrowed'"));
            await p.Click(JumpLocal("assign"));
            await p.Wait(Local("borrowed")+".matches(':focus')&&"+BackLocal()+".dataset.localReturn==='assign'");
            await Locals(p,"borrowed",2);await p.Click(Use("read","out_total"));
            await p.Wait(Part(primary,"[data-cell-id=out_total] [data-input-pin=value]")+".matches(':focus')&&"+choice+".value==='local:counter'");
            await p.Click(Part(primary,"[data-output-back]"));await p.Click(BackLocal());
            await p.Wait(Part(primary,"[data-cell-select=assign]")+".getAttribute('aria-pressed')==='true'&&"+In(total+".dirty&&"+total+".saved.value.local==='borrowed'"));
            That(Frames(store).Count==4&&host.Results==1,"Local round trip wrote or built");
            Console.WriteLine("DECLARE assign -> borrowed -> out_total/value -> declaration -> assign, confirmed only, private counter retained");
            await Select(p,primary,"locals");await Locals(p,"counter",1);
            await p.Wait(Use("read","seed")+".dataset.localPort==='x'");
            await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+dialog+"&&"+Local("counter")+".matches(':focus')");
            await Locals(p,"borrowed",2);
            await p.Wait(Use("write","assign")+"&&"+Use("read","out_total")+".dataset.localPort==='value'");
            await p.Click(Use("read","out_total"));
            await p.Wait(Part(primary,"[data-cell-id=out_total] [data-input-pin=value]")+".matches(':focus')&&"+choice+".value==='local:counter'");
            await p.Click(Part(primary,"[data-output-back]"));await p.Wait(Local("borrowed")+".matches(':focus')&&"+input+".value==="+J(draft));
            await Select(p,primary,"flow");await p.Click(In(total+".reset"));
            await p.Wait(In("!"+total+".dirty&&"+total+".bindingForm.choice.value==='local:borrowed'"));
            That(Frames(store).Count==4,"Local lookup committed an edit");
            Console.WriteLine("LOCAL counter read only, direct alias write/read, unsaved counter binding and body kept, Escape and exact input");
            var viewer=await host.ParticipantReply("invite shared LocalReader viewer",true);
            await using(var reader=await browser.NewPage(host.Url+"project/shared/"))
            {
                await reader.Fill(Q("#token"),viewer["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");
                await reader.Open(graph);await reader.Wait(total+".input.disabled&&"+total+".saved.value.local==='borrowed'");
                That((await reader.Eval("call('/api/function-previous-output?implementation="+Uri.EscapeDataString(graph)+"&output=total').then(()=>0,e=>e.status)"))!.I()==403,"Reader obtained previous output");
                string readLink=Q("[data-local-declaration=assign]");
                await reader.Click(readLink);await reader.Wait(Q("[data-local-use=read][data-local-cell=out_total]")+"&&"+total+".input.disabled");
                await reader.Eval("window.oldLink="+readLink+";true");
                await host.ParticipantReply("participant shared "+(await reader.Eval("chatParticipant")).S()+" revoke",true);
                await reader.Wait("!connected&&!"+Q("dialog[data-logic-preview]"));
                await reader.Eval("oldLink.click()");await reader.Wait("!"+Q("dialog[data-logic-preview]"));
                Console.WriteLine("DECLARE read-only confirmed sites, revocation closed lookup, retained control inert");
            }
            var restricted=await host.ParticipantReply("invite shared Limited scoped-viewer "+Id("Other"),true);
            await using(var scoped=await browser.NewPage(host.Url+"project/shared/"))
            {
                await scoped.Fill(Q("#token"),restricted["invitation"].S());await scoped.Click(Q("#join"));await scoped.Wait("connected");
                That((await ApiResult(scoped,"/project/shared/api/read",new{id=graph}))[0].I()==403,"Restricted user read locals");
            }
            var invitation=await host.ParticipantReply("invite shared LocalAuthor editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invitation["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            await p.Click(JumpLocal("assign"));await p.Wait(BackLocal());
            await p.Eval(In("window.oldReturn=document.querySelector('[data-local-return]');true"));
            await Locals(p,"borrowed",2);
            await p.Eval(In("window.oldRead=document.querySelector('[data-local-use=read]');true"));
            await BindingSave(peer,graph,totalField,new{local="counter"});await Saved(p,5);
            await p.Wait("!"+dialog+"&&"+In("!oldRead.isConnected&&"+total+".saved.value.local==='counter'"));
            await p.Eval(In("oldRead.click();oldReturn.click()"));await p.Wait(Panel(primary,"locals")+"&&!"+Part(primary,"[data-output-back]")+"&&!"+BackLocal());
            Console.WriteLine("DECLARE peer changed binding, old result and return rejected");
            await Locals(p,"borrowed",1);await p.Wait(Use("write","assign"));await p.Click(outputClose);
            await Locals(p,"counter",2);await p.Wait(Use("read","seed")+"&&"+Use("read","out_total"));await p.Click(outputClose);
            await p.Wait(input+".value==="+J(draft));Same(source,original);
            That(Frames(store).Count==5&&host.Results==1,"Lookup saved or built unexpectedly");
            Console.WriteLine("LOCAL read-only binding locked, scoped 403, peer r5 invalidated stale input, two new confirmed reads and unrelated body preserved");
            await Select(p,primary,"flow");
            var exportLink=Part(primary,"[data-export-declaration=out_total]");
            await p.Click(exportLink);await Outputs(p,Sites("total"));
            await p.Click(Export("out_total"));await p.Wait(Part(primary,"[data-cell-select=out_total]")+".matches(':focus')");
            await p.Click(Part(primary,"[data-output-back]"));
            await p.Wait(Sites("total")+".matches(':focus')");
            await p.Click(Part(primary,"[data-export-return=out_total]"));
            await p.Wait(exportLink+".matches(':focus')");
            That(Frames(store).Count==5&&host.Results==1,"Export round trip caused a write or Build");
            Console.WriteLine("EXPORT out_total -> out total -> confirmed site -> declaration -> out_total focus, no save or Build");
            await p.Click(exportLink);await p.Wait(Part(primary,"[data-export-return=out_total]"));
            await p.Eval(In("window.obsolete=[...document.querySelectorAll('[data-document-target]')].find(b=>b.dataset.documentTarget==='$output-binding:total');true"));
            await BindingSave(peer,graph,totalField,new{local="borrowed"});await Saved(p,6);
            await p.Wait(In("!obsolete.isConnected&&"+total+".saved.value.local==='borrowed'"));
            await p.Eval(In("obsolete.click()"));
            await p.Wait(Panel(primary,"outputs")+"&&!"+Part(primary,"[data-export-return]")+"&&"+input+".value==="+J(draft));
            That(Frames(store).Count==6&&host.Results==1,"Stale output lookup wrote or built");
            Console.WriteLine("EXPORT reader 403, declaration return focus, peer r6 invalidated obsolete link and kept unrelated draft");
        }
        // Reverse file order versus flow, and object key order versus pin order.
        // The private n parameter and the inner out_total/value are not root uses.
        string argRoot=source+"-arguments",argStore=argRoot+"-store",argConfig=argRoot+".json";
        await tools.Emit(argRoot,"--emit-overlay-plain-io-fixture");
        string argFile=Path.Combine(argRoot,"alpha","graph.json");
        var argTree=Parse(File.ReadAllText(argFile));
        argTree["nodes"]![2]!["arguments"]!["value"]=Parse(J(new{input="n"}));
        var serialTree=argTree.ToJsonString();
        // Pre-existing private frames require the switch profile. The
        // serial binding editor has its own, separate admission contract.
        argTree["profile"]="sync-acyclic-switch-v1";
        argTree["nodes"]!.AsArray().Add(Parse("""
            {"id":"group","kind":"graph","control":"next","intent":"Export total",
             "signature":{"args":[{"name":"z","type":"int"},{"name":"n","type":"int"},{"name":"a","type":"int"}],"return":"void"},
             "arguments":{"a":{"input":"n"},"n":{"constant":7},"z":{"input":"n"}},
             "graph":{"schema":1,"profile":"sync-acyclic-switch-v1","entry":"out_total",
              "locals":[{"id":"count","name":"n","type":"int","initial":{"constant":0}}],
              "nodes":[{"id":"out_total","kind":"set","control":"next","intent":"Export total","local":"count",
               "signature":{"args":[{"name":"value","type":"int"}],"return":"void"},"arguments":{"value":{"input":"n"}}}],
              "edges":[{"from":"out_total","port":"next","to":"exit:return"}],"exits":{"return":null}}}
            """));
        argTree["edges"]![0]!["to"]="group";
        argTree["edges"]!.AsArray().Add(Parse(J(new{from="group",port="next",to="assign"})));
        File.WriteAllText(argFile,argTree.ToJsonString());
        var argSnapshot=Snapshot(argRoot);var (argApproval,_)=await tools.Inspect(argRoot,argStore);
        File.WriteAllText(argConfig,J(new{projects=new[]{new{id="shared",label="Arguments",root=argRoot,store=argStore,projectFile=Path.Combine(argRoot,"project.cproj"),approval=argApproval,collaborationOwnerHash=hash}}}));
        const string allReads="group/z,group/a,out_total/value",outKey="$output-binding:total";
        string outState=Field(graph,outKey),outChoice=In(outState+".bindingForm.choice");
        await using(var host=await StartHome(argConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await p.Click(Part(primary,"[data-cell-select=seed]"));
            await p.Fill(input,draft);await p.Eval(input+".setSelectionRange(1,6)");
            await p.Eval(Body(primary)+".scrollTop=163");await Select(p,primary,"inputs");
            var camera=In("JSON.stringify([deskCamera.origin(),"+Row(graph)+".body.scrollLeft,"+Row(graph)+".body.scrollTop])");
            var origin=(await p.Eval(camera)).S();
            await p.Wait("!"+Part(primary,"[data-cell-id='group/out_total'] [data-export-declaration]"));
            foreach(var (cell,port) in new[]{("group","z"),("group","a"),("out_total","value")}){
                await Reads(p,allReads);await p.Click(ReadAt(cell,port));
                await p.Wait(Part(primary,"[data-cell-id='"+cell+"'] [data-input-pin='"+port+"']")+".matches(':focus')&&"+Part(primary,"[data-cell-id='"+cell+"']")+".dataset.selected==='true'");
                await p.Wait(Part(primary,"[data-cell-id='group/out_total']")+".dataset.selected==='false'");
                await p.Click(Part(primary,"[data-output-back]"));
                await p.Wait(Argument("n")+".matches(':focus')&&"+Panel(primary,"inputs")+"&&"+Part(primary,"[data-cell-id=seed]")+".dataset.selected==='true'");
                That((await p.Eval(camera)).S()==origin,"Argument visit moved origin");
                await p.Wait(input+".value==="+J(draft)+"&&"+input+".selectionStart===1&&"+input+".selectionEnd===6");
            }
            await Select(p,primary,"flow");await p.Wait(Body(primary)+".scrollTop===163");
            That(Frames(argStore).Count==0&&host.Results==0,"Argument navigation invoked a save or Build");
            Console.WriteLine("ARGUMENT "+allReads+" in cell and pin order, private n and constant omitted, three exact visits, seed, scroll 163, camera, draft selection 1..6 preserved");
            Same(argRoot,argSnapshot);
        }
        string directRoot=source+"-direct",directStore=directRoot+"-store",directConfig=directRoot+".json";
        await tools.Emit(directRoot,"--emit-overlay-plain-io-fixture");
        File.WriteAllText(Path.Combine(directRoot,"alpha","graph.json"),serialTree);
        var directSnapshot=Snapshot(directRoot);var (directApproval,_)=await tools.Inspect(directRoot,directStore);
        string sibling=source+"-sibling",siblingStore=sibling+"-store";
        await tools.Emit(sibling,"--emit-overlay-plain-io-fixture");
        var siblingSnapshot=Snapshot(sibling);var (siblingApproval,_)=await tools.Inspect(sibling,siblingStore);
        File.WriteAllText(directConfig,J(new{projects=new[]{
            new{id="shared",label="Serial arguments",root=directRoot,store=directStore,projectFile=Path.Combine(directRoot,"project.cproj"),approval=directApproval,collaborationOwnerHash=hash},
            new{id="other",label="Other arguments",root=sibling,store=siblingStore,projectFile=Path.Combine(sibling,"project.cproj"),approval=siblingApproval,collaborationOwnerHash=hash}
        }}));
        await using(var host=await StartHome(directConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await p.Fill(input,draft);
            // Same implementation and cell IDs in two live projects in one Home.
            await host.ParticipantReply("owner other "+secret,true);
            await p.Click(FindButton(primary));await Locate(p,draft,"1 / 1");
            await p.Click(Q("#home-button"));await p.Wait("!"+query);
            await p.Click(Q("[data-open-project=other]"));await p.Wait("editors.get('other')?.ready===true");
            string Sibling(string js)=>"editors.get('other').frame.contentWindow.eval("+J(js)+")";
            string SiblingEl(string css)=>Sibling(Q(css));
            if((await p.Eval(SiblingEl("#finder")+".hidden"))!.GetValue<bool>())await p.Click(SiblingEl("#finder-toggle"));
            await p.Fill(SiblingEl("#catalog-search"),"FirstBody");
            await p.Click(SiblingEl("[data-browse-id='"+graph+"']"));
            string siblingBody=Sibling(Field(graph,"node:seed")+".input");
            await p.Wait(siblingBody+"?.value==='return x;'");
            await p.Fill(siblingBody,"return x + 901;");
            await p.Click(Sibling(Card(graph)+".querySelector('[data-cell-find]')"));
            await p.Fill(SiblingEl("dialog.cell-find input"),draft);
            await p.Wait(SiblingEl("dialog.cell-find [data-find-count]")+".textContent==='0 / 0'");
            await p.Fill(SiblingEl("dialog.cell-find input"),"901");
            await p.Wait(SiblingEl(".cell-find-match")+".dataset.cellId==='seed'");
            await p.Click(Q("#project-tabs [data-editor=shared]"));await p.Wait(In("homeActive")+"&&!"+SiblingEl("dialog.cell-find"));
            await p.Click(FindButton(primary));await Locate(p,"901","0 / 0");await Locate(p,draft,"1 / 1");
            await p.KeyPress("Escape","Escape",27);await p.Wait("!"+query+"&&"+input+".value==="+J(draft)+"&&"+siblingBody+".value==='return x + 901;'");
            Same(sibling,siblingSnapshot);That(Frames(siblingStore).Count==0&&Frames(directStore).Count==0&&host.Results==0,"Cross-project search changed state");
            Console.WriteLine("FIND same function and cell IDs in two live projects, both private bodies isolated, inactive search closed, no writes");

            await p.Fill(outChoice,"local:counter");await p.Wait(In(outState+".dirty&&"+outState+".saved.value.input==='n'"));
            await Select(p,primary,"inputs");await Reads(p,"out_total/value");await p.Click(ReadAt("out_total","value"));
            await p.Wait(Part(primary,"[data-cell-id=out_total] [data-input-pin=value]")+".matches(':focus')&&"+outChoice+".value==='local:counter'");
            await p.Click(Part(primary,"[data-output-back]"));await p.Wait(Argument("n")+".matches(':focus')");
            await Select(p,primary,"flow");
            That(Frames(directStore).Count==0&&host.Results==0,"Argument preview wrote pending selection");
            Console.WriteLine("ARGUMENT confirmed out_total/value maintained despite pending local:counter");
            await p.Click(In(outState+".reset"));await p.Wait(outChoice+".value==='input:n'");
            var invite=await host.ParticipantReply("invite shared ArgReader viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),invite["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");
            await reader.Open(graph);await reader.Wait(outState+".input.disabled&&"+outState+".saved.value.input==='n'");
            var readerFind=outState+".row.card.querySelector('[data-cell-find]')";
            var readerInput=Q("dialog.cell-find input");
            await reader.Click(readerFind);await reader.Fill(readerInput,"x + 42");
            await reader.Wait(Q("dialog.cell-find [data-find-count]")+".textContent==='0 / 0'");
            await reader.Fill(readerInput,"return x;");
            await reader.Wait(Q("dialog.cell-find p")+".innerText.includes('확정 본문')&&"+Q("[data-cell-id=seed].cell-find-match"));
            await reader.Eval("window.oldStep=document.querySelector('dialog.cell-find [data-find-next]');true");
            var limited=await host.ParticipantReply("invite shared ArgLimited scoped-viewer "+Id("Other"),true);
            await using(var scoped=await browser.NewPage(host.Url+"project/shared/")){
                await scoped.Fill(Q("#token"),limited["invitation"].S());await scoped.Click(Q("#join"));await scoped.Wait("connected");
                That((await ApiResult(scoped,"/project/shared/api/read",new{id=graph}))[0].I()==403,"Restricted user read inputs");
            }
            var author=await host.ParticipantReply("invite shared ArgEditor editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),author["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            await Select(p,primary,"inputs");await Reads(p,"out_total/value");
            await p.Eval(In("window.oldArgument=document.querySelector('[data-argument-cell=out_total]');true"));
            await BindingSave(peer,graph,outKey,new{local="counter"});
            await p.Wait(model+".info.revision===1&&!"+dialog+"&&"+In("!oldArgument.isConnected&&"+outState+".saved.value.local==='counter'"));
            await reader.Wait("!"+readerInput+"&&!"+Q(".cell-find-match")+"&&"+outState+".saved.value.local==='counter'");
            await reader.Eval("oldStep.click()");await reader.Wait("!"+Q(".cell-find-match"));
            await reader.Click(readerFind);await reader.Fill(readerInput,"Snapshot");await reader.Wait(Q(".cell-find-match"));
            await host.ParticipantReply("participant shared "+(await reader.Eval("chatParticipant")).S()+" revoke",true);
            await reader.Wait("!connected&&!"+readerInput+"&&!"+Q(".cell-find-match"));
            Console.WriteLine("FIND viewer confirmed body only, stale result dismissed, detached next inert, revoked reader cleared");
            await p.Eval(In("oldArgument.click()"));await p.Wait(Panel(primary,"inputs")+"&&!"+Part(primary,"[data-output-back]"));
            await Reads(p,"");await p.Click(outputClose);
            await p.Wait(input+".value==="+J(draft)+"&&"+Argument("n")+".matches(':focus')");
            That(Frames(directStore).Count==1&&host.Results==0,"Unexpected writes after argument change");Same(directRoot,directSnapshot);
            Console.WriteLine("ARGUMENT locked reader, scoped 403, peer r1 changed binding, stale action inert, no direct reads and unrelated draft retained");
        }
        await using(var host=await StartHome(directConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"inputs");await Reads(p,"");await p.Click(outputClose);
            await Select(p,primary,"flow");await p.Fill(input,draft);
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==1,"Wrong argument revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll")],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Contains("plain=8,3,3")&&proof.Out.Contains("again=8,3,3"),proof.Out+proof.Err);
            Same(directRoot,directSnapshot);That(Frames(directStore).Count==1,"Unexpected argument commit");
            Console.WriteLine("ARGUMENT restart r1, approved executable excludes body draft "+proof.Out.Trim());
        }
        string routeRoot=source+"-switch",routeStore=routeRoot+"-store",routeConfig=routeRoot+".json";
        await tools.Emit(routeRoot,"--emit-overlay-native-switch-fixture");
        // The two arms deliberately use the same captions and the same private ID.
        var file=Path.Combine(routeRoot,"alpha","graph.json");
        var tree=Parse(File.ReadAllText(file));
        foreach(var (arm,id) in new[]{("yes","left"),("no","right")})
        {
            var edges=tree["edges"]!.AsArray();
            edges.Single(edge=>edge!["from"].S()==arm)!["to"]=id;
            edges.Add(Parse(J(new{from=id,port="next",to="return:choose"})));
            tree["nodes"]!.AsArray().Add(Parse("""
                {"id":"GROUP","kind":"graph","intent":"Same group","branchOwner":"choose","control":"next",
                 "signature":{"args":[],"return":"void"},"arguments":{},"graph":{
                  "schema":1,"profile":"sync-acyclic-switch-v1","entry":"mark",
                  "locals":[{"id":"count","name":"Count","type":"int","initial":{"constant":0}}],
                  "nodes":[{"id":"mark","kind":"set","control":"next","intent":"Same action","local":"count",
                    "signature":{"args":[{"name":"value","type":"int"}],"return":"void"},"arguments":{"value":{"constant":1}}}],
                  "edges":[{"from":"mark","port":"next","to":"exit:return"}],"exits":{"return":null}}}
                """.Replace("GROUP",id)));
        }
        File.WriteAllText(file,tree.ToJsonString());
        // Same local IDs and labels on opposite arms, with a named output.
        // Only an explicit binding is a use, not a shared storage name.
        string usesRoot=source+"-uses",usesStore=usesRoot+"-store",usesConfig=usesRoot+".json";
        await tools.Emit(usesRoot,"--emit-overlay-native-switch-fixture");
        var usesTree=Parse(tree.ToJsonString());
        foreach(string side in new[]{"left","right"})
        {
            var nested=usesTree["nodes"]!.AsArray().Single(n=>n!["id"].S()==side)!["graph"]!;
            var act=nested["nodes"]![0]!;
            var sink=Parse(act.ToJsonString());sink["id"]="sink";
            nested["locals"]!.AsArray().Add(Parse(J(new{id="idle",name="Count",type="int",initial=new{constant=0}})));
            if(side=="right")nested["locals"]!.AsArray().Add(Parse(J(new{id="snapshot",name="Count",type="int",initial=new{constant=0}})));
            act["outputLocal"]=side=="left"?"count":"snapshot";
            act["arguments"]!["value"]=Parse(J(new{local="count"}));
            sink["arguments"]!["value"]=Parse(J(new{node="mark",output="stored"}));
            nested["nodes"]!.AsArray().Add(sink);
            nested["edges"]![0]!["to"]="sink";
            nested["edges"]!.AsArray().Add(Parse(J(new{from="sink",port="next",to="exit:return"})));
        }
        File.WriteAllText(Path.Combine(usesRoot,"alpha","graph.json"),usesTree.ToJsonString());
        var usesSnapshot=Snapshot(usesRoot);var (usesApproval,_)=await tools.Inspect(usesRoot,usesStore);
        File.WriteAllText(usesConfig,J(new{projects=new[]{new{id="shared",label="Named uses",root=usesRoot,store=usesStore,projectFile=Path.Combine(usesRoot,"project.cproj"),approval=usesApproval,collaborationOwnerHash=hash}}}));
        await using(var host=await StartHome(usesConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);
            var keep=In(Field(graph,"node:after")+".input");
            const string bodyDraft="Console.WriteLine(\"kept-input\"); return;";
            await p.Fill(keep,bodyDraft);await p.Eval(keep+".setSelectionRange(3,9)");
            await p.Click(E("#desk-zoom"));await p.Click(E("[data-zoom-preset='75']"));await p.Click(E("#desk-zoom"));
            await p.Wait(In("deskCamera.scale()===0.75"));
            foreach(var (side,branch) in new[]{("left","yes"),("right","no")})
            {
                var pin=Part(primary,"[data-cell-id='"+side+"/mark'] [data-output-pin=stored]");
                var tab=Part(primary,"[data-branch-port='case:"+branch+"']");
                if((await p.Eval("!!"+tab))!.GetValue<bool>())await p.Click(tab);
                var jump=JumpLocal(side+"/mark");
                await p.Wait(jump+"?.dataset.localIdentity==="+J(side+"/count"));
                await p.Eval(jump+".scrollIntoView({block:'center',inline:'nearest'})");
                await p.Eval(keep+".focus({preventScroll:true})");await p.Eval(keep+".setSelectionRange(3,9,'backward')");
                var point=In("JSON.stringify([deskCamera.origin(),"+Row(graph)+".body.scrollLeft,"+Row(graph)+".body.scrollTop])");
                var baseline=(await p.Eval(point)).S();
                await p.ProjectPointer(jump,jump);
                await p.Wait(Local(side+"/count")+".matches(':focus')&&"+BackLocal()+".dataset.localReturn==="+J(side+"/mark"));
                await Locals(p,side+"/count",3);
                await p.Click(Use("write",side+"/sink"));await p.Wait(Part(primary,"[data-cell-select='"+side+"/sink']")+".matches(':focus')");
                await p.Click(Part(primary,"[data-output-back]"));await p.Wait(Local(side+"/count")+".matches(':focus')");
                await p.Click(BackLocal());
                await p.Wait(Body(primary)+".dataset.functionPage==='flow'&&"+keep+".matches(':focus')&&"+keep+".selectionStart===3&&"+keep+".selectionEnd===9&&"+keep+".selectionDirection==='backward'");
                await p.Wait(Part(primary,"[data-cell-id='"+side+"/mark']")+".dataset.selected==='true'&&"+keep+".value==="+J(bodyDraft));
                That((await p.Eval(point)).S()==baseline,"Declaration camera or scroll changed "+baseline+" vs "+await p.Eval(point));
                Console.WriteLine("DECLARE pointer "+side+"/mark -> "+side+"/count -> sink -> mark, 75%, origin "+baseline+", backward 3..9");
                await p.Wait(pin);await p.Eval(pin+".scrollIntoView({block:'center'})");
                await p.Click(pin);await p.Click(E("#window-popup [data-input-uses]"));
                var target=E("[data-input-consumer='"+side+"/sink'][data-consumer-port=value]");
                await p.Wait(target+"&&"+In("document.querySelectorAll('[data-input-consumer]').length===1"));
                var camera=In("JSON.stringify([deskCamera.origin(),"+Row(graph)+".body.scrollLeft,"+Row(graph)+".body.scrollTop])");
                var before=(await p.Eval(camera)).S();
                await p.Click(target);
                await p.Wait(Part(primary,"[data-cell-id='"+side+"/sink'] [data-input-pin=value]")+".matches(':focus')");
                await p.Click(Part(primary,"[data-output-back]"));
                await p.Wait(pin+".matches(':focus')&&"+Part(primary,"[data-cell-id='"+side+"/mark']")+".dataset.selected==='true'");
                That((await p.Eval(camera)).S()==before,"Camera differed "+before+" "+await p.Eval(camera));
                var from=Part(primary,"[data-cell-id='"+side+"/sink'] [data-source-of=value]");
                await p.Wait("!"+Part(primary,"[data-cell-id='"+side+"/mark'] [data-source-of=value]"));
                await p.Eval(from+".scrollIntoView({block:'center'})");
                before=(await p.Eval(camera)).S();await p.Click(from);
                var dest=E("[data-input-producer='"+side+"/mark'][data-producer-port=stored]");
                await p.Wait(dest+"&&"+In("document.querySelectorAll('[data-input-producer]').length===1"));
                await p.Click(dest);
                await p.Wait(pin+".matches(':focus')&&"+Part(primary,"[data-cell-id='"+side+"/mark']")+".dataset.selected==='true'");
                await p.Click(Part(primary,"[data-output-back]"));
                await p.Wait(Part(primary,"[data-cell-id='"+side+"/sink'] [data-input-pin=value]")+".matches(':focus')&&"+Part(primary,"[data-cell-id='"+side+"/sink']")+".dataset.selected==='true'");
                That((await p.Eval(camera)).S()==before,"Input camera differed "+before+" "+await p.Eval(camera));
                await p.Wait(keep+".value==="+J(bodyDraft)+"&&"+keep+".selectionStart===3&&"+keep+".selectionEnd===9");
            }
            // The pin round trip finishes on the right arm. Open the left
            // arm explicitly before using its collapse control.
            var leftTab=Part(primary,"[data-branch-port='case:yes']");
            await p.Click(leftTab);
            await p.Click(Part(primary,"[data-cell-select=after]"));
            await p.Click(Part(primary,"[data-cell-collapse=left]"));
            // At 75% the DOM scroll position is quantized to device pixels.
            // Compare the actual nonzero offsets before and after each visit.
            await p.Eval(Body(primary)+".scrollTop=151");
            var scroll=In(Row(graph)+".body.scrollTop");var flowTop=await p.Eval(scroll);
            await Select(p,primary,"locals");
            await p.Eval(Body(primary)+".style.maxHeight='146px'");await p.Eval(Body(primary)+".scrollTop=54");
            var position=In("JSON.stringify([deskCamera.origin(),"+Row(graph)+".body.scrollLeft,"+Row(graph)+".body.scrollTop])");
            var prior=(await p.Eval(position)).S();
            Console.WriteLine("LOCAL offsets "+flowTop+" "+prior+" "+await p.Eval(Panel(primary,"locals")+".innerText"));
            That((await p.Eval("Math.abs("+scroll+"-54)<1&&Math.abs("+flowTop+"-151)<1"))!.GetValue<bool>(),"Nonzero initial scroll unavailable");
            foreach(string side in new[]{"left","right"}){
                await Locals(p,side+"/idle",0);await p.Wait(dialog+".innerText.includes('없습니다')");await p.Click(outputClose);
                foreach(string kind in new[]{"write","read"}){
                    await Locals(p,side+"/count",3);
                    await p.Wait(Use("write",side+"/mark")+"&&"+Use("write",side+"/sink")+"&&"+Use("read",side+"/mark")+".dataset.localPort==='value'");
                    await p.Click(Use(kind,side+(kind=="write"?"/sink":"/mark")));
                    string wanted=kind=="write"?"[data-cell-select='"+side+"/sink']":"[data-cell-id='"+side+"/mark'] [data-input-pin=value]";
                    await p.Wait(Part(primary,wanted)+".matches(':focus')&&"+Body(primary)+".dataset.functionPage==='flow'");
                    await p.Click(Part(primary,"[data-output-back]"));
                    await p.Wait(Local(side+"/count")+".matches(':focus')&&"+Part(primary,"[data-cell-id=after]")+".dataset.selected==='true'&&"+Part(primary,"[data-cell-id=left]")+".dataset.collapsed==='true'");
                    await p.Wait(leftTab+".getAttribute('aria-selected')==='true'");
                    That((await p.Eval(position)).S()==prior,"Local camera or scroll changed");
                    Console.WriteLine("LOCAL return "+side+" "+kind);
                    await p.Wait(keep+".value==="+J(bodyDraft)+"&&"+keep+".selectionStart===3&&"+keep+".selectionEnd===9");
                }
            }
            await Locals(p,"right/snapshot",1);await p.Click(Use("stored","right/mark"));
            await p.Wait(Part(primary,"[data-cell-select='right/mark']")+".matches(':focus')");
            await p.Click(Part(primary,"[data-output-back]"));await p.Wait(Local("right/snapshot")+".matches(':focus')");
            await p.Eval(Body(primary)+".style.maxHeight=''");await Select(p,primary,"flow");await p.Wait(scroll+"==="+flowTop);
            Console.WriteLine("LOCAL same IDs and names across left/right, two writes and one read each, unused and separate outputLocal, stored pin excluded, 75% camera, exact measured offsets, fold and caret 3..9");
            That(Frames(usesStore).Count==0&&host.Results==0,"Input uses changed project");
            Same(usesRoot,usesSnapshot);
            Console.WriteLine("SOURCE left and right sink/value to exact mark/stored and back, 75% origin, panel offsets and selection retained");
            Console.WriteLine("USES named stored, identical left and right mark/sink IDs, exact input, 75% origin and scroll, unrelated draft selection 3..9, no journal or Build");
        }
        // Both arms have their own condition with exactly the same local ID.
        var foldRoot=source+"-fold";var foldStore=foldRoot+"-store";var foldConfig=foldRoot+".json";
        await tools.Emit(foldRoot,"--emit-overlay-native-switch-fixture");
        var foldTree=Parse(usesTree.ToJsonString());
        foreach(string side in new[]{"left","right"})
        {
            var nested=foldTree["nodes"]!.AsArray().Single(n=>n!["id"].S()==side)!["graph"]!;
            nested["entry"]="condition";
            nested["nodes"]!.AsArray().Add(Parse("""
                {"id":"condition","kind":"graph","control":"branch","intent":"Same condition","arguments":{},
                 "signature":{"args":[],"return":"bool"},"graph":{"schema":1,"profile":"sync-acyclic-switch-v1",
                 "entry":"exit:return","nodes":[],"edges":[],"exits":{"return":{"constant":true}}}}
                """));
            var alt=Parse(nested["nodes"]![1]!.ToJsonString());
            alt["id"]="alt";alt["intent"]="Other arm";alt["arguments"]!["value"]=Parse(J(new{constant=1}));
            nested["nodes"]!.AsArray().Add(alt);
            foreach(var (from,port,to) in new[]{("condition","true","mark"),("condition","false","alt"),("alt","next","exit:return")})
                nested["edges"]!.AsArray().Add(Parse(J(new{from,port,to})));
        }
        File.WriteAllText(Path.Combine(foldRoot,"alpha","graph.json"),foldTree.ToJsonString());
        var foldSnapshot=Snapshot(foldRoot);var (foldApproval,_)=await tools.Inspect(foldRoot,foldStore);
        File.WriteAllText(foldConfig,J(new{projects=new[]{new{id="shared",label="Nested",root=foldRoot,store=foldStore,projectFile=Path.Combine(foldRoot,"project.cproj"),approval=foldApproval,collaborationOwnerHash=hash}}}));
        string Fold(string key)=>Part(primary,"[data-branch-collapse='"+key+"']");
        string Closed(string key)=>Fold(key)+".getAttribute('aria-expanded')==='false'";
        string Arm(string scope,string port)=>Part(primary,"[data-branch-scope='"+scope+"'] [data-branch-port='"+port+"']");
        string Active(string scope,string port)=>Arm(scope,port)+".getAttribute('aria-selected')==='true'";
        await using(var host=await StartHome(foldConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);
            await p.ProjectPointer(Browse(graph),E("#workspace-surface"));
            var twin=Part(mirror,"[data-branch-collapse=choose]");
            await p.Wait(twin);
            var keep=In(Field(graph,"node:after")+".input");
            const string bodyDraft="return; // branch-draft";
            await p.Fill(keep,bodyDraft);
            await p.Click(E("#desk-zoom"));await p.Click(E("[data-zoom-preset='75']"));await p.Click(E("#desk-zoom"));
            await p.Wait(In("deskCamera.scale()===0.75"));
            foreach(var (side,port) in new[]{("left","case:yes"),("right","case:no")})
            {
                await p.Click(Arm("$root",port));
                await p.Click(Toggle(primary,side+"/mark"));
                await p.Click(Arm(side,"false"));
                await p.Click(Toggle(primary,side+"/alt"));
                await p.Click(Fold(side+"/condition"));
                await p.Wait(Closed(side+"/condition")+"&&"+Active(side,"false")+"&&!"+Part(primary,"[data-cell-id='"+side+"/alt']")+".offsetParent");
            }
            await p.Click(Part(primary,"[data-cell-select=after]"));
            await p.Eval(Fold("choose")+".scrollIntoView({block:'center',container:'nearest'})");
            var y=Fold("choose")+".getBoundingClientRect().top";
            var before=await p.Eval(y);
            await p.Click(Fold("choose"));
            var allClosed=Closed("choose")+"&&"+Closed("left/condition")+"&&"+Closed("right/condition")+"&&"+Active("$root","case:no");
            await p.Wait(allClosed+"&&"+keep+".offsetParent&&"+twin+".getAttribute('aria-expanded')==='true'&&"+Part(mirror,"[data-cell-id='left/mark']")+".offsetParent");
            That((await p.Eval("Math.abs("+y+"-"+before+")<1.1"))!.GetValue<bool>(),"Fold header moved "+before+" to "+await p.Eval(y));
            Console.WriteLine("FOLD 75% header "+before+" -> "+await p.Eval(y)+", two nested false tabs, independent second placement and visible continuation");
            await p.Eval(keep+".focus({preventScroll:true})");await p.Eval(keep+".setSelectionRange(3,9)");
            var top=Body(primary)+".scrollTop";
            foreach(var origin in new[]{"heading","input"})
            {
                if(origin=="input"){
                    await p.Eval(keep+".scrollIntoView({block:'center',container:'nearest'})");
                    await p.Eval("new Promise(ok=>requestAnimationFrame(()=>requestAnimationFrame(()=>ok(true))))");
                }
                var oldTop=await p.Eval(top);
                string FoldStatus()=>"JSON.stringify(["+allClosed+","+keep+".matches(':focus'),"+keep+".selectionStart,"+keep+".selectionEnd,"+top+"])";
                Console.WriteLine("FOLD original [closed, focus, start, end, top] "+await p.Eval(FoldStatus()));
                await p.KeyPress("f","KeyF",70,2);await p.Wait(query+"?.matches(':focus')");
                await Locate(p,"Other arm","1 / 2");
                await p.Wait(Hit(primary,"left/alt")+".offsetParent&&"+Closed("right/condition")+"&&"+Toggle(primary,"left/alt")+".getAttribute('aria-expanded')==='true'&&"+Folded(primary,"right/alt"));
                await p.Click(E("dialog.cell-find [data-find-next]"));
                await p.Wait(Hit(primary,"right/alt")+".offsetParent&&"+Closed("left/condition")+"&&"+Toggle(primary,"right/alt")+".getAttribute('aria-expanded')==='true'&&"+Folded(primary,"left/alt"));
                await p.Click(E("dialog.cell-find [data-find-back]"));
                Console.WriteLine("FOLD returned [closed, focus, start, end, top] "+await p.Eval(FoldStatus()));
                await p.Wait(allClosed+"&&"+keep+".matches(':focus')&&"+keep+".selectionStart===3&&"+keep+".selectionEnd===9&&Math.abs("+top+"-"+oldTop+")<1");
                Console.WriteLine("FOLD search left/alt -> right/alt, only active ancestry revealed, return focus 3..9, scroll "+oldTop);
            }
            await Select(p,primary,"locals");await Locals(p,"left/count",4);
            await p.Click(Use("read","left/mark"));
            await p.Wait(Part(primary,"[data-cell-id='left/mark'] [data-input-pin=value]")+".matches(':focus')&&"+Closed("right/condition"));
            await p.Click(Part(primary,"[data-output-back]"));
            await p.Wait(Local("left/count")+".matches(':focus')&&"+allClosed);
            await p.Wait(Folded(primary,"left/mark")+"&&"+Folded(primary,"right/mark")+"&&"+Folded(primary,"left/alt")+"&&"+Folded(primary,"right/alt"));
            Console.WriteLine("CELL equal labels and IDs on two arms, four leaf folds and three branch folds restored after search and pin jump");
            await Select(p,primary,"flow");
            await p.Wait(Part(primary,"[data-cell-id=after]")+".dataset.selected==='true'&&"+allClosed);
            await p.Click(Arm("$root","case:no"));await p.Click(Fold("right/condition"));
            await p.Wait(Active("right","false")+"&&"+Part(primary,"[data-cell-id='right/alt']")+".offsetParent&&"+Closed("left/condition")+"&&"+keep+".value==="+J(bodyDraft));
            await p.Click(Fold("right/condition"));await p.Click(Fold("choose"));
            await p.Wait(allClosed+"&&"+In("!closeNeedsWarning()"));
            await p.Navigate(host.Url);await Enter(host,p);
            await p.Wait(Fold("choose")+"&&"+twin+"&&"+allClosed+"&&"+twin+".getAttribute('aria-expanded')==='true'&&"+keep+".value==="+J(bodyDraft));
            Console.WriteLine("FOLD Home reload restores three folds, independent second placement and private draft");
            Same(foldRoot,foldSnapshot);That(Frames(foldStore).Count==0&&host.Results==0,"Fold changed project or built");
            Console.WriteLine("FOLD local read -> exact input pin -> tab restores three folds, active tab click reopens, draft intact, journal and Build zero");
        }
        var snapshot=Snapshot(routeRoot);var (routeApproval,_)=await tools.Inspect(routeRoot,routeStore);
        const string edgeName="$route:choose:case:yes";
        string edge=Field(graph,edgeName),route=In(edge+".input");
        string routeLink=Part(primary,"[data-logic-route='"+edgeName+"']");
        string recheck=Part(primary,"[data-logic-recheck]");
        async Task ConfirmRoute(Page p,string target,int rev)
        {
            await p.Wait(model+".info.revision==="+rev+"&&"+In(edge+".saved.value==="+J(target)+"&&!"+edge+".pending&&!"+edge+".dirty"));
            That(Frames(routeStore).Count==rev,"Expected a single route transaction "+rev);
        }
        File.WriteAllText(routeConfig,J(new{projects=new[]{new{id="shared",label="Switch",root=routeRoot,store=routeStore,projectFile=Path.Combine(routeRoot,"project.cproj"),approval=routeApproval,collaborationOwnerHash=hash}}}));
        await using(var host=await StartHome(routeConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,second);
            var elsewhere=In(Field(second,"node:after")+".input");
            await p.Fill(elsewhere,"return 7654321;");
            await Find(p,graph);
            await p.Click(Part(primary,"[data-cell-collapse=left]"));
            await p.Click(FindButton(primary));await Locate(p,"7654321","0 / 0");
            await Locate(p,"same action","1 / 2");
            await p.Wait(Hit(primary,"left/mark")+"&&"+Part(primary,"[data-cell-id=left]")+".dataset.collapsed==='false'");
            await p.Wait("(()=>{const cell="+Hit(primary,"left/mark")+".querySelector('.blueprint-cell-title').getBoundingClientRect(),pane="+Body(primary)+".getBoundingClientRect();return cell.top>=pane.top&&cell.top<pane.bottom})()");
            await p.KeyPress("Enter","Enter",13);
            await p.Wait(Hit(primary,"right/mark")+"&&"+matchCount+".textContent==='2 / 2'&&"+Part(primary,"[data-branch-port='case:no']")+".getAttribute('aria-selected')==='true'");
            await p.KeyPress("Enter","Enter",13,8);await p.Wait(Hit(primary,"left/mark"));
            await p.Click(E("dialog.cell-find [data-find-prev]"));await p.Wait(Hit(primary,"right/mark"));
            await p.Click(E("dialog.cell-find [data-find-next]"));await p.Wait(Hit(primary,"left/mark"));
            await p.KeyPress("Escape","Escape",27);
            await p.Wait("!"+query+"&&"+Part(primary,"[data-cell-select='left/mark']")+".matches(':focus')&&"+elsewhere+".value==='return 7654321;'");
            That(Frames(routeStore).Count==0&&host.Results==0,"Function search affected storage");
            Console.WriteLine("FIND left/mark and right/mark, no parent duplicates, reveal folded arm, Enter, Shift+Enter and button wrap, other function draft isolated");
            await p.Click(In(Field(second,"node:after")+".reset"));
            await p.Click(Part(primary,"[data-cell-collapse=left]"));
            await Outline(p,primary);
            await p.Wait(In("[...document.querySelectorAll('[data-logic-step]')].map(e=>e.dataset.logicStep).join(',')==='choose,yes,left,left/mark,no,right,right/mark,after'"));
            await p.Click(E("[data-logic-close]"));
            await p.Fill(route,"return:choose");await Outline(p,primary);
            await p.Wait("!"+Step("yes")+"&&"+Step("no")+"&&"+Step("after")+"&&"+dialog+".textContent.includes('return:choose')");
            await p.Click(E("[data-logic-cell=no]"));await p.Wait(route+".value==='return:choose'&&"+In(Field(graph,"$route:choose:case:yes")+".saved.value==='yes'"));
            That(Frames(routeStore).Count==0&&host.Results==0,"Route preview saved");Same(routeRoot,snapshot);
            Console.WriteLine("LOGIC switch draft skips only the chosen branch, shows continuation, preserved committed route without saving or building");
            string privateInput=In(Field(graph,"node:no")+".input");
            const string keep="Console.WriteLine(\"private-other\"); return;";
            await p.Fill(privateInput,keep);
            await p.Click(Arm("$root","case:yes"));await p.Click(Toggle(primary,"yes"));
            await p.Click(Arm("$root","case:no"));
            await p.Click(Fold("choose"));await p.Wait(Closed("choose"));
            await InspectPaths(p,primary);await p.Click(Issue("yes"));
            await p.Wait(Part(primary,"[data-cell-select=yes]")+".matches(':focus')&&"+Toggle(primary,"yes")+".getAttribute('aria-expanded')==='true'");
            await p.Click(Part(primary,"[data-logic-back]"));
            await p.Wait(Closed("choose")+"&&"+Folded(primary,"yes")+"&&"+Active("$root","case:no"));
            Console.WriteLine("CELL diagnostic yes restores both code fold and parent branch");
            await InspectPaths(p,primary);await p.Click(Issue("left/mark"));
            await p.Wait(Part(primary,"[data-cell-select='left/mark']")+".matches(':focus')");
            await p.Click(Part(primary,"[data-logic-back]"));
            await p.Wait(Closed("choose")+"&&"+Active("$root","case:no")+"&&"+privateInput+".value==="+J(keep));
            Console.WriteLine("FOLD inspection left/mark and return to folded case:no with unrelated draft");
            await InspectPaths(p,primary);
            Console.WriteLine("CHECK inspection "+await p.Eval(dialog+".innerText")+" offset="+await p.Eval(Step("no")+".querySelector('pre')?.offsetParent===null"));
            await p.Wait(In("[...document.querySelectorAll('[data-logic-issue]')].map(e=>e.dataset.logicIssue).sort().join(',')==='left,left/mark,yes'&&!document.querySelector('[data-logic-step=no] details').open&&!document.querySelector('[data-logic-preview]').innerText.includes('private-other')"));
            await p.Click(E("[data-logic-step=no] summary"));await p.Wait(Step("no")+".innerText.includes('private-other')");
            await p.Click(Issue("left/mark"));
            await p.Wait(Part(primary,"[data-cell-select='left/mark']")+".matches(':focus')&&"+Part(primary,"[data-branch-port='case:yes']")+".getAttribute('aria-selected')==='true'&&"+Part(primary,"[data-cell-id=left]")+".dataset.collapsed==='false'");
            await p.Click(recheck);await p.Wait(Issue("yes"));await p.Click(Issue("yes"));
            await p.Wait(Part(primary,"[data-cell-select=yes]")+".matches(':focus')");
            Console.WriteLine("CHECK route controls "+await p.Eval(In("[...document.querySelectorAll('[data-logic-route]')].map(e=>e.dataset.logicRoute)")));
            await p.Click(routeLink);await p.Wait(route+".matches(':focus')&&"+route+".value==='return:choose'");
            await p.Fill(route,"yes");await p.Click(recheck);
            await p.Wait(E("[data-logic-status]")+"?.dataset.logicStatus==='0'&&"+Step("left/mark")+"&&"+Step("right/mark")+"&&!"+Issue("yes"));
            await p.KeyPress("Escape","Escape",27,0);
            await p.Wait("!"+dialog+"&&"+route+".matches(':focus')&&"+privateInput+".value==="+J(keep));
            That(Frames(routeStore).Count==0&&host.Results==0,"Inspection changed revision or ran code");
            await p.Wait("!"+Part(primary,"[data-branch-follow],[data-branch-compose]"));
            await p.Wait("!"+Part(primary,"[data-csharp-cell='left/mark'],[data-csharp-cell='right/mark']"));
            Console.WriteLine("PAIR nested left/mark and right/mark never gain helper fields");
            Console.WriteLine("BRANCH nested left/mark and right/mark not public return declarations");
            Console.WriteLine("CHECK left/mark and right/mark, folded branch revealed, guarded route focus, private correction, 3 to 0, Escape, no journal or build");
            var view=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");
            await reader.Open(graph);await reader.Wait(edge+"?.input.disabled");
            string readerCheck=edge+".row.card.querySelector('[data-logic-check]')";
            await reader.Click(readerCheck);
            await reader.Wait("document.querySelector('[data-logic-status]')?.dataset.logicStatus==='0'&&!document.querySelector('[data-logic-preview]').textContent.includes('private-other')");
            await p.Fill(route,"return:choose");await p.Click(In(edge+".save"));await ConfirmRoute(p,"return:choose",1);
            await reader.Wait("!document.querySelector('[data-logic-preview]')&&"+edge+".saved.value==='return:choose'");
            await reader.Click(readerCheck);await reader.Click(Q("[data-logic-issue=yes]"));
            await reader.Wait("document.querySelector('[data-cell-select=yes]').matches(':focus')&&!document.querySelector('[data-logic-route]')&&"+edge+".input.disabled");
            await p.Wait(privateInput+".value==="+J(keep));
            Console.WriteLine("CHECK viewer confirmed only, stale snapshot dismissed on r1, warning inspection without route writes, owner draft kept");
            await InspectPaths(p,primary);await p.Click(Issue("yes"));await p.Click(routeLink);
            await p.Fill(route,"yes");await p.Click(recheck);await p.Wait(E("[data-logic-status]")+"?.dataset.logicStatus==='0'");
            await p.Click(E("[data-logic-close]"));await p.Wait(route+".matches(':focus')");
            await p.Click(In(edge+".save"));await ConfirmRoute(p,"yes",2);
            await p.Wait(privateInput+".value==="+J(keep));
            That(host.Results==0,"Explicit route changes built code");Same(routeRoot,snapshot);
            Console.WriteLine("CHECK saved correction r2, no automatic build, private body still intact");
        }
        await using(var host=await StartHome(routeConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await ConfirmRoute(p,"yes",2);
            await p.Click(In(edge+".dataUndo"));await ConfirmRoute(p,"return:choose",3);
            await InspectPaths(p,primary);await p.Wait(Issue("left/mark")+"&&!"+Issue("right/mark"));
            await p.Click(E("[data-logic-close]"));await p.Fill(route,"yes");await p.Click(In(edge+".save"));await ConfirmRoute(p,"yes",4);
            await InspectPaths(p,primary);await p.Wait(E("[data-logic-status]")+"?.dataset.logicStatus==='0'");await p.Click(E("[data-logic-close]"));
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==4,"Wrong correction revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll")],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Contains("switch-yes")&&proof.Out.Contains("switch-after")&&!proof.Out.Contains("switch-no")&&!proof.Out.Contains("private-other"),proof.Out+proof.Err);
            Same(routeRoot,snapshot);That(Frames(routeStore).Count==4,"Unexpected switch save");
            Console.WriteLine("CHECK restart r2, grouped Undo r3, repaired and approved r4 "+proof.Out.Trim());
        }
        // Keep the ordinary return, bypass only the named out parameter.
        string outRoot=source+"-total",outStore=outRoot+"-store",outConfig=outRoot+".json";
        await tools.Emit(outRoot,"--emit-overlay-plain-io-fixture");
        string totalFile=Path.Combine(outRoot,"alpha","graph.json");
        var totalTree=Parse(File.ReadAllText(totalFile));
        totalTree["profile"]="sync-acyclic-switch-v1";
        totalTree["edges"]!.AsArray().Single(e=>e!["from"].S()=="assign")!["to"]="exit:return";
        File.WriteAllText(totalFile,totalTree.ToJsonString());
        var totalSnapshot=Snapshot(outRoot);var (totalApproval,_)=await tools.Inspect(outRoot,outStore);
        File.WriteAllText(outConfig,J(new{projects=new[]{new{id="shared",label="Named output",root=outRoot,store=outStore,projectFile=Path.Combine(outRoot,"project.cproj"),approval=totalApproval,collaborationOwnerHash=hash}}}));
        await using(var host=await StartHome(outConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Outputs(p,outputCheck);
            const string totalEdge="$route:assign:next";string control=Field(graph,totalEdge);
            await p.Wait(E("[data-output-missing=total]")+"?.dataset.some==='false'&&!"+RootIssue()+"&&"+E("[data-output-step=assign]"));
            await p.Click(E("[data-output-export=out_total]"));
            await p.Wait(Part(primary,"[data-cell-select=out_total]")+".matches(':focus')");
            await Outputs(p,outputAgain);await p.Click(E("[data-output-route='"+totalEdge+"']"));
            await p.Wait(In(control+".input.matches(':focus')&&"+control+".input.value==='exit:return'"));
            await p.Fill(In(control+".input"),"out_total");
            That(Frames(outStore).Count==0&&host.Results==0,"Named output auto-saved");
            await p.Click(In(control+".save"));await p.Wait(model+".info.revision===1&&"+In(control+".saved.value==='out_total'&&!"+control+".pending"));
            await Outputs(p,outputAgain);await p.Wait("!"+E("[data-output-missing]")+"&&"+E("[data-output-name=total]"));
            await p.Click(outputClose);
            That(Frames(outStore).Count==1&&host.Results==0,"Named output save count");Same(outRoot,totalSnapshot);
            Console.WriteLine("OUTPUT out total missing independently of return, exact assign:next and out_total, explicit r1 resolves");
        }
        // A separate admitted fixture, with a partial root return at a join and
        // a private warning. The two private scopes reuse mark and give.
        string outputRoot=source+"-outputs",outputStore=outputRoot+"-store",outputConfig=outputRoot+".json";
        await tools.Emit(outputRoot,"--emit-overlay-native-switch-fixture");
        var nodes=tree["nodes"]!.AsArray();var routes=tree["edges"]!.AsArray();
        tree["exits"]!["return"]=null;
        routes.Single(e=>e!["port"].S()=="case:yes")!["to"]="return:choose";
        routes.Add(Parse(J(new{from="choose",port="default",to="no"})));
        foreach(var id in new[]{"left","right"})
        {
            var group=nodes.Single(n=>n!["id"].S()==id)!;
            group["signature"]!["return"]="int";
            var inner=group["graph"]!;
            var give=Parse("""
              {"id":"give","kind":"export","control":"next","intent":"Same output","output":"return",
               "signature":{"args":[{"name":"value","type":"int"}],"return":"void"},"arguments":{"value":{"constant":31}}}
              """);
            inner["nodes"]!.AsArray().Add(give.DeepClone());
            if(id=="left")inner["edges"]![0]!["to"]="give";
            inner["edges"]!.AsArray().Add(Parse(J(new{from="give",port="next",to="exit:return"})));
            give["id"]=id+"Give";give["branchOwner"]="choose";nodes.Add(give);
            routes.Single(e=>e!["from"].S()==id)!["to"]=id+"Give";
            routes.Add(Parse(J(new{from=id+"Give",port="next",to="return:choose"})));
        }
        File.WriteAllText(Path.Combine(outputRoot,"alpha","graph.json"),tree.ToJsonString());
        var outputSnapshot=Snapshot(outputRoot);var (outputApproval,_)=await tools.Inspect(outputRoot,outputStore);
        File.WriteAllText(outputConfig,J(new{projects=new[]{new{id="shared",label="Outputs",root=outputRoot,store=outputStore,projectFile=Path.Combine(outputRoot,"project.cproj"),approval=outputApproval,collaborationOwnerHash=hash}}}));
        async Task OutputSaved(Page page,int n,string expected)
        {
            await page.Wait(model+".info.revision==="+n+"&&"+In(edge+".saved.value==="+J(expected)+"&&!"+edge+".pending&&!"+edge+".dirty"));
            That(Frames(outputStore).Count==n,"Wrong number of output route saves");
        }
        string outputRoute=E("[data-output-route='"+edgeName+"']");
        string missingPrivate=E("[data-output-scope=right] [data-output-missing=return]");
        await using(var host=await StartHome(outputConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);
            string otherInput=In(Field(graph,"node:after")+".input");
            const string keepOutput="Console.WriteLine(\"other-private\"); return;";
            await p.Fill(otherInput,keepOutput);await p.Click(Part(primary,"[data-cell-select=after]"));
            await p.Click(Part(primary,"[data-cell-collapse=right]"));
            await p.Eval(otherInput+".focus()");await p.Eval(Body(primary)+".scrollTop=143");
            await Outputs(p,outputCheck);
            Console.WriteLine("OUTPUT sample "+await p.Eval(dialog+".innerText"));
            await p.Wait(RootIssue()+"?.dataset.some==='true'&&"+missingPrivate+"?.dataset.some==='false'&&!"+E("[data-output-scope=left] [data-output-missing]"));
            await p.Wait(In("document.querySelector('[data-output-scope=\"\"] [data-output-missing]')?.innerText.includes('case:yes')&&!document.querySelector('[data-output-scope=\"\"] [data-output-missing]')?.innerText.includes('case:no')"));
            await p.Click(E("[data-output-step='right/mark']"));
            await p.Wait(Part(primary,"[data-cell-select='right/mark']")+".matches(':focus')&&"+Part(primary,"[data-cell-id=right]")+".dataset.collapsed==='false'");
            await Outputs(p,outputAgain);await p.Click(E("[data-output-export='right/give']"));
            await p.Wait(Part(primary,"[data-cell-select='right/give']")+".matches(':focus')&&"+Part(primary,"[data-cell-id='left/give']")+".dataset.selected==='false'");
            await p.Click(Part(primary,"[data-output-back]"));
            await p.Wait(otherInput+".matches(':focus')&&"+Body(primary)+".scrollTop===143&&"+Part(primary,"[data-cell-id=after]")+".dataset.selected==='true'&&"+Part(primary,"[data-cell-id=right]")+".dataset.collapsed==='true'");
            That(Frames(outputStore).Count==0&&host.Results==0,"Navigation changed output state");
            Console.WriteLine("OUTPUT partial case:yes, private right/mark only, exact right/give, origin focus + scroll 143 and fold restored");
            var invitation=await host.ParticipantReply("invite shared Viewer viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),invitation["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");
            await reader.Open(graph);await reader.Wait(edge+"?.input.disabled");
            var readCheck=edge+".row.card.querySelector('[data-output-check]')";
            await reader.Click(readCheck);await reader.Wait("document.querySelector('[data-output-scope=\"\"] [data-output-missing]')&&!document.querySelector('[data-output-route]')");
            That((await ApiResult(reader,"/project/shared/api/preview?outputs=1&sites=1",new{id=graph}))[0].I()==200,"Read-only inspection refused");
            var limited=await host.ParticipantReply("invite shared Restricted scoped-viewer "+Id("Other"),true);
            await using(var scoped=await browser.NewPage(host.Url+"project/shared/"))
            {
                await scoped.Fill(Q("#token"),limited["invitation"].S());await scoped.Click(Q("#join"));await scoped.Wait("connected");
                That((await ApiResult(scoped,"/project/shared/api/preview?outputs=1",new{id=graph}))[0].I()==403,"Scoped participant read other outputs");
                That((await ApiResult(scoped,"/project/shared/api/preview?outputs=1&sites=1",new{id=graph}))[0].I()==403,"Scoped participant read other sites");
            }
            await Outputs(p,outputCheck);await p.Click(outputRoute);await p.Wait(route+".matches(':focus')&&"+route+".value==='return:choose'");
            await p.Fill(route,"yes");await Outputs(p,outputAgain);
            await p.Wait(RootIssue()+"&&"+dialog+".textContent.includes('초안 제외')");
            await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+dialog+"&&"+route+".matches(':focus')&&"+route+".value==='yes'");
            await Select(p,primary,"outputs");await Outputs(p,Sites("return"));
            Console.WriteLine("SITES before repair "+await p.Eval(dialog+".innerText"));
            await p.Wait(RootIssue()+".textContent.includes('case:yes')&&!"+missingPrivate+"&&!"+outputRoute+
                "&&"+In("document.querySelectorAll('[data-output-export]').length===2&&!document.querySelector('[data-output-step]')"));
            await p.Wait("!"+Part(primary,"[data-export-declaration]"));
            await p.Wait(Export("leftGive")+".parentElement.dataset.sitePath==='시작점에서 닿지 않음'&&"+
                Export("rightGive")+".parentElement.dataset.sitePath.includes('case:no')&&"+Export("rightGive")+".parentElement.dataset.sitePath.includes('default')");
            await p.Click(outputClose);await p.Wait(Sites("return")+".matches(':focus')");
            await Select(p,primary,"flow");await p.Wait(route+".value==='yes'&&"+In(edge+".dirty"));
            That(Frames(outputStore).Count==0&&host.Results==0,"Inspection applied draft");
            await p.Click(In(edge+".save"));await OutputSaved(p,1,"yes");
            await reader.Wait("!document.querySelector('[data-logic-preview]')&&"+edge+".saved.value==='yes'");
            await Outputs(p,outputAgain);await p.Wait("!"+RootIssue()+"&&"+missingPrivate);
            await p.Click(outputClose);await p.Wait(otherInput+".value==="+J(keepOutput));
            await p.Click(Part(primary,"[data-output-back]"));
            await Select(p,primary,"outputs");
            foreach(var side in new[]{"left","right"}){
                await Outputs(p,Sites("return"));
                var target=Export(side+"Give");
                await p.Wait("!"+RootIssue()+"&&!"+missingPrivate+"&&"+target+".parentElement.dataset.sitePath.includes("+J(side=="left"?"choose / case:yes":"case:no")+")");
                await p.Click(target);
                await p.Wait(Part(primary,"[data-cell-select='"+side+"Give']")+".matches(':focus')&&"+Part(primary,"[data-cell-id='"+side+"/give']")+".dataset.selected==='false'");
                await p.Click(Part(primary,"[data-output-back]"));
                await p.Wait(Sites("return")+".matches(':focus')&&"+otherInput+".value==="+J(keepOutput)+"&&"+Part(primary,"[data-cell-id=after]")+".dataset.selected==='true'");
            }
            await Select(p,primary,"flow");await p.Wait(Body(primary)+".scrollTop===143");
            Console.WriteLine("SITES private returns excluded, partial witness, draft branch excluded, confirmed yes/no/default, exact same-name root cells, focus, flow 143, viewer 200 restricted 403");
            That(host.Results==0,"Automatic Build");Same(outputRoot,outputSnapshot);
            Console.WriteLine("OUTPUT scoped 403, viewer stale result closed, draft excluded, explicit r1 repair, unrelated draft retained");
        }
        await using(var host=await StartHome(outputConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await OutputSaved(p,1,"yes");await Outputs(p,outputCheck);
            await p.Wait("!"+RootIssue()+"&&"+missingPrivate);await p.Click(outputClose);
            await p.Click(In(edge+".dataUndo"));await OutputSaved(p,2,"return:choose");
            await Outputs(p,outputCheck);await p.Wait(RootIssue()+"&&"+missingPrivate);await p.Click(outputRoute);
            await p.Fill(route,"yes");await p.Click(In(edge+".save"));await OutputSaved(p,3,"yes");
            await Outputs(p,outputAgain);await p.Wait("!"+RootIssue()+"&&"+missingPrivate);await p.Click(outputClose);
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==3,"Wrong output revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll")],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Contains("first=31;")&&proof.Out.Contains("switch-yes")&&!proof.Out.Contains("other-private"),proof.Out+proof.Err);
            Same(outputRoot,outputSnapshot);That(Frames(outputStore).Count==3,"Unexpected write");
            Console.WriteLine("OUTPUT restart, grouped Undo r2, approved r3 "+proof.Out.Trim());
            // Complete the earlier repair visit first. Its existing back button
            // belongs to the route, not to the output-tab result under test.
            await p.Click(Part(primary,"[data-output-back]"));
            await p.Wait("!"+Part(primary,"[data-output-back]"));
            await Select(p,primary,"outputs");await Outputs(p,Sites("return"));
            await p.Wait(Export("leftGive")+".parentElement.dataset.sitePath.includes('case:yes')");
            await p.Eval(In("window.oldSite=document.querySelector('[data-output-export=leftGive]');true"));
            var invite=await host.ParticipantReply("invite shared Author editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
            await peer.Open(graph);await peer.Wait(edge+".saved.value==='yes'&&!"+edge+".input.disabled");
            await peer.Fill(edge+".input","return:choose");await peer.Click(edge+".save");
            await OutputSaved(p,4,"return:choose");await p.Wait("!"+dialog);
            await p.Wait(In("!oldSite.isConnected")+"&&"+Panel(primary,"outputs")+"&&!"+Part(primary,"[data-output-back]"));
            await p.Eval(In("oldSite.click()"));await p.Wait(Panel(primary,"outputs")+"&&!"+Part(primary,"[data-output-back]"));
            await Outputs(p,Sites("return"));await p.Wait(RootIssue()+"&&"+Export("leftGive")+".parentElement.dataset.sitePath==='시작점에서 닿지 않음'");
            await p.Click(outputClose);Same(outputRoot,outputSnapshot);That(Frames(outputStore).Count==4,"Unexpected write after stale site");
            Console.WriteLine("SITES peer r4 invalidated open results, detached button inert, fresh case:yes missing and leftGive disconnected");
        }
        pass("Home confirmed output diagnostics, private paths, return and output cells, explicit repair, Undo and approved Build");
        pass("Home function sections, ref/out and local jump, branch navigation, independent layouts, shared closed cell draft, compound Undo, restart, approved Build and confirmed executable");
    }
}
