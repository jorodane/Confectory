using System.IO.Compression;
using static Check;

sealed partial class Scenarios
{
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

    async Task ExportLocalEditor(Page page,string[] hidden)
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
        That(archive.Entries.Count==3&&archive.GetEntry("reusable-pack.json")!=null,"Unexpected archive members");
        foreach(var entry in archive.Entries){
            using var reader=new StreamReader(entry.Open());var text=reader.ReadToEnd();
            That(!hidden.Any(text.Contains)&&!text.Contains("use object")&&!text.Contains("body:common"),"Pack leaked private or project data");
        }
        Console.WriteLine("TRANSFER native View, manifest and receipt only");
    }

    async Task<string> InstallLocalEditor(Page page)
    {
        await ProjectPackTab(page,"local");
        string file=Directory.GetFiles(Path.Combine(tools.Root,"transfer"),"*.zip").Single();
        string owner=Path.GetFileName(file).Split('-')[0];
        await page.Wait("$('home-pack-archive')");
        await page.ChooseFile("#home-pack-archive",file);
        await page.Wait("$('home-pack-file').textContent.includes("+J(owner)+")");
        await page.Capture(Path.Combine(tools.Evidence,"pack-registration.png"));
        await page.PointerClick("document.querySelector('[data-pack-draft-toggle]')");
        await page.Wait("editors.get('shared').info.revision===4||$('home-pack-file').textContent.includes('다시 선택')",90);
        That((await page.Eval("editors.get('shared').info.revision")).I()==4,"Registration failed: "+(await page.Eval("$('home-pack-file').textContent")).S());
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
