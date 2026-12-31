using System.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task TypedRuntimeResources()
    {
        string source=Path.Combine(tools.Root,"typed-resource-project"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        foreach(var (folder,pack) in new[]{("project-resources","Confectory.ProjectResources"),("file-stream","Confectory.FileStream")})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(file)),File.ReadAllBytes(file));
            Append(source,"project.cproj",$"registry {pack} \"packs/{folder}/pack.cpack\"; dependency {pack} version \"0.1.0\";");
        }
        Append(source,"start-body.celem","import Confectory.ProjectResources::Runtime as Resource (string,string,string) -> string;");
        Write(source,"start.csbody","""
            System.Text.Json.Nodes.JsonNode Json(string value)=>System.Text.Json.Nodes.JsonNode.Parse(value)!;
            string Text(System.Text.Json.Nodes.JsonNode? value)=>value!.GetValue<string>();
            string J(object value)=>System.Text.Json.JsonSerializer.Serialize(value);
            void Check(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
            System.Text.Json.Nodes.JsonNode R(string owner,string action,object payload)=>Json(calls.Resource.Invoke(owner,action,J(payload)));
            void Refuse(Action action){bool refused=false;try{action();}catch(ArgumentException){refused=true;}catch(ObjectDisposedException){refused=true;}Check(refused,"typed reference/owner should refuse");}
            var manifest=Json(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"project-resources.json")));
            var rows=manifest["resources"]!.AsArray();
            Check(rows.Count==4,"exact four approved resources");
            var expected=new System.Collections.Generic.Dictionary<string,string>{{"sample.txt","document"},{"sample.png","image"},{"renamed-mesh.txt","mesh"},{"sample.bin","file"}};
            var opened=R("","open",new{});string a=Text(opened["owner"]),b=Text(R("","open",new{})["owner"]);
            Check(a!=b&&opened["revision"]!.GetValue<long>()==5,"independent exact revision owner");
            try{
                foreach(var row in rows)
                {
                    string id=Text(row!["id"]),hash=Text(row["hash"]),kind=Text(row["kind"]),name=Text(row["name"]);
                    Check(expected.Remove(name,out var k)&&k==kind,"native type classification differs");
                    Refuse(()=>R(a,"load",new{id,hash,kind=kind=="file"?"document":"file"}));
                    Refuse(()=>R(a,"load",new{id,hash=new string('0',64),kind}));
                    var load=R(a,"load",new{id,hash,kind});string first=Text(load["handle"]);
                    var second=Text(R(a,"load",new{id,hash,kind})["handle"]);
                    var third=Text(R(b,"load",new{id,hash,kind})["handle"]);
                    Check(first!=second&&second!=third,"handle identities overlap");
                    string data=Text(R(a,"read",new{handle=first})["data"]);
                    var bytes=Convert.FromBase64String(data);
                    Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant()==hash,"actual runtime bytes differ");
                    Refuse(()=>R(b,"read",new{handle=first}));
                    Check(!R(b,"release",new{handle=first})["released"]!.GetValue<bool>(),"cross-owner release");
                    Check(R(a,"release",new{handle=first})["released"]!.GetValue<bool>(),"first release");
                    Check(!R(a,"release",new{handle=first})["released"]!.GetValue<bool>(),"duplicate release");
                    Refuse(()=>R(a,"read",new{handle=first}));
                    Check(Text(R(a,"read",new{handle=second})["data"])==data&&Text(R(b,"read",new{handle=third})["data"])==data,"release changed another handle");
                    R(a,"release",new{handle=second});R(b,"release",new{handle=third});
                }
                Check(expected.Count==0&&R(a,"snapshot",new{})["loadedBytes"]!.GetValue<int>()==0&&R(b,"snapshot",new{})["loaded"]!.GetValue<int>()==0,"resource release retained bytes");
            }finally{R(a,"close",new{});R(b,"close",new{});}
            Refuse(()=>R(a,"snapshot",new{}));Check(!R(a,"close",new{})["closed"]!.GetValue<bool>(),"duplicate close");
            // Closing a live owner releases its remaining handles, without
            // touching other owners or the independent runtime resource files.
            string c=Text(R("","open",new{})["owner"]);var last=rows[0]!;
            string retained=Text(R(c,"load",new{id=Text(last["id"]),hash=Text(last["hash"]),kind=Text(last["kind"])})["handle"]);
            Check(R(c,"close",new{})["closed"]!.GetValue<bool>(),"close live handle");Refuse(()=>R(c,"read",new{handle=retained}));
            Console.WriteLine("Native typed resources: document/image/mesh/file owners load/read/release/close PASS");return 0;
            """);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="typed",label="Typed resources",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        string[] names=["sample.txt","sample.png","sample.obj","sample.bin"];
        byte[][] bytes=[Encoding.UTF8.GetBytes("confirmed resource"),PicturePng(255,0,0),Encoding.UTF8.GetBytes("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n"),[0,12,33,255]];
        var sourceAssets=new Dictionary<string,byte[]>();for(int i=0;i<names.Length;i++)
        {
            string path=Path.Combine(tools.Root,names[i]);HostTools.WriteFixture(path,bytes[i]);sourceAssets[path]=bytes[i];
        }
        const string model="editors.get('typed')";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string textId="";
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage(host.Url))
        {
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=typed]')");await p.Wait(model+"?.ready===true");
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            int revision=0;
            foreach(var path in sourceAssets.Keys)
            {
                await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
                if(revision==0)textId=(await p.Eval(model+".resourceDraft.id")).S();
                await p.Click(E("resource-import"));await p.Wait(model+".resources.revision==="+(++revision)+"&&"+model+".resourceDraft===null");
            }
            string meshId=(await p.Eval(model+".resources.items.find(item=>item.name==='sample.obj').id")).S();
            await p.Click("document.querySelector("+J("[data-resource-id='"+meshId+"']")+")");
            await p.Wait(model+".resourceRead?.item.id==="+J(meshId));
            await p.Fill(E("resource-layout-name"),"renamed-mesh.txt");await p.Click(E("resource-rename"));await p.Click(E("resource-layout-confirm"));
            await p.Wait(model+".resources.revision===5&&"+model+".resourceLayoutDraft===null");
            That((await p.Eval(model+".resources.items.find(item=>item.id==="+J(meshId)+").kind==='mesh'"))!.GetValue<bool>(),"Display rename changed native resource kind");
            That(host.Results==0&&Frames(store).Count==0,"Resource import compiled or changed project journal");
            await p.Click(E("resource-close"));await p.Click(E("include-resources"));await p.Click(E("run"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();var review=await host.Review(id);
            That(review["resourceRevision"].I()==5&&review["includeResources"]!.GetValue<bool>(),"Typed resource snapshot not bound");
            await host.Command("approve "+id+" "+review["approval"].S());string job=model+".jobs.find(j=>j.id==="+J(id)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Native typed resource run failed: "+(await p.Eval(job+".message")).S());
            string root=await host.Artifact(id);
            var receipt=Parse(File.ReadAllText(Path.Combine(root,"reconstruction-receipt.json")));
            That(receipt["stdout"].S().Contains("Native typed resources: document/image/mesh/file owners load/read/release/close PASS",StringComparison.Ordinal),"Actual resource pack output missing");
            var metadata=Parse(File.ReadAllText(Path.Combine(receipt["report"]!["output"].S(),"project-resources.json")));
            That(metadata["revision"].I()==5&&metadata["resources"]!.AsArray().Count==4,"Detached type manifest mismatch");
        }
        string runtime=source+"-runtime",relocated=runtime+"-relocated";
        await tools.Probe("--export-local-runtime",store,"0","5",approval,"portable","-",runtime);
        var snapshot=Snapshot(runtime);
        relocated=Path.Combine(LongRuntimePath(relocated),"game");
        Directory.CreateDirectory(Path.GetDirectoryName(relocated)!);
        Directory.Move(runtime,relocated);
        var result=await tools.Command(tools.Dotnet,[Path.Combine(relocated,"Confectory.App.dll")],useTemp:true);
        That(result.Code==0&&result.Out.Contains("load/read/release/close PASS",StringComparison.Ordinal),"Relocated typed runtime failed: "+result.Err);
        Same(relocated,snapshot);
        // Disposable independent export only; source and ledger are never modified.
        var changed=bytes[0].ToArray();changed[0]^=1;File.WriteAllBytes(Path.Combine(relocated,"assets",textId),changed);
        result=await tools.Command(tools.Dotnet,[Path.Combine(relocated,"Confectory.App.dll")],useTemp:true);
        That(result.Code!=0&&!result.Out.Contains("load/read/release/close PASS",StringComparison.Ordinal),"Typed pack accepted changed bytes");
        Same(source,original);That(Frames(store).Count==0&&sourceAssets.All(pair=>File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)),"Runtime mutated original or declaration history");
        pass("Actual native ProjectResources typed document/image/mesh/file load/read/exact SHA and kind, independent handles/owner close, revoked handle refusal, confirmed Home Build/Run and relocated runtime, tamper rejection, original bytes and declaration journal unchanged");
    }
}
