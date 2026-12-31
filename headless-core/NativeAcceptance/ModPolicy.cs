using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ModPolicy()
    {
        string source=Path.Combine(tools.Root,"mod-policy"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        Write(source,"base.celem","object Integrated.App::Base { use schema Integrated.App::BaseSchema; data Count = 5; value externalModInheritanceAllowed = true; }");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new[]{new{id="policy",label="Policy",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string field="$external-mod-inheritance";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=policy]').contentWindow.eval("+J(expression)+")";
        string State(string subject)=>Page.State(Id(subject),field);
        // Independent peer store keeps the Home assertions at exact r0 and r2.
        string peerStore=source+"-peers",anchor=Id("Anchorone"),state=State("Anchorone");
        var(peerApproval,_)=await tools.Inspect(source,peerStore);
        await using(var server=await tools.Server(source,peerStore,peerApproval))
        {
            await using var author=await Login(server,"writerA");await using var peer=await Login(server,"writerB");
            await using var reader=await Login(server,"reader");
            foreach(var page in new[]{author,peer,reader})await page.Open(anchor);
            await author.Open("Integrated.Lib::External");
            That((await reader.Eval(state+".input.disabled"))!.GetValue<bool>()&&
                (await author.Eval(Page.State("Integrated.Lib::External",field)+".input.disabled"))!.GetValue<bool>(),
                "Reader or non-managed dependency can change mod policy");
            await Monitor(author);await Monitor(peer);
            await author.Click(state+".input");await peer.Click(state+".input");
            await Rebut(author,peer,anchor,field,anchor,field,peerStore);
            await TargetOnly(author);
            await peer.Wait(state+".input.checked&&"+state+".dirty");
            await peer.Button(anchor,field,"초안 취소");
            await author.Button(anchor,field);await peer.Confirm(anchor,field,true);await reader.Confirm(anchor,field,true);
            await reader.Wait(state+".input.checked");
            await author.Save(anchor,"$editor-icon","◆","◆");
            await reader.Confirm(anchor,"$editor-icon","◆");
        }
        string[]? published=null;
        async Task Session(bool restart)
        {
            await using var host=await StartHome(config);
            await using var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=policy]')");await p.Wait("editors.get('policy')?.ready");
            await p.Wait("document.querySelector('#mods-enabled').value==='false'");
            foreach(string subject in new[]{"Base","Child","Anchorone","Anchortwo"})
            {
                await p.Eval(Inside(Page.OpenAction(Id(subject))));
                bool expected=restart?subject=="Anchorone":subject=="Base";
                await p.Wait(Inside(State(subject)+"?.input.type==='checkbox'&&"+State(subject)+".input.checked==="+J(expected)));
            }
            byte[]? modCode=null;
            async Task Build(int revision,bool enabled,bool allowed,bool execute)
            {
                await p.Wait("editors.get('policy').info.revision==="+revision);
                await p.Fill("document.querySelector('#mods-enabled')",enabled?"true":"false");
                await p.Click("document.querySelector('#"+(execute?"run":"build")+"')");
                await p.Wait("editors.get('policy').jobs.some(j=>j.state==='awaiting-approval'||j.state==='failed')");
                That(!(await p.Eval("editors.get('policy').jobs.some(j=>j.state==='failed')"))!.GetValue<bool>(),"Job failed before host approval");
                string id=(await p.Eval("editors.get('policy').jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["revision"].I()==revision&&review["modsEnabled"]!.GetValue<bool>()==enabled,"Mode and revision in host approval");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job="editors.get('policy').jobs.find(j=>j.id==="+J(id)+")";
                await p.Wait("['completed','failed'].includes("+job+".state)",120);
                That((await p.Eval(job+".state")).S()=="completed","Build failed "+(await p.Eval(job+".message")).S());
                var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(id),"reconstruction-receipt.json")));
                var report=receipt["report"]!;
                if(enabled&&!restart)
                {
                    byte[] assembly=File.ReadAllBytes(Path.Combine(report["output"].S(),"Confectory.App.dll"));
                    var invocations=report["statistics"]!["targetInvocations"]!;
                    if(modCode!=null)That(modCode.SequenceEqual(assembly)&&invocations["link"]==null&&invocations["compile-contract"]==null&&invocations["compile-pack"]==null,"Mod flag data relinked");
                    modCode=assembly;
                    File.WriteAllText(Path.Combine(tools.Evidence,"delta-mod-"+revision+".json"),J(new{revision,enabled,sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(assembly)),invocations}));
                }
                var catalog=Parse(File.ReadAllText(report["publicCatalog"].S()));
                That(receipt["executed"]!.GetValue<bool>()==execute&&(!execute||receipt["stdout"].S().Contains("bonus="))&&
                    report["modsEnabled"]!.GetValue<bool>()==enabled&&catalog["modsEnabled"]!.GetValue<bool>()==enabled&&
                    !catalog["coreProvidesRuntimeModLoader"]!.GetValue<bool>(),"Execution or linkage policy differs");
                var elements=catalog["elements"]!.AsArray().ToDictionary(e=>e!["id"].S());
                var ids=elements.Keys.Order(StringComparer.Ordinal).ToArray();
                published??=ids;
                That(ids.SequenceEqual(published),"Mode or object policy changed publication");
                bool Flag(string name)=>elements[Id(name)]!["externalModInheritanceAllowed"]!.GetValue<bool>();
                That(Flag("Anchorone")==allowed&&!Flag("Anchortwo")&&!Flag("Child")&&Flag("Base")==!allowed&&
                    elements[Id("Child")]!["parent"].S()==Id("Base"),"Local policy, ordinary inheritance or unconfirmed edit leaked");
            }
            if(restart){await Build(2,true,true,true);return;}
            await p.Click(Inside(State("Anchorone")+".input"));
            await p.Wait(Inside(State("Anchorone")+".dirty"));
            await Build(0,true,false,false);
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Click(Inside(State("Base")+".input"));
            foreach(string subject in new[]{"Anchorone","Base"})
            {
                await p.Click(Inside(State(subject)+".save"));
                await p.Wait(Inside("!"+State(subject)+".pending&&!"+State(subject)+".dirty&&"+State(subject)+".saved.value==="+J(subject=="Anchorone")));
            }
            if(host.Trace is { } trace)
            {
                string warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(")&&!warm.Contains(source+Path.DirectorySeparatorChar)&&!warm.Contains("confectory-approved-pack-cache-")&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                    "Object policy Save entered compiler, project DLL, cache or original");
            }
            await Build(2,false,true,true);
            await Build(2,true,true,false);
        }
        await Session(false);Same(source,original);Directory.Move(source,source+"-offline");
        await Session(true);Same(source+"-offline",original);
        pass("Object-local external mod inheritance checkbox, peer rebuttal and reader/dependency guards, confirmed-only Build/Run mode and host approval, same published IDs, no loader, source-offline restart");
    }
}
