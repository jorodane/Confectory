using System.Text;
using System.Text.Json;
using Confectory.Headless.Legacy;

internal static class CopyObjectSmoke
{
    public static void Run(string root)
    {
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException();
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string source=Path.Combine(root,"source"),lib=Path.Combine(source,"library");
        Directory.CreateDirectory(source);Directory.CreateDirectory(lib);
        string manifest=Path.Combine(source,"project.cproj");
        string manifestText="project Create.App version \"1\" {\r\n  // 한글 }\r\n  registry Create.Lib \"library/pack.cpack\";\r\n  dependency Create.Lib version \"1\";\r\n  element Settings schema \"settings.celem\";\r\n  element Existing object \"existing.celem\";\r\n}\r\n// trailing }";
        File.WriteAllText(manifest,manifestText,new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(source,"settings.celem"),"schema Create.App::Settings { field Count single general long; }");
        File.WriteAllText(Path.Combine(source,"existing.celem"),"object Create.App::Existing { use schema Create.App::Settings; data Count = 7; }");
        File.WriteAllText(Path.Combine(source,"Occupied.celem"),"// unregistered file; do not overwrite");
        File.WriteAllText(Path.Combine(source,"notes.txt"),"untouched notes");
        File.WriteAllText(Path.Combine(lib,"pack.cpack"),"pack Create.Lib version \"1\" { element Foreign schema \"foreign.celem\"; }");
        File.WriteAllText(Path.Combine(lib,"foreign.celem"),"schema Create.Lib::Foreign { field Flag single general bool; }");
        Directory.CreateDirectory(Path.Combine(source,"bin"));
        File.WriteAllBytes(Path.Combine(source,"bin","generated.dll"),[1,2,3]);
        Directory.CreateDirectory(Path.Combine(source,".confectory"));
        File.WriteAllText(Path.Combine(source,".confectory","private.txt"),"not copied");
        string revision=LegacyWorkspace.InspectSource(manifest).Revision;
        Dictionary<string,byte[]> Snapshot(string dir)=>Directory.GetFiles(dir,"*",SearchOption.AllDirectories).ToDictionary(p=>Path.GetRelativePath(dir,p),File.ReadAllBytes);
        var original=Snapshot(source);
        void CheckOriginal()
        {
            var now=Snapshot(source);
            Check(now.Count==original.Count&&original.All(p=>now.TryGetValue(p.Key,out var b)&&b.SequenceEqual(p.Value)),"original source tree unchanged");
        }
        string dest=Path.Combine(root,"created");
        var result=CopyObjectCreate.Create(manifest,dest,"NewObject","Create.App::Settings",revision);
        Check(result.Object=="Create.App::NewObject"&&result.Project==Path.Combine(dest,"project.cproj"),"explicit new object in published copy");
        CheckOriginal();
        var copied=Snapshot(dest);
        string expected=manifestText.Replace("\r\n}\r\n","\r\n  element NewObject object \"NewObject.celem\";\r\n}\r\n",StringComparison.Ordinal);
        Check(copied["project.cproj"].SequenceEqual(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(expected))),"manifest trivia exact insertion");
        Check(copied["NewObject.celem"].SequenceEqual(Encoding.UTF8.GetBytes("object Create.App::NewObject { use schema Create.App::Settings; }\n")),"new declaration only no automatic data");
        Check(original.Where(p=>p.Key!="project.cproj"&&!p.Key.StartsWith("bin/")&&!p.Key.StartsWith(".confectory/")).All(p=>copied[p.Key].SequenceEqual(p.Value)),"unrelated copied source bytes exact");
        Check(!Directory.Exists(Path.Combine(dest,"bin"))&&!Directory.Exists(Path.Combine(dest,".confectory")),"generated artifacts excluded");
        using(var ws=new LegacyWorkspace(result.Project,Path.Combine(root,"opened")))
            Check(ws.Inspect().Elements.Single(e=>e.Declaration.Id==result.Object).Declaration.Data.Count==0,"published object reopens");
        using var value=JsonDocument.Parse("42");
        var saved=DirectDataSave.Save(result.Project,result.Object,"Count",value.RootElement,result.Revision);
        using(var ws=new LegacyWorkspace(result.Project,Path.Combine(root,"edited")))
            Check(saved.Changed&&ws.ReadScalar(result.Object,"Count").GetInt64()==42&&ws.ReadScalar("Create.App::Existing","Count").GetInt64()==7,"new object field edit reopens");
        CheckOriginal();
        var bare=CopyObjectCreate.Create(manifest,Path.Combine(root,"bare"),"Bare",null,revision);
        Check(LegacyWorkspace.InspectSource(bare.Project).Elements.Single(e=>e.Declaration.Id==bare.Object).Declaration.Uses.Count==0,"explicit bare object has no synthetic schema");
        var foreign=CopyObjectCreate.Create(manifest,Path.Combine(root,"foreign"),"ForeignSchema","Create.Lib::Foreign",revision);
        Check(LegacyWorkspace.InspectSource(foreign.Project).Elements.Single(e=>e.Declaration.Id==foreign.Object).Declaration.Uses.Single().Id=="Create.Lib::Foreign","registered existing schema selection");
        void Reject(Action action,string label,string? absent=null)
        {
            try{action();throw new Exception("Expected refusal "+label);}
            catch(Exception e) when(e is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or Confectory.Core.BuildError){Check(true,"refused "+label);}
            if(absent is not null)Check(!Directory.Exists(absent)&&!File.Exists(absent),"no destination published");
            CheckOriginal();
        }
        string bad=Path.Combine(root,"bad");
        Reject(()=>CopyObjectCreate.Create(manifest,dest,"Another",null,revision),"existing destination");
        Reject(()=>CopyObjectCreate.Create(manifest,bad,"Existing",null,revision),"registered ID collision",bad);
        Reject(()=>CopyObjectCreate.Create(manifest,bad,"Occupied",null,revision),"unregistered filename collision",bad);
        Reject(()=>CopyObjectCreate.Create(manifest,bad,"Bad.Name",null,revision),"invalid ID",bad);
        Reject(()=>CopyObjectCreate.Create(manifest,bad,"Missing","Create.App::Missing",revision),"missing schema",bad);
        Reject(()=>CopyObjectCreate.Create(manifest,bad,"Wrong","Create.App::Existing",revision),"wrong schema kind",bad);
        Reject(()=>CopyObjectCreate.Create(manifest,bad,"Stale",null,"stale"),"stale revision",bad);
        string deniedParent=Path.Combine(root,"denied");Directory.CreateDirectory(deniedParent);
        var originalMode=File.GetUnixFileMode(deniedParent);
        File.SetUnixFileMode(deniedParent,UnixFileMode.UserRead|UnixFileMode.UserExecute);
        try{Reject(()=>CopyObjectCreate.Create(manifest,Path.Combine(deniedParent,"new"),"Denied",null,revision),"destination permission",Path.Combine(deniedParent,"new"));}
        finally{File.SetUnixFileMode(deniedParent,originalMode);}
        File.AppendAllText(Path.Combine(source,"existing.celem")," // external revision");
        original=Snapshot(source);
        Reject(()=>CopyObjectCreate.Create(manifest,bad,"StaleAfterChange",null,revision),"actual source revision drift",bad);
        revision=LegacyWorkspace.InspectSource(manifest).Revision;
        string orphan=Path.Combine(root,".new.headless-create-abandoned.pending");
        Directory.CreateDirectory(orphan);File.WriteAllText(Path.Combine(orphan,"sentinel"),"unowned pending stage");
        var next=CopyObjectCreate.Create(manifest,Path.Combine(root,"new"),"Another",null,revision);
        Check(File.ReadAllText(Path.Combine(orphan,"sentinel"))=="unowned pending stage"&&File.Exists(next.ElementPath),"unrelated pending stage never adopted or deleted");
        CheckOriginal();
        Console.WriteLine("PASS staged source-copy object creation");
    }
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
}
