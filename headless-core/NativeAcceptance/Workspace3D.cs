using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task Workspace3D()
    {
        // Explicit repository-owned native Bundle compilation is outside
        // project admission, the renderer's data reads and ordinary Save.
        var prepared=await tools.Probe("--prepare-workspace3d");
        That(prepared["prepared"]!.GetValue<bool>()&&prepared["resources"].I()==11,"Fixed native renderer bundle not prepared");
        string bundle=prepared["output"].S();
        var verified=await tools.Probe("--verify-workspace3d-bundle",bundle);
        That(verified["valid"]!.GetValue<bool>()&&verified["fingerprint"].S()==prepared["fingerprint"].S(),"Prepared bundle identity differs");
        var reused=await tools.Probe("--prepare-workspace3d");
        That(reused["reused"]!.GetValue<bool>()&&reused["output"].S()==bundle,"Renderer not reused");
        var altered=Parse(File.ReadAllText(bundle)).AsObject();altered.Remove("workspace-3d/office.js");
        string tampered=Path.Combine(tools.Root,"incomplete-renderer.json");File.WriteAllText(tampered,altered.ToJsonString());
        await tools.Refuse("--verify-workspace3d-bundle",tampered);
        altered=Parse(File.ReadAllText(bundle)).AsObject();altered["workspace-3d/office.js"]!["base64"]="YQ==";File.WriteAllText(tampered,altered.ToJsonString());
        await tools.Refuse("--verify-workspace3d-bundle",tampered);

        string source=Path.Combine(tools.Root,"workspace-3d"),store=source+"-store",category=Id("Officezone"),one=Id("Anchorone"),two=Id("Anchortwo");
        await tools.Emit(source);
        Append(source,"project.cproj","element Officezone category \"office-zone.celem\"; always Integrated.App::Officezone;");
        Write(source,"office-zone.celem",$"category {category} {{ description \"Office projection\"; value editorBrowserGroup = \"concept\"; }}");
        Append(source,"anchorone.celem",$"value editorFolder = {J(category)};");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string profile=source+"-browser",committedLayout="";int port;
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Room(string id)=>"document.querySelector("+J("[data-office-map-list='"+id+"']")+")";
        string Canvas="document.querySelector('#office-host .office-scene>canvas')";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await using var persistent=await Browser.Launch(tools,persistentProfile:profile);
            await using var p=await persistent.NewPersistentPage(server.Url);await p.Login(server.Token("writerA"));await using var q=await Login(server,"writerB");await using var limited=await Login(server,"limited");
            await p.Viewport(1600,1000);await p.Open(one);await q.Open(two);await p.Input(one,"Count","19");await Monitor(p);
            That((await p.Eval("!"+E("office-open")+".hidden&&"+E("office-host")+".hidden"))!.GetValue<bool>(),"Prepared view not offered as optional");
            That((await limited.Eval(E("office-open")+".hidden"))!.GetValue<bool>(),"Scoped reader offered full office projection");
            await p.Click(E("office-open"));
            await p.Wait(E("office-host")+".dataset.officeStatus==='ready'&&"+Canvas+"?.width>0",45);
            That((await p.Eval("officeSource().objects.some(o=>o.id==="+J(one)+"&&o.parent==="+J(category)+")&&officeSource().objects.every(o=>o.owned&&o.id.startsWith('Integrated.App::'))&&officeSource().helpers.length===0"))!.GetValue<bool>(),"Office projection substituted external/demo data");
            var manifest=Parse(File.ReadAllText(Path.Combine(tools.Repo,"packs","workspace-3d","ui","manifest.json")));
            string expectedHash=manifest["office.js"]!["sha256"].S();
            That((await p.Eval("(async()=>{const b=await (await fetch('/renderer/workspace3d/office.js')).arrayBuffer();return [...new Uint8Array(await crypto.subtle.digest('SHA-256',b))].map(v=>v.toString(16).padStart(2,'0')).join('')})()")).S()==expectedHash,"HTTP renderer bytes differ from native pack");
            That((await p.Eval("(async()=> (await fetch('/renderer/workspace3d/not-a-resource.js')).status)()")).I()==404,"Unknown renderer resource accepted");
            await p.Click(E("office-map"));await p.Wait("!document.querySelector('.office-map-dialog').hidden&&"+Room(category)+"!==null");
            await p.Click(Room(category));await p.Wait("document.querySelector('.office-map-dialog').hidden");
            var beforeCamera=(await p.Eval("JSON.stringify(officeState.view.camera())")).S();
            await p.Eval(Canvas+".focus()");
            await p.KeyPress("ArrowRight","ArrowRight",39);
            await p.Wait("JSON.stringify(officeState.view.camera())!=="+J(beforeCamera));
            That((await p.Eval("recorded.length===0&&"+Page.State(one,"Count")+".dirty&&"+Page.State(one,"Count")+".input.value==='19'"))!.GetValue<bool>(),"3D controls wrote to the project or lost draft");
            // An independent confirmed update arrives while the 3D display
            // is active; the ordinary document draft remains private.
            await q.Save(two,"Count","8",8);
            var moved=(await p.Eval("JSON.stringify(officeState.view.camera())")).S();
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden&&"+E("workspace-surface")+".hidden===false");
            That((await p.Eval(Page.State(one,"Count")+".input.value==='19'&&document.querySelector('#office-host .voxel-office').hidden"))!.GetValue<bool>(),"Panel restoration lost draft or failed to pause renderer");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await p.Eval("JSON.stringify(officeState.view.camera())==="+J(moved)))!.GetValue<bool>(),"Camera not restored in same local workspace");
            string selector(string css)=>"document.querySelector("+J(css)+")";
            string catalog=selector(".office-build-catalog"),plant=selector("[data-office-build-kind=plant]"),undo=selector("[data-office-undo]"),redo=selector("[data-office-redo]");
            string propCount="officeLayout().geometry.props.length";
            await p.Wait(propCount+"===0");
            async Task Place()
            {
                await p.Click(E("office-map"));await p.Wait("!document.querySelector('.office-map-dialog').hidden");
                await p.Click(Room("__lobby"));await p.Wait("document.querySelector('.office-map-dialog').hidden");
                await p.Click(E("office-zoom"));var zoom=selector(".office-zoom-menu input[type=number]");
                await p.Fill(zoom,"90");await p.Click(E("office-zoom"));
                await p.Click(plant);await p.Wait(plant+".getAttribute('aria-pressed')==='true'");
                var label=selector(".office-room-label[data-office-id='__lobby']");
                await p.Eval(Canvas+".scrollIntoView({block:'center'})");await p.Wait(label+"?.getBoundingClientRect().width>0");
                var center=await p.Eval("(()=>{const r="+label+".getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2}})()");
                foreach(var (dx,dy) in new[]{(-70,35),(70,35),(-110,30),(110,30),(0,85),(-60,-40),(60,-40),(-120,0),(120,0)})
                {
                    await p.PointerClickAt(center!["x"].D()+dx,center["y"].D()+dy);
                    if((await p.Eval(plant+".getAttribute('aria-pressed')!=='true'"))!.GetValue<bool>())break;
                }
                try{await p.Wait(plant+".getAttribute('aria-pressed')!=='true'&&!"+undo+".disabled",5);}
                catch(Exception error){await p.Capture(Path.Combine(tools.Root,"arrangement-placement-failure.png"));throw new InvalidOperationException("Placement observation "+(await p.Eval("JSON.stringify({center:"+center!.ToJsonString()+",camera:officeState.view.camera(),label:"+label+".getBoundingClientRect().toJSON(),canvas:"+Canvas+".getBoundingClientRect().toJSON(),hint:document.querySelector('[data-office-build-hint]').textContent,status:document.querySelector('#office-status').textContent})")).S(),error);}
            }
            await p.Click(E("office-arrange-bubble"));await p.Wait("!"+catalog+".hidden&&"+undo+".disabled");
            await Place();
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Provisional geometry persisted");
            await p.Click(undo);await p.Wait("!"+redo+".disabled");await p.Click(redo);await p.Wait(redo+".disabled");
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden");
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Paused private arrangement entered checkpoint");
            await p.Click(E("office-open"));await p.Wait("!"+catalog+".hidden");
            await p.Click(selector("[data-office-build-cancel]"));await p.Wait(catalog+".hidden");
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Cancel persisted furniture");
            await p.Click(E("office-arrange-bubble"));await Place();
            await p.Eval("window.originalOfficeStorage=Storage.prototype.setItem;Storage.prototype.setItem=function(key,value){if(key.endsWith(':workspace3d-geometry-v1'))throw new DOMException('fixture quota','QuotaExceededError');return originalOfficeStorage.call(this,key,value)}");
            await p.Click(selector("[data-office-build-confirm]"));await p.Wait(catalog+".hidden&&!"+E("office-retry-private")+".hidden");
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Failed private checkpoint replaced prior value");
            await p.Eval("Storage.prototype.setItem=originalOfficeStorage");await p.Click(E("office-retry-private"));await p.Wait(propCount+"===1");

            string committed=(await p.Eval("JSON.stringify(officeLayout().geometry.props)")).S();committedLayout=committed;
            // Same browser profile and same role: a second tab can read
            // confirmed geometry but must not compete as arrangement owner.
            await using(var twin=await persistent.NewPersistentPage(server.Url))
            {
                await twin.Login(server.Token("writerA"));await twin.Click(E("office-open"));await twin.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
                That((await twin.Eval(E("office-arrange-bubble")+".disabled&&JSON.stringify(officeLayout().geometry.props)==="+J(committed)))!.GetValue<bool>(),"Competing tab obtained private arrangement authority");
            }
            // A distinct browser has its own independent private state.
            await q.Click(E("office-open"));await q.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await q.Eval(propCount+"===0"))!.GetValue<bool>(),"Private arrangement leaked to independent browser");
            await q.Click(E("office-panels"));
            await p.Click(E("office-arrange-bubble"));await Place();
            await p.Eval("window.retiredPrivateConfirm=document.querySelector('[data-office-build-confirm]').onclick");
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden");
            await p.Eval("retiredPrivateConfirm()");await p.Click(E("office-open"));await p.Wait("!"+catalog+".hidden");
            That((await p.Eval("JSON.stringify(officeLayout().geometry.props)==="+J(committed)))!.GetValue<bool>(),"Hidden callback confirmed private draft");
            await p.Click(E("office-panels"));
            That((await p.Eval(Page.State(one,"Count")+".dirty&&"+Page.State(one,"Count")+".input.value==='19'"))!.GetValue<bool>(),"Private geometry staging affected project draft");
            await p.Save(one,"Count","19",19);await q.Open(one);await q.Confirm(one,"Count",19);
            // Reconnect recreates the renderer in this same tab. Confirmed
            // geometry survives; a provisional second prop never persists.
            await p.Click(E("disconnect"));await p.Wait(E("workspace")+".hidden");
            await p.Login(server.Token("writerA"));await p.Open(one);await p.Input(one,"Count","20");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await p.Eval("JSON.stringify(officeLayout().geometry.props)==="+J(committed)+"&&"+catalog+".hidden"))!.GetValue<bool>(),"Private checkpoint not restored on new renderer");
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden");
            await p.Eval("officeState.view.dispose();officeState.view=null");
            // Synthetic lack of WebGL exercises the real module's fallback,
            // not a simulated successful renderer.
            await p.Eval("window.savedCanvasContext=HTMLCanvasElement.prototype.getContext;HTMLCanvasElement.prototype.getContext=function(kind,...args){if(String(kind).startsWith('webgl')||kind==='experimental-webgl')return null;return savedCanvasContext.call(this,kind,...args)}");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='unavailable'&&"+E("workspace-surface")+".hidden===false",45);
            await p.Eval("HTMLCanvasElement.prototype.getContext=savedCanvasContext");
            That((await p.Eval(Page.State(one,"Count")+".dirty&&"+Page.State(one,"Count")+".input.value==='20'&&document.querySelector('#office-host .voxel-office')===null"))!.GetValue<bool>(),"WebGL failure lost draft or retained a broken view");
            await p.Input(one,"Count","19");
            That(Frames(store).Count==2,"Presentation created a confirmed journal entry");
            Same(source,original);
        }
        // Actual persistent browser and server process both restarted.
        // No sessionStorage survives this new tab.
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(server.Url))
        {
            await p.Login(server.Token("writerA"));await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await p.Eval("!"+E("office-arrange-bubble")+".disabled&&JSON.stringify(officeLayout().geometry.props)==="+J(committedLayout)))!.GetValue<bool>(),"Cold browser private arrangement not restored");
            That(Frames(store).Count==2,"Private geometry restart changed project");Same(source,original);
        }
        pass("compiled original Workspace3D native Bundle, exact renderer resources and tamper refusal, actual WebGL room/map and local camera, scope filtering and no fake actors, native private placement, local Undo/Redo, cancel, checkpoint failure/retry, hidden callback fencing, competing tab read-only and actual browser/server cold restore, separate browser state, panel/draft isolation, real fallback and ordinary Save");
    }
}
