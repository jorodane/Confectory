using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ResourceViewReference()
    {
        const string render="Example.PictureOnly::Render",model="editors.get('art')",doc="documents.get('Example.PictureOnly::Render').fields.get('document')";
        string source=Path.Combine(tools.Root,"art-source"),config=source+".json";
        var fixture=await PictureFixture(source,false,true);
        string elsewhere=source+"-other";
        var other=await PictureFixture(elsewhere,false,true);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="art",label="Artwork",root=source,store=fixture.Store,projectFile=Path.Combine(source,"project.cproj"),approval=fixture.Approval,collaborationOwnerHash=hash},
            new{id="other",label="Other art",root=elsewhere,store=other.Store,projectFile=Path.Combine(elsewhere,"project.cproj"),approval=other.Approval,collaborationOwnerHash=hash}}}));
        string E(string id)=>"document.querySelector('#"+id+"')";
        string I(string js)=>"document.querySelector('iframe[data-project=art]').contentWindow.eval("+J(js)+")";
        string M(string view)=>"[...viewInstances.values()].find(v=>v.instanceView==='Example.PictureOnly::"+view+"')?.mirrors.get('document')";
        async Task<Page> OpenOwner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await host.ParticipantReply("owner art "+secret,true);
            await p.Click("document.querySelector('[data-open-project=art]')");await p.Wait(model+"?.ready===true");
            return p;
        }
        async Task Instance(Page page,string view)
        {
            if((await page.Eval(I("!!"+M(view))))!.GetValue<bool>())return;
            await page.Click(I(E("project-views")));
            await page.Click(I("document.querySelector('[data-view-instance=\"Example.PictureOnly::"+view+"\"]')"));
            await page.Wait(I(M(view)+"?.still"));
        }
        string Dialog(string selector)=>I("document.querySelector('.picture-source-dialog "+selector+"')");
        async Task Preview(Page p,string view,string id,string search)
        {
            await p.Click(I(M(view)+".still"));
            await p.Wait(Dialog("[data-source-id=\""+id+"\"]"));
            await p.Fill(Dialog("input"),search);
            That((await p.Eval(I("document.querySelectorAll('.picture-source-dialog [data-source-id]').length===1")))!.GetValue<bool>(),
                "Unexpected filtered picture choices for "+search+" "+(await p.Eval(I("document.querySelector('.picture-source-dialog')?.innerText"))));
            await p.Click(Dialog("[data-source-id=\""+id+"\"]"));
            await p.Wait(Dialog("img")+".naturalWidth===2&&!"+Dialog("img")+".hidden");
        }
        string red="",blue="",draft="",dropped="";
        byte[] blueBytes=PicturePng(0,0,255);
        string blueFile=Path.Combine(tools.Root,"same.png");HostTools.WriteFixture(blueFile,blueBytes);
        await using(var host=await StartHome(config))
        await using(var p=await OpenOwner(host))
        {
            var invitation=await host.ParticipantReply("invite art Reader viewer",true);
            await using var guest=await browser.NewPage(host.Url+"project/art/");
            await guest.Fill(E("token"),invitation["invitation"].S());await guest.Click(E("join"));await guest.Wait("connected&&!canWrite");
            await guest.Open(render);
            await Instance(p,"Card");await Instance(p,"Table");
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            await p.Fill(E("resource-layout-name"),"Ref");await p.Click(E("resource-new-folder"));await p.Click(E("resource-layout-confirm"));
            await p.Wait(model+".resources.revision===1&&!"+model+".resourceSending");
            string folder=(await p.Eval(model+".resources.folders[0].id")).S();
            await p.Fill(E("resource-folder"),folder);
            await p.ChooseFile("#resource-file",blueFile);await p.Wait(model+".resourceDraft?.parent==="+J(folder));
            blue=(await p.Eval(model+".resourceDraft.id")).S();
            await p.Click(E("resource-import"));await p.Wait(model+".resources.revision===2&&!"+model+".resourceSending");
            await p.Click(E("resource-close"));
            await p.Fill(I(E("catalog-group")),"feature");
            string drop=I("(()=>{const t=new DataTransfer();t.items.add(new File([new Uint8Array(524289)],'large.png'));t.items.add(new File(['text'],'note.txt'));t.items.add(new File([Uint8Array.from(atob("+J(Convert.ToBase64String(PicturePng(255,0,0)))+"),c=>c.charCodeAt(0))],'same.png',{type:'image/png'}));document.querySelector('#finder').dispatchEvent(new DragEvent('drop',{dataTransfer:t,bubbles:true,cancelable:true}))})()");
            await p.Eval(drop);await p.Wait(model+".resourceDraft?.remaining.length===1&&"+model+".resourceDraft.parent===null");
            await p.Click(E("resource-cancel"));That((await p.Eval(model+".resources.revision===2&&"+model+".resourceFolder==="+J(folder)))!.GetValue<bool>(),"Cancel changed folder or resource revision");
            await p.Eval(drop);await p.Wait(model+".resourceDraft?.remaining.length===1");
            await p.Click(E("resource-import"));await p.Wait(model+".resources.revision===4&&!"+model+".resourceSending");
            red=(await p.Eval(model+".resources.items.find(r=>r.name==='same.png'&&!r.parent).id")).S();
            That((await p.Eval(model+".resourceSelected==="+J(red)+"&&"+model+".resourceFolder===null&&"+E("resource-status")+".textContent.includes('large.png')&&"+I(E("catalog-group")+".value==='feature'")))!.GetValue<bool>(),"Mixed drop lost Finder filter, ignored oversized item or selected wrong resource");
            await p.Click(E("resource-close"));
            await p.Eval(I("window.probePosts=[];const probeSend=window.fetch;window.fetch=(path,o)=>{if(o?.method==='POST')probePosts.push({path,body:JSON.parse(o.body)});return probeSend(path,o)}"));
            await Preview(p,"Card",blue,"Ref");await p.Click(Dialog("[data-source-cancel]"));
            await p.Wait(I("!"+doc+".dirty&&document.activeElement==="+M("Card")+".still"));
            await Preview(p,"Table",red,red);await p.Click(Dialog("[data-source-apply]"));
            await p.Wait(I(M("Card")+".still.dataset.pictureSource==="+J(red)+"&&"+doc+".dirty"));
            await Preview(p,"Card",blue,"Ref");await p.Click(Dialog("[data-source-cancel]"));
            await p.Wait(I(M("Table")+".still.dataset.pictureSource==="+J(red)));
            await Preview(p,"Table",blue,"Ref");await p.Click(Dialog("[data-source-apply]"));
            await p.Wait(I(M("Card")+".still.dataset.pictureSource==="+J(blue)));
            draft=(await p.Eval(I(doc+".input.value"))).S();
            That(Parse(draft)["object"]!["picture"]!["hash"].S()==Convert.ToHexString(SHA256.HashData(blueBytes)).ToLowerInvariant(),"Wrong same-name bytes");
            That((await p.Eval(I("probePosts.every(r=>r.path.endsWith('/api/rig/picture-read'))")))!.GetValue<bool>()&&Frames(fixture.Store).Count==0,"Picking sent a draft or confirmed an edit");
            That((await guest.Eval("!"+Page.State(render,"document")+".saved.pictureAssets&&!"+Page.State(render,"document")+".input.value.includes("+J(blue)+")&&!document.querySelector('[data-picture-source]')"))!.GetValue<bool>()&&
                await Api(guest,"/project/art/api/rig/picture-choices")==403&&await Api(guest,"/project/art/api/rig/picture-read",new{id=blue,hash=Parse(draft)["object"]!["picture"]!["hash"].S()})==403,
                "Reader received a draft or unauthorized asset access");
            await p.Click(I("[..."+M("Card")+".section.closest('.window').querySelectorAll('header button')].find(b=>b.textContent==='닫기')"));
            await Instance(p,"Card");await p.Wait(I(M("Card")+".still.dataset.pictureSource==="+J(blue)));
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Click(I(M("Card")+".actions.get('save')"));
            await p.Wait(I(doc+".saved.value==="+J(draft)+"&&!"+doc+".dirty&&!"+doc+".pending"));
            await guest.Confirm(render,"document",draft);
            That(Frames(fixture.Store).Count==1&&host.Results==0&&(await p.Eval(I("probePosts.filter(r=>r.path.endsWith('/api/propose')).length===1&&probePosts.filter(r=>r.path.endsWith('/api/propose')).every(r=>Object.keys(r.body).every(k=>['id','field','version','basis'].includes(k)))")))!.GetValue<bool>(),"Expected one direct confirmed Save and target-only proposal");
            if(host.Trace is {} trace){
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(")&&!log.Contains("csc.dll")&&!log.Contains(source+Path.DirectorySeparatorChar)&&
                    !log.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Picker Save accessed compiler, source or project DLL");
            }
            // Retire a locally selected but not yet confirmed picture. The
            // server must reject that draft, and both local Views must keep it.
            await Preview(p,"Card",red,red);await p.Click(Dialog("[data-source-apply]"));
            await p.Click(E("resource-toggle"));await p.Wait(model+".resourceOpen");
            await p.Click("document.querySelector('[data-resource-id=\""+red+"\"]')");await p.Wait(model+".resourceRead?.item.id==="+J(red));
            await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));await p.Wait(model+".resources.revision===5");
            await p.Click(E("resource-close"));await p.Click(I(M("Table")+".actions.get('save')"));
            await p.Wait(I("probePosts.filter(r=>r.path.endsWith('/api/submit')).length===2&&!"+doc+".pending&&"+doc+".dirty"));
            That(Frames(fixture.Store).Count==1&&(await p.Eval(I(M("Card")+".still.dataset.pictureSource==="+J(red)+"&&"+M("Table")+".still.dataset.pictureSource==="+J(red))))!.GetValue<bool>(),"Retired source confirmed or lost local draft");
            await p.Click(I(M("Table")+".actions.get('reset')"));await p.Wait(I(M("Card")+".still.dataset.pictureSource==="+J(blue)));
            await p.Click(I(E("history-toggle")));await p.Wait(I("document.querySelector('#history-entries [data-revision=\"1\"]')"));
            // Copying a referenced PNG does not transfer or rewrite the live View binding.
            await p.Click(E("resource-toggle"));await p.Wait(model+".resourceOpen");
            await p.Fill(E("resource-folder"),folder);
            await p.Click("document.querySelector('[data-resource-id=\""+blue+"\"]')");await p.Wait(model+".resourceRead?.item.id==="+J(blue));
            await p.Click(E("resource-uses"));
            string usage=I("document.querySelector('#reference-uses [data-consumer=\""+render+"\"]')");
            await p.Wait(usage+"?.querySelector('input').disabled");
            await p.Click(usage+".querySelector('button')");
            await p.Wait(I("document.activeElement==="+doc+".rigEditor.still&&"+doc+".rigEditor.still.dataset.pictureSource==="+J(blue)));
            await p.Click(E("resource-toggle"));await p.Wait(model+".resourceOpen");
            That(await Api(guest,"/home/resources/layout",new{id="art",revision=5,command=Guid.NewGuid().ToString("N"),operation="duplicate",resource=blue,sources=new[]{blue}})==401,"Project token allowed Home asset duplication");
            await p.Click(E("resource-duplicate"));await p.Click(E("resource-layout-confirm"));await p.Wait(model+".resources.revision===6&&!"+model+".resourceSending");
            string cloned=(await p.Eval(model+".resourceMarks[0]")).S();
            That(cloned!=blue,"Picture copied onto original");
            await p.Click("document.querySelector('[data-resource-id=\""+cloned+"\"]')");await p.Wait(model+".resourceRead?.item.id==="+J(cloned));
            That((await p.Eval(E("resource-content-edit")+".disabled&&"+model+".resourceRead.item.hash==="+J(Parse(draft)["object"]!["picture"]!["hash"].S())))!.GetValue<bool>(),"PNG copy changed type or bytes");
            await p.Click("document.querySelector('[data-resource-mark=\""+blue+"\"]')");
            await p.Click(E("resource-remove"));await p.Wait(model+".resourceLayoutDraft.sources.length===2");
            await p.Click(E("resource-layout-confirm"));await p.Wait("!"+model+".resourceSending&&"+model+".resourceStatus.includes('요청 유지')");
            await p.Click(E("resource-layout-cancel"));await p.Click(E("resource-refresh"));await p.Wait(model+".resources.revision===6");
            await p.Click("document.querySelector('[data-resource-id=\""+cloned+"\"]')");await p.Wait(model+".resourceRead?.item.id==="+J(cloned));
            await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));await p.Wait(model+".resources.revision===7&&!"+model+".resourceSending");
            await p.Click("document.querySelector('[data-resource-id=\""+blue+"\"]')");await p.Wait(model+".resourceRead?.item.id==="+J(blue));
            await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));await p.Wait("!"+model+".resourceSending&&"+model+".resourceStatus.includes('요청 유지')");
            That((await p.Eval(model+".resources.revision===7&&"+I(doc+".saved.value==="+J(draft))))!.GetValue<bool>()&&Frames(fixture.Store).Count==1,"Copied resource affected referenced source");
            await p.Click(E("resource-layout-cancel"));await p.Click(E("resource-close"));
            string redFile=Path.Combine(tools.Root,"drop","same.png");
            Directory.CreateDirectory(Path.GetDirectoryName(redFile)!);HostTools.WriteFixture(redFile,PicturePng(255,0,0));
            await p.Viewport(2400,1100);await p.DropFinderFiles("art",0,redFile);
            await p.Wait(E("resource-local-picture")+".naturalWidth===2&&"+model+".resources.revision===7&&"+model+".resourceDraft.parent===null");
            dropped=(await p.Eval(model+".resourceDraft.id")).S();
            That(dropped!=blue&&dropped!=red&&await Api(guest,"/home/resources/import",new{id="art"})==401,"Finder file ID collision or reader acquired Home import");
            await p.Click(E("resource-import"));await p.Wait(model+".resources.revision===8&&!"+model+".resourceSending&&"+model+".resourceSelected==="+J(dropped));
            await p.Click(E("resource-close"));await p.Wait(I("!"+doc+".dirty&&"+doc+".saved.value==="+J(draft)));
            That(Frames(fixture.Store).Count==1,"Import implicitly connected a picture");
            string[] batch=Enumerable.Range(0,18).Select(n=>Path.Combine(tools.Root,"drop",$"tile-{n:D2}.png")).ToArray();
            for(int n=0;n<batch.Length;n++)HostTools.WriteFixture(batch[n],PicturePng(40,(byte)(30+n),80));
            await p.DropFinderFiles("art",0,batch);
            await p.Wait("!"+E("resource-import")+".disabled");await p.Click(E("resource-import"));
            await p.Wait(model+".resources.revision===26&&!"+model+".resourceSending");
            await p.Click(E("resource-close"));
        }
        Same(source,fixture.Original);
        await using(var host=await StartHome(config))
        await using(var p=await OpenOwner(host))
        {
            await Instance(p,"Table");await p.Wait(I(doc+".saved.value==="+J(draft)+"&&"+M("Table")+".still.dataset.pictureSource==="+J(blue)));
            // Hold two genuine read replies across a filter change. The network
            // wrapper never supplies a successful replacement for a failed read.
            const string observe="""
                (()=>{
                  const send=window.fetch;
                  const t=window.thumbs={requests:[],active:0,peak:0,delayed:[],aborted:0,mode:'hold'};
                  window.fetch=async(path,o)=>{
                    if(!path.endsWith('/api/rig/picture-read'))return send(path,o);
                    const mode=t.mode;
                    const request=JSON.parse(o.body);
                    t.requests.push({path,id:request.id});
                    t.peak=Math.max(t.peak,++t.active);
                    if(mode==='denied')delete o.headers.Authorization;
                    try{
                      const reply=await send(path,o);
                      if(mode==='denied')t.denial=reply.status;
                      if(mode==='hold'){
                        const data=await reply.json();
                        await new Promise(resolve=>t.delayed.push(resolve));
                        if(o.signal?.aborted)t.aborted++;
                        return Response.json(data);
                      }
                      if(mode==='corrupt'){
                        const data=await reply.json();data.data='AAAA';return Response.json(data);
                      }
                      return reply;
                    }finally{t.active--}
                  };
                  t.restore=()=>{window.fetch=send};
                })()
                """;
            string Canvas(string key)=>Dialog("[data-source-id=\""+key+"\"] canvas");
            string Color(string key,string rgb)=>"(c=>c&&c.getContext('2d').getImageData(64,48,1,1).data.join(',')==="+J(rgb)+")("+Canvas(key)+")";
            string Apply()=>Dialog("[data-source-apply]");
            await p.Eval(I(observe));
            await p.Click(I(M("Table")+".still"));
            await p.Wait(I("thumbs.delayed.length===2&&document.querySelectorAll('.source-options button').length===20"));
            await p.Fill(Dialog("input"),"same.png");await p.Wait(I("document.querySelectorAll('.source-options button').length===2"));
            await p.Eval(I("thumbs.mode='ok';thumbs.delayed.splice(0).forEach(resolve=>resolve());void 0"));
            await p.Wait(Color(blue,"0,0,255,255")+"&&"+Color(dropped,"255,0,0,255")+"&&"+Apply()+".disabled");
            That((await p.Eval(I("thumbs.aborted===2&&thumbs.peak===2&&thumbs.requests.length===4&&thumbs.requests.every(r=>r.path.startsWith('/project/art/'))&&!"+doc+".dirty")))!.GetValue<bool>(),"Stale thumbnails survived or crossed authorization scope");
            await p.Eval(I("thumbs.requests=[];void 0"));await p.Fill(Dialog("input"),"tile-");
            await p.Wait(I("document.querySelectorAll('.source-options canvas').length>=2"));
            await p.Eval("new Promise(done=>setTimeout(()=>done(true),350))");
            var before=(await p.Eval(I("thumbs.requests.length"))).I();
            That(before>=2&&before<=6,"Read too many PNG files "+before);
            await p.Eval("((list)=>{list.scrollTop=list.scrollHeight})("+Dialog(".source-options")+")");
            await p.Wait(I("!!document.querySelector('.source-options button:last-child canvas')&&!document.querySelector('.source-options button:first-child canvas')"));
            Console.WriteLine("PASS PNG thumbnails: 20 candidates, 2 delayed reads cancelled, peak 2, same-name RGB exact, "+before+"/18 at top before scroll");
            await p.Eval(I("thumbs.mode='corrupt';void 0"));await p.Fill(Dialog("input"),blue);
            await p.Wait(Dialog("[data-state=error]")+"&&!"+Canvas(blue)+"&&"+Apply()+".disabled");
            await p.Eval(I("thumbs.mode='denied';void 0"));await p.Fill(Dialog("input"),dropped);
            await p.Wait(I("[401,403].includes(thumbs.denial)&&!document.querySelector('.source-options button')")+"&&"+Apply()+".disabled");
            await p.Escape();await p.Wait(I("!sourceDialog&&!"+doc+".dirty"));
            await p.Eval(I("thumbs.mode='hold';void 0"));await p.Click(I(M("Table")+".still"));
            await p.Wait(I("thumbs.delayed.length===2"));
            await host.ParticipantReply("owner other "+secret,true);
            await p.Click(E("home-button"));await p.Wait(I("!sourceDialog"));
            await p.Click("document.querySelector('[data-open-project=other]')");await p.Wait("editors.get('other')?.ready");
            await p.Eval(I("thumbs.delayed.splice(0).forEach(resolve=>resolve());thumbs.restore();void 0"));
            await p.Wait(I("thumbs.aborted===4&&!document.querySelector('.source-thumbnail')"));
            string Foreign(string code)=>"editors.get('other').frame.contentWindow.eval("+J(code)+")";
            That((await p.Eval(Foreign("call('/api/rig/picture-choices').then(x=>x.resources.length===0)")))!.GetValue<bool>()&&
                 (await p.Eval(Foreign("call('/api/rig/picture-read',"+Parse(draft)["object"]!["picture"]!.ToJsonString()+").then(()=>false,e=>e.status===409)")))!.GetValue<bool>()&&Frames(other.Store).Count==0,"Foreign project read another PNG");
            await p.Click(E("settings-toggle"));await p.Click(E("settings-images"));
            await p.Wait(E("linked-status")+".textContent.includes('없습니다')&&!"+E("linked-rows")+".children.length&&!"+E("linked-image")+".hasAttribute('src')");
            await p.Fill(E("linked-search"),"Other only");await p.Click(E("settings-build"));
            await p.Click("document.querySelector('#project-tabs [data-editor=art]')");await p.Wait(I("homeActive&&!"+doc+".dirty"));
            Console.WriteLine("PASS PNG thumbnails: corrupt payload isolated, real read denial, delayed project switch, empty second catalog and foreign ID refusal");
            await Preview(p,"Table",blue,"Ref");await p.Click(Dialog("[data-source-cancel]"));
            await Preview(p,"Table",dropped,dropped);await p.Click(Dialog("[data-source-apply]"));
            await p.Wait(I(doc+".dirty&&"+M("Table")+".still.dataset.pictureSource==="+J(dropped)+"&&"+doc+".saved.value==="+J(draft)));
            await p.Click(E("settings-toggle"));await p.Click(E("settings-images"));
            var link=E("linked-rows")+".firstElementChild";
            await p.Wait(E("linked-rows")+".children.length===1&&"+link+".dataset.link.startsWith("+J(blue+":")+")");
            await p.Click(link);await p.Wait("!"+E("linked-image")+".hidden&&"+E("linked-image")+".naturalWidth===2");
            await p.Escape();await p.Wait("document.activeElement==="+link);
            await p.Fill(E("linked-search"),"Ref");
            await p.Click("document.querySelector('#project-tabs [data-editor=other]')");
            await p.Wait("!"+E("settings-targets")+".hidden&&!"+E("linked-rows")+".children.length");
            await p.Click(E("settings-images"));await p.Wait(E("linked-search")+".value==='Other only'&&!"+E("linked-rows")+".children.length");
            await p.Click("document.querySelector('#project-tabs [data-editor=art]')");
            await p.Wait(E("linked-search")+".value==='Ref'&&"+link+"?.dataset.link.startsWith("+J(blue+":")+")&&"+link+".getAttribute('aria-pressed')==='true'");
            if((await p.Eval(I(E("finder")+".hidden")))!.GetValue<bool>())await p.Click(I(E("finder-toggle")));
            await p.Eval(I("document.querySelector('#catalog-search').focus();void 0"));
            await p.KeyPress("End","End",35);
            await p.Wait("!"+E("linked-pictures")+".hidden&&"+I("document.activeElement.id==='catalog-search'"));
            Console.WriteLine("SETTINGS_TABS separate project tabs, filtered selection and Finder key isolation PASS");
            await p.Click(E("settings-toggle"));
            That((await p.Eval(I(doc+".dirty&&"+M("Table")+".still.dataset.pictureSource==="+J(dropped))+"&&"+model+".info.revision===1"))!.GetValue<bool>()&&Frames(fixture.Store).Count==1,"Settings changed private or confirmed picture");
            Console.WriteLine("LINKED_PNG two projects, confirmed render only, unlinked same-name and 18 others excluded, unsaved replacement retained PASS");
            await p.Click(I(M("Table")+".actions.get('reset')"));await p.Wait(I("!"+doc+".dirty&&"+M("Table")+".still.dataset.pictureSource==="+J(blue)));
            Console.WriteLine("PASS Finder PNG: explicit storage, denied viewer import, restart, exact same-name choice, optional draft and reset to original");
            await p.Fill(E("run-target"),OperatingSystem.IsLinux()?"linux":"windows");await p.Click(E("run"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();var review=await host.Review(id);
            That(review["revision"].I()==1,"Run did not use saved reference revision");
            await host.Command("approve "+id+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(id)+")";await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Explicit Run failed: "+(await p.Eval(job+".message")).S());
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(id),"reconstruction-receipt.json")));
            var actual=Parse(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("PICTURE_FRAME ",StringComparison.Ordinal))[14..]);
            That(actual["mode"].S()=="still"&&actual["picture"]!["id"].S()==blue&&actual["picture"]!["hash"].S()==Parse(draft)["object"]!["picture"]!["hash"].S(),"Native renderer selected wrong reference");
        }
        Same(elsewhere,other.Original);Same(source,fixture.Original);That(File.ReadAllBytes(blueFile).SequenceEqual(blueBytes),"Imported file changed");
        pass("Finder multi-file root/drop, folder-aware same-name PNG picker, Card/Table canonical draft, cancel/reopen, viewer isolation, PNG copy/removal and reference protection, single Save/history, failed stale Save, restart and explicit RenderAuthoring Run");
    }
}
