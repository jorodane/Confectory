using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Confectory.Headless.Legacy;

internal static class DirectSaveSmoke
{
    public static void Run(string root)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Fresh directory required");
        foreach (int count in new[] { 2, 40, 400 })
        {
            string dir = Path.Combine(root, count.ToString());
            Directory.CreateDirectory(dir);
            string manifest = Path.Combine(dir, "project.cproj");
            string library = Path.Combine(dir,"library");
            Directory.CreateDirectory(library);
            File.WriteAllText(Path.Combine(library,"pack.cpack"),"pack Fixture.Library version \"1\" { element Settings schema \"schema.celem\"; element Foreign object \"foreign.celem\"; }");
            File.WriteAllText(Path.Combine(library,"schema.celem"),"schema Fixture.Library::Settings { field Count single general long; }");
            File.WriteAllText(Path.Combine(library,"foreign.celem"),"object Fixture.Library::Foreign { use schema Fixture.Library::Settings; data Count = 7; }");
            string entries = string.Join("\n", Enumerable.Range(0,count).Select(i => $"element O{i} object \"o{i}.celem\";"));
            File.WriteAllText(manifest, "project Fixture.App version \"1\" { registry Fixture.Library \"library/pack.cpack\"; dependency Fixture.Library version \"1\"; element Settings schema \"schema.celem\"; " + entries + " }");
            File.WriteAllText(Path.Combine(dir,"schema.celem"), "schema Fixture.App::Settings { field Count single general long; field Note single general string; field Unset single general bool; }");
            string Original(int i) => $"object Fixture.App::O{i} {{\r\n // 한글\r\n use schema Fixture.App::Settings;\r\n data Count  = 7 ; // keep\r\n data Note = \"data Count = 7;\";\r\n}}\r\n";
            for (int i=0;i<count;i++) File.WriteAllText(Path.Combine(dir,$"o{i}.celem"),Original(i),new UTF8Encoding(true));
            string path = Path.Combine(dir,"o0.celem");
            var original = Snapshot();
            var revision = LegacyWorkspace.InspectSource(manifest).Revision;
            var timings = new List<double>();
            for(int j=0;j<5;j++)
            {
                int v=9+j;
                var sw=Stopwatch.StartNew();
                var result=Save(v.ToString(),revision);
                timings.Add(sw.Elapsed.TotalMilliseconds);
                Check(result.Changed,"changed");
                revision=result.Revision;
                byte[] expected = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(Original(0).Replace("Count  = 7","Count  = "+v))).ToArray();
                Check(File.ReadAllBytes(path).SequenceEqual(expected),"exact literal bytes");
                Check(LegacyWorkspace.InspectSource(manifest).Revision==revision,"reopen");
                foreach(var pair in original.Where(p=>p.Key!=path)) Check(File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value),"unrelated file unchanged");
            }
            Console.WriteLine($"{count} objects Save ms: {string.Join(", ",timings.Select(t=>t.ToString("F1")))}");
            var current=Snapshot();
            using (var foreignValue=JsonDocument.Parse("9"))
                Reject(()=>DirectScalarSave.Save(manifest,"Fixture.Library::Foreign","Count",foreignValue.RootElement,revision));
            Reject(()=>Save("true",revision));
            Reject(()=>Save("15","stale"));
            Reject(()=>Save("true",revision,"Unset"));
            var noop=Save("13",revision); Check(!noop.Changed,"no-op");
            CheckSame(current);
            var mode=File.GetUnixFileMode(path);
            File.SetUnixFileMode(path,mode & ~UnixFileMode.UserWrite);
            Reject(()=>Save("15",revision));
            File.SetUnixFileMode(path,mode);
            CheckSame(current);
            using(var lease=new FileStream(Path.Combine(dir,".confectory","source-transaction.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                Reject(()=>Save("15",revision));
            CheckSame(current);
            File.AppendAllText(Path.Combine(dir,"o1.celem"),"// external\n");
            var external=Snapshot();
            Reject(()=>Save("15",revision));
            CheckSame(external);
            revision=LegacyWorkspace.InspectSource(manifest).Revision;
            string moved=path+".original";
            File.Move(path,moved);
            File.CreateSymbolicLink(path,moved);
            Reject(()=>Save("15",revision));
            File.Delete(path);
            File.Move(moved,path);
            CheckSame(external);
            Console.WriteLine("PASS exact bytes, stale, unsupported, permission, competing lease, symlink, reopen");

            DirectScalarSaveResult Save(string json,string expected,string field="Count")
            {
                using var doc=JsonDocument.Parse(json);
                return DirectScalarSave.Save(manifest,"Fixture.App::O0",field,doc.RootElement,expected);
            }
            Dictionary<string,byte[]> Snapshot()=>Directory.GetFiles(dir,"*",SearchOption.AllDirectories).Where(p=>!p.Contains("/.confectory/",StringComparison.Ordinal)).ToDictionary(p=>p,File.ReadAllBytes);
            void CheckSame(Dictionary<string,byte[]> previous)
            {
                var now=Snapshot();
                Check(now.Count==previous.Count && previous.All(p=>now.TryGetValue(p.Key,out var b)&&b.SequenceEqual(p.Value)),"failure left sources unchanged");
            }
        }
    }
    private static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    private static void Reject(Action action)
    {
        try { action(); } catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or Confectory.Core.BuildError) { return; }
        throw new Exception("Expected rejection");
    }
}
