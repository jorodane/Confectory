using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Characterization only: never authorizes a narrower production Save.
internal static class ValidationScopeSmoke
{
    const string N="Loaded.App::", L="Loaded.Lib::";
    static void Check(bool value,string label)
    {
        if(!value)throw new InvalidOperationException(label);
        Console.WriteLine("PASS "+label);
    }
    public static void Run(string root)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string manifest=LoadedReadSmoke.Fixture(root,40,7);
        string app=Path.GetDirectoryName(manifest)!;
        string selected=Path.Combine(app,"item0.celem"), unrelated=Path.Combine(app,"item2.celem");
        string original=File.ReadAllText(unrelated);
        var opened=LegacyLoadedProject.Open(manifest);
        var first=opened.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(20));
        Check(first.Receipt.Changed&&first.View.ReadScalar(N+"Item1","Count").GetInt32()==20,"full Save publishes a valid inherited value");
        var published=first.View;
        var oldBytes=File.ReadAllBytes(selected);

        string? Full(Registry registry)
        {
            try{RegistryValidation.Validate(registry,registry.Project.Targets.Keys.FirstOrDefault()??"common");return null;}
            catch(BuildError e){return e.Diagnostic.Code;}
        }
        string? SelectedAndChild(Registry registry)
        {
            try
            {
                _=SchemaContracts.Validate(registry,N+"Item0");
                _=SchemaContracts.Validate(registry,N+"Item1");
                return null;
            }
            catch(BuildError e){return e.Diagnostic.Code;}
        }
        LegacyRead Candidate(JsonElement value)
        {
            var initial=new LegacyRead(manifest);
            var patch=LegacyDirectDataEdit.Prepare(initial,N+"Item0","Count",value);
            return new LegacyRead(manifest,new Dictionary<string,byte[]>{{patch.Path,patch.Bytes}});
        }
        foreach(var (label,value,expected) in new (string,JsonElement,string?)[]
        {
            ("valid integer",JsonSerializer.SerializeToElement(21),null),
            ("integer overflow",JsonSerializer.SerializeToElement(4294967296L),"SCHEMA_TYPE"),
            ("wrong primitive kind",JsonSerializer.SerializeToElement("bad"),"SCHEMA_TYPE"),
            ("nonintegral number",JsonSerializer.SerializeToElement(12.5),"SCHEMA_TYPE")
        })
        {
            string? full=Full(Candidate(value).Registry!),partial=SelectedAndChild(Candidate(value).Registry!);
            Check(full==expected&&partial==full,"same-input characterization "+label+" / "+(full??"valid"));
        }
        Check(File.ReadAllBytes(selected).SequenceEqual(oldBytes),"candidate characterization did not persist");

        void InvalidUnrelated(string text,string diagnostic,string label)
        {
            File.WriteAllText(unrelated,text);
            try
            {
                // A saved-source Open/Refresh is not a full validation receipt.
                var invalid=published.Refresh();
                Check(invalid.Revision!=published.Revision&&invalid.ReadObject(N+"Item0").Fields.Single(f=>f.Name=="Count").Scalar!.Value.GetInt32()==20,
                    "refresh and selected read do not prove global validity / "+label);
                var value=JsonSerializer.SerializeToElement(22);
                Check(SelectedAndChild(Candidate(value).Registry!) is null&&Full(Candidate(value).Registry!)==diagnostic,
                    "selected checks miss "+label);
                try{published.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(22));throw new Exception("Stale snapshot admitted");}
                catch(InvalidOperationException){Check(true,"old revision refused / "+label);}
                try{invalid.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(22));throw new Exception("Invalid unrelated input admitted");}
                catch(BuildError e){Check(e.Diagnostic.Code==diagnostic,"fresh revision still rejects "+label);}
                Check(File.ReadAllBytes(selected).SequenceEqual(oldBytes)&&published.ReadScalar(N+"Item1","Count").GetInt32()==20,
                    "failure preserves destination and old view / "+label);
            }
            finally{File.WriteAllText(unrelated,original);}
        }
        InvalidUnrelated(original.Replace("data Peer = "+L+"Target;","data Peer = "+N+"Missing;",StringComparison.Ordinal),
            "MISSING_ELEMENT","unrelated reference");
        InvalidUnrelated(original.Replace("data Count = 9;","data Count = \"bad\";",StringComparison.Ordinal),
            "SCHEMA_TYPE","unrelated scalar with unchanged topology");
        InvalidUnrelated(original.Replace("object "+N+"Item2 {","object "+N+"Item2 extends "+N+"Item2 {",StringComparison.Ordinal),
            "INHERITANCE_CYCLE","unrelated inheritance cycle");
        string schema=Path.Combine(root,"lib","fields.celem");
        string originalSchema=File.ReadAllText(schema);
        File.WriteAllText(schema,originalSchema.Replace("Count single general int","Count single general long",StringComparison.Ordinal));
        try
        {
            var changed=published.Refresh();
            Check(changed.Revision!=published.Revision&&changed.ReadObject(N+"Item1").Fields.Single(f=>f.Name=="Count").Type=="long",
                "changed schema invalidates revision and changes inherited contract");
            try{published.SaveData(N+"Item0","Count",JsonSerializer.SerializeToElement(22));throw new Exception("Stale schema admitted");}
            catch(InvalidOperationException){Check(true,"stale schema refused");}
        }
        finally{File.WriteAllText(schema,originalSchema);}
        Check(published.Refresh().Revision==published.Revision,"restoring exact sources recovers previous revision");
        Check(File.ReadAllBytes(selected).SequenceEqual(oldBytes),"all refused mutations preserve committed data");
        Console.WriteLine("PASS Save validation scope characterization");
    }
}
