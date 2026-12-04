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
        var request=new CertificateRequest("CN=127.0.0.1",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(IPAddress.Loopback);request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},false));
        using var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddHours(2));
        HostTools.WriteFixture(certPath,cert.Export(X509ContentType.Pkcs12));
        if(OperatingSystem.IsLinux())File.SetUnixFileMode(certPath,UnixFileMode.UserRead|UnixFileMode.UserWrite);
        string pin=Convert.ToBase64String(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
        // Isolated TLS test only: loopback second port with exact synthetic
        // fixture SPKI trust, not a production certificate bypass or LAN exposure.
        int port,ownerPort;
        using(var listener=new TcpListener(IPAddress.Loopback,0))
        using(var ownerListener=new TcpListener(IPAddress.Loopback,0))
        {listener.Start();ownerListener.Start();port=((IPEndPoint)listener.LocalEndpoint).Port;ownerPort=((IPEndPoint)ownerListener.LocalEndpoint).Port;}
        File.WriteAllText(config,J(new{lan=new{address="127.0.0.1",port,certificateFile=certPath},projects=new[]{
            new{id="shared",label="Chat",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,
                collaborationOwnerHash=hash,lanEnabled=true}
        }}));
        string tls=$"https://127.0.0.1:{port}/project/shared/",obj=Id("Other");
        await using var tlsBrowser=await Browser.Launch(tools,pin);
        string? guestToken=null,guestIdentity=null,oldMessage=null,attachmentMessage=null;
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
            That((await guest.Eval("location.protocol==='https:'&&document.querySelector('#chat-history').hidden&&chatObserved.size===0"))!.GetValue<bool>(),"Guest inherited prior chat or transport differs");
            That(await Api(guest,"/project/shared/api/chat/history")==403,"Guest archive access allowed");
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
            await guest.Wait("!connected");
            await guest.Click("document.querySelector('#connect')");await guest.Wait("connected&&document.querySelector('#status').textContent.includes('접속 복구')");
            await guest.Wait(Page.State(obj,"Name")+".dirty&&"+Page.State(obj,"Name")+".input.value==='local draft'");
            That((await guest.Eval("session!=="+J(previous)+"&&chatObserved.size===0"))!.GetValue<bool>(),"Recovery did not fence prior session or hide prior chat");
            That(await Download(guest,attachmentMessage)=="403","Earlier session attachment remained available");
            await Chat(owner,"after reconnect");await guest.Wait("document.querySelector('#chat-messages').textContent.includes('after reconnect')");
            await guest.Button(obj,"Name","초안 취소");await owner.Open(obj);
            await guest.Save(obj,"Name","confirmed after recovery","confirmed after recovery");await owner.Confirm(obj,"Name","confirmed after recovery");
            Same(source,original);
        }
        await using(var host=await StartHome(config,ownerPort))
        {
            await using var owner=await Owner(host);
            await using var guest=await tlsBrowser.NewPage(tls);await guest.Login(guestToken!);
            await guest.Wait("connected");
            That((await guest.Eval("sessionIdentity.endsWith("+J(":"+guestIdentity)+")&&chatObserved.size===0"))!.GetValue<bool>(),"Restart lost participant identity or leaked archive");
            await guest.Open(obj);await guest.Confirm(obj,"Name","confirmed after recovery");
            That(await Download(guest,attachmentMessage!)=="403"&&await Download(guest,oldMessage!)=="403","Restart guest obtained earlier-session attachment");
            await owner.Eval("document.querySelector('#shared-chat').open=true");await owner.Click("document.querySelector('#chat-history')");
            await owner.Wait("document.querySelector('#chat-messages').textContent.includes('prior host message')&&document.querySelector('#chat-messages').textContent.includes('after reconnect')");
            That(await Download(owner,attachmentMessage!)==attachmentText,"Owner durable attachment missing after restart");
            await Chat(guest,"new session message");await owner.Wait("document.querySelector('#chat-messages').textContent.includes('new session message')");
            Same(source,original);
        }
        // The fixture never listens on a shared cloud/LAN interface.
        pass("creator-only durable chat and exact attachments, live guest-only session view, no old archive/file on recovery or restart, same durable participant, isolated TLS second listener rejects host authority, actual browser editor recovery and source unchanged");
    }
}
