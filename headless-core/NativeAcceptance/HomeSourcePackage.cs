using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task HomeSourcePackage()
    {
        string root=Path.Combine(tools.Root,"home-source-workspace"),restored=root+"-restored";
        const string pack="Reuse.Blank",second="Reuse.Second",obj="Reuse.Blank::Counter",rootObj="Project.Packagework::Localcounter";
        await tools.Refuse("--prepare-local-editor-new",root,"Packagework","Project.Packagework");
        That(!Directory.Exists(root),"Duplicate project namespace created a workspace");
        await tools.Refuse("--prepare-local-editor-new",root,"Packagework","Confectory.UIOrder");
        That(!Directory.Exists(root),"Engine-owned namespace created a workspace");
        var prepared=await tools.Probe("--prepare-local-editor-new",root,"Packagework",pack);
        await tools.Refuse("--prepare-local-editor-new",root,"Packagework",pack);
        string source=Path.GetDirectoryName(prepared["project"].S())!,store=prepared["store"].S(),approval=prepared["approval"].S();
        var original=Snapshot(source);
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string slot,string expression)=>"document.querySelector("+J("iframe[data-project='"+slot+"']")+").contentWindow.eval("+J(expression)+")";
        string Model(string slot)=>"editors.get("+J(slot)+")";
        async Task<Page> Open(HomeHost host,string slot)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector("+J("#project-list [data-open-project='"+slot+"']")+")");
            await p.Wait(Model(slot)+"?.ready===true");return p;
        }
        async Task Create(Page p,string slot,string schema,string name,string id,string? owner)
        {
            await p.Click(Inside(slot,E("finder-create")));
            await p.Click(Inside(slot,"document.querySelector('[data-create-field=\"object:new\"]')"));
            await p.Wait(Inside(slot,"activePanel!==null&&documents.get(activePanel)?.fields.has('object:new')"));
            string anchor=(await p.Eval(Inside(slot,"activePanel"))).S(),f=Page.Field(anchor,"object:new");
            async Task Fill(string selector,string value)=>await p.Fill(Inside(slot,f+".querySelector("+J(selector)+")"),value);
            That((await p.Eval(Inside(slot,f+".querySelector('[data-part=object-pack]').value"))).S()=="","ProjectPack must be the default");
            if(owner is not null)await Fill("[data-part=object-pack]",owner);
            await Fill("[data-part=schema-name]",schema);await Fill("[data-part=name]",name);
            await Fill("[data-field-name='0']","Count");await Fill("[data-field-value='0']","3");
            await p.Click(Inside(slot,Page.State(anchor,"object:new")+".save"));
            await p.Wait(Inside(slot,"catalogEntries.has("+J(id)+")&&!"+Page.State(anchor,"object:new")+".pending"));
        }
        async Task OpenField(Page p,string slot,string id,int expected)
        {
            await p.Wait(Inside(slot,"catalogEntries.has("+J(id)+")"));
            await p.Eval(Inside(slot,Page.OpenAction(id)));
            await p.Wait(Inside(slot,Page.State(id,"Count")+"?.saved.value==="+expected));
        }
        string package="",asset="";int revision=0;
        await using(var host=await StartHome(prepared["catalog"].S()))
        {
            await using var p=await Open(host,"project");
            await Create(p,"project","Localdata","Localcounter",rootObj,null);
            await Create(p,"project","Counterdata","Counter",obj,pack);
            await OpenField(p,"project",obj,3);
            string field=Page.State(obj,"Count");
            await p.Fill(Inside("project",field+".input"),"7");await p.Click(Inside("project",field+".save"));
            await p.Wait(Inside("project",field+".saved.value===7&&!"+field+".pending"));
            await p.Fill(Inside("project",field+".input"),"99");
            string resource=Path.Combine(tools.Root,"source-package-note.txt");HostTools.WriteFixtureText(resource,"source package asset");
            await p.Click(E("resource-toggle"));await p.Wait(Model("project")+".resources?.revision===0");
            await p.ChooseFile("#resource-file",resource);
            await p.Wait(Model("project")+".resourceDraft!=null");await p.Click(E("resource-import"));
            await p.Wait(Model("project")+".resources.revision===1&&"+Model("project")+".resourceDraft===null");
            asset=(await p.Eval(Model("project")+".resources.items[0].id")).S();await p.Click(E("resource-close"));
            revision=Frames(store).Count;await p.Wait(Model("project")+".info.revision==="+revision);
            await p.Click(E("source-export"));
            await p.Wait(Model("project")+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(Model("project")+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            That(review["sourcePackage"]!.GetValue<bool>()&&review["revision"].I()==revision&&host.Results==0,"Source package approval boundary");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(Model("project")+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
            package=await host.Artifact(job);
            That((await p.Eval(Inside("project",field+".dirty&&"+field+".input.value==='99'")))!.GetValue<bool>()&&Frames(store).Count==revision,"Source export affected draft or history");
        }
        Same(source,original);
        string digest=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(package,"package.json")))).ToLowerInvariant();
        var packageBytes=Snapshot(package);
        That(!Directory.EnumerateFiles(package,"*.dll",SearchOption.AllDirectories).Any(),"Source-only export contains compiled DLL");
        var authored=(await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),approval))["sourceApproval"]?.GetValue<string>()??"-";
        var exported=await tools.Probe("--export-reusable-native-pack",store,revision.ToString(),approval,authored,pack,root+"-reusable");
        That(exported["compiled"]?.GetValue<bool>()!=true,"Reusable pack export compiled unexpectedly");
        await tools.Refuse("--restore-local-editor-package",package,new string('0',64),restored);
        That(!Directory.Exists(restored),"Invalid restore produced a workspace");
        await tools.Refuse("--restore-local-editor-package",package,digest,restored,pack);
        That(!Directory.Exists(restored),"Duplicate reusable pack namespace restored a workspace");
        var restore=await tools.Probe("--restore-local-editor-package",package,digest,restored,second);
        await tools.Refuse("--restore-local-editor-package",package,digest,restored);
        await using(var host=await StartHome(restore["catalog"].S()))
        {
            await using var p=await Open(host,"restored");
            await OpenField(p,"restored",obj,7);await OpenField(p,"restored",rootObj,3);
            await Create(p,"restored","Seconddata","Secondcounter",second+"::Secondcounter",second);
            await OpenField(p,"restored",second+"::Secondcounter",3);
            await p.Click(E("resource-toggle"));
            await p.Wait(Model("restored")+".resources?.items.some(a=>a.id==="+J(asset)+")");
            await p.Click("document.querySelector("+J("[data-resource-id='"+asset+"']")+")");
            await p.Wait(Model("restored")+".resourceRead?.preview==='source package asset'");
        }
        string restoredStore=restore["store"].S();var build=await Build(restoredStore,Frames(restoredStore).Count,restore["approval"].S(),"portable");
        DeleteBuild(build,tools.BuildTemp);
        Same(package,packageBytes);Same(source,original);
        That(Frames(store).Count==revision,"Restoration changed original history");
        pass("native Home source-only exact approval/export excludes drafts and DLLs, asset restoration, fresh/forked empty managed packs and explicit ProjectPack default, reusable export and independent restored Build/Run");
    }
}
