using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // Same logical ID and filename, intentionally different bytes in each project.
    const string AndroidImage="0123456789abcdef0123456789abcdef";
    static byte[] AndroidPng(bool first)=>first?PicturePng(255,0,0):PicturePng(0,0,255,3);
    static string AndroidHash(bool first)=>Convert.ToHexString(SHA256.HashData(AndroidPng(first))).ToLowerInvariant();
    void AndroidResourceFixture(string source,string ns)
    {
        foreach(var (folder,pack) in new[]{("project-resources","ProjectResources"),("file-stream","FileStream"),("render-authoring","RenderAuthoring")})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(f=>Path.GetExtension(f) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(file)),File.ReadAllBytes(file));
            Append(source,"project.cproj",$"registry Confectory.{pack} \"packs/{folder}/pack.cpack\"; dependency Confectory.{pack} version \"0.1.0\";");
        }
        Append(source,"start-body.celem","import Confectory.ProjectResources::Runtime as Resource (string,string,string) -> string;");
        Append(source,"project.cproj",$"element Render object \"render.celem\"; always {ns}::Render;");
        string document=J(new{schemaVersion=1,categories=new[]{new{id="Pictures",baseActions=new[]{new{id="Flip",meaning="Finished images"}}}},@object=new{id="Art",category="Pictures",expression="Completed artwork"}});
        Write(source,"render.celem",$"object {ns}::Render extends Confectory.RenderAuthoring::RenderDefinitionDocument {{ value document = {J(document)}; }}");
    }

    static string AndroidRead(bool first)=>$$"""
        var app=System.Reflection.Assembly.GetEntryAssembly()!;
        using var linked=app.GetManifestResourceStream("public-linkage.json")!;
        var catalog=System.Text.Json.Nodes.JsonNode.Parse(linked)!;
        var entry=System.Linq.Enumerable.Single(catalog["elements"]!.AsArray(),e=>e!["id"]!.ToString()==catalog["project"]!.ToString()+"::Render")!;
        var doc=System.Text.Json.Nodes.JsonNode.Parse(entry["metadataValues"]!["document"]!["value"]!.ToString())!;
        var picture=doc["object"]!["pictureTracks"]![0]!["frames"]![0]!["picture"]!;
        string id=picture["id"]!.ToString(),hash=picture["hash"]!.ToString();
        System.Text.Json.Nodes.JsonNode Request(string who,string op,object value)=>System.Text.Json.Nodes.JsonNode.Parse(calls.Resource.Invoke(who,op,System.Text.Json.JsonSerializer.Serialize(value)))!;
        var opened=Request("","open",new{});
        string owner=opened["owner"]!.ToString();
        try
        {
            if(opened["count"]!.GetValue<int>()!=1||opened["revision"]!.GetValue<int>()!={{(first?2:3)}})return 10;
            try{Request(owner,"load",new{id,hash="{{AndroidHash(!first)}}",kind="image"});return 11;}catch(ArgumentException){}
            var token=Request(owner,"load",new{id,hash,kind="image"})["handle"]!.ToString();
            var data=Request(owner,"read",new{handle=token})["data"]!.ToString();
            Console.WriteLine("asset="+id+" "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(data))).ToLowerInvariant());
            if(!Request(owner,"release",new{handle=token})["released"]!.GetValue<bool>())return 12;
        }
        finally{Request(owner,"close",new{});}
        """+"\n";

    async Task AndroidAssetDraft(Page p,string slot,string ns,bool first)
    {
        string model="editors.get("+J(slot)+")",directory=Path.Combine(tools.Root,"inputs-"+slot);
        Directory.CreateDirectory(directory);
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expr)=>"document.querySelector('iframe[data-project="+slot+"]').contentWindow.eval("+J(expr)+")";
        await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
        int revision=0;
        async Task Import(string name,byte[] bytes,bool confirm)
        {
            string path=Path.Combine(directory,name);HostTools.WriteFixture(path,bytes);
            await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft?.file.name==="+J(name));
            if(!confirm)return;
            if(revision==0)await p.Eval(model+".resourceDraft.id="+J(AndroidImage));
            await p.Click(E("resource-import"));
            await p.Wait(model+".resources.revision==="+(++revision)+"&&!"+model+".resourceDraft");
        }
        await Import("art.png",AndroidPng(first),true);
        await Import("unreferenced.png",PicturePng(0,255,0),true);
        if(!first)await Import("other.txt","another-unrelated-document"u8.ToArray(),true);
        await Import("not-confirmed.png",PicturePng(255,255,0),false);
        await p.Click(E("resource-close"));
        string render=ns+"::Render",state=Page.State(render,"document");
        string Control(string part)=>state+".rigEditor.picturePanel.holder.querySelector('[data-part="+J(part)+"]')";
        await p.Eval(Inside(Page.OpenAction(render)));await p.Wait(Inside(state+"?.rigEditor?.picturePanel"));
        await p.Click(Inside(Control("picture-load")));await p.Wait(Inside(state+".rigEditor.pictureChoices?.resources.length===2"));
        await p.Fill(Inside(Control("picture-action")),"Flip");await p.Fill(Inside(Control("picture-initial")),AndroidImage);
        await p.Click(Inside(Control("picture-add-track")));
        await p.Click(Inside(state+".save"));await p.Wait(Inside("!"+state+".dirty&&"+state+".saved.value.includes("+J(AndroidHash(first))+")"));
        await p.Wait(model+".info.revision==="+(first?2:3));
        // Add a local-only reference to an otherwise unlinked committed image.
        string unused=(await p.Eval(model+".resources.items.find(r=>r.name==='unreferenced.png').id")).S();
        await p.Fill(Inside(Control("picture-initial")),unused);await p.Click(Inside(Control("picture-add-frame")));
        await p.Wait(Inside(state+".dirty&&"+state+".input.value.includes("+J(unused)+")"));
    }

    static void AndroidAssetPackage(string root,bool first)
    {
        string folder=Path.Combine(root,"ProjectData");
        var files=Directory.GetFiles(folder,"*",SearchOption.AllDirectories);
        var manifest=Parse(File.ReadAllText(Path.Combine(folder,"project-resources.json")));
        var row=manifest["resources"]!.AsArray().Single()!;
        That(files.Length==2&&manifest["revision"].I()==(first?2:3)&&row["id"].S()==AndroidImage&&row["hash"].S()==AndroidHash(first)&&
            File.ReadAllBytes(Path.Combine(folder,"assets",AndroidImage)).SequenceEqual(AndroidPng(first)),"ProjectPack reference closure differs");
    }
}
