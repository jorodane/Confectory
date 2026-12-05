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
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Room(string id)=>"document.querySelector("+J("[data-office-map-list='"+id+"']")+")";
        string Canvas="document.querySelector('#office-host .office-scene>canvas')";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var limited=await Login(server,"limited");
            await p.Open(one);await q.Open(two);await p.Input(one,"Count","19");await Monitor(p);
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
            That((await p.Eval(Page.State(one,"Count")+".input.value==='19'&&document.querySelector('#office-host .voxel-office')===null"))!.GetValue<bool>(),"Panel restoration lost draft or retained renderer");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await p.Eval("JSON.stringify(officeState.view.camera())==="+J(moved)))!.GetValue<bool>(),"Camera not restored in same local workspace");
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden");
            // Synthetic lack of WebGL exercises the real module's fallback,
            // not a simulated successful renderer.
            await p.Eval("window.savedCanvasContext=HTMLCanvasElement.prototype.getContext;HTMLCanvasElement.prototype.getContext=function(kind,...args){if(String(kind).startsWith('webgl')||kind==='experimental-webgl')return null;return savedCanvasContext.call(this,kind,...args)}");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='unavailable'&&"+E("workspace-surface")+".hidden===false",45);
            await p.Eval("HTMLCanvasElement.prototype.getContext=savedCanvasContext");
            That((await p.Eval(Page.State(one,"Count")+".dirty&&"+Page.State(one,"Count")+".input.value==='19'&&document.querySelector('#office-host .voxel-office')===null"))!.GetValue<bool>(),"WebGL failure lost draft or retained a broken view");
            await p.Save(one,"Count","19",19);
            await q.Open(one);await q.Confirm(one,"Count",19);
            That(Frames(store).Count==2,"Presentation created a confirmed journal entry");
            Same(source,original);
        }
        pass("compiled original Workspace3D native Bundle, exact renderer resources and tamper refusal, actual WebGL room/map and local camera, scope filtering and no fake actors, panel/draft isolation, real fallback and ordinary Save");
    }
}
