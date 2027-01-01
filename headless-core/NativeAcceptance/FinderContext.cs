using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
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
            element Actionstats schema "actionstats.celem";
            element Actioninfo schema "actioninfo.celem";
            element Actionone object "actionone.celem";
            element Actiontwo object "actiontwo.celem";
            element Compoundaction function "compoundaction.celem";
            element Compoundactionbody implementation "compoundactionbody.celem";
            element Refaction function "refaction.celem";
            element Refactionbody implementation "refactionbody.celem";
            always Integrated.App::Actionone; always Integrated.App::Actiontwo;
            }
            """);
        HostTools.WriteFixtureText(Path.Combine(source,"menuowner.celem"),"""
            object Integrated.App::Menuowner {
              use schema Integrated.App::OtherSchema; data Name = "menu"; data Flag = false;
              value editorContextMenu = true; value editorName = "Typed action";
              provide Integrated.App::Typedaction with Integrated.App::Typedactionbody;
              provide Integrated.App::Start with Integrated.App::StartBody;
              provide Integrated.App::Compoundaction with Integrated.App::Compoundactionbody;
              provide Integrated.App::Refaction with Integrated.App::Refactionbody;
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
        string Symbol(string id)=>"E"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(id)))).ToLowerInvariant()[..24];
        string nominal="Confectory.Information."+Symbol("Integrated.App")+"."+Symbol(Id("Actioninfo"));
        string reference="Confectory.Reference."+Symbol("Integrated.App")+"."+Symbol(Id("Actioninfo"));
        Write(source,"actionstats.celem",$"schema {Id("Actionstats")} {{ field Wide single general long; field Label single general string; }}");
        Write(source,"actioninfo.celem",$"schema {Id("Actioninfo")} {{ field Score single general int; field Nested single compound {Id("Actionstats")}; }}");
        Write(source,"actionone.celem",$"object {Id("Actionone")} {{ use schema {Id("Actioninfo")}; data Score = 3; data Nested = {{ Wide = 9007199254740993; Label = \"one\"; }}; }}");
        Write(source,"actiontwo.celem",$"object {Id("Actiontwo")} {{ use schema {Id("Actioninfo")}; data Score = 4; data Nested = {{ Wide = 17; Label = \"two\"; }}; }}");
        Write(source,"compoundaction.celem",$"function {Id("Compoundaction")} ({nominal} value, {nominal} manual) -> string {{ provide {Id("Compoundaction")} with {Id("Compoundactionbody")}; }}");
        Write(source,"compoundactionbody.celem",$"implementation {Id("Compoundactionbody")} for {Id("Compoundaction")} ({nominal} value, {nominal} manual) -> string {{ body common \"compoundaction.csbody\"; }}");
        Write(source,"compoundaction.csbody","return value.Nested.Label + \":\" + value.Score + \":\" + value.Nested.Wide + \":\" + manual.Nested.Label + \":\" + manual.Score;");
        Write(source,"refaction.celem",$"function {Id("Refaction")} ({reference} value) -> bool {{ provide {Id("Refaction")} with {Id("Refactionbody")}; }}");
        Write(source,"refactionbody.celem",$"implementation {Id("Refactionbody")} for {Id("Refaction")} ({reference} value) -> bool {{ body common \"refaction.csbody\"; }}");
        Write(source,"refaction.csbody","return value.IsBound;");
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
        string Control(string selector)=>Inside("document.querySelector("+J(selector)+")");
        await p.Viewport(1540,1040);
        if((await p.Eval(Control("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Control("#finder-toggle"));
        await FlowPointer(p,Control("#finder-new"),"project browser");
        const string browserWindow="[data-finder-window] ";
        await FlowPointer(p,Control(browserWindow+"[data-area=feature]"),"functions");
        await FlowPointer(p,Control(browserWindow+"[data-finder-folder='']"),"function root",context:true);
        string create=Control("#window-popup [data-create-field='function:new']");
        await p.Wait(create);
        await p.Wait(Inside("$('window-popup').children.length===2&&$('window-popup').firstElementChild.dataset.declarationKind==='category'"));
        await p.Capture(Path.Combine(tools.Evidence,"function-menu.png"));
        await FlowPointer(p,create,"create function");
        await p.Wait(Inside("activePanel!==null&&documents.get(activePanel)?.fields.has('function:new')"));
        var functionAnchor=(await p.Eval(Inside("activePanel"))).S();
        string functionForm=Page.Field(functionAnchor,"function:new");
        await p.Fill(Inside(functionForm+".querySelector('[data-part=function-name]')"),"Finderfunction");
        await p.Fill(Inside(functionForm+".querySelector('[data-parameter-name=\"0\"]')"),"n");
        await p.Fill(Inside(functionForm+".querySelector('[data-part=function-source]')"),"return n + 10;");
        await FlowPointer(p,Control("#finder-areas [data-area=feature]"),"sidebar functions");
        await FlowPointer(p,Control("#finder-create"),"same menu");
        await p.Wait(Inside("$('finder-create-menu').children.length===2"));
        await FlowPointer(p,Control("#finder-create-menu [data-create-field='function:new']"),"resume draft");
        await p.Wait(Inside("activePanel==="+J(functionAnchor)+"&&"+Page.State(functionAnchor,"function:new")+".functionForm.source.value==='return n + 10;'"));
        await FlowPointer(p,Inside(functionForm+".querySelector('[data-part=function-name]')"),"resumed function name");
        await p.Capture(Path.Combine(tools.Evidence,"function-draft.png"));
        await FlowPointer(p,Inside(Page.State(functionAnchor,"function:new")+".save"),"save declaration");
        await p.Click(Control("#finder-areas [data-area='']"));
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
        await p.Wait(Inside("!!document.querySelector('[data-action-id="+J(Id("Start"))+"]')"));
        That((await p.Eval(Inside("document.querySelector('[data-action-id="+J(Id("Start"))+"]').disabled")))!.GetValue<bool>(),"Unsupported imported-call context function presented as executable");
        await FlowPointer(p,Inside("document.querySelector('[data-action-id="+J(feature)+"]')"),"context function");
        await p.Fill(Inside("document.querySelector('[data-context-input=n]')"),"7");
        await p.Fill(Inside("document.querySelector('[data-context-input=enabled]')"),"true");
        await p.Fill(Inside("document.querySelector('[data-context-input=label]')"),"hello");
        await p.Fill(Inside("document.querySelector('[data-context-input=wide]')"),"9007199254740993");
        That((await p.Eval(Inside("!document.querySelector('#context-compare-enable')&&document.querySelectorAll('#context-arguments [data-context-input]').length===4")))!.GetValue<bool>(),"Unexpected non-contract inputs");
        await p.Capture(Path.Combine(tools.Evidence,"context-form.png"));
        await p.Wait("editors.get(selected).info.revision===5");
        var bad=await p.Eval("""
            (async()=>{const headers={Authorization:'Bearer '+homeToken,'Content-Type':'application/json'};
              const response=await fetch('/home/run',{method:'POST',headers,body:JSON.stringify({id:'fixture',revision:5,target:'portable',execute:true,context:{selected:'Integrated.App::Anchorone',owner:'Integrated.App::Menuowner',function:'Integrated.App::Missing',provider:'Integrated.App::Typedactionbody',signature:'invalid',args:[]}})});return response.status})()
            """);
        That(bad.I()>=400&&bad.I()<500,"Unregistered context action accepted");
        await FlowPointer(p,Inside("document.querySelector('#context-invoke')"),"contract invocation");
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
        string one=Id("Actionone"),two=Id("Actiontwo"),compound=Id("Compoundaction");
        async Task Select(string id)
        {
            await Search(id);await p.Wait(Inside("!!document.querySelector('[data-select-id="+J(id)+"]')"));
            await p.Click(Inside("document.querySelector('[data-select-id="+J(id)+"]')"));
        }
        await Select(one);
        await Search(one);await p.Click(Inside("document.querySelector('[data-context-for="+J(one)+"]')"));
        await p.Click(Inside("document.querySelector('[data-action-id="+J(compound)+"]')"));
        That((await p.Eval(Inside("document.querySelector('[data-context-binding=value]').value"))).S()==one,"Single exact nominal selection not auto-bound");
        await p.Click(Inside("[...document.querySelector('#context-arguments').querySelectorAll('button')].at(-1)"));
        await Search(two);await p.Click(Inside("document.querySelector('[data-select-id="+J(two)+"]')"));
        await p.Click(Inside("document.querySelector('#selection-open')"));
        await p.Wait(Inside("windows.has("+J(one)+")&&windows.has("+J(two)+")"));
        await p.Fill(Inside(Page.State(one,"Score")+".input"),"99");
        await Search(one);await p.Click(Inside("document.querySelector('[data-context-for="+J(one)+"]')"));
        await p.Wait(Inside("!!document.querySelector('[data-action-id="+J(Id("Refaction"))+"]')"));
        That((await p.Eval(Inside("document.querySelector('[data-action-id="+J(Id("Refaction"))+"]').disabled")))!.GetValue<bool>(),"Live reference advertised as value snapshot");
        await p.Click(Inside("document.querySelector('[data-action-id="+J(compound)+"]')"));
        That((await p.Eval(Inside("document.querySelector('[data-context-binding=value]').value"))).S()=="?","Ambiguous selection silently resolved");
        await p.Fill(Inside("document.querySelector('[data-context-binding=value]')"),one);
        That((await p.Eval(Inside("!document.querySelector('[data-context-input=Score]')")))!.GetValue<bool>(),"Bound object still mounted manual fields");
        await p.Fill(Inside("document.querySelector('[data-context-binding=manual]')"),"");
        // Manual compound fields are separate from the auto-bound hidden group.
        await p.Fill(Inside("[...document.querySelectorAll('[data-context-input=Score]')].at(-1)"),"8");
        await p.Fill(Inside("[...document.querySelectorAll('[data-context-input=Wide]')].at(-1)"),"5");
        await p.Fill(Inside("[...document.querySelectorAll('[data-context-input=Label]')].at(-1)"),"manual");
        var incompatible=await p.Eval("(async()=>{const headers={Authorization:'Bearer '+homeToken,'Content-Type':'application/json'};const action="+Inside("contextActions.find(x=>x.function==="+J(compound)+")")+";return (await fetch('/home/run',{method:'POST',headers,body:JSON.stringify({id:'fixture',revision:5,target:'portable',execute:true,context:{selected:"+J(obj)+",owner:action.owner,function:action.function,provider:action.provider,signature:action.signature,args:[{$object:"+J(obj)+"},{Nested:{Label:'x',Wide:0},Score:1}]}})})).status})()");
        That(incompatible.I()>=400&&incompatible.I()<500,"Wrong nominal object accepted before approval");
        await p.Click(Inside("document.querySelector('#context-invoke')"));
        await p.Wait("editors.get(selected).jobs.some(j=>j.kind==='context'&&j.id!=="+J(job)+"&&j.state==='awaiting-approval')");
        string second=(await p.Eval("editors.get(selected).jobs.find(j=>j.kind==='context'&&j.id!=="+J(job)+"&&j.state==='awaiting-approval').id")).S();
        var approval2=await host.Review(second);
        That(approval2["context"]?["args"]?[0]?["$object"].S()==one&&approval2["context"]?["selectedObjects"]?.AsArray().Count==2,"Exact selected object identity not approved");
        await host.Command("approve "+second+" "+approval2["approval"].S());
        await p.Wait("editors.get(selected).jobs.some(j=>j.id==="+J(second)+"&&['completed','failed'].includes(j.state))",120);
        var outcome=await p.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(second)+")");
        That(outcome?["state"].S()=="completed","Compound invocation failed: "+outcome?.ToJsonString());
        await p.Wait("jobLogs.get("+J(second)+")?.includes('one:3:9007199254740993:manual:8')");
        That((await p.Eval(Inside(Page.State(one,"Score")+".dirty&&"+Page.State(one,"Score")+".input.value==='99'")))!.GetValue<bool>(),"Bound selection read or replaced dirty draft");
        // Actual native lowering uses only confirmed graph and source.
        string graph=Id("FirstBody");await Open(graph);
        await p.Fill(Inside(Page.State(graph,"node:before")+".input"),"return 123456;");
        await p.Eval(Inside("window.documentDraft="+Page.State(graph,"node:before")+".input"));
        string function=Id("First");await Open(function);
        await p.Click(Inside("documents.get("+J(function)+").functionDocument.querySelector('[data-open-implementation=common]')"));
        await p.Wait(Inside("activePanel==="+J(graph)));
        That((await p.Eval(Inside(Page.State(graph,"node:before")+".input===documentDraft&&documentDraft.value==='return 123456;'")))!.GetValue<bool>(),
            "Function contract document opened a separate implementation draft");
        long previewOffset=host.Trace is null?0:new FileInfo(host.Trace).Length;
        await p.Eval(Inside("window.previewPosts=[];window.oldPreviewFetch=window.fetch;window.fetch=(path,options)=>{if(path.includes('/api/preview'))previewPosts.push(JSON.parse(options.body));return oldPreviewFetch(path,options)}"));
        await p.Click(Inside("documents.get("+J(graph)+").card.querySelector('[data-generated-preview]')"));
        await p.Wait(Inside("documents.get("+J(graph)+").card.querySelector('.generated-preview pre').textContent.length>0"));
        That((await p.Eval(Inside("!documents.get("+J(graph)+").card.querySelector('.generated-preview pre').textContent.includes('123456')&&"+Page.State(graph,"node:before")+".input.value==='return 123456;'")))!.GetValue<bool>(),"Confirmed preview disclosed/replaced draft");
        That((await p.Eval(Inside("previewPosts.length===1&&Object.keys(previewPosts[0]).join()==='id'")))!.GetValue<bool>(),"Preview transmitted local draft values");
        if(host.Trace is { } trace)
        {
            var relevant=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)previewOffset));
            That(!relevant.Contains("execve(",StringComparison.Ordinal)&&!relevant.Contains("csc.dll",StringComparison.Ordinal)&&
                !relevant.Contains(source+"/",StringComparison.Ordinal)&&!relevant.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                "Native preview compiled or reopened project files");
        }
        That(Frames(store).Count==5,"Invocation and preview must not commit any values");
        // The same hosted document, not a second draft model, becomes the
        // new exact preview only after ordinary confirmed Save.
        await p.Click(Inside(Page.State(graph,"node:before")+".save"));
        await p.Wait(Inside(Page.State(graph,"node:before")+".saved.value==='return 123456;'"));
        await p.Wait(Inside("documents.get("+J(graph)+").card.querySelector('.generated-preview pre').textContent===''&&documents.get("+J(graph)+").card.querySelector('.generated-preview p').textContent.includes('확정본 변경됨')"));
        await p.Click(Inside("documents.get("+J(graph)+").card.querySelector('[data-generated-preview]')"));
        await p.Click(Inside("documents.get("+J(graph)+").card.querySelector('[data-generated-preview]')"));
        await p.Wait(Inside("documents.get("+J(graph)+").card.querySelector('.generated-preview pre').textContent.includes('123456')"));
        await p.Wait("editors.get(selected).info.revision===6");
        await p.Click("document.querySelector('#run')");
        await p.Wait("editors.get(selected).jobs.some(j=>j.kind!=='context'&&j.state==='awaiting-approval')");
        string run=(await p.Eval("editors.get(selected).jobs.find(j=>j.kind!=='context'&&j.state==='awaiting-approval').id")).S();
        var runApproval=await host.Review(run);
        await host.Command("approve "+run+" "+runApproval["approval"].S());
        await p.Wait("editors.get(selected).jobs.some(j=>j.id==="+J(run)+"&&['completed','failed'].includes(j.state))",120);
        var runReceipt=await p.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(run)+")");
        That(runReceipt?["state"].S()=="completed","Explicit final Build failed: "+runReceipt?.ToJsonString());
        await p.Wait("jobLogs.get("+J(run)+")?.includes('first=123456')");
        That(Frames(store).Count==6,"Explicit Run must not commit values");Same(source,original);
        pass("native Finder creation and typed contract document, multi-selection nominal compound value binding, exact host-approved call, unsupported live reference refusal, confirmed generated C# preview, explicit Build/Run and local draft preservation");
    }
}
