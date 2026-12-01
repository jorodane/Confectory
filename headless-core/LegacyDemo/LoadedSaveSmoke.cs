using System.Diagnostics;
using System.Text.Json;
using Confectory.Headless.Legacy;
using Confectory.Core;

internal static class LoadedSaveSmoke
{
    const string N="Loaded.App::", L="Loaded.Lib::";
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
    // Exercise the Windows candidate's exact-byte reader/memo sequence on
    // Linux without invoking any Windows filesystem API.
    static void MemoDifferential(string manifest)
    {
        var plain=new LegacyRead(manifest);
        var facts=plain.Snapshot.Packs.Select(row=>row.Path).Concat(plain.Snapshot.Elements.Select(row=>row.Path))
            .ToDictionary(path=>path,File.ReadAllBytes,StringComparer.Ordinal);
        var input=JsonSerializer.SerializeToElement(21);
        var patch=LegacyDirectDataEdit.Prepare(plain,N+"Item0","Count",input);
        var overlay=new Dictionary<string,byte[]>{{patch.Path,patch.Bytes}};
        var phaseCounts=new Dictionary<LegacyReadPhase,int>();
        LegacyRead Read(Dictionary<string,byte[]> observed,ExactDocumentReadMemo? memo=null,
            IReadOnlyDictionary<string,byte[]>? edits=null) =>
            new(manifest,edits,path=>observed[path],memo:memo,
                readTiming:(phase,ticks)=>{if(ticks<0)throw new InvalidOperationException("Negative timing");phaseCounts[phase]=phaseCounts.GetValueOrDefault(phase)+1;});
        var uncached=Read(facts,edits:overlay);
        LegacyDirectDataEdit.Verify(plain,uncached,N+"Item0","Count",input,patch.Path,patch.Bytes);
        phaseCounts.Clear();
        var reused=new ExactDocumentReadMemo();
        var baseline=Read(facts,reused);
        var candidate=Read(facts,reused,overlay);
        LegacyDirectDataEdit.Verify(baseline,candidate,N+"Item0","Count",input,patch.Path,patch.Bytes);
        Check(candidate.Snapshot.Revision==uncached.Snapshot.Revision&&
            DirectScalarSave.SameProjection(candidate.Snapshot,uncached.Snapshot)&&
            reused.Reused==plain.Snapshot.Elements.Length-1&&
            phaseCounts[LegacyReadPhase.DocumentParse]==baseline.Registry!.Statistics.ParsedDocuments.Count+
                candidate.Registry!.Statistics.ParsedDocuments.Count&&
            phaseCounts[LegacyReadPhase.DocumentMemo]==plain.Snapshot.Elements.Length*2,
            "exact-byte candidate reuses every unchanged element with the same full validation");
        var finalFacts=new Dictionary<string,byte[]>(facts,StringComparer.Ordinal){[patch.Path]=patch.Bytes};
        var final=Read(finalFacts);
        Check(DirectScalarSave.SameProjection(candidate.Snapshot,final.Snapshot)&&
            final.Registry!.Statistics.ParsedDocuments.Count==plain.Registry!.Statistics.ParsedDocuments.Count,
            "independent final projection reparses every declaration");

        string unrelated=plain.ElementPath(N+"Item2"), schema=facts.Keys.Single(path=>Path.GetFileName(path)=="fields.celem");
        string original=LegacyRead.Decode(facts[unrelated]), schemaText=LegacyRead.Decode(facts[schema]);
        void Reject(string path,string text,string expected)
        {
            var changed=new Dictionary<string,byte[]>(facts,StringComparer.Ordinal){[path]=LegacyRead.Encode(text,false)};
            string? Error(ExactDocumentReadMemo? memo)
            {
                var before=Read(facts,memo);
                try
                {
                    var edited=Read(changed,memo,overlay);
                    LegacyDirectDataEdit.Verify(before,edited,N+"Item0","Count",input,patch.Path,patch.Bytes);
                    return null;
                }
                catch(BuildError error){return error.Diagnostic.Code;}
            }
            var memo=new ExactDocumentReadMemo();
            Check(Error(null)==expected&&Error(memo)==expected,
                "exact-byte memo retains global rejection of changed input "+expected);
        }
        Reject(unrelated,original.Replace("data Peer = "+L+"Target;","data Peer = "+N+"Missing;",StringComparison.Ordinal),"MISSING_ELEMENT");
        Reject(unrelated,original.Replace("data Count = 9;","data Count = \"bad\";",StringComparison.Ordinal),"SCHEMA_TYPE");
        Reject(unrelated,original.Replace("object "+N+"Item2 {","object "+N+"Item2 extends "+N+"Item2 {",StringComparison.Ordinal),"INHERITANCE_CYCLE");
        Reject(schema,schemaText.Replace("Count single general int","Count single general string",StringComparison.Ordinal),"SCHEMA_TYPE");
        Check(facts.All(pair=>File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)),"differential cases do not write any source");
    }

    public static void Run(string root,int count,string mode)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string manifest=LoadedReadSmoke.Fixture(root,count,7);
        var view=LegacyLoadedProject.Open(manifest);
        var initial=view;
        if(mode=="smoke")
        {
            int hashCalls=0;
            long hashTicks=0;
            var measured=new LegacyRead(manifest, hashTiming: ticks => { hashCalls++; hashTicks+=ticks; });
            var plain=new LegacyRead(manifest);
            Check(hashCalls>0&&hashTicks>=0&&measured.Snapshot.Revision==plain.Snapshot.Revision&&
                DirectScalarSave.SameProjection(measured.Snapshot,plain.Snapshot),
                "optional hash timing preserves the exact loaded revision and projection");
            MemoDifferential(manifest);
        }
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
                Check(result.RegistryLoads==3&&result.EquivalentCheckpoints==1,"three full registries and one equivalent physical checkpoint");
                Console.WriteLine($"SAVE observations {result.ObservedSourceReads}; parsed {result.ParsedDocuments}; published reads {view.SourceReads}; equivalence {result.EquivalentCheckpoints}; observe {result.ObservationMs:F2}; physical reader {result.SourceReadMs:F2}; validate {result.ValidationMs:F2}");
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
            if(OperatingSystem.IsLinux()) ExerciseIntermediateProof(manifest,root);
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
            void Stale(string label)
            {
                try{view.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(91));throw new Exception("Changed input accepted");}
                catch(InvalidOperationException){Check(retained.SequenceEqual(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(manifest)!,"item0.celem"))),"stale "+label+" rejected without write");}
            }
            string schema=Path.Combine(root,"lib","fields.celem"), originalSchema=File.ReadAllText(schema);
            File.WriteAllText(schema,originalSchema.Replace("Count single general int","Count single general long",StringComparison.Ordinal));
            Stale("registered schema");
            var changedSchema=view.Refresh();
            Check(changedSchema.ReadObject(N+"Item1").Fields.Single(f=>f.Name=="Count").Type=="long"&&view.ReadObject(N+"Item1").Fields.Single(f=>f.Name=="Count").Type=="int","schema change is not hidden by transaction memo");
            var changedValue=changedSchema.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(4294967296L));
            Check(changedValue.View.ReadScalar(N+"Item1","Count").GetInt64()==4294967296L,"new scalar contract validated");
            // Restore a valid value before reverting schema for the next fixture.
            view=changedValue.View.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(lastCount)).View;
            File.WriteAllText(schema,originalSchema);
            view=view.Refresh();retained=File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(manifest)!,"item0.celem"));
            string originalManifest=File.ReadAllText(manifest);
            File.WriteAllText(manifest,originalManifest.Replace("dependency Loaded.Lib version \"1\";","dependency Loaded.Lib version \"2\";",StringComparison.Ordinal));
            Stale("dependency expectation");
            File.WriteAllText(manifest,originalManifest);
            string toolFile=Path.Combine(Path.GetDirectoryName(manifest)!,"tool.celem");
            File.WriteAllText(toolFile,"buildtarget Loaded.App::Tool { tool \"not-executed.dll\"; }");
            File.WriteAllText(manifest,originalManifest[..originalManifest.LastIndexOf('}')]+ " element Tool buildtarget \"tool.celem\"; target portable Loaded.App::Tool; }");
            Stale("manifest/target");
            var targetView=view.Refresh();
            var targetSaved=targetView.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(lastCount+1));
            Check(targetSaved.View.ReadScalar(N+"Item1","Count").GetInt32()==lastCount+1,"explicit changed target metadata Save without compiler");
            File.WriteAllText(toolFile,"buildtarget Loaded.App::Tool { tool \"other-not-executed.dll\"; }");
            try{targetSaved.View.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(92));throw new Exception("Target declaration change accepted");}
            catch(InvalidOperationException){Check(true,"changed target declaration rejected");}

        }
        Console.WriteLine("PASS loaded Save publication");
    }
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    static void ExerciseIntermediateProof(string manifest,string root)
    {
        LegacyRead Capture()=>new(manifest,rawReader:LinuxSourceFiles.ReadSnapshot,memo:new ExactDocumentReadMemo());
        var observed=Capture();
        int count=observed.SourceReads,parsed=observed.Registry!.Statistics.ParsedDocuments.Count;
        Check(observed.ProveIntermediateEquivalent()&&observed.SourceReads==2*count&&observed.Registry.Statistics.ParsedDocuments.Count==parsed,
            "intermediate proof independently rereads every source twice without parsing");
        void Reject(string path,string content,string label)
        {
            var before=Capture();
            byte[] original=File.ReadAllBytes(path);
            File.WriteAllText(path,content);
            try
            {
                try{before.ProveIntermediateEquivalent();throw new Exception("Changed input accepted");}
                catch(IOException){Check(true,"intermediate "+label+" rejected");}
            }
            finally{File.WriteAllBytes(path,original);}
        }
        string app=Path.GetDirectoryName(manifest)!;
        string item=Path.Combine(app,"item2.celem");
        Reject(item,File.ReadAllText(item)+" // changed","object bytes");
        string schema=Path.Combine(root,"lib","fields.celem");
        Reject(schema,File.ReadAllText(schema).Replace("Count single general int","Count single general long"),"schema");
        Reject(manifest,File.ReadAllText(manifest).Replace("dependency Loaded.Lib version \"1\";","dependency Loaded.Lib version \"2\";"),"manifest/dependency");
        string pack=Path.Combine(root,"lib","pack.cpack");
        Reject(pack,File.ReadAllText(pack)+" // changed","registered pack manifest");
        var topology=Capture();
        string copy=Path.Combine(app,"same-bytes.celem"), backup=Path.Combine(app,"item2.backup");
        File.Copy(item,copy);File.Move(item,backup);File.CreateSymbolicLink(item,copy);
        try
        {
            try{topology.ProveIntermediateEquivalent();throw new Exception("Redirect admitted");}
            catch(IOException){Check(true,"intermediate same-byte locator redirect rejected");}
        }
        finally{File.Delete(item);File.Move(backup,item);File.Delete(copy);}
        Check(Capture().ProveIntermediateEquivalent(),"restored exact topology admitted");
    }
    static double Median(List<double> values){var sorted=values.Order().ToArray();return (sorted[(sorted.Length-1)/2]+sorted[sorted.Length/2])/2;}
}
