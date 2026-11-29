using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class DirectSchemaSmoke
{
    public static void Run(string root,string targetManifest)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"),lib=Path.Combine(root,"lib");
        Directory.CreateDirectory(app);Directory.CreateDirectory(lib);
        const string a="Schema.App::",l="Schema.Lib::";
        string manifest=Path.Combine(app,"project.cproj"),schema=a+"Stats",type=InformationStructs.Type(schema);
        void Write(string dir,string file,string source,bool bom=false)=>File.WriteAllText(Path.Combine(dir,file),source,new UTF8Encoding(bom));
        Write(lib,"pack.cpack","pack Schema.Lib version \"1\" { element Foreign schema \"foreign.celem\"; }");
        Write(lib,"foreign.celem",$"schema {l}Foreign {{ field F single general long; }}");
        Write(app,"project.cproj","project Schema.App version \"1\" { standalone true; entry Schema.App::Main; registry Schema.Lib \"../lib/pack.cpack\"; dependency Schema.Lib version \"1\"; registry Confectory.Build.DotNet "+JsonSerializer.Serialize(Path.GetFullPath(targetManifest))+"; dependency Confectory.Build.DotNet version \"0.1.0\"; target portable Confectory.Build.DotNet::Portable; element Stats schema \"stats.celem\"; element Derived schema \"derived.celem\"; element Other schema \"other.celem\"; element Base object \"base.celem\"; element Child object \"child.celem\"; element Peer object \"peer.celem\"; element Both object \"both.celem\"; element Read function \"read.celem\"; element ReadBody implementation \"read-body.celem\"; element Main function \"main.celem\"; element MainBody implementation \"main-body.celem\"; always Schema.App::Child; always Schema.App::Peer; }");
        string schemaText=$"schema {schema} {{\r\n  // 한글 }} + trivia\r\n  field Count single general long;\r\n  field Unused single general string;\r\n  value note = "+JsonSerializer.Serialize("} // quote \"")+";\r\n}\r\n// trailing }";
        Write(app,"stats.celem",schemaText,true);
        Write(app,"derived.celem",$"schema {a}Derived extends {schema} {{ field Conflict single general long; }}");
        Write(app,"other.celem",$"schema {a}Other {{ field Collision single general long; }}");
        Write(app,"base.celem",$"object {a}Base {{ use schema {schema}; data Count = 7; }}");
        Write(app,"child.celem",$"object {a}Child extends {a}Base {{ data Count = 8; }}");
        Write(app,"peer.celem",$"object {a}Peer {{ use schema {a}Derived; data Count = 9; data Conflict = 2; }}");
        Write(app,"both.celem",$"object {a}Both {{ use schema {schema}; use schema {a}Other; data Collision = 1; }}");
        Write(app,"read.celem",$"function {a}Read ({type} item) -> long {{ provide {a}Read with {a}ReadBody; }}");
        Write(app,"read-body.celem",$"implementation {a}ReadBody for {a}Read ({type} item) -> long {{ body common \"read.csbody\"; }}");
        Write(app,"read.csbody","return item.Count;");
        Write(app,"main.celem",$"function {a}Main () -> int {{ provide {a}Main with {a}MainBody; }}");
        Write(app,"main-body.celem",$"implementation {a}MainBody for {a}Main () -> int {{ import {a}Read as Read ({type}) -> long; body common \"main.csbody\"; }}");
        string marker=Path.Combine(Path.GetFullPath(root),"entry-runs.txt");
        Write(app,"main.csbody","System.IO.File.AppendAllText("+JsonSerializer.Serialize(marker)+",\"run\\n\"); "+$"Console.WriteLine(typeof({type}).GetField(\"Bonus\") is null ? \"old\" : \"new\"); Console.WriteLine(calls.Read.Invoke(new {type} {{ Count = 3 }})); return 0;");
        string Revision()=>LegacyWorkspace.InspectSource(manifest).Revision;
        Dictionary<string,byte[]> Snapshot()=>Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(p=>p,File.ReadAllBytes);
        void Same(Dictionary<string,byte[]> before,string? changed=null)
        {
            var after=Snapshot();
            Check(after.Count==before.Count&&before.Where(p=>p.Key!=changed).All(p=>after[p.Key].SequenceEqual(p.Value)),"all unrelated source bytes unchanged");
        }
        void Run(JsonObject report,string expected)
        {
            var result=Processes.Run(report["run"]!.AsArray().Select(x=>x!.GetValue<string>()).ToArray());
            Check(result.ExitCode==0&&result.Stdout.Trim().Replace("\r\n","\n",StringComparison.Ordinal)==expected,"actual explicit entry "+expected.Replace("\n",","));
        }
        var cold=LegacyFinalBuild.Build(manifest,"portable",Revision());
        Check(!File.Exists(marker),"initial Build does not execute entry");
        Run(cold,"old\n3");
        string latest=Path.Combine(app,".confectory","outputs","portable","latest.json");
        byte[] prior=File.ReadAllBytes(latest);
        var dlls=Directory.GetFiles(Path.Combine(app,".confectory"),"*.dll",SearchOption.AllDirectories).ToDictionary(p=>p,p=>JsonData.HashBytes(File.ReadAllBytes(p)));
        var original=Snapshot();string revision=Revision();
        string draftRoot=Path.Combine(root,"pending");
        using var draft=new LegacyWorkspace(manifest,draftRoot);
        using(var draftValue=JsonDocument.Parse("99"))draft.SaveScalar(a+"Child","Count",draftValue.RootElement,draft.Inspect().Revision);
        string draftPath=Path.Combine(draftRoot,"legacy-overlay.json");byte[] draftBytes=File.ReadAllBytes(draftPath);
        byte[] markerBefore=File.ReadAllBytes(marker);
        var added=DirectSchemaSave.AddField(manifest,schema,"Bonus","long",revision);
        Check(added.Changed&&added.Revision==Revision(),"one schema field persisted and reopens");
        string schemaPath=Path.Combine(app,"stats.celem");
        string expected=schemaText.Replace("\r\n}\r\n","\r\n  field Bonus single general long;\r\n}\r\n",StringComparison.Ordinal);
        Check(File.ReadAllBytes(schemaPath).SequenceEqual(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(expected))),"exact BOM CRLF comments and insertion");
        Same(original,schemaPath);
        Check(File.ReadAllBytes(draftPath).SequenceEqual(draftBytes),"pending independent draft not consolidated");
        try{draft.Inspect();throw new Exception("Expected stale draft");}catch(IOException){Check(true,"draft retained but stale");}
        Check(File.ReadAllBytes(marker).SequenceEqual(markerBefore),"schema Save does not execute entry");
        Check(File.ReadAllBytes(latest).SequenceEqual(prior)&&dlls.All(p=>JsonData.HashBytes(File.ReadAllBytes(p.Key))==p.Value),"schema edit does not publish builds or change DLLs");
        Run(cold,"old\n3");
        var stable=Snapshot();
        void Reject(Action action,string label,string? code=null)
        {
            try{action();throw new Exception("Expected refusal "+label);}
            catch(Exception e) when(e is BuildError or InvalidOperationException or IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
            {Check(code is null||e is BuildError b&&b.Diagnostic.Code==code,"refused "+label);}
            Same(stable);
        }
        string current=added.Revision;
        Reject(()=>DirectSchemaSave.AddField(manifest,schema,"Bonus","long",current),"duplicate field");
        Reject(()=>DirectSchemaSave.AddField(manifest,a+"Derived","Count","long",current),"inherited field already exists");
        Reject(()=>DirectSchemaSave.AddField(manifest,schema,"Conflict","long",current),"descendant field conflict");
        Reject(()=>DirectSchemaSave.AddField(manifest,schema,"Collision","long",current),"consumer schema ambiguity","SCHEMA_AMBIGUITY");
        Reject(()=>DirectSchemaSave.AddField(manifest,l+"Foreign","Extra","long",current),"foreign schema ownership");
        Reject(()=>DirectSchemaSave.AddField(manifest,schema,"Complex","object",current),"unsupported type");
        Reject(()=>DirectSchemaSave.AddField(manifest,schema,"bad.name","long",current),"unsupported CLR member");
        Reject(()=>DirectSchemaSave.AddField(manifest,schema,Generation.Symbol(a+"Derived"),"long",current),"descendant CLR type collision");
        Reject(()=>DirectSchemaSave.AddField(manifest,schema,"Stale","long",revision),"stale source revision");
        Reject(()=>DirectSchemaSave.RemoveField(manifest,schema,"Count",current),"used field removal");
        Reject(()=>DirectSchemaSave.RemoveField(manifest,schema,"Unused",current),"unproved unused field removal");
        using(var lease=new FileStream(Path.Combine(app,".confectory","source-transaction.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            Reject(()=>DirectSchemaSave.AddField(manifest,schema,"Held","long",current),"cooperative lease");
        using(var ws=new LegacyWorkspace(manifest,Path.Combine(root,"reopen")))
        {
            Check(ws.Inspect().Elements.Single(e=>e.Declaration.Id==schema).Declaration.Fields["Bonus"].Type=="long","named field reopened");
            Check(ws.Inspect().Elements.Single(e=>e.Declaration.Id==a+"Child").Declaration.Data.Count==1,"no implicit inherited data materialization");
            Check(ws.ReadScalar(a+"Child","Count").GetInt64()==8&&ws.ReadScalar(a+"Peer","Count").GetInt64()==9,"existing inherited consumers unchanged");
        }
        var stats=new BuildStatistics();var registry=new Registry(manifest,new Documents("",stats,File.ReadAllBytes),stats);
        Check(SchemaContracts.Fields(registry,a+"Child")["Bonus"].Origin==schema&&SchemaContracts.Fields(registry,a+"Peer")["Bonus"].Origin==schema,"effective fields inherited through object and schema");
        using var value=JsonDocument.Parse("42");
        var saved=DirectDataSave.Save(manifest,a+"Child","Bonus",value.RootElement,current);
        Check(saved.Changed,"explicit local value on newly added field");
        Same(stable,Path.Combine(app,"child.celem"));
        using(var ws=new LegacyWorkspace(manifest,Path.Combine(root,"value-reopen")))
            Check(ws.ReadScalar(a+"Child","Bonus").GetInt64()==42&&ws.ReadScalar(a+"Child","Count").GetInt64()==8,"new value reopens with old value intact");
        Check(File.ReadAllBytes(latest).SequenceEqual(prior),"ordinary edits do not dispatch Build");
        markerBefore=File.ReadAllBytes(marker);
        var final=LegacyFinalBuild.Build(manifest,"portable",Revision());
        Check(File.ReadAllBytes(marker).SequenceEqual(markerBefore),"explicit final Build does not execute entry");
        var operations=final["statistics"]!["targetInvocations"]!;
        Console.WriteLine("FINAL schema change target calls "+operations.ToJsonString());
        Check((operations["compile-contract"]?.GetValue<int>()??0)>0&&(operations["compile-pack"]?.GetValue<int>()??0)>0,"explicit final Build observes changed information contract");
        Run(final,"new\n3");Run(cold,"old\n3");
        Console.WriteLine("PASS explicit named schema field addition and independent Build");
    }
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
}
