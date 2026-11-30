using System.Diagnostics;
using System.Text.Json;
using Confectory.Headless.Legacy;

internal static class LoadedSaveSmoke
{
    const string N="Loaded.App::", L="Loaded.Lib::";
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
    public static void Run(string root,int count,string mode)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string manifest=LoadedReadSmoke.Fixture(root,count,7);
        var view=LegacyLoadedProject.Open(manifest);
        var initial=view;
        var measurements=new Dictionary<string,(List<double> Whole,List<double> Save,List<double> Publish)>();
        bool paired=mode is "paired" or "reverse";
        var beforeFiles=Directory.GetFiles(Path.GetDirectoryName(manifest)!).ToDictionary(p=>p,File.ReadAllBytes);
        int lastCount=7;string lastPeer=L+"Target";
        for(int i=0;i<(paired?12:6);i++)
        {
            bool scalar=i%2==0;
            string field=scalar?"Count":"Peer";
            if(scalar)lastCount=20+i;else lastPeer=lastPeer==L+"Target"?N+"Item2":L+"Target";
            var value=scalar?JsonSerializer.SerializeToElement(lastCount):JsonSerializer.SerializeToElement(new Dictionary<string,string>{{"$ref",lastPeer}});
            var previous=view;
            long start=Stopwatch.GetTimestamp(), saved;
            DirectScalarSaveResult receipt;
            bool baseline=mode=="before"||paired&&((i/2)%2==0)==(mode=="paired");
            string label=baseline?"before":"after";
            if(baseline)
            {
                receipt=DirectDataSave.Save(manifest,N+"Item0",field,value,view.Revision);
                saved=Stopwatch.GetTimestamp();
                view=view.Refresh();
            }
            else
            {
                var result=view.SaveData(N+"Item0",field,value);
                saved=Stopwatch.GetTimestamp();receipt=result.Receipt;view=result.View;
                Check(result.RegistryLoads==4,"only transaction's four verified registry loads");
                Console.WriteLine($"SAVE observations {result.ObservedSourceReads}; parsed {result.ParsedDocuments}; published reads {view.SourceReads}");
            }
            // Immediate view query, including the inherited consumer.
            long completed=Stopwatch.GetTimestamp();
            var inherited=view.ReadObject(N+"Item1");
            Check(receipt.Changed&&receipt.Revision==view.Revision&&view.ReadScalar(N+"Item1","Count").GetInt32()==lastCount&&view.ReadReference(N+"Item1","Peer").Target==lastPeer&&
                inherited.Fields.Single(f=>f.Name=="Peer").Reference==lastPeer,"immediate saved inherited scalar/reference view");
            Check(previous.Revision!=view.Revision,"old view unchanged in identity");
            if(!measurements.TryGetValue(label,out var row)) measurements[label]=row=(new(),new(),new());
            row.Whole.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            row.Save.Add(Stopwatch.GetElapsedTime(start,saved).TotalMilliseconds);
            row.Publish.Add(Stopwatch.GetElapsedTime(saved,completed).TotalMilliseconds);
        }
        foreach(var (label,row) in measurements)
            Console.WriteLine($"{mode}/{label} {count} whole ms {string.Join(", ",row.Whole.Select(t=>t.ToString("F2")))}; median {Median(row.Whole):F2}; Save ms median {Median(row.Save):F2}; publish/refresh ms median {Median(row.Publish):F2}");
        Check(initial.ReadScalar(N+"Item1","Count").GetInt32()==7&&initial.ReadReference(N+"Item1","Peer").Target==L+"Target","initial snapshot unchanged");
        Check(beforeFiles.Where(p=>Path.GetFileName(p.Key)!="item0.celem").All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"unrelated source bytes unchanged");
        if(mode=="smoke")
        {
            var reopened=view.Refresh();
            Check(reopened.Revision==view.Revision&&reopened.ReadScalar(N+"Item1","Count").GetInt32()==lastCount&&reopened.ReadReference(N+"Item1","Peer")==view.ReadReference(N+"Item1","Peer"),"published view equals fresh reopen");
            int reads=view.SourceReads,parsed=view.ParsedDocuments;
            _=view.ReadObject(N+"Item1");
            Check(view.SourceReads==reads&&view.ParsedDocuments==parsed,"published view needs no source reads or parses");
            var noOp=view.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(lastCount));
            Check(!noOp.Receipt.Changed&&noOp.RegistryLoads==3&&noOp.View.Revision==view.Revision,"no-op publishes verified fresh registry without reopen");
            string other=LoadedReadSmoke.Fixture(Path.Combine(root,"other"),count,88);
            var isolated=LegacyLoadedProject.Open(other);
            Check(isolated.ReadScalar(N+"Item1","Count").GetInt32()==88&&view.ReadScalar(N+"Item1","Count").GetInt32()==lastCount,"same IDs in other project isolated");
            string external=Path.Combine(Path.GetDirectoryName(manifest)!,"item2.celem");
            string ext=File.ReadAllText(external);File.AppendAllText(external," // external edit");
            var retained=File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(manifest)!,"item0.celem"));
            try{view.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(90));throw new Exception("External revision accepted");}
            catch(InvalidOperationException){Check(true,"external unrelated edit refuses stale view Save");}
            Check(view.ReadScalar(N+"Item1","Count").GetInt32()==lastCount&&retained.SequenceEqual(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(manifest)!,"item0.celem"))),"stale rejection leaves view and destination intact");
            File.WriteAllText(external,ext);
            try{view.SaveData(N+"Item0","Peer",JsonSerializer.SerializeToElement(new Dictionary<string,string>{{"$ref",N+"Missing"}}));throw new Exception("Invalid reference accepted");}
            catch(Confectory.Core.BuildError){Check(true,"invalid reference rejected by existing validation");}
            Check(view.ReadReference(N+"Item1","Peer").Target==lastPeer,"failed reference retains view");
        }
        Console.WriteLine("PASS loaded Save publication");
    }
    static double Median(List<double> values){var sorted=values.Order().ToArray();return (sorted[(sorted.Length-1)/2]+sorted[sorted.Length/2])/2;}
}
