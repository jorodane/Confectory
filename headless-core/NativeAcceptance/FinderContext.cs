using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task FinderContext()
    {
        string source=Path.Combine(tools.Root,"finder-context"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        string manifest=Path.Combine(source,"project.cproj");
        string project=File.ReadAllText(manifest);
        File.WriteAllText(manifest,project[..project.LastIndexOf('}')]+"""
            element Menuowner object "menuowner.celem";
            element Typedaction function "typedaction.celem";
            element Typedactionbody implementation "typedactionbody.celem";
            always Integrated.App::Menuowner;
            }
            """);
        HostTools.WriteFixtureText(Path.Combine(source,"menuowner.celem"),"""
            object Integrated.App::Menuowner {
              use schema Integrated.App::OtherSchema; data Name = "menu"; data Flag = false;
              value editorContextMenu = true; value editorName = "Typed action";
              provide Integrated.App::Typedaction with Integrated.App::Typedactionbody;
              provide Integrated.App::Start with Integrated.App::StartBody;
            }
            """);
        HostTools.WriteFixtureText(Path.Combine(source,"typedaction.celem"),"""
            function Integrated.App::Typedaction (int n, bool enabled, string label, long wide) -> string {
              provide Integrated.App::Typedaction with Integrated.App::Typedactionbody;
            }
            """);
        HostTools.WriteFixtureText(Path.Combine(source,"typedactionbody.celem"),"""
            implementation Integrated.App::Typedactionbody for Integrated.App::Typedaction (int n, bool enabled, string label, long wide) -> string {
              body common "typedaction.csbody";
            }
            """);
        HostTools.WriteFixtureText(Path.Combine(source,"typedaction.csbody"),"return label + \":\" + (enabled ? n*2 : n) + \":\" + wide;");
        var original=Snapshot(source);var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="fixture",label="Finder context",root=source,store,projectFile=manifest,approval}}}));
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('[data-open-project=fixture]')");
        await p.Wait("editors.get('fixture')?.ready===true");
        string Inside(string expression)=>"document.querySelector('iframe[data-project=fixture]').contentWindow.eval("+J(expression)+")";
        async Task Search(string name)=>await p.Fill(Inside("document.querySelector('#catalog-search')"),name);
        async Task Open(string id)
        {
            await Search(id);await p.Wait(Inside("!!document.querySelector('[data-browse-id="+J(id)+"]')"));
            await p.Click(Inside("document.querySelector('[data-browse-id="+J(id)+"]')"));
            await p.Wait(Inside("windows.has("+J(id)+")"));
        }
        string obj=Id("Anchorone"),feature=Id("Typedaction"),created=Id("Finderconcept");
        await p.Click(Inside("document.querySelector('#finder-create')"));
        await p.Wait(Inside("!!document.querySelector('[data-create-field=\"semantic:new\"]')"));
        await p.Click(Inside("document.querySelector('[data-create-field=\"semantic:new\"]')"));
        await p.Wait(Inside("activePanel!==null&&documents.get(activePanel)?.fields.has('semantic:new')"));
        string anchor=(await p.Eval(Inside("activePanel"))).S();
        await p.Wait(Inside(Page.State(anchor,"semantic:new")+"?.section!==undefined"));
        string form=Page.Field(anchor,"semantic:new");
        await p.Fill(Inside(form+".querySelector('[data-part=semantic-kind]')"),"concept");
        await p.Fill(Inside(form+".querySelector('[data-part=semantic-name]')"),"Finderconcept");
        await p.Fill(Inside(form+".querySelector('[data-part=semantic-description]')"),"Created through Finder");
        await p.Click(Inside(Page.State(anchor,"semantic:new")+".save"));
        await p.Wait(Inside("catalogEntries.has("+J(created)+")"));
        await Open(created);
        That((await p.Eval(Inside(Page.State(created,"$description")+".saved.value"))).S()=="Created through Finder","Finder creation did not use native confirmed document");
        async Task<string> ChooseCreation(string field)
        {
            await p.Click(Inside("document.querySelector('#finder-create')"));
            await p.Click(Inside("document.querySelector('[data-create-field="+J(field)+"]')"));
            await p.Wait(Inside("activePanel!==null&&documents.get(activePanel)?.fields.has("+J(field)+")"));
            return (await p.Eval(Inside("activePanel"))).S();
        }
        string newObject=Id("Finderobject"),newFunction=Id("Finderfunction"),newBody=Id("Finderfunction_Body");
        var objectAnchor=await ChooseCreation("object:new");string objectForm=Page.Field(objectAnchor,"object:new");
        await p.Fill(Inside(objectForm+".querySelector('[data-part=schema-name]')"),"Finderschema");
        await p.Fill(Inside(objectForm+".querySelector('[data-part=name]')"),"Finderobject");
        await p.Fill(Inside(objectForm+".querySelector('[data-field-name=\"0\"]')"),"Count");
        await p.Fill(Inside(objectForm+".querySelector('[data-field-value=\"0\"]')"),"12");
        await p.Click(Inside(Page.State(objectAnchor,"object:new")+".save"));
        await p.Wait(Inside("catalogEntries.has("+J(newObject)+")"));
        await Open(newObject);
        await p.Fill(Inside(Page.State(newObject,"Count")+".input"),"13");await p.Click(Inside(Page.State(newObject,"Count")+".save"));
        await p.Wait(Inside(Page.State(newObject,"Count")+".saved.value===13"));
        var functionAnchor=await ChooseCreation("function:new");string functionForm=Page.Field(functionAnchor,"function:new");
        await p.Fill(Inside(functionForm+".querySelector('[data-part=function-name]')"),"Finderfunction");
        await p.Fill(Inside(functionForm+".querySelector('[data-parameter-name=\"0\"]')"),"n");
        await p.Fill(Inside(functionForm+".querySelector('[data-part=function-source]')"),"return n + 10;");
        await p.Click(Inside(Page.State(functionAnchor,"function:new")+".save"));
        await p.Wait(Inside("catalogEntries.get("+J(newFunction)+")?.document!==undefined"));
        await Open(newFunction);
        That((await p.Eval(Inside("documents.get("+J(newFunction)+").functionDocument.textContent"))).S().Contains("int n",StringComparison.Ordinal),"Created native function document missing");
        await p.Click(Inside("documents.get("+J(newFunction)+").functionDocument.querySelector('button')"));
        await p.Wait(Inside("windows.has("+J(newBody)+")"));
        await p.Fill(Inside(Page.State(newBody,"body:common")+".input"),"return n + 11;");
        await p.Click(Inside(Page.State(newBody,"body:common")+".save"));
        await p.Wait(Inside(Page.State(newBody,"body:common")+".saved.value==='return n + 11;'"));
        await Open(feature);
        That((await p.Eval(Inside("documents.get("+J(feature)+").functionDocument.textContent"))).S().Contains("long wide",StringComparison.Ordinal),"Function signature not shown");
        await p.Click(Inside("documents.get("+J(feature)+").functionDocument.querySelector('button')"));
        await p.Wait(Inside("windows.has("+J(Id("Typedactionbody"))+")"));
        await Open(obj);
        await p.Fill(Inside(Page.State(obj,"Count")+".input"),"71");
        await Search(obj);
        await p.Wait(Inside("!!document.querySelector('[data-context-for="+J(obj)+"]')"));
        await p.Click(Inside("document.querySelector('[data-context-for="+J(obj)+"]')"));
        That((await p.Eval(Inside("document.querySelector('[data-action-id="+J(Id("Start"))+"]').disabled")))!.GetValue<bool>(),"Unsupported imported-call context function presented as executable");
        await p.Click(Inside("document.querySelector('[data-action-id="+J(feature)+"]')"));
        await p.Fill(Inside("document.querySelector('[data-context-input=n]')"),"7");
        await p.Fill(Inside("document.querySelector('[data-context-input=enabled]')"),"true");
        await p.Fill(Inside("document.querySelector('[data-context-input=label]')"),"hello");
        await p.Fill(Inside("document.querySelector('[data-context-input=wide]')"),"9007199254740993");
        await p.Wait("editors.get(selected).info.revision===5");
        var bad=await p.Eval("""
            (async()=>{const headers={Authorization:'Bearer '+homeToken,'Content-Type':'application/json'};
              const response=await fetch('/home/run',{method:'POST',headers,body:JSON.stringify({id:'fixture',revision:5,target:'portable',execute:true,context:{selected:'Integrated.App::Anchorone',owner:'Integrated.App::Menuowner',function:'Integrated.App::Missing',provider:'Integrated.App::Typedactionbody',signature:'invalid',args:[]}})});return response.status})()
            """);
        That(bad.I()>=400&&bad.I()<500,"Unregistered context action accepted");
        await p.Click(Inside("document.querySelector('#context-invoke')"));
        await p.Wait("editors.get(selected).jobs.some(j=>j.state==='awaiting-approval')");
        string job=(await p.Eval("editors.get(selected).jobs.find(j=>j.state==='awaiting-approval').id")).S();
        var review=await host.Review(job);
        That(host.Results==0&&review["context"]?["selected"].S()==obj&&review["context"]?["args"]?[3]?.ToJsonString()=="9007199254740993","Exact typed host approval missing");
        await host.Command("approve "+job+" "+review["approval"].S());
        await p.Wait("editors.get(selected).jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",120);
        var completed=await p.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(job)+")");
        That(completed?["state"].S()=="completed","Context execution failed: "+completed?.ToJsonString());
        await p.Wait("jobLogs.get("+J(job)+")?.includes('hello:14:9007199254740993')");
        That((await p.Eval(Inside(Page.State(obj,"Count")+".dirty&&"+Page.State(obj,"Count")+".input.value==='71'")))!.GetValue<bool>(),"Context invocation modified unrelated local draft");
        That(Frames(store).Count==5,"Invocation must not commit any values");Same(source,original);
        pass("native Finder creation, contract document and host-approved typed context invocation preserve original and local drafts");
    }
}
