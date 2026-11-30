using System.Diagnostics;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class LoadedReadSmoke
{
    const string N="Loaded.App::", L="Loaded.Lib::";
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
    internal static string Fixture(string root,int count,int value)
    {
        string app=Path.Combine(root,"app"),lib=Path.Combine(root,"lib");Directory.CreateDirectory(app);Directory.CreateDirectory(lib);
        File.WriteAllText(Path.Combine(lib,"pack.cpack"),"pack Loaded.Lib version \"1\" { element Fields schema \"fields.celem\"; element Target object \"target.celem\"; }");
        File.WriteAllText(Path.Combine(lib,"fields.celem"),"schema Loaded.Lib::Fields { field Count single general int; field Peer single reference Loaded.Lib::Fields; field Unset single general string; }");
        File.WriteAllText(Path.Combine(lib,"target.celem"),"object Loaded.Lib::Target { use schema Loaded.Lib::Fields; data Count = 3; }");
        string entries=string.Join(" ",Enumerable.Range(0,count).Select(i=>$"element Item{i} object \"item{i}.celem\";"));
        string manifest=Path.Combine(app,"project.cproj");
        File.WriteAllText(manifest,"project Loaded.App version \"1\" { registry Loaded.Lib \"../lib/pack.cpack\"; dependency Loaded.Lib version \"1\"; "+entries+" }");
        for(int i=0;i<count;i++)
            File.WriteAllText(Path.Combine(app,$"item{i}.celem"),i==1 ? $"object {N}Item1 extends {N}Item0 {{}}" :
                $"object {N}Item{i} {{ use schema {L}Fields; data Count = {value+i}; data Peer = {L}Target; }}");
        return manifest;
    }
    public static void Run(string root,int count,string mode)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string manifest=Fixture(root,count,7);
        string selected=N+"Item1";
        const int rounds=9;
        var times=new List<double>();
        if(mode=="before")
        {
            var start=Stopwatch.GetTimestamp();
            using var workspace=new LegacyWorkspace(manifest,Path.Combine(root,"work"));
            Console.WriteLine($"OPEN {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3} ms");
            for(int i=0;i<rounds;i++)
            {
                start=Stopwatch.GetTimestamp();
                var scalar=workspace.ReadScalar(selected,"Count");
                var peer=workspace.ReadReference(selected,"Peer");
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if(scalar.GetInt32()!=7||peer.Target!=L+"Target")throw new Exception("Baseline mismatch");
            }
        }
        else
        {
            var start=Stopwatch.GetTimestamp();
            var loaded=LegacyLoadedProject.Open(manifest);
            Console.WriteLine($"OPEN {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3} ms; source reads {loaded.SourceReads}, parsed {loaded.ParsedDocuments}");
            int reads=loaded.SourceReads,parsed=loaded.ParsedDocuments;
            for(int i=0;i<rounds;i++)
            {
                start=Stopwatch.GetTimestamp();
                var scalar=loaded.ReadScalar(selected,"Count");
                var peer=loaded.ReadReference(selected,"Peer");
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if(scalar.GetInt32()!=7||peer.Target!=L+"Target")throw new Exception("Loaded mismatch");
            }
            Check(loaded.SourceReads==reads&&loaded.ParsedDocuments==parsed,"no reads or parses after open");
            if(mode=="smoke")
            {
                start=Stopwatch.GetTimestamp();var view=loaded.ReadObject(selected);
                Console.WriteLine($"OBJECT VIEW {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3} ms");
                Check(view.Revision==loaded.Revision&&view.Fields.Single(f=>f.Name=="Count").Scalar!.Value.GetInt32()==7&&
                    view.Fields.Single(f=>f.Name=="Peer").Reference==L+"Target"&&!view.Fields.Single(f=>f.Name=="Unset").HasValue,
                    "effective field, inherited data, reference, unset field");
                view.Fields[0]=new("bogus","general","single","int",N+"Item1",false,null,null,null);
                Check(loaded.ReadObject(selected).Fields.All(f=>f.Name!="bogus"),"view mutation does not mutate snapshot");
                string other=Fixture(Path.Combine(root,"other"),count,88);
                var isolated=LegacyLoadedProject.Open(other);
                Check(isolated.ReadScalar(selected,"Count").GetInt32()==88&&loaded.ReadScalar(selected,"Count").GetInt32()==7&&loaded.Revision!=isolated.Revision,"same IDs across projects isolated");
                string item=Path.Combine(Path.GetDirectoryName(manifest)!,"item0.celem");
                string original=File.ReadAllText(item);
                File.WriteAllText(item,original.Replace("Count = 7;","Count = 19;",StringComparison.Ordinal));
                Check(loaded.ReadScalar(selected,"Count").GetInt32()==7,"old snapshot retains captured input");
                var refreshed=loaded.Refresh();
                Check(refreshed.Revision!=loaded.Revision&&refreshed.ReadScalar(selected,"Count").GetInt32()==19,"explicit refresh sees disk edit");
                using var value=JsonDocument.Parse("20");
                try{DirectScalarSave.Save(manifest,N+"Item0","Count",value.RootElement,loaded.Revision);throw new Exception("Stale Save accepted");}
                catch(InvalidOperationException){Check(File.ReadAllText(item).Contains("Count = 19;",StringComparison.Ordinal),"fresh Save conflict guard unchanged");}
                string fields=Path.Combine(root,"lib","fields.celem");
                string oldSchema=File.ReadAllText(fields);
                File.WriteAllText(fields,oldSchema.Replace("field Unset single general string;", "field Unset single general string; field Extra single general bool;",StringComparison.Ordinal));
                var schemaRefresh=refreshed.Refresh();
                Check(!refreshed.ReadObject(selected).Fields.Any(f=>f.Name=="Extra")&&schemaRefresh.ReadObject(selected).Fields.Any(f=>f.Name=="Extra"),"explicit refresh sees registered pack schema change");
                File.WriteAllText(fields,oldSchema);
                File.WriteAllText(item,"malformed");
                try{refreshed.Refresh();throw new Exception("Malformed refresh accepted");}catch(BuildError){Check(true,"failed refresh rejected");}
                Check(refreshed.ReadScalar(selected,"Count").GetInt32()==19,"failed refresh retains old snapshot");
                File.WriteAllText(item,original);
                Check(loaded.SourceReads==reads&&loaded.ParsedDocuments==parsed,"no hidden source refresh across all reads");
            }
        }
        Console.WriteLine($"{mode} {count} queries ms: {string.Join(", ",times.Select(x=>x.ToString("F3")))}; median {times.Order().ElementAt(rounds/2):F3}");
        Console.WriteLine("PASS loaded read benchmark");
    }
}
