using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task ResourcePreview()
    {
        string root=Path.Combine(tools.Root,"resource-preview-example");
        var prepared=await tools.Probe("--prepare-local-editor-example",root);
        string store=prepared["store"].S(),source=Path.GetDirectoryName(prepared["project"].S())!,config=prepared["catalog"].S();
        var original=Snapshot(source);
        string png=Path.Combine(tools.Root,"raster.png"),wrong=Path.Combine(tools.Root,"not-raster.png");
        File.WriteAllBytes(png,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQnHkXAAJGAYgWjYpbAAAAAElFTkSuQmCC"));
        HostTools.WriteFixtureText(wrong,"<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>");
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        const string model="editors.get('counter')";
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=counter]')");await p.Wait(model+"?.ready===true");
        await p.Click(E("resource-toggle"));await p.Wait(model+".resources!=null");
        async Task<string> Import(string path,int revision)
        {
            await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
            string id=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(E("resource-import"));await p.Wait(model+".resources.revision==="+revision+"&&"+model+".resourceDraft===null");return id;
        }
        string image=await Import(png,1),nonimage=await Import(wrong,2);
        await p.Click("document.querySelector('[data-resource-id="+J(image)+"]')");
        await p.Wait("!"+E("resource-image-preview")+".hidden&&"+E("resource-image-preview")+".naturalWidth===1");
        var metadata=await p.Eval(model+".resourceRead.item");
        await using var unauth=await browser.NewPage(host.Url);
        var denied=await unauth.Eval("(async()=> (await fetch('/home/resources/read',{method:'POST',headers:{'Content-Type':'application/json'},body:"+J(J(new{id="counter",resource=image,hash=metadata!["hash"].S()}))+"})).status)()");
        That(denied.I()==401||denied.I()==403,"Resource bytes exposed without host permission");
        await p.Click("document.querySelector('[data-resource-id="+J(nonimage)+"]')");
        await p.Wait(model+".resourceRead?.item.id==="+J(nonimage)+"&&"+E("resource-image-preview")+".hidden&&!"+E("resource-image-preview")+".hasAttribute('src')");
        await p.Click("document.querySelector('[data-resource-id="+J(image)+"]')");await p.Wait("!"+E("resource-image-preview")+".hidden");
        await p.Click(E("resource-close"));await p.Wait(E("resource-image-preview")+".hidden&&!"+E("resource-image-preview")+".hasAttribute('src')");
        That(Frames(store).Count==0,"Asset previews touched revision journal");
        Same(source,original);
        pass("native managed owner-only verified PNG preview, mismatched active SVG not rendered, actual browser raster decode and scope-close URL disposal; zero project commits");
    }
}
