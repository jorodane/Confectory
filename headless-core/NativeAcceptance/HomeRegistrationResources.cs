using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task HomeRegistrationResources()
    {
        string a=Path.Combine(tools.Root,"registered first"),b=Path.Combine(tools.Root,"registered second 한글"),store=a+"-store",second=b+"-store",
            config=Path.Combine(tools.Root,"registration-original.json"),output=Path.Combine(tools.Root,"registered-catalog");
        await tools.Emit(a);await tools.Emit(b);
        // Fixed, locally approved sample consuming the existing inert runtime
        // resource manifest and asset bytes. No external I/O or authored upload.
        Write(b,"start.csbody","""
            var root=AppContext.BaseDirectory;
            var rows=System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root,"web-resources.json")))!.AsObject();
            foreach(var row in rows)
            {
                Console.WriteLine("Resource:"+System.IO.File.ReadAllText(System.IO.Path.Combine(root,row.Value!["file"]!.GetValue<string>())));
            }
            return 0;
            """);
        var originalA=Snapshot(a);var originalB=Snapshot(b);var(approval,_)=await tools.Inspect(a,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new[]{new{id="first",label="First",root=a,store,projectFile=Path.Combine(a,"project.cproj"),approval}}}));
        var prior=File.ReadAllBytes(config);
        string[] args=[config,b,second,"second","Second selected folder",output];
        var inspect=await tools.Probe(["--inspect-home-registration",..args]);
        string review=inspect["approval"].S();
        That(!Directory.Exists(output)&&!Directory.Exists(second)&&inspect["registered"]!.GetValue<bool>()==false,"Inspection wrote catalog or store");
        await tools.Refuse(["--register-home-project",..args,new string('0',64)]);
        await tools.Refuse("--inspect-home-registration",config,a,second,"second","Duplicate folder",output);
        await tools.Refuse("--inspect-home-registration",config,b,second,"first","Duplicate ID",output);
        string body=File.ReadAllText(Path.Combine(b,"start.csbody"));Write(b,"start.csbody",body+"\n// changed after review");
        await tools.Refuse(["--register-home-project",..args,review]);
        Write(b,"start.csbody",body);
        That(!Directory.Exists(output)&&!Directory.Exists(second),"Refused registration wrote storage");
        var registered=await tools.Probe(["--register-home-project",..args,review]);
        That(registered["registered"]!.GetValue<bool>()&&!Directory.Exists(second)&&prior.AsSpan().SequenceEqual(File.ReadAllBytes(config)),"Registration opened or changed a project");
        await tools.Refuse(["--register-home-project",..args,review]);
        config=registered["catalog"].S();
        const string model="editors.get('second')";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        async Task<Page> Open(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            That((await p.Eval("document.querySelectorAll('#project-list [data-open-project]').length")).I()==2,"Home did not keep both registered cards");
            await p.Click("document.querySelector('#project-list [data-open-project=second]')");await p.Wait(model+"?.ready===true");return p;
        }
        string note=Path.Combine(tools.Root,"runtime resource.txt");HostTools.WriteFixtureText(note,"before");
        string asset="";
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            That(!Directory.Exists(store),"Opening second also opened first");
            string reference=Path.Combine(tools.Root,"editor-only.png");
            HostTools.WriteFixture(reference,PicturePng(255,0,0));
            await p.Click(E("settings-toggle"));await p.Click(E("settings-images"));await p.Click(E("reference-add"));
            await p.ChooseFile("#reference-file",reference);await p.Click(E("reference-accept"));
            await p.Wait("document.querySelector('[data-reference-id]')!=null");
            var referenceId=(await p.Eval("document.querySelector('[data-reference-id]').dataset.referenceId")).S();
            await p.Click(E("settings-toggle"));
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            await p.ChooseFile("#resource-file",note);await p.Wait(model+".resourceDraft!=null");
            await p.Click(E("resource-import"));await p.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
            asset=(await p.Eval(model+".resources.items[0].id")).S();
            await p.Click(E("resource-close"));
            await p.Wait("!"+E("include-resources-label")+".hidden&&!"+E("include-resources")+".checked");
            await p.Click(E("include-resources"));
            async Task<(string Id,JsonNode Review)> Request(bool run,int revision)
            {
                await p.Click(E(run?"run":"build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var info=await host.Review(id);
                That(info["includeResources"]!.GetValue<bool>()&&info["resourceRevision"].I()==revision&&info["resourceDigest"].S().Length==64,"Resource approval differs");
                return(id,info);
            }
            async Task<string> Finish((string Id,JsonNode Review) job,string expected,bool execute)
            {
                await host.Command("approve "+job.Id+" "+job.Review["approval"].S());
                string state=model+".jobs.find(j=>j.id==="+J(job.Id)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+state+".state)",180);
                That((await p.Eval(state+".state")).S()=="completed","Resource run failed: "+(await p.Eval(state+".message")).S());
                var root=await host.Artifact(job.Id);var receipt=Parse(File.ReadAllText(Path.Combine(root,"reconstruction-receipt.json")));
                That(receipt["resourceRevision"].I()==job.Review["resourceRevision"].I()&&receipt["executed"]!.GetValue<bool>()==execute&&(!execute||receipt["stdout"].S().Contains("Resource:"+expected,StringComparison.Ordinal)),"Native runtime read wrong resource");
                var stats=receipt["report"]!["statistics"];
                int Calls(string op)=>stats?["targetInvocations"]?[op]?.GetValue<int>()??0;
                if(expected=="after"&&execute)
                    That(Calls("compile-pack")==0&&Calls("compile-contract")==0&&Calls("link")==0&&
                        receipt["buildTiming"]!["assets"]!.GetValue<int>()>0&&receipt["buildTiming"]!["reused"]!.GetValue<bool>(),"Resource-only change must attach fresh assets without recompiling DLLs");
                if(!execute)That(receipt["buildTiming"]!["reused"]!.GetValue<bool>(),"Resource-bound repeated Build did not reuse link");
                File.WriteAllText(Path.Combine(tools.Evidence,"asset-"+expected+"-"+execute+".json"),
                    J(new{expected,execute,timing=receipt["buildTiming"],statistics=stats}));
                string path=Path.Combine(receipt["report"]!["output"].S(),"assets",asset);
                That(File.ReadAllText(path)==expected,"Attached resource bytes differ");
                That(!File.Exists(Path.Combine(Path.GetDirectoryName(path)!,referenceId)),"Editor-only project reference entered the game assets");
                return path;
            }
            var old=await Request(true,1);
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===1");
            await p.Click("document.querySelector("+J("[data-resource-id='"+asset+"']")+")");
            await p.Wait(model+".resourceRead?.editorText==='before'");
            await p.Click(E("resource-content-edit"));await p.Wait(model+".resourceContentDraft!=null");
            await p.Fill(E("resource-content-text"),"after");
            await p.Click(E("resource-content-save"));
            await p.Wait(model+".resources.revision===2&&"+model+".resourceContentDraft===null");
            That(host.Results==0&&Frames(second).Count==0,"Asset edit executed or wrote declaration history");
            await p.Click(E("resource-close"));
            string oldFile=await Finish(old,"before",true);
            await Finish(await Request(true,2),"after",true);
            await Finish(await Request(false,2),"after",false);
            That(File.ReadAllText(oldFile)=="before"&&File.ReadAllText(note)=="before","Later asset edit changed old runtime or original");
            string stalePayload=J(new{id="second",revision=0,target="portable",execute=false,resourceRevision=1,includeResources=true});
            var unauthorized=await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{'Content-Type':'application/json'},body:"+J(stalePayload)+"})).status)()");
            That(unauthorized.I()==401,"Unauthenticated resource-bound Build accepted");
            var stale=await p.Eval("request('/home/run',"+stalePayload+")");
            string staleId=stale!["id"].S();
            await p.Wait(model+".jobs.some(j=>j.id==="+J(staleId)+"&&j.state==='failed')");
            That(host.Results==3&&Frames(second).Count==0,"Stale resource-bound Build produced output or declaration history");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===2");
            That(Frames(second).Count==0,"Resource-only edits changed declaration revision");
        }
        Same(a,originalA);Same(b,originalB);
        pass("Host selected-folder inspection and exact registration/new catalog, duplicate/stale/no overwrite, actual Home open/restart, reference PNG excluded from explicit resource-inclusive Build/Run pinned before later edit and native manifest data read, original and declaration history unchanged");
    }
}
