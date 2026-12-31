using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task NativeHelperRegions()
    {
        string source=Path.Combine(tools.Root,"native-helper-regions"),store=source+"-store",graph=Id("FirstBody");
        const string body="node:yes",helpers="node-helper:yes";
        const string beforeBody="Say(); return;",beforeHelper="private static void Say(){ Console.WriteLine(\"helper-before\"); }";
        const string nextBody="Say(); Console.WriteLine(\"body-edit\"); return;",nextHelper="private static void Say(){ Console.WriteLine(\"helper-after\"); }";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        string recordPath=Directory.GetFiles(source,"yes.node.json",SearchOption.AllDirectories).Single();
        var record=JsonNode.Parse(File.ReadAllText(recordPath))!.AsObject();
        record["source"]=beforeBody;record["helpers"]=beforeHelper;
        File.WriteAllText(recordPath,record.ToJsonString());
        string mixed=source+"-mixed";
        await tools.Emit(mixed,"--emit-overlay-native-switch-fixture");
        string mixedPath=Directory.GetFiles(mixed,"yes.node.json",SearchOption.AllDirectories).Single();
        var mixedRecord=JsonNode.Parse(File.ReadAllText(mixedPath))!.AsObject();
        const string originalCode="Say();\r\nreturn;\n// 끝\r\n";
        const string savedCode="Say();\r\n    Console.WriteLine(\"body-edit\");\r\nreturn;\n// 끝\r\n";
        mixedRecord["source"]=originalCode;mixedRecord["helpers"]=beforeHelper;
        File.WriteAllText(mixedPath,mixedRecord.ToJsonString());
        await PairedRegionsHome(mixed,originalCode,beforeHelper,savedCode,nextHelper);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task VerifyRun(string required,string absent,bool editedBody)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string output=receipt["stdout"].S();
                That(output.Contains(required,StringComparison.Ordinal)&&!output.Contains(absent,StringComparison.Ordinal)&&
                    output.Contains("body-edit",StringComparison.Ordinal)==editedBody&&
                    output.Contains("switch-after",StringComparison.Ordinal),"Native helper lowering differs: "+output);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await ExpandNativeContract(p,graph,helpers);await ExpandNativeContract(q,graph,helpers);await p.Confirm(graph,body,beforeBody);await p.Confirm(graph,helpers,beforeHelper);
            await r.Wait(Page.State(graph,helpers)+".input.disabled");
            That((await p.Eval("[...windows.get("+J(graph)+").fields.keys()].filter(k=>k.startsWith('node-helper:')).join(',')==="+J(helpers)))!.GetValue<bool>(),
                "Only the admitted native helper region should be editable");
            await Monitor(p);await Monitor(q);
            await q.Input(graph,helpers,nextHelper+" // dirty");
            await p.Input(graph,helpers,nextHelper);
            await Rebut(p,q,graph,helpers,graph,helpers,store);
            await p.Button(graph,helpers,"초안 취소");
            await q.Input(graph,helpers,nextHelper);
            await p.Input(graph,body,nextBody);
            await p.Button(graph,body);await r.Confirm(graph,body,nextBody);await p.Confirm(graph,body,nextBody);
            await q.Wait(Page.State(graph,helpers)+".dirty");
            await q.Button(graph,helpers);await r.Confirm(graph,helpers,nextHelper);
            await q.Confirm(graph,helpers,nextHelper);await p.Confirm(graph,helpers,nextHelper);
            await TargetOnly(p);await TargetOnly(q);
            That(Frames(store).Count==2,"Only two independent authored regions should be written");
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await VerifyRun("helper-after","helper-before",true);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,helpers);
            await p.Confirm(graph,helpers,nextHelper);await p.Confirm(graph,body,nextBody);
            await p.Save(graph,helpers,beforeHelper,beforeHelper);
            await p.Save(graph,body,beforeBody,beforeBody);
        }
        await VerifyRun("helper-before","helper-after",false);Same(source+"-offline",original);
        pass("native captured code/helper regions, separate verified target-only commits, peer draft rebuttal, source-offline restart, explicit Build/Run and exact text restoration");
    }

    async Task PairedRegionsHome(string source,string beforeBody,string beforeHelper,string nextBody,string nextHelper)
    {
        string store=source+"-home-store",config=source+"-home.json";
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string graph=Id("FirstBody");
        const string model="editors.get('shared')";
        string Row(string id)=>"windows.get("+J(id)+")";
        string Card(string id)=>Row(id)+"?.card";
        string primary=Card(graph);
        string Part(string card,string css)=>In(card+"?.querySelector("+J(css)+")");
        string Tab(string card,string key)=>Part(card,"[data-document-section="+key+"]");
        string Body(string card)=>Part(card,".panel-body");
        string Browse(string id)=>E("[data-browse-id='"+id+"']");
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
        async Task<string> BuildAt(HomeHost host,Page p,int revision,bool fail=false)
        {
            int prior=host.Results;
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==revision,"Build received wrong revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            if(fail)
            {
                await p.Wait(job+".state==='failed'&&"+job+".message.includes('CS0103')");
                That(host.Results==prior,"Failed build replaced the last artifact");
                Console.WriteLine("PAIR approved r"+revision+" CS0103, no new result");return "";
            }
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            return Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll");
        }
        async Task Execute(string dll,string helper,bool edited)
        {
            var proof=await tools.Command(tools.Dotnet,[dll],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Contains(helper)&&proof.Out.Contains("body-edit")==edited&&proof.Out.Contains("switch-after"),proof.Out+proof.Err);
            Console.WriteLine("PAIR approved binary "+helper+" edited body "+edited);
        }
        const string key="node:yes",other="node-helper:yes";
        string body=In(Page.State(graph,key)),helper=In(Page.State(graph,other));
        string Pair(string area)=>Part(primary,"[data-csharp-cell=yes] [data-region="+area+"]");
        string Get(string field)=>"fetch(apiBase+'/api/function-previous-body?implementation='+encodeURIComponent("+J(graph)+")+'&region='+encodeURIComponent("+J(field)+"),{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}}).then(r=>r.status)";
        string search=E("dialog.cell-find input"),result=E("dialog.cell-find [data-find-result]"),count=E("dialog.cell-find [data-find-count]");
        string locate=E("dialog.cell-find [data-find-jump]");
        async Task Match(Page p,string expected,string label,string field,int start,int length)
        {
            string el=field+".input";
            var actual=(await p.Eval(count+".textContent+' '+ "+result+".textContent")).S();
            That(actual.StartsWith(expected+" yes · "+label,StringComparison.Ordinal),"Region find mismatch "+actual);
            var observed=await p.Eval("(()=>{const t="+el+";return [t.dataset.findSource,t.selectionStart,t.selectionEnd,t.value.length,"+search+"?.matches(':focus'),t.ownerDocument.activeElement?.tagName]})()");
            Console.WriteLine("Find range "+label+" "+observed!.ToJsonString());
            await p.Wait(el+".hasAttribute('data-find-source')&&"+el+".selectionStart==="+start+"&&"+el+".selectionEnd==="+(start+length)+"&&"+search+".matches(':focus')");
        }
        async Task FocusCode(Page p,string area,int start,int end)
        {
            string field=area=="body"?body:helper;
            await p.Click(Pair(area));
            await p.Eval(field+".input.setSelectionRange("+start+","+end+",'backward')");
            await p.Wait(field+".input.matches(':focus')");
        }
        async Task CheckText(Page p,string field,string text,int start,int end,string step)
        {
            string el=field+".input";
            var actual=await p.Eval("(()=>{const t="+el+";return [t.value,t.selectionStart,t.selectionEnd,t.selectionDirection]})()");
            That(actual![0].S()==text&&actual[1].I()==start&&actual[2].I()==end,step+" got "+actual);
        }
        async Task EditHistory(Page p)
        {
            string plain=beforeBody.Replace("\r\n","\n");
            await FocusCode(p,"body",7,7);
            await p.KeyPress("Tab","Tab",9);
            await CheckText(p,body,plain.Insert(7,"    "),11,11,"single Tab");
            await FocusCode(p,"helpers",8,14);
            await p.KeyPress("Tab","Tab",9);
            await CheckText(p,helper,beforeHelper.Remove(8,6).Insert(8,"    "),12,12,"helper Tab");
            await p.Click(Pair("body"));await p.KeyPress("z","KeyZ",90,2);
            await CheckText(p,body,plain,7,7,"body undo");
            await p.Wait("!"+body+".dirty&&"+helper+".dirty");
            await p.KeyPress("z","KeyZ",90,10);
            await CheckText(p,body,plain.Insert(7,"    "),11,11,"body redo");
            await p.Click(Pair("helpers"));await p.KeyPress("z","KeyZ",90,2);
            await CheckText(p,helper,beforeHelper,8,14,"helper undo");
            await p.Wait(helper+".input.selectionDirection==='backward'&&"+body+".dirty&&!"+helper+".dirty");
            await p.KeyPress("y","KeyY",89,2);
            await CheckText(p,helper,beforeHelper.Remove(8,6).Insert(8,"    "),12,12,"helper redo");
            await p.Click(helper+".reset");await p.Click(body+".reset");
            await FocusCode(p,"body",3,10);
            await p.KeyPress("z","KeyZ",90,2);
            await CheckText(p,body,plain,3,10,"cancel invalidates history");
            await p.KeyPress("Tab","Tab",9);
            await CheckText(p,body,plain.Remove(3,7).Insert(3,"    "),7,7,"multi-line selection");
            await p.Eval(body+".input.dispatchEvent(new InputEvent('beforeinput',{inputType:'historyUndo',bubbles:true,cancelable:true}))");
            await CheckText(p,body,plain,3,10,"beforeinput undo");
            await p.Wait(body+".input.selectionDirection==='backward'");
            await p.Eval(body+".input.dispatchEvent(new InputEvent('beforeinput',{inputType:'historyRedo',bubbles:true,cancelable:true}))");
            await CheckText(p,body,plain.Remove(3,7).Insert(3,"    "),7,7,"beforeinput redo");
            await p.KeyPress("z","KeyZ",90,2);
            await p.CommitText("가\n나");
            await p.KeyPress("y","KeyY",89,2);
            await CheckText(p,body,plain.Remove(3,7).Insert(3,"가\n나"),6,6,"new edit breaks redo");
            await p.KeyPress("z","KeyZ",90,2);
            await CheckText(p,body,plain,3,10,"multiline undo");
            Console.WriteLine("INDENT caret + selected range across lines; independent Ctrl+Z, Ctrl+Shift+Z, Ctrl+Y, beforeinput, backward selection, cancel, redo branch");
            await FocusCode(p,"helpers",0,0);
            await p.ComposeText("ㅎ");await p.ComposeText("한");
            await p.Wait(helper+".input.value.startsWith('한')");
            That((await p.Eval(helper+".input.dispatchEvent(new KeyboardEvent('keydown',{key:'Tab',isComposing:true,bubbles:true,cancelable:true}))"))!.GetValue<bool>(),"Composing Tab captured");
            await p.CommitText("한글");
            await CheckText(p,helper,"한글"+beforeHelper,2,2,"IME commit");
            await p.KeyPress("z","KeyZ",90,2);
            await CheckText(p,helper,beforeHelper,0,0,"IME undo as one");
            await p.KeyPress("Tab","Tab",9,8);await p.Wait("!"+helper+".input.matches(':focus')");
            await FocusCode(p,"body",7,7);
            await p.KeyPress("Escape","Escape",27);await p.KeyPress("Tab","Tab",9);
            await p.Wait("!"+body+".input.matches(':focus')&&!"+body+".dirty&&!"+helper+".dirty");
            await FocusCode(p,"body",7,7);
            await p.KeyPress("f","KeyF",70,2);await p.Fill(search,"Say()");
            await p.KeyPress("Tab","Tab",9);
            await p.Wait("!"+search+".matches(':focus')&&"+E("dialog.cell-find [data-find-prev]")+".matches(':focus')");
            await p.KeyPress("Escape","Escape",27);await p.Wait("!"+search);
            await CheckText(p,body,plain,7,7,"search Tab");
            That(Frames(store).Count==0,"Local edits reached journal");
            Console.WriteLine("INDENT CDP Korean composition one Undo, composing Tab untouched, Shift+Tab and Esc Tab focus exit, search Tab isolated");
        }
        async Task Show(Page p)
        {
            await Find(p,graph);await Select(p,primary,"flow");
            await p.Click(Part(primary,"[data-branch-port='case:yes']"));
            await p.Wait(Pair("body")+"?.offsetParent&&"+Pair("helpers")+"?.offsetParent");
            await p.Wait("!"+Part(primary,"[data-csharp-cell=no]"));
        }
        async Task Save(Page p,string field,string name,string text,int rev)
        {
            await p.Click(field+".save");
            await p.Wait(model+".info.revision==="+rev+"&&!"+field+".dirty&&!"+field+".pending&&"+field+".saved.value==="+J(text));
            var entries=Frames(store);
            var changes=entries.Last().Commit["Changes"]!.AsArray();
            That(entries.Count==rev&&changes.Count==1&&changes[0]!["Target"]!["ObjectId"].S()==graph&&
                changes[0]!["Target"]!["FieldId"].S()==name&&changes[0]!["Value"].S()==text,"Region ownership mismatch");
            Console.WriteLine("PAIR r"+rev+" only "+name);
        }
        async Task Undo(Page p,string field,string name,string text,int rev)
        {
            await p.Click(field+".bodyUndo");await p.Wait(field+".dirty&&"+field+".input.value==="+J(text.Replace("\r\n","\n")));
            That(Frames(store).Count==rev-1,"Region undo wrote without explicit Save");
            await Save(p,field,name,text,rev);
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);
            await EditHistory(p);
            var padding=string.Concat(Enumerable.Repeat("// "+new string('x',120)+"\n",40));
            await p.Click(Pair("body"));await p.Fill(body+".input",padding+nextBody);
            await p.Eval(In("(()=>{const b="+Page.State(graph,key)+".input;b.focus();b.setSelectionRange(21,35,'backward');b.scrollTop=87;b.scrollLeft=41;window.pairTop=b.closest('.panel-body').scrollTop;return true})()"));
            await p.Click(Pair("helpers"));await p.Fill(helper+".input",padding+nextHelper);
            await p.Eval(In("(()=>{const b="+Page.State(graph,other)+".input;b.focus();b.setSelectionRange(65,72);b.scrollTop=129;return true})()"));
            await p.Click(Pair("body"));
            await p.Wait(body+".input.matches(':focus')&&"+body+".input.selectionStart===21&&"+body+".input.selectionEnd===35&&"+body+".input.selectionDirection==='backward'&&"+body+".input.scrollTop===87&&"+body+".input.scrollLeft===41&&"+Body(primary)+".scrollTop==="+In("pairTop"));
            await p.Click(Pair("helpers"));
            await p.Wait(helper+".input.matches(':focus')&&"+helper+".input.selectionStart===65&&"+helper+".input.selectionEnd===72&&"+helper+".input.scrollTop===129");
            const string phrase="말.[x]";
            string draft=padding+"// "+phrase+" "+phrase,shared=padding+"// "+new string('z',167)+" "+phrase;
            await p.Fill(body+".input",draft);await p.Fill(helper+".input",shared);
            await p.Eval(In("(()=>{const b="+Page.State(graph,key)+".input,h="+Page.State(graph,other)+".input;b.setSelectionRange(4,8);b.scrollTop=50;h.focus();h.setSelectionRange(65,72,'backward');h.scrollTop=129;h.scrollLeft=31;window.findTop=h.closest('.panel-body').scrollTop;return true})()"));
            await p.KeyPress("f","KeyF",70,2);await p.Wait(search+"?.matches(':focus')");
            await p.Fill(search,"helper-before");await p.Wait(count+".textContent==='0 / 0'");
            await p.Fill(search,"말.[X]");
            await Match(p,"1 / 3","내 초안 본문 · 41행 4열",body,draft.IndexOf(phrase,StringComparison.Ordinal),phrase.Length);
            await p.KeyPress("Enter","Enter",13);
            await Match(p,"2 / 3","내 초안 본문 · 41행 10열",body,draft.LastIndexOf(phrase,StringComparison.Ordinal),phrase.Length);
            await p.Click(E("dialog.cell-find [data-find-next]"));
            await Match(p,"3 / 3","내 초안 보조 함수 · 41행 172열",helper,shared.Length-phrase.Length,phrase.Length);
            await p.Wait(helper+".input.scrollLeft>31&&"+helper+".input.scrollTop>129&&"+body+".input.selectionStart===4&&"+body+".input.scrollTop===50");
            await p.KeyPress("Enter","Enter",13);
            await Match(p,"1 / 3","내 초안 본문",body,draft.IndexOf(phrase,StringComparison.Ordinal),phrase.Length);
            await p.KeyPress("Enter","Enter",13,8);
            await Match(p,"3 / 3","내 초안 보조 함수",helper,shared.Length-phrase.Length,phrase.Length);
            await p.KeyPress("Escape","Escape",27);
            await p.Wait("!"+search+"&&!"+E("[data-find-source]")+"&&"+helper+".input.matches(':focus')&&"+helper+".input.selectionStart===65&&"+helper+".input.selectionEnd===72&&"+helper+".input.selectionDirection==='backward'&&"+helper+".input.scrollTop===129&&"+helper+".input.scrollLeft===31&&"+Body(primary)+".scrollTop==="+In("findTop"));
            await p.KeyPress("f","KeyF",70,2);await p.Fill(search,phrase);await p.Click(E("dialog.cell-find [data-find-prev]"));
            await p.Click(locate);
            await p.Wait("!"+search+"&&"+helper+".input.matches(':focus')&&"+helper+".input.selectionStart==="+(shared.Length-phrase.Length)+"&&"+helper+".input.selectionEnd==="+shared.Length);
            await p.KeyPress("f","KeyF",70,2);await p.Fill(search,phrase);
            await p.Eval(In("window.priorJump=document.querySelector('[data-find-jump]');true"));
            await p.Fill(body+".input","return; // changed");
            await p.Wait("!"+search+"&&!"+E("[data-find-source]"));
            await p.Eval(In("priorJump.click()"));
            await p.Wait(body+".input.value==='return; // changed'&&"+helper+".input.value==="+J(shared)+"&&!"+E(".cell-find-match"));
            Console.WriteLine("CODEFIND 2 body + 1 helper draft, literal, wrap, jump, stale edit inert, Escape backward selection + scroll X/Y and panel");
            await p.Click(helper+".reset");await p.Wait(body+".dirty&&!"+helper+".dirty&&"+helper+".input.value==="+J(beforeHelper));
            await p.Click(body+".reset");
            That(Frames(store).Count==0&&host.Results==0,"Navigation caused writes or Build");
            Console.WriteLine("PAIR independent selections, backward range, X/Y scroll, cancel, no journal or Build");
            await FocusCode(p,"body",7,7);
            await p.KeyPress("Tab","Tab",9);
            await p.CommitText("Console.WriteLine(\"body-edit\");\n");
            await p.Wait(In("draftCandidate("+Page.State(graph,key)+")")+"==="+J(nextBody));
            await p.Fill(helper+".input",nextHelper);
            await p.Click(Part(primary,"[data-cell-find]"));await p.Fill(search,"Say()");
            await Match(p,"1 / 2","내 초안 본문",body,0,5);
            await p.KeyPress("Escape","Escape",27);
            await Save(p,body,key,nextBody,1);await p.Wait(helper+".dirty&&"+helper+".input.value==="+J(nextHelper));
            await p.Click(Part(primary,"[data-cell-find]"));await p.Fill(search,"Say()");
            await Match(p,"1 / 2","확정 본문",body,0,5);
            await p.KeyPress("Enter","Enter",13);
            await Match(p,"2 / 2","내 초안 보조 함수",helper,nextHelper.IndexOf("Say()",StringComparison.Ordinal),5);
            await p.KeyPress("Escape","Escape",27);
            Console.WriteLine("CODEFIND confirmed body with private helper, separate status at r1");
            await FocusCode(p,"body",0,0);await p.KeyPress("z","KeyZ",90,2);
            await CheckText(p,body,nextBody.Replace("\r\n","\n"),0,0,"saved edit history cleared");
            await p.Wait("!"+body+".dirty&&"+helper+".dirty");
            Console.WriteLine("INDENT r1 exact mixed CRLF/LF after Tab + insert, Ctrl+Z after Save did not enter project Undo");
            await Save(p,helper,other,nextHelper,2);
            That(host.Results==0,"Implicit Build");
            var dll=await BuildAt(host,p,2);await Execute(dll,"helper-after",true);
            string digest=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dll)));
            const string invalid="private static void Say(){ MissingFromHelper(); }";
            await p.Fill(helper+".input",invalid);await Save(p,helper,other,invalid,3);
            That(host.Results==1,"Saving unfinished code caused Build");
            await BuildAt(host,p,3,true);
            That(digest==Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dll))),"Prior binary changed");
            await Execute(dll,"helper-after",true);Same(source,original);
            Console.WriteLine("PAIR previous executable unchanged SHA256 "+digest);
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);await p.Wait(helper+".saved.value.includes('MissingFromHelper')");
            await p.Wait(body+".saved.value==="+J(nextBody));
            await Undo(p,helper,other,nextHelper,4);await Undo(p,body,key,beforeBody,5);
            Console.WriteLine("INDENT restart r1 text retained, explicit r5 restoration exact mixed line separators");
            await Execute(await BuildAt(host,p,5),"helper-after",false);
            var view=await host.ParticipantReply("invite shared PairView viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
            await reader.Wait(Page.State(graph,key)+".input.disabled&&"+Page.State(graph,other)+".input.disabled");
            That((await reader.Eval(Get(other))).I()==403,"Viewer received author history");
            var invite=await host.ParticipantReply("invite shared PairWriter editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            await ExpandNativeContract(peer,graph,other);
            That((await peer.Eval(Get("node-helper:group/yes"))).I()==403,"Unknown nested region");
            await peer.Input(graph,key,nextBody.Replace("\r\n","\n")+" // peer");
            await p.Eval(In("window.staleRegion=document.querySelector('[data-csharp-cell=yes] [data-region=helpers]');true"));
            await ExpandNativeContract(reader,graph,other);
            string readerSearch=Q("dialog.cell-find input");
            await reader.Click(Page.State(graph,key)+".row.card.querySelector('[data-cell-find]')");
            await reader.Fill(readerSearch,"helper-after");
            await reader.Wait(Q("dialog.cell-find p")+".textContent.includes('확정 보조 함수')&&"+Q("[data-find-jump]")+".hidden");
            await p.Click(Part(primary,"[data-cell-find]"));await p.Fill(search,"// peer");
            await p.Wait(count+".textContent==='0 / 0'");
            await p.Fill(search,"helper-after");await Match(p,"1 / 1","확정 보조 함수",helper,nextHelper.IndexOf("helper-after",StringComparison.Ordinal),12);
            await p.Eval(In("window.staleHit=document.querySelector('[data-find-jump]');true"));
            await peer.Save(graph,other,beforeHelper,beforeHelper);
            await p.Wait(helper+".saved.value==="+J(beforeHelper)+"&&"+model+".info.revision===6");
            await p.Wait("!"+search+"&&!"+E("[data-find-source]"));
            await reader.Wait("!"+readerSearch+"&&!"+Q("[data-find-source]"));
            await p.Eval(In("staleHit.click()"));
            await p.Wait("!"+helper+".input.matches(':focus')&&!"+E(".cell-find-match"));
            await reader.Click(Page.State(graph,key)+".row.card.querySelector('[data-cell-find]')");
            await reader.Fill(readerSearch,"helper-before");await reader.Wait(Q("dialog.cell-find p")+".textContent.includes('확정 보조 함수')");
            await host.ParticipantReply("participant shared "+(await reader.Eval("chatParticipant")).S()+" revoke",true);
            await reader.Wait("!connected&&!"+readerSearch+"&&!"+Q(".cell-find-match"));
            Console.WriteLine("CODEFIND viewer confirmed only, peer draft hidden, peer save invalidates hit, detached jump inert, revocation closed search");
            await p.Wait(In("!staleRegion.isConnected"));
            await p.Click(Pair("body"));await p.Eval(In("staleRegion.click()"));
            await p.Wait(body+".input.matches(':focus')&&!"+helper+".dirty");
            await peer.Wait(Page.State(graph,key)+".dirty&&"+Page.State(graph,key)+".input.value==="+J(nextBody.Replace("\r\n","\n")+" // peer"));
            That(Frames(store).Count==6&&host.Results==1,"Stale switch changed state");
            Same(source,original);Console.WriteLine("PAIR viewer and unknown nested history 403, stale switch inert, peer body draft retained");
        }
        string nested=source+"-twins",twinStore=nested+"-store",twinConfig=nested+".json";
        await tools.Emit(nested);
        var snapshot=Snapshot(nested);var(twinApproval,_)=await tools.Inspect(nested,twinStore);
        File.WriteAllText(twinConfig,J(new{projects=new[]{new{id="shared",label="Nested",root=nested,store=twinStore,projectFile=Path.Combine(nested,"project.cproj"),approval=twinApproval,collaborationOwnerHash=hash}}}));
        await using(var host=await StartHome(twinConfig,traceLinux:false))
        await using(var p=await Open(host))
        {
            string twin=Id("SecondBody"),slot="node:group/inner";
            string left=In(Page.State(graph,slot)),right=In(Page.State(twin,slot));
            await Find(p,graph);await Select(p,primary,"flow");await p.Wait(left+".input.offsetParent");
            await p.Fill(left+".input","return; // Alpha");
            await Find(p,twin);await Select(p,Card(twin),"flow");await p.Wait(right+".input.offsetParent");
            await p.Fill(right+".input","return; // Beta");
            await p.Wait(left+".dirty&&"+right+".dirty&&"+left+".input.value==='return; // Alpha'&&"+right+".input.value==='return; // Beta'");
            foreach(var id in new[]{graph,twin})
                await p.Wait("!"+In(Page.State(id,"node-helper:group/inner"))+"&&!"+Part(Card(id),"[data-csharp-cell='group/inner']"));
            await p.Click(Part(Card(twin),"[data-cell-find]"));await p.Fill(search,"Alpha");
            await p.Wait(count+".textContent==='0 / 0'");
            await p.Fill(search,"Beta");await p.Wait(result+".textContent.includes('group/inner · 내 초안 본문')&&!"+Part(primary,".cell-find-match"));
            await p.KeyPress("Escape","Escape",27);
            Console.WriteLine("CODEFIND same nested path in two windows, other function excluded");
            await p.Click(right+".reset");await p.Wait("!"+right+".dirty&&"+left+".dirty");
            That(Frames(twinStore).Count==0&&host.Results==0,"Nested draft changed saved data");
            Same(nested,snapshot);
            Console.WriteLine("PAIR nested group/inner twins isolated, no synthetic helper, no journal or Build");
        }
        pass("Home paired C# regions, independent drafts, saves, failed approved build and retained executable, restart, exact Undo, peer isolation");
    }
}
