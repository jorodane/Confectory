using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalParticipants()
    {
        string source=Path.Combine(tools.Root,"local-participant-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string obj=Id("Other"),hidden=Id("Anchorone"),project="shared";
        void Config(string? ownerHash)=>File.WriteAllText(config,J(new{projects=new[]{new{id=project,label="Local shared project",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=ownerHash}}}));
        Config(hash);
        string? participantToken=null,viewerToken=null,viewerIdentity=null;
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        async Task<Page> HostPage(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");return p;
        }
        async Task<string> OpenStatus(Page page)=>(await page.Eval("(async()=>{const r=await fetch('/home/open',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'shared'})});return String(r.status)})()")).S();
        async Task<Page> Join(HomeHost host,string invite)
        {
            var page=await browser.NewPage(host.Url+"project/shared/");
            await page.Fill("document.querySelector('#token')",invite);await page.Click("document.querySelector('#join')");
            await page.Wait("connected===true");return page;
        }
        async Task Record(Page page)=>_ = await page.Eval("""
            (()=>{window.recorded=[];window.notices=[];const original=window.fetch;
            window.fetch=async function(path,options){if(options?.method==='POST'&&options.body)recorded.push({path,body:JSON.parse(options.body)});
            const response=await original(path,options);if(path.startsWith(apiBase+'/api/events')&&response.ok)
            response.clone().json().then(r=>notices.push(...r.events));return response}})()
            """);
        async Task<int> ReadStatus(Page page,string id)=>await Api(page,"/project/shared/api/read",new{id});
        await using(var host=await StartHome(config))
        {
            await using var home=await HostPage(host);
            That(await OpenStatus(home)=="403"&&!Directory.Exists(store),"Starter opened a non-enrolled project");
            await host.ParticipantReply("owner shared "+new string('0',64),false);
            That(await OpenStatus(home)=="403"&&!Directory.Exists(store),"Wrong creator proof created store");
            await host.ParticipantReply("owner shared "+secret,true);
            That(Parse(Encoding.UTF8.GetString(ReadObservedBytes(Path.Combine(store,"baseline.json"))))["CreatorHash"].S()==hash,"Creator binding not persisted in exact baseline");
            await home.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await home.Wait("editors.get('shared')?.ready===true");
            string ownerToken=(await home.Eval(Inside("token"))).S();
            // Local connected=false precedes the disconnect response. Prove
            // server release before another writer can propose.
            await home.Eval("(()=>{const child=document.querySelector('iframe').contentWindow,credential=child.eval('token'),generation=child.eval('session');window.fixtureBootstrapStatus=async()=> (await fetch('/project/shared/api/events?after=0',{headers:{Authorization:'Bearer '+credential,'X-Target-Session':generation}})).status})()");
            await home.Eval(Inside("document.querySelector('#disconnect').click()"));
            await home.Wait(Inside("!connected&&session===''"));
            That((await home.Eval("fixtureBootstrapStatus()")).I()==401,"Home bootstrap writer not released");
            await using var owner=await browser.NewPage(host.Url+"project/shared/");await owner.Login(ownerToken);
            var editorInvitation=await host.ParticipantReply("invite shared Editor editor",true);
            var scopedInvitation=await host.ParticipantReply("invite shared Observer scoped-viewer "+obj,true);
            var viewerInvitation=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var editor=await Join(host,editorInvitation["invitation"].S());
            await using var scoped=await Join(host,scopedInvitation["invitation"].S());
            await using var viewer=await Join(host,viewerInvitation["invitation"].S());
            participantToken=(await editor.Eval("token")).S();
            viewerToken=(await viewer.Eval("token")).S();viewerIdentity=viewerInvitation["participant"].S();
            string editorId=editorInvitation["participant"].S();
            That((await editor.Eval("sessionIdentity.endsWith("+J(":"+editorId)+")&&canWrite"))!.GetValue<bool>(), "Editor identity/role differs");
            That((await scoped.Eval("!canWrite&&catalogEntries.size===1&&catalogEntries.has("+J(obj)+")&&schemaBootstrap.size===0&&!catalogEntries.has("+J(hidden)+")"))!.GetValue<bool>(), "Scoped catalog differs");
            That(await ReadStatus(scoped,hidden)==403&&await Api(scoped,"/project/shared/api/history")==403,"Restricted observer read boundary differs");
            // Participant credentials cannot become operator capabilities.
            foreach(var guest in new[]{editor,viewer,scoped})
                That(await Api(guest,"/home/run",new{id=project,revision=0,target="portable",execute=false})==401&&
                     await Api(guest,"/home/catalog")==401,"Invitation gained host execution or catalog access");
            // Redial one extra view with its own member credential, fencing
            // only its old generation. The original reader stays connected.
            That((await viewer.Eval("""
                (async()=>{
                    const post=(route,generation='')=>fetch('/project/shared/api/'+route,{
                      method:'POST',headers:{Authorization:'Bearer '+token,'Content-Type':'application/json','X-Target-Session':generation},
                      body:'{}'});
                    const a=await (await post('connect')).json();
                    const b=await (await post('connect',a.session)).json();
                    if(!b.recovered||a.participant!==b.participant||!a.session||a.session===b.session)return false;
                    return (await post('disconnect',a.session)).status===403&&(await post('disconnect',b.session)).ok;
                })()
                """))!.GetValue<bool>()&&await ReadStatus(viewer,obj)==200,"Reconnect must fence only the replaced generation");
            // A consumed invitation cannot admit another participant.
            await using(var unused=await browser.NewPage(host.Url+"project/shared/"))
            {
                await unused.Fill("document.querySelector('#token')",editorInvitation["invitation"].S());await unused.Click("document.querySelector('#join')");
                await unused.Wait("document.querySelector('#status').textContent.includes('401')&&!connected");
            }
            // Host archive, guest session and restricted observer stay distinct even on the same loopback origin.
            const string NoArchive="document.querySelector('#chat-history').hidden";
            const string ChatEmpty="chatObserved.size===0&&!document.querySelector('#chat-messages').childElementCount";
            That((await owner.Eval("chatAvailable&&!"+NoArchive+"&&document.querySelector('#chat-scope').textContent.includes('호스트에 보관')"))!.GetValue<bool>(),"Creator archive not marked");
            That((await scoped.Eval("!chatAvailable&&document.querySelector('#shared-chat').hidden&&"+NoArchive))!.GetValue<bool>()&&
                await Api(scoped,"/project/shared/api/chat/history")==403&&
                await Api(scoped,"/project/shared/api/chat/send",new{id=Guid.NewGuid().ToString("N"),text="not shared"})==403,
                "Restricted observer gained project chat");
            foreach(var guest in new[]{editor,viewer})
                That((await guest.Eval("chatAvailable&&"+NoArchive+"&&document.querySelector('#chat-scope').textContent.includes('현재 접속')"))!.GetValue<bool>()&&
                    await Api(guest,"/project/shared/api/chat/history")==403,"Loopback guest gained host archive");
            await owner.Eval("document.querySelector('#shared-chat').open=true");
            await owner.Fill("document.querySelector('#chat-input')","current session only");
            await owner.Click("document.querySelector('#chat-send')");
            await editor.Wait("chatObserved.size===1");await viewer.Wait("chatObserved.size===1");
            That((await scoped.Eval(ChatEmpty))!.GetValue<bool>(),"Chat leaked outside full project scope");
            await Record(owner);await Record(editor);await Record(scoped);await Record(viewer);
            await owner.Open(obj);await editor.Open(obj);await scoped.Open(obj);await viewer.Open(obj);
            That((await scoped.Eval(Page.State(obj,"Name")+".canWrite===false&&"+Page.State(obj,"Flag")+".canWrite===false"))!.GetValue<bool>(), "Observer fields writable");
            await owner.Open(hidden);await owner.Save(hidden,"Count","11",11);
            await viewer.Wait("notices.some(n=>n.id==="+J(hidden)+"&&n.kind==='committed')");
            That((await scoped.Eval("!notices.some(n=>n.id==="+J(hidden)+")"))!.GetValue<bool>(), "Hidden delta delivered");
            long traceOffset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await editor.Input(obj,"Name","local parked");await editor.Close(obj);
            await owner.Save(obj,"Flag","true",true);
            await scoped.Confirm(obj,"Flag",true);await viewer.Confirm(obj,"Flag",true);
            var before=Snapshot(store);
            await owner.Input(obj,"Name","owner value");await owner.Button(obj,"Name");
            await editor.Wait("documents.get("+J(obj)+").fields.get('Name').incoming?.needsDecision===true");
            await editor.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await owner.Wait("!"+Page.State(obj,"Name")+".pending");
            var incidentAfter=Snapshot(store);
            That(File.Exists(Path.Combine(store,"incidents.journal"))&&incidentAfter.Where(pair=>pair.Key!="incidents.journal").ToDictionary().Count==before.Where(pair=>pair.Key!="incidents.journal").Count()&&
                before.Where(pair=>pair.Key!="incidents.journal").All(pair=>incidentAfter.GetValueOrDefault(pair.Key)==pair.Value),"Veto touched more than separate incident history");
            That((await owner.Eval("recorded.filter(r=>r.path.endsWith('/api/propose')).every(r=>Object.keys(r.body).every(k=>['id','field','version','basis'].includes(k)))"))!.GetValue<bool>(), "Proposal included draft contents");
            That((await scoped.Eval("notices.filter(n=>n.kind==='proposal').every(n=>!('value' in n)&&!('affected' in n))"))!.GetValue<bool>(), "Scoped proposal contained value");
            await owner.Button(obj,"Name");
            await editor.Wait("documents.get("+J(obj)+").fields.get('Name').incoming?.needsDecision===true");
            await editor.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await owner.Confirm(obj,"Name","owner value");await scoped.Confirm(obj,"Name","owner value");
            // Downgrade and upgrade require reconnect under the same stable
            // identity, with editing capability changed by the creator only.
            // Use the actual creator-only Home role control. Preview is
            // local; the explicit versioned confirmation is the mutation.
            await home.Click("document.querySelector('#participants-toggle')");
            await home.Wait("editors.get('shared').participants?.members.some(m=>m.id==="+J(editorId)+")===true");
            string Member(string id)=>"editors.get('shared').participants.members.find(m=>m.id==="+J(id)+")";
            string Tile(string id)=>"document.querySelector('[data-participant-id="+id+"]')";
            async Task<int> Versioned(Page page,string id,string action,int version)=>await Api(page,"/home/participants/change",new{id="shared",participant=id,action,expectedVersion=version});
            int initialVersion=(await home.Eval(Member(editorId)+".version")).I();
            That(await Versioned(editor,editorId,"viewer",initialVersion)==401,"Participant could mutate owner authority");
            // Project authority stays separate from membership duties, even for a writer.
            string branch=Guid.NewGuid().ToString("N"),leaf=Guid.NewGuid().ToString("N");
            var directoryBefore=Snapshot(store);
            That((await home.Eval("""
                (async(member,branch,leaf)=>{
                  const data=await request('/home/participants?id=shared');
                  const group=(id,name,parentId=null)=>({id,name,parentId,members:[],visibleToMembers:false,visibleToGroupIds:[]});
                  const ready=await request('/home/participants/groups',{id:'shared',version:data.audienceVersion,
                    groups:[group(branch,'상위'),group(leaf,'하위',branch)]});
                  const edit={id:'shared',person:member,title:'기록 담당',groups:[leaf],lead:[branch],manage:[],
                    version:ready.audienceVersion,memberVersion:ready.members.find(m=>m.id===member).version,
                    policyVersion:ready.policyVersion,revision:ready.revision,preview:false};
                  const after=await request('/home/participants/assignment',edit);
                  if(after.positions.length!==1||after.positions[0].title!==edit.title)return false;
                  try{await request('/home/participants/assignment',{...edit,title:'stale'});return false}
                  catch(error){return error.status===409}
                })
                """+"("+J(editorId)+","+J(branch)+","+J(leaf)+")"))!.GetValue<bool>(),"Versioned compound assignment");
            That(await Api(scoped,"/project/shared/api/team")==403,"Scoped reader saw organization");
            That((await viewer.Eval("(async()=>{const r=await call('/api/team');return !r.view.groups.length&&!JSON.stringify(r).includes("+J(editorId)+")})()"))!.GetValue<bool>(),
                "Hidden membership became visible");
            That((await editor.Eval("""
                (async(person,group)=>{
                  let {teamStamp,view}=await call('/api/team');
                  if(!view.groups.some(g=>g.id===group&&g.lead&&g.manage))return false;
                  const edge={stamp:teamStamp,person,group,edge:'member',enabled:true};
                  const after=await call('/api/team',edge);
                  try{await call('/api/team',{...edge,enabled:false});return false}
                  catch(error){if(error.status!==409)return false}
                  await call('/api/team',{...edge,stamp:after.teamStamp,enabled:false});
                  return canWrite;
                })
                """+"("+J(viewerIdentity)+","+J(leaf)+")"))!.GetValue<bool>(),"Inherited manager or stale stamp");
            That((await home.Eval(Member(editorId)+".version")).I()==initialVersion&&
                Snapshot(store)["confirmed.journal"]==directoryBefore["confirmed.journal"]&&await ReadStatus(viewer,obj)==200,
                "Organization modified project or writer authority");
            pass("organization title, inherited leadership, scoped and hidden privacy, stale assignments, project journal unchanged");
            // Scoped viewers cannot become broad writers through this UI.
            await home.Click(Tile(scopedInvitation["participant"].S()));
            That((await home.Eval("[...document.querySelector('#participant-action').options].every(o=>o.value==='revoke')"))!.GetValue<bool>(),"Scoped role control broadened scope");
            async Task Change(string action,string expectedMode,bool revoked=false)
            {
                int prior=(await home.Eval(Member(editorId)+".version")).I();
                await home.Click(Tile(editorId));await home.Fill("document.querySelector('#participant-action')",action);
                await home.Click("document.querySelector('#participant-preview')");
                await home.Wait("!document.querySelector('#participant-confirm').disabled");
                That((await home.Eval(Member(editorId)+".version==="+prior+"&&!"+Member(editorId)+".revoked"))!.GetValue<bool>(),"Preview altered current role");
                await home.Click("document.querySelector('#participant-confirm')");
                await home.Wait(Member(editorId)+".mode==="+J(expectedMode)+"&&"+Member(editorId)+".revoked==="+J(revoked)+"&&document.querySelector('#participant-result').textContent.includes('확정')");
            }
            // Retain the actual pre-downgrade credential and generation in this page only.
            await editor.Eval("window.downgradeHeaders={'Authorization':'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'};true");
            await Change("viewer","viewer");await editor.Wait("!connected");
            var stale=await home.Eval("(async()=>{const r=await fetch('/home/participants/change',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(new{id="shared",participant=editorId,action="editor",expectedVersion=initialVersion}))+"});return r.status})()");
            That(stale.I()==409,"Stale role preview succeeded");
            var denied=await editor.Eval("(async()=>{const r=await fetch('/project/shared/api/read',{method:'POST',headers:window.downgradeHeaders,body:JSON.stringify({id:"+J(obj)+"})});delete window.downgradeHeaders;return r.status===403&&(await r.json()).code==='content_scope_changed'})()");
            That(denied!.GetValue<bool>(),"Old generation must be fenced on role change");
            await editor.Click("document.querySelector('#connect')");await editor.Wait("connected&&!canWrite&&document.querySelector('#participant-self-role').dataset.mode==='viewer'&&document.querySelector('#participant-self-role').textContent.includes('새 권한')");
            That((await editor.Eval(ChatEmpty+"&&"+NoArchive))!.GetValue<bool>(),"Guest retained previous session chat through role change");
            await editor.Open(obj);await editor.Wait("!"+Page.State(obj,"Name")+".canWrite");
            That((await editor.Eval(Page.State(obj,"Name")+".input.value==='local parked'&&"+Page.State(obj,"Name")+".dirty&&!"+Page.State(obj,"Name")+".canWrite"))!.GetValue<bool>(), "Role downgrade lost draft or retained write access");
            await Change("editor","editor");await editor.Wait("!connected");
            await editor.Click("document.querySelector('#connect')");await editor.Wait("connected&&canWrite&&document.querySelector('#participant-self-role').dataset.mode==='editor'&&document.querySelector('#participant-self-role').textContent.includes('새 권한')");
            // Scope invalidation drops windows. Reopen the parked draft as a writer.
            await editor.Open(obj);
            await editor.Wait(Page.State(obj,"Name")+".canWrite");
            That((await editor.Eval(Page.State(obj,"Name")+".input.value==='local parked'&&"+Page.State(obj,"Name")+".dirty"))!.GetValue<bool>(),"Role upgrade discarded the parked input");
            await editor.Button(obj,"Name","초안 취소");
            await editor.Save(obj,"Name","peer confirmed","peer confirmed");await owner.Confirm(obj,"Name","peer confirmed");
            await scoped.Confirm(obj,"Name","peer confirmed");
            // Revoke while a proposal is awaiting owner consent. The exact
            // prior journal remains intact and the peer is released.
            await owner.Input(obj,"Name","owner parked");await editor.Input(obj,"Name","revoked pending");
            before=Snapshot(store);await editor.Button(obj,"Name");
            await owner.Wait(Page.State(obj,"Name")+".incoming?.needsDecision===true");
            await Change("revoke","editor",true);
            await owner.Wait("!"+Page.State(obj,"Name")+".incoming");
            That(Snapshot(store)["confirmed.journal"]==before["confirmed.journal"]&&Snapshot(store)["baseline.json"]==before["baseline.json"],"Revocation changed confirmed project");await owner.Button(obj,"Name","초안 취소");
            await editor.Wait("!connected&&document.querySelector('#workspace').hidden");
            That((await editor.Eval(ChatEmpty+"&&"+NoArchive+"&&!chatAvailable"))!.GetValue<bool>(),"Revoked editor kept visible chat");
            That(await ReadStatus(editor,obj)==403,"Revoked participant retained read access");
            That((await editor.Eval("documents.get("+J(obj)+")?.fields.get('Name').input.value==='revoked pending'"))!.GetValue<bool>(),"Revocation lost parked local input");
            await owner.Save(obj,"Flag","false",false);await scoped.Confirm(obj,"Flag",false);
            if(host.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)traceOffset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Ordinary collaboration reopened sources or compiled");
            }
            Same(source,original);
        }
        // A different starter cannot claim the enrolled store by omitting
        // the optional field; the private original creator record persists.
        Config(null);
        await using(var host=await StartHome(config))
        {
            await using var home=await HostPage(host);That(await OpenStatus(home)=="409","Enrolled store reopened without creator proof");
        }
        string otherSecret=new string('a',64),otherHash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(otherSecret))).ToLowerInvariant();
        Config(otherHash);
        await using(var host=await StartHome(config))
        {
            await using var home=await HostPage(host);
            await host.ParticipantReply("owner shared "+otherSecret,false);
            That(await OpenStatus(home)=="403","Changed config claimed immutable creator binding");
        }
        Config(hash);
        await using(var host=await StartHome(config))
        {
            await using var home=await HostPage(host);That(await OpenStatus(home)=="403","Restart bypassed creator proof");
            await host.ParticipantReply("owner shared "+secret,true);
            var members=await host.ParticipantReply("participants shared",true);
            That(members["members"]!.AsArray().Any(m=>m?["id"].S()==viewerIdentity&&!m!["revoked"]!.GetValue<bool>()),"Persistent participant absent");
            That(!members["roomOpen"]!.GetValue<bool>(),"Restart unexpectedly admitting participants");
            await host.ParticipantReply("room shared open",true);
            await using var viewer=await browser.NewPage(host.Url+"project/shared/");await viewer.Login(viewerToken!);
            That((await viewer.Eval("sessionIdentity.endsWith("+J(":"+viewerIdentity)+")&&!canWrite"))!.GetValue<bool>(),"Persistent identity or viewer grant differs");
            That(await Api(viewer,"/project/shared/api/read",new{id=obj})==200,"Re-admitted viewer denied");
            await viewer.Open(obj);await viewer.Confirm(obj,"Name","peer confirmed");await viewer.Confirm(obj,"Flag",false);
            await using var expired=await browser.NewPage(host.Url+"project/shared/");
            await expired.Fill("document.querySelector('#token')",participantToken!);await expired.Click("document.querySelector('#connect')");
            await expired.Wait("document.querySelector('#status').textContent.includes('participant_revoked')&&!connected");
            string ticket=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            await host.Command("owner-pair shared "+ticket);
            _=await host.ParticipantReply("participants shared",true); // operator pipe barrier
            That(await OpenStatus(home)=="401","Prior Home bearer survived pairing");
            await using var paired=await browser.NewPage(host.Url+"#launch="+ticket);
            await paired.Wait("editors.get('shared')?.ready===true");
            That(await Api(viewer,"/home/run",new{id=project,revision=Frames(store).Count,target="portable",execute=true})==401&&
                 await ReadStatus(viewer,obj)==200,"Pairing changed participant read / execute boundary");
            That((await expired.Eval("(async()=> (await fetch('/home/launch',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({ticket:"+J(ticket)+"})})).status)()")).I()==403,
                "Participant replayed owner ticket");
            await paired.Click("document.querySelector('#run')");
            await paired.Wait("editors.get(selected).jobs.some(job=>job.state==='awaiting-approval')");
            string job=(await paired.Eval("editors.get(selected).jobs.find(job=>job.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);That(review["revision"].I()==Frames(store).Count,"Owner Run did not pin current confirmed revision");
            await host.Command("approve "+job+" "+review["approval"].S());
            await paired.Wait("editors.get(selected).jobs.some(job=>job.id==="+J(job)+"&&job.state==='completed')",120);
        }
        // Uncertain authority history is not truncated on startup.
        // Preserve the partial evidence and refuse access, including owner Open.
        using(var file=new FileStream(Path.Combine(store,"collaboration.journal"),FileMode.Append,FileAccess.Write,FileShare.None))
        {file.WriteByte(0x5a);file.Flush(true);}
        var uncertain=Snapshot(store);
        await using(var host=await StartHome(config))
        {
            await using var home=await HostPage(host);
            await host.ParticipantReply("owner shared "+secret,false);
            That(await OpenStatus(home)=="403","Uncertain authority history allowed owner Open");
        }
        Same(store,uncertain);Same(source,original);
        pass("creator-bound enrolled local project, one-time independent browser invitations, actual scoped catalog/delta, editor hidden-draft rebut/consent, role downgrade/reconnect/upgrade and revoke, exact restart state with durable membership and revocation, no ordinary compile/source read");
    }
}
