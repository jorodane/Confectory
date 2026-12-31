using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalChatTransport()
    {
        string source=Path.Combine(tools.Root,"chat-transport-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string certPath=Path.Combine(tools.Root,"local-chat-tls.pfx"),attachment=Path.Combine(tools.Root,"chat-note.txt");
        const string attachmentText="isolated attachment 한글";
        HostTools.WriteFixtureText(attachment,attachmentText);
        using var rsa=RSA.Create(2048);
        var request=new CertificateRequest("CN=127.0.0.2",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(IPAddress.Parse("127.0.0.2"));request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},false));
        using var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddHours(2));
        HostTools.WriteFixture(certPath,cert.Export(X509ContentType.Pkcs12));
        if(OperatingSystem.IsLinux())File.SetUnixFileMode(certPath,UnixFileMode.UserRead|UnixFileMode.UserWrite);
        string pin=Convert.ToBase64String(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
        // Isolated TLS test only: loopback second port with exact synthetic
        // fixture SPKI trust, not a production certificate bypass or LAN exposure.
        int port,ownerPort;
        using(var listener=new TcpListener(IPAddress.Parse("127.0.0.2"),0))
        using(var ownerListener=new TcpListener(IPAddress.Loopback,0))
        {listener.Start();ownerListener.Start();port=((IPEndPoint)listener.LocalEndpoint).Port;ownerPort=((IPEndPoint)ownerListener.LocalEndpoint).Port;}
        File.WriteAllText(config,J(new{lan=new{address="127.0.0.2",port,certificateFile=certPath},projects=new[]{
            new{id="shared",label="Chat",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,
                collaborationOwnerHash=hash,lanEnabled=true}
        }}));
        string tls=$"https://127.0.0.2:{port}/project/shared/",obj=Id("Other");
        await using var tlsBrowser=await Browser.Launch(tools,pin);
        string? guestToken=null,guestIdentity=null,oldMessage=null,attachmentMessage=null;
        string unusedInvitation;
        async Task Locked(HomeHost host)
        {
            // The process has been explicitly started. Its TLS project must
            // remain unavailable until the creator unlocks this generation.
            using var http=new HttpClient(new HttpClientHandler{
                AllowAutoRedirect=false,UseProxy=false,
                ServerCertificateCustomValidationCallback=(_,peer,_,errors)=>
                    peer is not null&&peer.RawData.AsSpan().SequenceEqual(cert.RawData)&&
                    (errors & ~System.Net.Security.SslPolicyErrors.RemoteCertificateChainErrors)==0
            });
            using var response=await http.GetAsync(tls);
            That(response.StatusCode==HttpStatusCode.Forbidden,"Locked project served on the participant port");
            await host.ParticipantReply("invite shared Early editor",false);
        }
        async Task ConcurrentSaves(Page owner,Page guest)
        {
            // Delay only the actual clients' outgoing votes until *both*
            // proposals coexist. No substitute votes, responses or commits.
            foreach(var page in new[]{owner,guest})
                await page.Eval("""
                    (()=>{
                      const send=window.fetch;
                      let release;
                      const barrier=new Promise(resolve=>release=resolve);
                      const probe=window.voteProbe={votes:0,submits:0,targets:0,targetOnly:true,release};
                      window.fetch=async(path,options)=>{
                        if(path===apiBase+'/api/propose'){
                          probe.targets++;
                          probe.targetOnly&&=Object.keys(JSON.parse(options.body)).every(k=>['id','field','version','basis'].includes(k));
                        }
                        if(path===apiBase+'/api/submit')probe.submits++;
                        if(path===apiBase+'/api/vote'){probe.votes++;await barrier}
                        return send(path,options);
                      };
                    })()
                    """);
            await owner.Input(obj,"Flag","true");await guest.Input(obj,"Name","parallel editor");
            await owner.Button(obj,"Flag");await guest.Button(obj,"Name");
            foreach(var (page,field) in new[]{(owner,"Flag"),(guest,"Name")})
            {
                await page.Wait("voteProbe.votes===1&&"+Page.State(obj,field)+".pending?.id!=null");
                That((await page.Eval("voteProbe.targets===1&&voteProbe.targetOnly&&voteProbe.submits===0"))!.GetValue<bool>(),
                    "Proposal included data or submitted before consent");
            }
            That(Frames(store).Count==1,"Concurrent proposal changed journal before consent");
            await owner.Eval("voteProbe.release()");await guest.Eval("voteProbe.release()");
            foreach(var page in new[]{owner,guest})
            {
                await page.Confirm(obj,"Flag",true);await page.Confirm(obj,"Name","parallel editor");
                await page.Wait("voteProbe.submits===1&&['Name','Flag'].every(k=>{const f=windows.get("+J(obj)+").fields.get(k);return !f.pending&&!f.dirty})");
            }
            That(Frames(store).Count==3,"Expected one durable frame per independent save");
            // A TLS editor with a hidden, overlapping draft can still veto.
            await guest.Input(obj,"Name","parked TLS input");await guest.Close(obj);
            await owner.Input(obj,"Name","unconfirmed owner");await owner.Button(obj,"Name");
            string parked="documents.get("+J(obj)+").fields.get('Name')";
            await guest.Wait(parked+".incoming?.needsDecision===true");
            await guest.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await owner.Wait("!"+Page.State(obj,"Name")+".pending");
            That((await owner.Eval("voteProbe.submits===1&&"+Page.State(obj,"Name")+".input.value==='unconfirmed owner'"))!.GetValue<bool>()&&
                (await guest.Eval(parked+".dirty&&"+parked+".input.value==='parked TLS input'"))!.GetValue<bool>()&&
                Frames(store).Count==3,"TLS veto lost drafts or committed a change");
        }
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var home=await browser.NewPage(host.Url);
            try
            {
                await home.Fill("document.querySelector('#home-token')",host.Token);await home.Click("document.querySelector('#home-connect')");
                await home.Wait("!document.querySelector('#catalog').hidden");await home.Click("document.querySelector('#project-list [data-open-project=shared]')");
                await home.Wait("editors.get('shared')?.ready===true");
                string token=(await home.Eval("document.querySelector('iframe').contentWindow.eval('token')")).S();
                // Obtaining the credential through Home creates a real writer.
                // Close it through the normal UI and prove the server has
                // released that exact generation before the standalone owner
                // joins. Browser disposal alone deliberately retains a lease.
                await home.Eval("(()=>{const child=document.querySelector('iframe').contentWindow,credential=child.eval('token'),generation=child.eval('session');window.fixtureBootstrapStatus=async()=> (await fetch('/project/shared/api/events?after=0',{headers:{Authorization:'Bearer '+credential,'X-Target-Session':generation}})).status})()");
                That((await home.Eval("fixtureBootstrapStatus()")).I()==200,"Home bootstrap writer not admitted");
                await home.Click("document.querySelector('#project-close')");await home.Wait("!editors.has('shared')");
                That((await home.Eval("fixtureBootstrapStatus()")).I()==401,"Home bootstrap writer was not released");
                var owner=await browser.NewPage(host.Url+"project/shared/");await owner.Login(token);return owner;
            }
            finally{await home.DisposeAsync();}
        }
        async Task Chat(Page page,string text,bool withFile=false)
        {
            await page.Eval("document.querySelector('#shared-chat').open=true");
            await page.Fill("document.querySelector('#chat-input')",text);
            if(withFile)await page.ChooseFile("#chat-file",attachment);
            await page.Click("document.querySelector('#chat-send')");
            await page.Wait("document.querySelector('#chat-status').textContent==='확정 전달'");
        }
        async Task<string> Message(Page page,string text)=>(await page.Eval("[...document.querySelector('#chat-messages').children].find(row=>row.textContent.includes("+J(text)+")).dataset.chatId")).S();
        async Task<string> Download(Page page,string id)=>(await page.Eval("(async()=>{const r=await fetch(apiBase+'/api/chat/file?message='+encodeURIComponent("+J(id)+"),{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}});return r.ok?await r.text():String(r.status)})()")).S();
        await using(var host=await StartHome(config,ownerPort))
        {
            await Locked(host);
            That(!Directory.Exists(store),"Locked TLS access created a project store");
            await using var owner=await Owner(host);
            await Chat(owner,"prior host message");oldMessage=await Message(owner,"prior host message");
            string ownerToken=(await owner.Eval("token")).S();
            var invitation=await host.ParticipantReply("invite shared Guest editor",true);
            await using var guest=await tlsBrowser.NewPage(tls);
            // The participant TLS listener cannot serve administrative
            // routes or accept the owner's editor credential.
            That((await guest.Eval("(async()=>String((await fetch('/home/catalog',{headers:{Authorization:'Bearer '+ "+J(host.Token)+"}})).status))()")).S()=="403","TLS listener exposed host home");
            await guest.Fill("document.querySelector('#token')",ownerToken);await guest.Click("document.querySelector('#connect')");
            await guest.Wait("!connected&&document.querySelector('#status').textContent.includes('401')");
            await guest.Fill("document.querySelector('#token')",invitation["invitation"].S());await guest.Click("document.querySelector('#join')");
            await guest.Wait("connected&&chatAvailable");
            guestToken=(await guest.Eval("token")).S();guestIdentity=invitation["participant"].S();
            That(invitation["expiresSeconds"].I()==300,"Unexpected invitation lifetime");
            await using(var replay=await tlsBrowser.NewPage(tls))
                That(await Api(replay,"/project/shared/api/join",new{invitation=invitation["invitation"].S()})==401,"TLS invitation reused");
            var limited=await host.ParticipantReply("invite shared Limited scoped-viewer "+obj,true);
            await using var observer=await tlsBrowser.NewPage(tls);
            await observer.Fill("document.querySelector('#token')",limited["invitation"].S());
            await observer.Click("document.querySelector('#join')");
            await observer.Wait("connected&&!canWrite&&catalogEntries.size===1&&catalogEntries.has("+J(obj)+")");
            That((await observer.Eval("!chatAvailable&&document.querySelector('#shared-chat').hidden"))!.GetValue<bool>()&&
                await Api(observer,"/project/shared/api/read",new{id=Id("Anchorone")})==403&&
                await Api(observer,"/project/shared/api/chat/history")==403&&
                await Api(observer,"/project/shared/api/chat/send",new{id=Guid.NewGuid().ToString("N"),text="restricted"})==403,
                "TLS object-scoped observer gained unrelated data or chat");
            await observer.Open(obj);
            That((await guest.Eval("location.protocol==='https:'&&document.querySelector('#chat-history').hidden&&chatObserved.size===0"))!.GetValue<bool>(),"Guest inherited prior chat or transport differs");
            That(await Api(guest,"/project/shared/api/chat/history")==403,"Guest archive access allowed");
            That(await Api(guest,"/home/participants/change",new{id="shared",participant=guestIdentity,action="editor",expectedVersion=1})==403,"TLS participant could use host authority control");
            var before=Snapshot(store);
            await Chat(guest,"live attachment",true);
            await owner.Wait("document.querySelector('#chat-messages').textContent.includes('live attachment')");
            attachmentMessage=await Message(guest,"live attachment");
            That(await Download(owner,attachmentMessage)==attachmentText&&await Download(guest,attachmentMessage)==attachmentText,"Exact attachment bytes differ");
            That(Snapshot(store)["confirmed.journal"]==before["confirmed.journal"]&&Snapshot(store)["baseline.json"]==before["baseline.json"],"Chat mutated project data");
            // Reconnect inside the existing lease. No previous chat
            // history is carried into the new session; data drafts are.
            await guest.Open(obj);await guest.Input(obj,"Name","local draft");
            string previous=(await guest.Eval("session")).S();
            await guest.Eval("(()=>{const f=window.fetch;window.fetch=async(path,options)=>{if(path.startsWith(apiBase+'/api/events')){window.fetch=f;throw Error('fixture transport interruption')}return f(path,options)}})()");
            await guest.Wait("!connected&&!document.querySelector('#connect').disabled&&session==="+J(previous));
            // The status banner is shared by asynchronous optional renderer
            // preparation and recovery. Observe the exact connect receipt
            // and the actual recovery text transition, not a transient
            // banner value at a later polling instant. Retain no credential.
            await guest.Eval("""
                (()=>{window.fixtureRecovery=null;window.fixtureRecoveryBanner=false;
                  const status=document.querySelector('#status');
                  const observer=new MutationObserver(()=>{if(status.textContent.includes('접속 복구'))window.fixtureRecoveryBanner=true});
                  observer.observe(status,{childList:true,characterData:true,subtree:true});
                  const original=window.fetch;
                  window.fetch=async(path,options)=>{const r=await original(path,options);
                    if(path===apiBase+'/api/connect'){window.fetch=original;
                      const body=await r.clone().json().catch(()=>null);
                      window.fixtureRecovery={status:r.status,recovered:body?.recovered===true};}
                    return r;
                  };
                })()
                """);
            await guest.Click("document.querySelector('#connect')");
            try{await guest.Wait("connected&&fixtureRecovery?.status===200&&fixtureRecovery?.recovered===true&&fixtureRecoveryBanner");}
            catch(TimeoutException error)
            {
                var state=await guest.Eval("({connected,receipt:fixtureRecovery,banner:fixtureRecoveryBanner,status:document.querySelector('#status').textContent,disabled:document.querySelector('#connect').disabled,changed:session!=="+J(previous)+"})");
                throw new TimeoutException("Actual reconnect receipt not observed: "+state,error);
            }
            await guest.Wait(Page.State(obj,"Name")+".dirty&&"+Page.State(obj,"Name")+".input.value==='local draft'");
            That((await guest.Eval("session!=="+J(previous)+"&&chatObserved.size===0"))!.GetValue<bool>(),"Recovery did not fence prior session or hide prior chat");
            That(await Download(guest,attachmentMessage)=="403","Earlier session attachment remained available");
            await Chat(owner,"after reconnect");await guest.Wait("document.querySelector('#chat-messages').textContent.includes('after reconnect')");
            await guest.Button(obj,"Name","초안 취소");await owner.Open(obj);
            string field=Page.State(obj,"Name");
            // Deliberately reproduce the old fixture's orphaned writer:
            // a distinct owner tab closes without a disconnect receipt.
            // The server must not infer consent or auto-commit.
            string orphan;
            await using(var abandoned=await browser.NewPage(host.Url+"project/shared/"))
            {
                await abandoned.Login(ownerToken);await abandoned.Wait("connected");
                orphan=(await abandoned.Eval("session")).S();
                // Model an abrupt loss: neither the test harness's graceful
                // Dispose nor the browser's best-effort pagehide request
                // reaches the server. All other traffic remains real.
                await abandoned.Eval("(()=>{const original=window.fetch;window.fetch=(path,options)=>path===apiBase+'/api/disconnect'?Promise.reject(Error('fixture lost transport')):original(path,options)})()");
            }
            await owner.Eval("(()=>{const generation="+J(orphan)+";window.fixtureOrphan=async(path,method)=> (await fetch(apiBase+path,{method,headers:{Authorization:'Bearer '+token,'X-Target-Session':generation},cache:'no-store'})).status;window.fixtureVoteAcks=[];const original=window.fetch;window.fetch=async(path,options)=>{const reply=await original(path,options);if(path===apiBase+'/api/vote'&&reply.ok)fixtureVoteAcks.push(JSON.parse(options.body).proposal);return reply}})()");
            That((await owner.Eval("fixtureOrphan('/api/events?after=0','GET')")).I()==200,"A browser-disposed writer must retain the existing lease");
            await guest.Input(obj,"Name","confirmed after recovery");await guest.Button(obj,"Name");
            await guest.Wait(field+".pending?.id!=null");
            string proposed=(await guest.Eval(field+".pending.id")).S();
            await owner.Wait("fixtureVoteAcks.includes("+J(proposed)+")");
            That((await guest.Eval(field+".pending?.id!=null&&!"+field+".pending.sent&&"+field+".dirty"))!.GetValue<bool>()&&Frames(store).Count==0,
                "Orphaned writer did not keep the actual target awaiting consent");
            That((await owner.Eval("fixtureOrphan('/api/disconnect','POST')")).I()==200,"Explicit orphan release failed");
            await guest.Wait("!"+field+".pending&&"+field+".dirty&&"+field+".input.value==='confirmed after recovery'");
            That((await owner.Eval("fixtureOrphan('/api/events?after=0','GET')")).I()==401&&Frames(store).Count==0,"Release did not cancel the old proposal and fence its generation");
            // A new proposal after the observed release must commit with
            // only the actual connected owner voting. No expiry/sleep/retry.
            await guest.Button(obj,"Name");
            try{await guest.Confirm(obj,"Name","confirmed after recovery");await owner.Confirm(obj,"Name","confirmed after recovery");}
            catch(TimeoutException error){
                string state="(()=>{const f="+field+";return {connected,dirty:f?.dirty,pending:!!f?.pending,sent:f?.pending?.sent??false,decision:!!f?.incoming,version:f?.saved?.version,status:f?.state?.textContent}})()";
                throw new InvalidOperationException("Chat reconnect Save after explicit session release: guest="+(await guest.Eval(state))+"; owner="+(await owner.Eval(state))+"; frames="+Frames(store).Count,error);
            }
            await guest.Wait("!"+field+".dirty&&!"+field+".pending");
            That(Frames(store).Count==1,"Reconnect Save did not produce exactly one confirmed delta");
            await ConcurrentSaves(owner,guest);
            await observer.Confirm(obj,"Name","parallel editor");await observer.Confirm(obj,"Flag",true);
            That((await observer.Eval("chatObserved.size===0&&!"+Page.State(obj,"Name")+".canWrite"))!.GetValue<bool>(),
                "Scoped TLS observer received chat or edit access");
            unusedInvitation=(await host.ParticipantReply("invite shared Pending viewer",true))["invitation"].S();
            Same(source,original);
        }
        await using(var host=await StartHome(config,ownerPort))
        {
            await Locked(host);
            await using var owner=await Owner(host);
            await using(var stale=await tlsBrowser.NewPage(tls))
                That(await Api(stale,"/project/shared/api/join",new{invitation=unusedInvitation})==401,"Unused invitation survived restart");
            await using var guest=await tlsBrowser.NewPage(tls);
            async Task<int> ExternalConnect()=> (await guest.Eval("(async()=> (await fetch('/project/shared/api/connect',{method:'POST',headers:{Authorization:'Bearer '+ "+J(guestToken!)+",'Content-Type':'application/json'},body:'{}'})).status)()")).I();
            That(await ExternalConnect()==403,"Restart opened an external room without consent");
            await host.ParticipantReply("room shared open",true);
            await guest.Login(guestToken!);
            await guest.Wait("connected");
            That((await guest.Eval("sessionIdentity.endsWith("+J(":"+guestIdentity)+")&&chatObserved.size===0"))!.GetValue<bool>(),"Restart lost participant identity or leaked archive");
            await guest.Open(obj);await guest.Confirm(obj,"Name","parallel editor");await guest.Confirm(obj,"Flag",true);
            That(Frames(store).Count==3,"Concurrent saves were lost or duplicated on restart");
            That(await Download(guest,attachmentMessage!)=="403"&&await Download(guest,oldMessage!)=="403","Restart guest obtained earlier-session attachment");
            await owner.Eval("document.querySelector('#shared-chat').open=true");await owner.Click("document.querySelector('#chat-history')");
            await owner.Wait("document.querySelector('#chat-messages').textContent.includes('prior host message')&&document.querySelector('#chat-messages').textContent.includes('after reconnect')");
            That(await Download(owner,attachmentMessage!)==attachmentText,"Owner durable attachment missing after restart");
            await Chat(guest,"new session message");await owner.Wait("document.querySelector('#chat-messages').textContent.includes('new session message')");
            await host.ParticipantReply("room shared close",true);
            await guest.Wait("!connected");
            That(await ExternalConnect()==403,"Guest retained access to closed room");
            await host.ParticipantReply("room shared open",true);
            That(await ExternalConnect()==403,"Guest reused a terminated credential");
            await host.ParticipantReply("room shared close",true);
            pass("Closed local-only startup, explicit independent TLS reopen, close invalidates old participant credentials and keeps owner");
            Same(source,original);
        }
        await using(var host=await StartHome(config,ownerPort))
        {
            await host.ParticipantReply("owner shared "+secret,true);
            string claim=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            await host.Command("owner-pair shared "+claim);
            _=await host.ParticipantReply("participants shared",true);
            await using var creator=await browser.NewPage(host.Url+"#launch="+claim);
            await creator.Wait("editors.get('shared')?.ready===true");
            string El(string id)=>"document.getElementById('"+id+"')";
            Task Click(string id)=>creator.PointerClick(El(id));
            await Click("participants-toggle");
            await creator.Wait("!document.getElementById('room-toggle').disabled");
            await Click("room-toggle");
            await creator.Wait("!document.getElementById('viewer-issue').disabled");
            await creator.Fill(El("viewer-target"),"tls");
            await creator.Wait("!document.getElementById('viewer-address').hidden");
            await Click("viewer-address-copy");
            await creator.Wait("document.getElementById('viewer-message').textContent.includes('주소를 복사')");
            That(await creator.ReadFixtureClipboard()==tls+"#guest","Invitation address is not the public TLS page");
            async Task<string> Issue()
            {
                await Click("viewer-issue");
                await creator.Wait("!document.getElementById('viewer-secret').hidden");
                await Click("viewer-copy");
                await creator.Wait("document.getElementById('viewer-message').textContent.includes('초대장을 복사')");
                var code=await creator.ReadFixtureClipboard();
                That(code.StartsWith("CF-EDITOR-1|"+tls+"|")&&code.Split('|').Length==6,"Bad private invitation");
                That(!(await creator.Eval("document.body.innerText.includes('CF-EDITOR-1|')"))!.GetValue<bool>(),"Invitation in page text");
                return code;
            }
            var packet=await Issue();
            await using var peer=await tlsBrowser.NewPage(tls+"#guest");
            await peer.Wait("document.getElementById('token').parentElement.hidden&&document.getElementById('connect').hidden&&document.activeElement===document.getElementById('pasted-pass')");
            await peer.Capture(Path.Combine(tools.Evidence,"guest-entry.png"));
            async Task Submit(string code,string expected)
            {
                await peer.PointerClick(El("pasted-pass"));await peer.CommitText(code);await peer.Enter();
                await peer.Wait("document.getElementById('pasted-pass').value===''&&"+expected);
            }
            string Status(string prefix)=>"document.getElementById('status').innerText.includes("+J(prefix)+")";
            string Alter(int index,string value){var a=packet.Split('|');a[index]=value;return string.Join("|",a);}
            await Submit(Alter(1,tls+"x"),Status("참가 주소"));
            await Submit(Alter(2,"other"),Status("인증서"));
            await Submit(Alter(3,"other"),Status("다른 방"));
            await Submit(Alter(4,"1000000000000"),Status("만료"));
            That((await creator.Eval("(async()=> (await fetch('/project/shared/api/join',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({invitation:"+J(packet.Split('|')[5])+"})})).status)()")).I()==401,"Wrong channel consumed ticket");
            await Submit(packet,"connected&&!canWrite");
            await peer.Wait("!document.getElementById('disconnect').disabled");
            await peer.PointerClick(El("disconnect"));
            await peer.Wait("!connected&&!document.getElementById('resume-pass').hidden");
            await peer.PointerClick(El("resume-pass"));await peer.Wait("connected&&!canWrite");
            That(await Api(peer,"/project/shared/api/join",new{invitation=packet.Split('|')[5]})==401,"Consumed again");
            await creator.Wait("document.getElementById('viewer-secret').hidden",20);
            var pending=await Issue();
            await creator.PointerClick("document.querySelector('#viewer-pending button')");
            await creator.Wait("document.getElementById('viewer-secret').hidden");
            That(await Api(peer,"/project/shared/api/join",new{invitation=pending.Split('|')[5]})==401,"Withdrawn ticket admitted");
            await creator.Wait("!editors.get('shared').participantSending&&editors.get('shared').participants.roomOpen");
            await Click("room-toggle");
            await creator.Wait("!editors.get('shared').participantSending");
            Console.WriteLine("GUI CLOSE "+await creator.Eval("({open:editors.get('shared').participants.roomOpen,notice:document.getElementById('viewer-message').textContent})"));
            Console.WriteLine("GUI EVENT "+await peer.Eval("(async()=>({status:(await fetch(apiBase+'/api/events?after=0',{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}})).status,connected}))()"));
            await creator.Wait("!editors.get('shared').participants.roomOpen");
            await peer.Wait("!connected");
            await Click("room-toggle");
            await creator.Wait("!editors.get('shared').participantSending&&editors.get('shared').participants.roomOpen");
            await peer.PointerClick(El("resume-pass"));
            await peer.Wait("!redeeming&&!connected&&"+Status("재접속할 수 없습니다"));
            await Click("room-toggle");
            await creator.Wait("!editors.get('shared').participantSending&&!editors.get('shared').participants.roomOpen");
            Same(source,original);
            pass("Paired Home TLS GUI public address, secret copy, keyboard redemption, wrong address, leaf, generation, expiry and route, resume, replay, withdraw and close");
        }
        // The fixture never listens on a shared cloud/LAN interface.
        pass("explicit creator unlock on start and restart, single-use and process-bound TLS invitations, isolated TLS listener rejects host authority, scoped observer deltas without chat or editing, host-only chat archive and exact attachments, session-only guest recovery, orphan writer release, concurrent target-only saves and closed-draft veto, durable restart and source unchanged");
    }
}
