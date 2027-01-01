using System.IO.Compression;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalMcpBinaryWindows()
    {
        await PanelScenario(false,named:true,workshop:true,binary:true,buildTarget:"windows");
        await PanelScenario(false,named:true,workshop:true,consumer:true,binary:true,buildTarget:"windows");
    }

    public async Task LocalMcpBinary()
    {
        await PanelScenario(false,named:true,workshop:true,binary:true);
        await PanelScenario(false,named:true,workshop:true,consumer:true,binary:true);
    }

    static async Task ProjectPackTab(Page page,string group)
    {
        await page.Viewport(1440,1020);
        foreach(string id in new[]{"project-title","settings-toggle","settings-packs"})
            await page.PointerClick("document.getElementById("+J(id)+")");
        // Home and project settings share one browser. Wait for the project
        // settings response to mount it here before aiming the real pointer.
        await page.Wait("$('project-pack-browser').querySelector('#home-packs:not([hidden])')&&$('home-pack-list').children.length>0");
        await page.PointerClick("document.getElementById("+J("home-pack-"+group)+")");
    }

    async Task ExportLocalEditor(Page page,string[] hidden,bool binary=false)
    {
        string directory=Path.Combine(tools.Root,"transfer");
        Directory.CreateDirectory(directory);
        await page.AcceptDownloads(directory);
        await ProjectPackTab(page,"mine");
        await page.Wait("document.querySelector('[data-pack-save]')");
        await page.Capture(Path.Combine(tools.Evidence,"pack-export.png"));
        await page.PointerClick("document.querySelector('[data-pack-save]')");
        for(int i=0;i<100&&!Directory.EnumerateFiles(directory,"*.zip").Any();i++)await Task.Delay(100);
        using var archive=ZipFile.OpenRead(Directory.GetFiles(directory,"*.zip").Single());
        That(archive.Entries.Count==(binary?8:3)&&archive.GetEntry("reusable-pack.json")!=null,"Unexpected archive members");
        foreach(var entry in archive.Entries){
            That(entry.FullName.EndsWith(".celem")||entry.FullName.EndsWith(".cpack")||entry.FullName=="reusable-pack.json"||
                binary&&entry.FullName.EndsWith(".dll"),"Unexpected file");
            using var stream=entry.Open();
            using var buffer=new MemoryStream();stream.CopyTo(buffer);
            var bytes=buffer.ToArray();var text=System.Text.Encoding.UTF8.GetString(bytes);
            if(entry.FullName.EndsWith(".dll"))
                That(bytes[0]=='M'&&bytes[1]=='Z'&&!hidden.Any(System.Text.Encoding.Unicode.GetString(bytes).Contains),"Invalid assembly");

            That(!hidden.Any(text.Contains)&&!text.Contains("use object")&&!text.Contains("body:common"),"Pack leaked private or project data");
        }
        if(binary)That(archive.Entries.Count(e=>e.FullName.EndsWith(".dll"))==3,"Compiler output unavailable");
        Console.WriteLine(binary?"TRANSFER independent provider and View manifests, three DLLs, no private state":"TRANSFER native View, manifest and receipt only");
    }

    static async Task RejectDamagedPack(Page page,string file,int revision)
    {
        foreach(bool manifest in new[]{false,true}){
            using var stream=new MemoryStream();stream.Write(File.ReadAllBytes(file));stream.Position=0;
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Update,true)){
                var item=manifest?zip.GetEntry("reusable-pack.json")!:zip.Entries.First(e=>e.FullName.EndsWith(".dll"));
                using var output=item.Open();
                if(manifest){using var reader=new StreamReader(output,leaveOpen:true);var text=reader.ReadToEnd();
                    output.Position=0;output.Write(System.Text.Encoding.UTF8.GetBytes(text.Replace("Functions.P","Functions.Q")));}
                else output.WriteByte(0);
            }
            var bytes=Convert.ToBase64String(stream.ToArray());
            That((await page.Eval("request('/home/view-packs',{id:'shared',revision:"+revision+",bytes:"+J(bytes)+"}).then(()=>false,e=>[400,409].includes(e.status))"))!.GetValue<bool>(),"Damaged package accepted");
        }
        Console.WriteLine("TRANSFER altered assembly and altered provider receipt refused before registration");
    }

    async Task<string> InstallLocalEditor(Page page,int revision=4)
    {
        await ProjectPackTab(page,"local");
        string file=Directory.GetFiles(Path.Combine(tools.Root,"transfer"),"*.zip").Single();
        string owner=Path.GetFileName(file).Split('-')[0];
        await page.Wait("$('home-pack-archive')");
        await page.ChooseFile("#home-pack-archive",file);
        await page.Wait("$('home-pack-file').textContent.includes("+J(owner)+")||$('home-pack-file').textContent.includes('확인하세요')",70);
        That((await page.Eval("$('home-pack-file').textContent")).S().Contains(owner),"File rejected: "+(await page.Eval("$('home-pack-file').textContent")).S());
        await page.Capture(Path.Combine(tools.Evidence,"pack-registration.png"));
        await page.PointerClick("document.querySelector('[data-pack-draft-toggle]')");
        await page.Wait("editors.get('shared').info.revision==="+revision+"||$('home-pack-file').textContent.includes('다시 선택')",90);
        That((await page.Eval("editors.get('shared').info.revision" )).I()==revision,"Registration failed: "+(await page.Eval("$('home-pack-file').textContent")).S());
        await page.Wait("editors.get('shared').settings?.configurationVersion===editors.get('shared').info.configurationVersion&&!!$('project-pack-browser').querySelector('#home-packs')");
        await page.PointerClick("$('home-pack-installed')");
        await page.Fill("$('home-pack-search')",owner);await page.PointerClick("$('home-pack-submit')");
        await page.Wait("document.querySelector('[data-pack-name=\""+owner+"\"]')");
        await page.Capture(Path.Combine(tools.Evidence,"pack-installed.png"));
        await page.Click("$('resolution-close')");
        Console.WriteLine("TRANSFER installed "+owner+" using pack manager");
        return owner+"::Editor";
    }
}
