using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task PublicProjection()
    {
        string source=Path.Combine(tools.Root,"public-projection-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        const string secretText="PRIVATE_BODY_SENTINEL";
        File.WriteAllText(Path.Combine(source,"bonus.csbody"),"string hidden = \""+secretText+"\"; if (hidden.Length>0) return 2; return 3;");
        string declaration=Path.Combine(source,"bonus.celem");
        File.WriteAllText(declaration,File.ReadAllText(declaration).Replace("{ provide","{ description \"Public bonus description\"; value editorHelp = \"<summary>Public function help</summary><returns>Integer result</returns>\"; provide"));
        string schemaPath=Path.Combine(source,"pair-schema.celem");
        File.WriteAllText(schemaPath,File.ReadAllText(schemaPath).Replace("{ field","{ description \"Shared pair description\"; value editorHelpCount = \"<summary>Count explanation</summary>\"; field"));
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Projection",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        string func=Id("Bonus"),impl=Id("BonusBody"),schema=Id("PairSchema"),obj=Id("Anchorone"),field=Page.State(impl,"body:common");
        string Inside(string exp)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(exp)+")";
        string query=J(new{id=func,implementation=impl,variant="common"});
        string Projection(string id)=>"windows.get("+J(id)+").functionDocument.querySelector('.public-projection')";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
            return p;
        }
        async Task Open(Page p,string id)
        {await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));}
        async Task Read(Page p)
        {
            await p.Click(Inside("[...windows.get("+J(func)+").functionDocument.querySelectorAll('button')].find(b=>b.textContent==='공개 알고리즘 · common')"));
            await p.Wait(Inside(Projection(func)+".querySelector('[data-projection-status]')!==null"));
        }
        string cache=Path.Combine(store,"projection.journal");
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await Open(p,func);await Open(p,impl);await Open(p,schema);await Open(p,obj);
            await p.Click(Inside("[...windows.get("+J(schema)+").functionDocument.querySelectorAll('button')].find(b=>b.textContent==='공개 스키마 도움말')"));
            await p.Wait(Inside(Projection(schema)+".textContent.includes('Count explanation')&&"+Projection(schema)+".textContent.includes('Shared pair description')"));
            await Read(p);
            That(!File.Exists(cache),"Public read implicitly created projection or compiler work");
            await p.Click(Inside("[..."+Projection(func)+".querySelectorAll('button')].find(b=>b.textContent.includes('의미 투영 요청'))"));
            await p.Wait(Inside(Projection(func)+".textContent.includes('conditional branch')&&"+Projection(func)+".textContent.includes('Public function help')"));
            That(File.Exists(cache)&&Frames(store).Count==0,"Projection mutated project revisions");
            string response=(await p.Eval(Inside("(async()=>JSON.stringify(await call('/api/public-projection',"+query+")))()"))).S();
            That(!response.Contains(secretText)&&!response.Contains("string hidden")&&response.Contains("syntax only")&&response.Contains("Integer result"),"Public projection leaked private source or missing XML help");
            var viewerInvitation=await host.ParticipantReply("invite shared Viewer viewer",true);
            await using var viewer=await browser.NewPage(host.Url+"project/shared/");
            await viewer.Fill("document.querySelector('#token')",viewerInvitation["invitation"].S());await viewer.Click("document.querySelector('#join')");await viewer.Wait("connected");
            var shared=await viewer.Eval("(async()=>await call('/api/public-projection',"+query+"))()");
            That(shared?["status"].S()=="current"&&!shared.ToJsonString().Contains(secretText),"Authorized shared read missing or leaked source");
            var unauthorized=await viewer.Eval("(async()=>String((await fetch('/home/projection/maintain',{method:'POST',headers:{Authorization:'Bearer '+token,'Content-Type':'application/json'},body:JSON.stringify({id:'shared'})})).status))()");
            That(unauthorized.S()=="401","Viewer obtained maintenance authority");
            var savedCache=File.ReadAllBytes(cache);
            // Two confirmed edits of one selected function coalesce; local draft and
            // unrelated data changes are not callback requests.
            await p.Fill(Inside(field+".input"),"return 71;");await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value==='return 71;'"));
            await p.Fill(Inside(field+".input"),"if(true)return 72;return 73;");await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value==='if(true)return 72;return 73;'"));
            await p.Fill(Inside(Page.State(obj,"Count")+".input"),"8");await p.Click(Inside(Page.State(obj,"Count")+".save"));await p.Wait(Inside(Page.State(obj,"Count")+".saved.value===8"));
            await p.Fill(Inside(field+".input"),"return 999; // PRIVATE_DRAFT");
            That(File.ReadAllBytes(cache).SequenceEqual(savedCache),"Ordinary Save or typing performed projection publication");
            var pending=await p.Eval(Inside("(async()=>await call('/api/public-projection',"+query+"))()"));
            That(pending?["status"].S()=="pending"&&pending["artifact"] is null,"Old artifact visible after confirmed body revision");
            await p.Click("document.querySelector('#project-title')");
            await p.Click("document.querySelector('#projection-maintain')");
            await p.Wait(Inside(Projection(func)+".textContent.includes('syntax-projected')&&"+Projection(func)+".textContent.includes('r2')"));
            That((await p.Eval("document.querySelector('#status').textContent.includes('1개 처리')&&document.querySelector('#status').textContent.includes('0개 대기')"))!.GetValue<bool>(),"Batch did not coalesce one function");
            var current=await p.Eval(Inside("(async()=>await call('/api/public-projection',"+query+"))()"));
            That(current?["status"].S()=="current"&&current["sourceRevision"].I()==2&&current["sourceVersion"].I()==3&&!current.ToJsonString().Contains("PRIVATE_DRAFT"),"Batch did not use exact confirmed body");
            That((await p.Eval(Inside(field+".dirty&&"+field+".input.value.includes('PRIVATE_DRAFT')")) )!.GetValue<bool>(),"Projection discarded local draft");
            await p.Click(Inside(field+".reset"));
            var invite=await host.ParticipantReply("invite shared Reader scoped-viewer "+obj,true);
            await using var scoped=await browser.NewPage(host.Url+"project/shared/");
            await scoped.Fill("document.querySelector('#token')",invite["invitation"].S());await scoped.Click("document.querySelector('#join')");await scoped.Wait("connected");
            var denied=await scoped.Eval("(async()=>{try{await call('/api/public-projection',"+query+");return false}catch{return true}})()");
            That(denied!.GetValue<bool>(),"Scoped participant saw hidden function");
            await p.Fill(Inside(field+".input"),"return ;;; {");await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value==='return ;;; {'"));
            await p.Click("document.querySelector('#project-title')");
            await p.Click("document.querySelector('#projection-maintain')");
            await p.Wait(Inside(Projection(func)+".textContent.includes('invalid-syntax')&&"+Projection(func)+".textContent.includes('r4')"));
            That(Frames(store).Count==4,"Projection used project confirmation or modified unrelated data");Same(source,original);
        }
        File.WriteAllText(config,File.ReadAllText(config).Replace("\"localSupervision\":true","\"localSupervision\":true,\"projectionMaintenance\":true"));
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await Open(p,func);await Read(p);
            var current=await p.Eval(Inside("(async()=>await call('/api/public-projection',"+query+"))()"));
            That(current?["status"].S()=="current"&&current["artifact"]?["status"].S()=="invalid-syntax"&&current["sourceRevision"].I()==4,"Exact durable projection did not reopen");
            await Open(p,impl);await Open(p,obj);
            var priorCache=File.ReadAllBytes(cache);
            await p.Fill(Inside(field+".input"),"return 81;");
            await Task.Delay(450);
            That(File.ReadAllBytes(cache).SequenceEqual(priorCache),"Automatic callback observed unconfirmed typing");
            await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value==='return 81;'"));
            await p.Wait(Inside(Projection(func)+".textContent.includes('syntax-projected')&&"+Projection(func)+".textContent.includes('r5')"));
            byte[] afterCallback=File.ReadAllBytes(cache);
            await p.Fill(Inside(Page.State(obj,"Count")+".input"),"9");await p.Click(Inside(Page.State(obj,"Count")+".save"));await p.Wait(Inside(Page.State(obj,"Count")+".saved.value===9"));
            await Task.Delay(450);
            That(File.ReadAllBytes(cache).SequenceEqual(afterCallback),"Data-only Save dispatched automatic function projection");
            Same(source,original);
        }
        pass("historical source-free C# syntax tree and shared declaration/XML help, explicit local authorized coalesced confirmed-function callback, draft and data isolation, exact stale/invalid syntax handling, scoped refusal, durable reopen and explicit opt-in automatic local callback only on confirmed function Save");
    }
}
