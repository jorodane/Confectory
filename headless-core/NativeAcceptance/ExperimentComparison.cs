using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ExperimentComparison()
    {
        string source=Path.Combine(tools.Root,"context-experiment"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        string obj=Id("Anchorone"),feature=Id("Comparevalue"),provider=Id("Comparebody"),owner=Id("Comparemenu");
        Append(source,"project.cproj","element Comparemenu object \"compare-menu.celem\"; element Comparevalue function \"compare-value.celem\"; element Comparebody implementation \"compare-body.celem\"; always "+owner+";");
        Write(source,"compare-menu.celem",$"object {owner} {{ use schema {Id("OtherSchema")}; data Name = \"compare\"; data Flag = false; value editorContextMenu = true; value editorName = \"Compare confirmed inputs\"; provide {feature} with {provider}; }}");
        Write(source,"compare-value.celem",$"function {feature} (int n,bool doubled) -> int {{ provide {feature} with {provider}; }}");
        Write(source,"compare-body.celem",$"implementation {provider} for {feature} (int n,bool doubled) -> int {{ body common \"compare-body.csbody\"; }}");
        Write(source,"compare-body.csbody","""
            // Test the actual process boundary, not a simulated separate model.
            if(AppDomain.CurrentDomain.GetData("ExperimentFixture") is not null)throw new InvalidOperationException("Case inherited another process's state");
            AppDomain.CurrentDomain.SetData("ExperimentFixture",n);
            Console.WriteLine("case input "+n);return doubled?n*2:n;
            """);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="experiment",label="Context experiment",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string model="editors.get('experiment')";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=experiment]').contentWindow.eval("+J(expression)+")";
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage(host.Url))
        {
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=experiment]')");await p.Wait(model+"?.ready===true");
            await p.Eval(Inside(Page.OpenAction(obj)));
            await p.Wait(Inside(Page.State(obj,"Count")+"?.saved!=null"));
            await p.Fill(Inside(Page.State(obj,"Count")+".input"),"71");
            await p.Fill(Inside("document.querySelector('#catalog-search')"),obj);
            await p.Wait(Inside("!!document.querySelector('[data-context-for="+J(obj)+"]')"));
            await p.Click(Inside("document.querySelector('[data-context-for="+J(obj)+"]')"));
            await p.Click(Inside("document.querySelector('[data-action-id="+J(feature)+"]')"));
            await p.Wait(Inside("document.querySelector('#context-invoke')!==null"));
            That((await p.Eval(Inside("!document.querySelector('#context-compare-enable')&&document.querySelectorAll('#context-arguments [data-context-input]').length===2")))!.GetValue<bool>(),"Experiment controls leaked into ordinary function inputs");
            await p.Escape();
            // A/B is an isolated host test. Obtain the admitted signature from the
            // same authenticated catalog and exercise the actual approval protocol.
            var signature=(await p.Eval(Inside("contextActions.find(a=>a.owner==="+J(owner)+"&&a.function==="+J(feature)+").signature"))).S();
            object Case(int n,bool doubled)=>new{selected=obj,selectedObjects=new[]{obj},owner,function=feature,provider,signature,args=new object[]{n,doubled}};
            async Task Compare(object first,object second)
            {
                var body=J(new{id="experiment",revision=0,target="portable",execute=true,context=first,compareWith=second});
                await p.Eval("request('/home/run',"+body+")");
            }
            That(host.Results==0&&Frames(store).Count==0,"Experiment input became a save or execution");
            await Compare(Case(4,true),Case(9,false));
            await p.Wait(model+".jobs.some(j=>j.kind==='experiment'&&j.state==='awaiting-approval')",120);
            string id=(await p.Eval(model+".jobs.find(j=>j.kind==='experiment').id")).S();var review=await host.Review(id);
            That(review["revision"].I()==0&&review["context"]!["args"]![0].I()==4&&review["compareWith"]!["args"]![0].I()==9&&host.Results==0,"Exact A/B values not host-approved together");
            var forged=review["compareWith"]!.DeepClone();forged["function"]=Id("Start");
            string payload=J(new{id="experiment",revision=0,target="portable",execute=true,context=review["context"],compareWith=forged});
            var denied=await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(payload)+"})).status)()");
            That(denied.I()>=400&&denied.I()<500,"Different/unregistered function accepted for B");
            await host.Command("approve "+id+" "+new string('0',64));That(host.Results==0,"Wrong experiment approval executed");
            await host.Command("approve "+id+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(id)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",120);
            That((await p.Eval(job+".state")).S()=="completed","Comparison failed: "+(await p.Eval(job+".message")).S());
            await p.Wait("jobLogs.get("+J(id)+")?.includes('A: 8')&&jobLogs.get("+J(id)+")?.includes('B: 9')");
            string root=await host.Artifact(id);
            var receipt=Parse(File.ReadAllText(Path.Combine(root,"comparison-receipt.json")));
            That(receipt["compilerInvocations"].I()==1&&receipt["caseA"]!["value"].I()==8&&receipt["caseB"]!["value"].I()==9&&
                receipt["caseA"]!["artifact"].S()==receipt["caseB"]!["artifact"].S()&&receipt["caseA"]!["processId"].I()!=receipt["caseB"]!["processId"].I(),"Comparison did not run one compiled function in separate processes");
            string artifact=receipt["artifact"].S();
            async Task<(string Id,JsonNode Review)> Next(int n,string priorId)
            {
                await Compare(Case(n,true),Case(n,true));
                await p.Wait(model+".jobs.some(j=>j.kind==='experiment'&&j.id!=="+J(priorId)+"&&j.state==='awaiting-approval')",120);
                string nextId=(await p.Eval(model+".jobs.find(j=>j.kind==='experiment'&&j.state==='awaiting-approval').id")).S();
                return(nextId,await host.Review(nextId));
            }
            var next=await Next(11,id);
            That(next.Review["reuseArtifact"].S()==artifact&&next.Review["context"]!["args"]![0].I()==11&&host.Results==1,"Repeated input failed to bind prior exact artifact");
            await host.Command("approve "+next.Id+" "+next.Review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(next.Id)+"&&['completed','failed'].includes(j.state))",120);
            That((await p.Eval(model+".jobs.find(j=>j.id==="+J(next.Id)+").state")).S()=="completed","Comparison reuse failed: "+(await p.Eval(model+".jobs.find(j=>j.id==="+J(next.Id)+").message")).S());
            var reused=Parse(File.ReadAllText(Path.Combine(await host.Artifact(next.Id),"comparison-receipt.json")));
            That(reused["compilerInvocations"].I()==0&&reused["artifact"].S()==artifact&&reused["caseA"]!["value"].I()==22&&reused["caseB"]!["value"].I()==22&&
                reused["caseA"]!["processId"].I()!=reused["caseB"]!["processId"].I(),"Identical input A/B did not independently run exact compiled artifact with zero compiler");
            await p.Wait("jobLogs.get("+J(next.Id)+")?.includes('A: 22')&&jobLogs.get("+J(next.Id)+")?.includes('B: 22')");
            That((await p.Eval(Inside(Page.State(obj,"Count")+".dirty&&"+Page.State(obj,"Count")+".input.value==='71'")))!.GetValue<bool>()&&Frames(store).Count==0,"Experiment changed or lost unconfirmed editor work");
            Same(source,original);
        }
        pass("Native Finder context Experiment A/B exact typed inputs and host approval, one compiled artifact, two independent fresh OS processes, process-local state isolation, visible results, no declaration commit and retained draft, repeated same-basis identical A/B input reuses exact artifact with compiler 0");
    }
}
