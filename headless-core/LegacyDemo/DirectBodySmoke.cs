using System.Text;
using System.Text.Json;
using Confectory.Headless.Legacy;

internal static class DirectBodySmoke
{
    public static void Run(string root)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"),lib=Path.Combine(root,"lib"),work=Path.Combine(root,"work");
        Directory.CreateDirectory(app);Directory.CreateDirectory(lib);
        const string a="Body.App::", l="Body.Lib::";
        string manifest=Path.Combine(app,"project.cproj");
        void Write(string dir,string file,string text,bool bom=false)=>File.WriteAllText(Path.Combine(dir,file),text,new UTF8Encoding(bom));
        Write(lib,"pack.cpack","pack Body.Lib version \"1\" { element Foreign function \"foreign.celem\"; element ForeignBody implementation \"foreign-body.celem\"; }");
        Write(lib,"foreign.celem",$"function {l}Foreign (long n) -> long {{ provide {l}Foreign with {l}ForeignBody; }}");
        Write(lib,"foreign-body.celem",$"implementation {l}ForeignBody for {l}Foreign (long n) -> long {{ body common \"foreign.csbody\"; }}");
        Write(lib,"foreign.csbody","return n;");
        Write(app,"project.cproj","project Body.App version \"1\" { registry Body.Lib \"../lib/pack.cpack\"; dependency Body.Lib version \"1\"; target portable Body.App::Tool; target linux Body.App::Tool; element Tool buildtarget \"tool.celem\"; element First function \"first.celem\"; element FirstBody implementation \"first-body.celem\"; element Second function \"second.celem\"; element SecondBody implementation \"second-body.celem\"; element Settings schema \"settings.celem\"; element Item object \"item.celem\"; }");
        Write(app,"tool.celem",$"buildtarget {a}Tool {{ tool \"not-executed.dll\"; }}");
        foreach(string name in new[]{"First","Second"})
        {
            string file=name.ToLowerInvariant();
            Write(app,file+".celem",$"function {a}{name} (long n) -> long {{ provide {a}{name} with {a}{name}Body; }}");
            Write(app,file+"-body.celem",$"implementation {a}{name}Body for {a}{name} (long n) -> long {{ body common \"{file}.csbody\"; "+(name=="First"?"body linux \"first-linux.csbody\"; ":"")+"}");
        }
        string initial="// 한글\r\nreturn n + 1;\r\n";
        Write(app,"first.csbody",initial,true);
        Write(app,"first-linux.csbody","return n+100;");
        Write(app,"second.csbody","return n*2;");
        Write(app,"settings.celem",$"schema {a}Settings {{ field Count single general long; }}");
        Write(app,"item.celem",$"object {a}Item {{ use schema {a}Settings; data Count = 7; }}");
        using var ws=new LegacyWorkspace(manifest,work);
        using var draftValue=JsonDocument.Parse("99");
        ws.SaveScalar(a+"Item","Count",draftValue.RootElement,ws.Inspect().Revision);
        using var arg=JsonDocument.Parse("[3]");
        TypedLegacyArtifact Compile(string name,int count)
        {
            var r=ws.CompileTyped(a+name,a+name+"Body","portable");
            if(!r.Success)throw new Exception(r.Diagnostics);
            Check(r.CompilerInvocations==count,"explicit compile "+name+" "+count);
            return r.Artifact!;
        }
        long Run(TypedLegacyArtifact artifact)=>ws.RunTyped(artifact.Id,arg.RootElement).Value.GetInt64();
        var first=Compile("First",1);var second=Compile("Second",1);
        Check(Run(first)==4&&Run(second)==6,"initial explicit execution");
        string state=Path.Combine(work,"legacy-overlay.json");
        byte[] pending=File.ReadAllBytes(state);
        var files=Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(p=>p,File.ReadAllBytes);
        var body=DirectBodySave.Inspect(manifest,a+"FirstBody","common");
        Check(body.Text==initial&&body.HasBom,"exact original text");
        string invalid="// invalid but saved as text\r\nreturn missing + ;\r\n";
        var saved=DirectBodySave.Save(manifest,a+"FirstBody","common",invalid,body.Revision);
        Check(saved.Changed&&saved.Body.Text==invalid&&DirectBodySave.Inspect(manifest,a+"FirstBody","common")==saved.Body,"invalid C# round trip");
        Check(File.ReadAllBytes(Path.Combine(app,"first.csbody")).SequenceEqual(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(invalid))),"BOM and requested CRLF retained");
        Check(files.Where(p=>p.Key!=Path.Combine(app,"first.csbody")).All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"all other body and declaration bytes unchanged");
        Check(File.ReadAllBytes(state).SequenceEqual(pending)&&ws.ReadScalar(a+"Item","Count").GetInt64()==99,"unrelated pending edit remains intact");
        Check(Run(first)==4,"old artifact stays active only by explicit Run");
        var failed=ws.CompileTyped(a+"First",a+"FirstBody","portable");
        Check(!failed.Success&&failed.CompilerInvocations==1&&Run(first)==4,"explicit invalid compile retains old artifact");
        try{DirectBodySave.Save(manifest,a+"FirstBody","common","return 0;",body.Revision);throw new Exception("Expected stale refusal");}
        catch(InvalidOperationException){Check(true,"stale body revision refused");}
        Check(DirectBodySave.Inspect(manifest,a+"FirstBody","common")==saved.Body,"stale input did not write");
        string valid="// saved text\nreturn n + 5;\n";
        try{DirectBodySave.Save(manifest,a+"FirstBody","common","return n;"+char.MinValue,saved.Body.Revision);throw new Exception("Expected NUL refusal");}
        catch(ArgumentException){Check(true,"NUL transport refused");}
        Check(DirectBodySave.Inspect(manifest,a+"FirstBody","common")==saved.Body,"encoding refusal leaves source unchanged");
        var next=DirectBodySave.Save(manifest,a+"FirstBody","common",valid,saved.Body.Revision);
        Check(next.Body.Text==valid&&Run(first)==4,"successful text save does not activate artifact");
        var revised=Compile("First",1);
        Check(Run(revised)==8&&Compile("Second",0).Id==second.Id,"new explicit compile/run and unaffected function reuse");
        Check(!DirectBodySave.Save(manifest,a+"FirstBody","common",valid,next.Body.Revision).Changed,"exact no-op");
        try{DirectBodySave.Inspect(manifest,l+"ForeignBody","common");throw new Exception("Expected foreign refusal");}catch(InvalidOperationException){Check(true,"foreign body refused");}
        try{DirectBodySave.Inspect(manifest,a+"FirstBody","portable");throw new Exception("Expected fallback refusal");}catch(InvalidOperationException){Check(true,"implicit target fallback refused for Save");}
        using(var lease=new FileStream(Path.Combine(app,".confectory","source-transaction.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            try{DirectBodySave.Save(manifest,a+"FirstBody","common","return 0;",next.Body.Revision);throw new Exception("Expected lease refusal");}
            catch(IOException){Check(true,"competing writer refused");}
        }
        var linux=DirectBodySave.Inspect(manifest,a+"FirstBody","linux");
        var linuxSaved=DirectBodySave.Save(manifest,a+"FirstBody","linux","return n+200;",linux.Revision);
        Check(linuxSaved.Body.Text=="return n+200;"&&DirectBodySave.Inspect(manifest,a+"FirstBody","common")==next.Body,"explicit target variant remains independent");
        Check(Compile("First",0).Id==revised.Id,"common compile unaffected by Linux body Save");
        ws.Dispose();
        using var reopened=new LegacyWorkspace(manifest,work);
        Check(reopened.ReadScalar(a+"Item","Count").GetInt64()==99&&reopened.RunTyped(revised.Id,arg.RootElement).Value.GetInt64()==8,"body and independent draft reopen");
        string aliasRoot=Path.Combine(root,"alias");
        foreach(string name in new[]{"app","lib"})
        {
            string dir=Path.Combine(aliasRoot,name);Directory.CreateDirectory(dir);
            foreach(string file in Directory.GetFiles(Path.Combine(root,name)))File.Copy(file,Path.Combine(dir,Path.GetFileName(file)));
        }
        string aliasManifest=Path.Combine(aliasRoot,"app","project.cproj");
        var beforeMetadata=DirectBodySave.Inspect(aliasManifest,a+"FirstBody","common");
        File.AppendAllText(Path.Combine(aliasRoot,"app","item.celem")," // external declaration change");
        try{DirectBodySave.Save(aliasManifest,a+"FirstBody","common","return 0;",beforeMetadata.Revision);throw new Exception("Expected declaration stale refusal");}
        catch(InvalidOperationException){Check(true,"declaration drift fences body Save");}
        Check(DirectBodySave.Inspect(aliasManifest,a+"FirstBody","common").Text==beforeMetadata.Text,"metadata stale refusal leaves body intact");
        string aliased=Path.Combine(aliasRoot,"app","second-body.celem");
        File.WriteAllText(aliased,File.ReadAllText(aliased).Replace("second.csbody","first.csbody",StringComparison.Ordinal));
        try{DirectBodySave.Inspect(aliasManifest,a+"FirstBody","common");throw new Exception("Expected alias refusal");}
        catch(IOException){Check(true,"shared source body refused");}
        File.WriteAllText(aliased,File.ReadAllText(aliased).Replace("body common \"first.csbody\"","blueprint common \"alias.graph.json\"",StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(aliasRoot,"app","alias.graph.json"),"{\"schema\":1,\"profile\":\"sync-acyclic-v1\",\"nodes\":[{\"id\":\"alias\",\"kind\":\"code\",\"implementation\":\"first.csbody\"}]}");
        try{DirectBodySave.Inspect(aliasManifest,a+"FirstBody","common");throw new Exception("Expected graph alias refusal");}
        catch(IOException){Check(true,"registered graph node source alias refused");}
        Console.WriteLine("PASS explicit direct C# body text Save");
    }
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
}
