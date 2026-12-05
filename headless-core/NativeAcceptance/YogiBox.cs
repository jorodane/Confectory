using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task YogiBox()
    {
        string source=Path.Combine(tools.Root,"native-yogi-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Yogi",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string obj=Id("Anchorone"),other=Id("Anchortwo"),message="",guestToken="",pixelsHash="",guestIdentity="";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Receipt(string id)=>"document.querySelector("+J("[data-yogi-receipt=\""+id+"\"]")+")";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(1800,1050);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait("editors.get('shared')?.ready===true");
            return p;
        }
        async Task<(Page Page,JsonNode Invitation)> Invite(HomeHost host,string label,string mode,string? element=null)
        {
            var invitation=await host.ParticipantReply("invite shared "+label+" "+mode+(element is null?"":" "+element),true);
            var page=await browser.NewPage(host.Url+"project/shared/");await page.Fill(E("token"),invitation["invitation"].S());await page.Click(E("join"));
            await page.Wait("connected");return(page,invitation);
        }
        long SharedLength()=>new FileInfo(Path.Combine(store,"collaboration.journal")).Length;
        int port;
        await using(var host=await StartHome(config))
        {
            port=new Uri(host.Url).Port;
            await using var p=await Owner(host);
            var invited=await Invite(host,"Recipient","editor");await using var guest=invited.Page;guestIdentity=invited.Invitation["participant"].S();
            guestToken=(await guest.Eval("token")).S();
            var observer=await Invite(host,"Bystander","viewer");await using var bystander=observer.Page;
            var limitedInvite=await Invite(host,"Limited","scoped-viewer",other);await using var limited=limitedInvite.Page;
            That((await limited.Eval(E("yogi-box")+".hidden"))!.GetValue<bool>(),"Scoped reader offered Yogi");
            That(await Api(limited,"/project/shared/api/yogi/prepare",new{targets=new[]{obj}})==403,"Scoped prepare accepted");
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
            await p.Eval(Inside(E("shared-chat")+".open=true;"+E("yogi-box")+".open=true"));
            await p.Eval(Inside("window.yogiWire=[];const oldYogiFetch=window.fetch;window.fetch=async(path,opt)=>{if(String(path).includes('/api/yogi/'))yogiWire.push({path:String(path),keys:opt?.body?Object.keys(JSON.parse(opt.body)):[]});return oldYogiFetch(path,opt)}"));
            long before=SharedLength();int rev=Frames(store).Count;
            await p.Click(Inside(E("yogi-add-ey")));await p.Wait(Inside("yogiState.ids.includes("+J(obj)+")"));
            await p.Fill(Inside(E("yogi-text")),"Explicit local EY / LaY");
            // Unsaved source values cannot accidentally become a capture.
            await p.Fill(Inside(Page.State(obj,"Count")+".input"),"777");await p.Click(Inside(E("yogi-capture")));
            await p.Wait(Inside(E("yogi-status")+".textContent.includes('깨끗한')&&yogiState.image===null"));
            await p.Click(Inside(Page.State(obj,"Count")+".reset"));await p.Wait(Inside("!"+Page.State(obj,"Count")+".dirty"));
            async Task Capture()
            {
                await p.Click(Inside(E("yogi-capture")));
                try{await p.Wait(Inside("!yogiState.capturing&&yogiState.image!==null"),45);}
                catch(Exception error){await p.Capture(Path.Combine(tools.Root,"yogi-capture-failure.png"));throw new InvalidOperationException("Capture observation: "+(await p.Eval(Inside(E("yogi-status")+".textContent"))).S(),error);}
                That((await p.Eval(Inside("(()=>{const c=document.querySelector('#yogi-items canvas'),rgba=c.getContext('2d').getImageData(0,0,c.width,c.height).data;return new Set(rgba).size>4})()")) )!.GetValue<bool>(),"LaY captured only a uniform blank");
            }
            await Capture();pixelsHash=(await p.Eval(Inside("yogiState.image.hash"))).S();
            // Hold the actual completed rasterization while a local field
            // is changed and restored; the net value alone is not proof
            // that no transient private input entered the capture.
            await p.Eval(Inside("window.actualYogiCapture=html2canvas;window.releaseFixtureCapture=null;html2canvas=async(...args)=>{const result=await actualYogiCapture(...args);await new Promise(resolve=>releaseFixtureCapture=resolve);return result}"));
            await p.Click(Inside(E("yogi-capture")));await p.Wait(Inside("typeof releaseFixtureCapture==='function'"));
            await p.Fill(Inside(Page.State(obj,"Count")+".input"),"778");await p.Click(Inside(Page.State(obj,"Count")+".reset"));
            await p.Wait(Inside("!"+Page.State(obj,"Count")+".dirty"));await p.Eval(Inside("releaseFixtureCapture();html2canvas=actualYogiCapture"));
            await p.Wait(Inside("!yogiState.capturing&&"+E("yogi-status")+".textContent.includes('확정 상태 변경')"));
            That((await p.Eval(Inside("yogiState.image.hash==="+J(pixelsHash))))!.GetValue<bool>(),"Transient input replaced previous clean LaY");
            That(SharedLength()==before&&Frames(store).Count==rev&&(await p.Eval(Inside("yogiWire.every(row=>row.path.endsWith('/prepare')&&row.keys.join(',')==='targets')")) )!.GetValue<bool>(),"Private Yogi content sent before handoff");
            async Task Seal()
            {
                await p.Click(Inside(E("yogi-seal")));await p.Wait(Inside("yogiState.sealed!==null"));
                await p.Fill(Inside(E("yogi-recipient")),guestIdentity);
            }
            await Seal();
            // Exact confirmed basis changes: old seal and image are retained,
            // not silently rebased or transmitted.
            await guest.Open(other);await guest.Save(other,"Count","11",11);
            await p.Click(Inside(E("yogi-send")));await p.Wait(Inside(E("yogi-status")+".textContent.includes('revision changed')"));
            That(SharedLength()==before&&(await p.Eval(Inside("yogiState.sealed!==null&&yogiState.image.hash==="+J(pixelsHash))))!.GetValue<bool>(),"Stale Yogi lost private contents or sent");
            await p.Click(Inside(E("yogi-unseal")));await p.Click(Inside("[...document.querySelectorAll('#yogi-items button')].find(b=>b.textContent==='이미지 제거')"));
            await Capture();pixelsHash=(await p.Eval(Inside("yogiState.image.hash"))).S();await Seal();
            // An invalid hash is independently rejected by native package
            // validation; it must not consume the request or publish.
            var badStatus=await p.Eval(Inside("(async()=>{const image=yogiState.image,body={id:crypto.randomUUID().replaceAll('-',''),recipient:yogiState.recipient,text:'bad',targets:yogiState.ids,revision:yogiState.sealed.revision,image:{id:image.id,width:image.width,height:image.height,pixels:image.pixels,hash:'0'.repeat(64)}};const r=await fetch(apiBase+'/api/yogi/send',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify(body)});return {status:r.status,response:(await r.text()).slice(0,256)}})()"));
            That(badStatus!["status"].I()==409&&SharedLength()==before,"Invalid native RGB hash result: "+badStatus!.ToJsonString()+", journal "+before+"/"+SharedLength());
            var invalidNative=await p.Eval(Inside("(async()=>{const r=await fetch(apiBase+'/api/yogi/send',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify({id:crypto.randomUUID().replaceAll('-',''),recipient:yogiState.recipient,text:'bad'+String.fromCharCode(0),targets:yogiState.ids,revision:yogiState.sealed.revision,image:null})});return {status:r.status,code:(await r.json()).code}})()"));
            That(invalidNative!["status"].I()==409&&invalidNative["code"].S()=="native_package"&&SharedLength()==before,"Native package text validation bypassed");
            // Drop only the first successful response after its real durable
            // commit. Retrying the identical request ID must not duplicate.
            await p.Eval(Inside("window.dropYogiAck=true;const previousYogiFetch=window.fetch;window.fetch=async(path,opt)=>{const response=await previousYogiFetch(path,opt);if(dropYogiAck&&String(path).endsWith('/api/yogi/send')&&response.ok){dropYogiAck=false;throw Error('fixture response lost')}return response}"));
            await p.Click(Inside(E("yogi-send")));await p.Wait(Inside(E("yogi-status")+".textContent.includes('fixture response lost')"));
            string uncertain=(await p.Eval(Inside("yogiState.request.id"))).S();long durable=SharedLength();
            await guest.Wait(Receipt(uncertain)+"!==null");
            await p.Click(Inside(E("yogi-send")));
            try{await p.Wait(Inside(E("yogi-status")+".textContent.includes('확정 전달')&&yogiState.ids.length===0"),8);}
            catch(Exception error){throw new InvalidOperationException("Yogi send observation: "+(await p.Eval(Inside(E("yogi-status")+".textContent"))).S(),error);}
            message=(await p.Eval(Inside("document.querySelector('[data-yogi-receipt]').dataset.yogiReceipt"))).S();
            That(message==uncertain&&SharedLength()==durable,"Yogi retry duplicated or changed confirmed receipt");
            await guest.Wait(Receipt(message)+"!==null");
            That(SharedLength()>before&&Frames(store).Count==rev+1,"Yogi did not use separate confirmed delivery journal");
            That((await bystander.Eval("yogiState.receipts.size===0"))!.GetValue<bool>()&&await Api(bystander,"/project/shared/api/yogi/read?message="+message)==403,"Recipient-specific Yogi exposed to bystander");
            That(await Api(guest,"/project/shared/api/yogi/history")==403,"Guest archive exposed");
            await guest.Eval(E("shared-chat")+".open=true;"+E("yogi-box")+".open=true");
            await guest.Click(Receipt(message)+".querySelector('button')");await guest.Wait("document.querySelector('[data-yogi-image]')!==null");
            var observed=await guest.Eval("(async()=>{const c=document.querySelector('[data-yogi-image]'),rgba=c.getContext('2d').getImageData(0,0,c.width,c.height).data,rgb=new Uint8Array(c.width*c.height*3);for(let i=0;i<c.width*c.height;i++){rgb[i*3]=rgba[i*4];rgb[i*3+1]=rgba[i*4+1];rgb[i*3+2]=rgba[i*4+2]}return [...new Uint8Array(await crypto.subtle.digest('SHA-256',rgb))].map(n=>n.toString(16).padStart(2,'0')).join('')})()");
            That(observed.S()==pixelsHash,"Received historical LaY pixels differ");
            await guest.Click("document.querySelector("+J("[data-yogi-open=\""+obj+"\"]")+")");await guest.Wait("windows.has("+J(obj)+")");
            await guest.Click(E("disconnect"));await guest.Wait(E("workspace")+".hidden");
            await guest.Login(guestToken);
            That((await guest.Eval("yogiState.receipts.size===0"))!.GetValue<bool>()&&await Api(guest,"/project/shared/api/yogi/read?message="+message)==403,"Guest rejoin inherited old private Yogi");
            Same(source,original);
        }
        await using(var host=await StartHome(config,port))
        {
            await using var p=await Owner(host);
            await p.Eval(Inside(E("shared-chat")+".open=true;"+E("yogi-box")+".open=true"));
            await p.Click(Inside(E("yogi-history")));await p.Wait(Inside(Receipt(message)+"!==null"));
            await p.Click(Inside(Receipt(message)+".querySelector('button')"));await p.Wait(Inside("document.querySelector('[data-yogi-image]')!==null"));
            Same(source,original);
        }
        pass("native YogiBox sealed exact local recipient EY/LaY, actual bounded DOM RGB capture, clean source and transient draft fencing, stale seal/hash/native text refusal, no pre-send content, exact lost-response replay, exact received pixels and target open, bystander/guest archive refusal, owner restart and independent project journal");
    }
}
