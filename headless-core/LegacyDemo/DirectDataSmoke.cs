using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class DirectDataSmoke
{
    public static void Run(string root)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"),lib=Path.Combine(root,"lib"),other=Path.Combine(root,"other");
        Directory.CreateDirectory(app);Directory.CreateDirectory(lib);Directory.CreateDirectory(other);
        const string a="Data.App::", l="Data.Lib::";
        string manifest=Path.Combine(app,"project.cproj");
        void Write(string dir,string file,string source,bool bom=false)=>File.WriteAllText(Path.Combine(dir,file),source,new UTF8Encoding(bom));
        Write(lib,"pack.cpack","pack Data.Lib version \"1\" { element Target schema \"target.celem\"; element Foreign object \"foreign.celem\"; }");
        Write(lib,"target.celem",$"schema {l}Target {{ field Count single general long; }}");
        Write(lib,"foreign.celem",$"object {l}Foreign {{ use schema {l}Target; data Count = 100; }}");
        Write(other,"pack.cpack","pack Data.Other version \"1\" { dependency Data.Lib version \"1\"; element OtherTarget object \"target.celem\"; }");
        Write(other,"target.celem","object Data.Other::OtherTarget { use schema Data.Lib::Target; data Count = 200; }");
        Write(app,"project.cproj","project Data.App version \"1\" { registry Data.Lib \"../lib/pack.cpack\"; registry Data.Other \"../other/pack.cpack\"; dependency Data.Lib version \"1\"; element Derived schema \"derived.celem\"; element Nested schema \"nested.celem\"; element Holder schema \"holder.celem\"; element HolderDerived schema \"holder-derived.celem\"; element Base object \"base.celem\"; element Child object \"child.celem\"; element ChildSame object \"child-same.celem\"; element Empty object \"empty.celem\"; element Local object \"local.celem\"; element LocalChild object \"local-child.celem\"; element Wrong object \"wrong.celem\"; }");
        Write(app,"derived.celem",$"schema {a}Derived extends {l}Target {{ }}");
        Write(app,"nested.celem",$"schema {a}Nested {{ field N single general int; }}");
        Write(app,"holder.celem",$"schema {a}Holder {{ field Count single general long; field Link single reference {l}Target; field Unset single general bool; field Nested single compound {a}Nested; field Many multiple general int; value editorInformationDefaults = \"typed-json-v1\"; value editorFieldDefault_Unset = \"true\"; }}");
        Write(app,"holder-derived.celem",$"schema {a}HolderDerived extends {a}Holder {{ }}");
        Write(app,"local.celem",$"object {a}Local {{ use schema {a}Derived; data Count = 7; }}");
        Write(app,"local-child.celem",$"object {a}LocalChild extends {a}Local {{ data Count = 8; }}");
        Write(app,"wrong.celem",$"object {a}Wrong {{ }}");
        string baseText=$"object {a}Base {{\r\n  // 한글 }} and fake reference {a}Local\r\n  use schema {a}HolderDerived;\r\n  data Count = 4;\r\n  data Link  = {a}Local ; // exact reference\r\n  data Nested = {{ N = 2; }};\r\n  value note = "+JsonSerializer.Serialize("} // escaped quote \"")+";\r\n}\r\n// trailing }";
        // A deliberately quoted closing brace, slash and escaped quote, plus
        // nested datum braces and trailing comment, exercise the exact insertion.
        Write(app,"base.celem",baseText,true);
        string childText=$"object {a}Child extends {a}Base {{\r\n  // keep }}\r\n}}\r\n";
        Write(app,"child.celem",childText,true);
        string sameText=$"object {a}ChildSame extends {a}Base {{ }}";
        Write(app,"child-same.celem",sameText);
        string emptyText=$"object {a}Empty {{ use schema {a}HolderDerived; }} // trailing }}";
        Write(app,"empty.celem",emptyText);
        string Revision()=>LegacyWorkspace.InspectSource(manifest).Revision;
        string revision=Revision();
        Dictionary<string,byte[]> Snapshot()=>Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).Concat(Directory.GetFiles(other)).ToDictionary(p=>p,File.ReadAllBytes);
        void Same(Dictionary<string,byte[]> before,string? changed=null)
        {
            var after=Snapshot();
            Check(after.Count==before.Count&&before.Where(p=>p.Key!=changed).All(p=>after[p.Key].SequenceEqual(p.Value)),"unrelated source bytes unchanged");
        }
        DirectScalarSaveResult Save(string owner,string field,string json,string? expected=null)
        {
            using var doc=JsonDocument.Parse(json);
            return DirectDataSave.Save(manifest,owner,field,doc.RootElement,expected??revision);
        }
        void Exact(string owner,string field,string json,string filename,string expected,bool bom)
        {
            var before=Snapshot();
            var result=Save(owner,field,json);
            Check(result.Changed,"changed "+owner+"/"+field);
            revision=result.Revision;
            string path=Path.Combine(app,filename);
            byte[] wanted=(bom?new UTF8Encoding(true).GetPreamble():[]).Concat(Encoding.UTF8.GetBytes(expected)).ToArray();
            Check(File.ReadAllBytes(path).SequenceEqual(wanted),"exact bytes "+filename);
            Same(before,path);
            Check(Revision()==revision,"source revision reopens");
        }
        // An unrelated pending overlay must not be materialized by direct Save.
        string draftRoot=Path.Combine(root,"pending-draft");
        using var pending=new LegacyWorkspace(manifest,draftRoot);
        using(var pendingValue=JsonDocument.Parse("99"))
        {
            var draft=pending.SaveScalar(a+"LocalChild","Count",pendingValue.RootElement,pending.Inspect().Revision);
            var before=Snapshot();
            try{Save(a+"Base","Link","{\"$ref\":\"Data.Lib::Foreign\"}",draft.Revision);throw new Exception("Expected overlay revision rejection");}
            catch(InvalidOperationException){Check(true,"overlay revision cannot authorize direct Save");}
            Same(before);
        }
        string draftPath=Path.Combine(draftRoot,"legacy-overlay.json");
        byte[] draftBytes=File.ReadAllBytes(draftPath);
        Exact(a+"Base","Link","{\"$ref\":\"Data.Lib::Foreign\"}","base.celem",baseText.Replace("data Link  = "+a+"Local","data Link  = "+l+"Foreign",StringComparison.Ordinal),true);
        Check(File.ReadAllBytes(draftPath).SequenceEqual(draftBytes),"unrelated pending overlay not consolidated");
        try{pending.Inspect();throw new Exception("Expected stale draft");}catch(IOException){Check(true,"pending input preserved but stale");}
        using(var inherited=new LegacyWorkspace(manifest,Path.Combine(root,"inherited-before")))
            Check(inherited.ReadReference(a+"Child","Link").Target==l+"Foreign"&&inherited.ReadReference(a+"Child","Link").DatumOrigin==a+"Base","inherited reference follows parent prior to explicit override");
        Exact(a+"Child","Count","9","child.celem",childText[..childText.LastIndexOf('}')]+ "  data Count = 9;\r\n}\r\n",true);
        // Build the expected insertion text independently at the actual closing line.
        string childExpected=File.ReadAllText(Path.Combine(app,"child.celem"));
        Exact(a+"Child","Link","{\"$ref\":\"Data.App::LocalChild\"}","child.celem",childExpected[..childExpected.LastIndexOf('}')]+ "  data Link = "+a+"LocalChild;\r\n}\r\n",true);
        Exact(a+"ChildSame","Count","4","child-same.celem",sameText.Replace("}"," data Count = 4; }",StringComparison.Ordinal),false);
        string emptyExpected=emptyText.Replace("; }",";  data Unset = false; }",StringComparison.Ordinal);
        Exact(a+"Empty","Unset","false","empty.celem",emptyExpected,false);
        Exact(a+"Empty","Link","{\"$ref\":\"Data.Lib::Foreign\"}","empty.celem",emptyExpected.Replace("} // trailing"," data Link = "+l+"Foreign; } // trailing",StringComparison.Ordinal),false);
        string baseExpected=File.ReadAllText(Path.Combine(app,"base.celem"));
        int close=baseExpected.IndexOf("\r\n}\r\n",StringComparison.Ordinal)+2;
        Exact(a+"Base","Unset","true","base.celem",baseExpected[..close]+"  data Unset = true;\r\n"+baseExpected[close..],true);
        var stable=Snapshot();
        void Reject(Action action,string label,string? code=null)
        {
            try{action();throw new Exception("Expected refusal "+label);}
            catch(Exception e) when(e is BuildError or InvalidOperationException or IOException or ArgumentException or UnauthorizedAccessException)
            {Check(code is null || e is BuildError build && build.Diagnostic.Code==code,"refused "+label+(code is null?"":" / "+code));}
            Same(stable);
        }
        Reject(()=>Save(a+"Child","Link","{\"$ref\":\"Data.App::Wrong\"}"),"wrong schema","SCHEMA_REFERENCE");
        Reject(()=>Save(a+"Child","Link","{\"$ref\":\"Data.App::Derived\"}"),"wrong kind","ELEMENT_KIND");
        Reject(()=>Save(a+"Child","Link","{\"$ref\":\"Data.App::Absent\"}"),"missing object","MISSING_ELEMENT");
        Reject(()=>Save(a+"Child","Link","{\"$ref\":\"Missing.Pack::Object\"}"),"undeclared dependency","UNDECLARED_DEPENDENCY");
        Reject(()=>Save(a+"Child","Link","{\"$ref\":\"Data.Other::OtherTarget\"}"),"registered but undeclared dependency","UNDECLARED_DEPENDENCY");
        Reject(()=>Save(a+"Child","Link","\"Data.App::Local\""),"string is not reference transport");
        Reject(()=>Save(a+"Child","Link","{\"$ref\":\"Data.App::Local\",\"extra\":1}"),"ambiguous reference transport");
        Reject(()=>Save(a+"Child","Count","true"),"invalid scalar type","SCHEMA_TYPE");
        Reject(()=>Save(a+"Child","Unknown","7"),"no automatic field creation");
        Reject(()=>Save(a+"Child","Nested","{\"N\":3}"),"compound outside scope");
        Reject(()=>Save(a+"Child","Many","[1]"),"multiple outside scope");
        Reject(()=>Save(l+"Foreign","Count","3"),"foreign owner");
        Reject(()=>Save(a+"Child","Count","10","stale"),"stale revision");
        File.AppendAllText(Path.Combine(app,"wrong.celem")," // external change");
        stable=Snapshot();
        Reject(()=>Save(a+"Child","Count","10"),"actual unrelated source drift");
        revision=Revision();
        using(var lease=new FileStream(Path.Combine(app,".confectory","source-transaction.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            Reject(()=>Save(a+"Child","Count","10"),"cooperative lease");
        var no=Save(a+"Child","Link","{\"$ref\":\"Data.App::LocalChild\"}");
        Check(!no.Changed&&no.Revision==revision,"reference no-op");Same(stable);
        using(var ws=new LegacyWorkspace(manifest,Path.Combine(root,"reopen")))
        {
            Check(ws.ReadReference(a+"Base","Link").Target==l+"Foreign","explicit reference reopened");
            Check(ws.ReadReference(a+"Child","Link").Target==a+"LocalChild"&&ws.ReadReference(a+"Child","Link").DatumOrigin==a+"Child","new reference override reopened");
            Check(ws.ReadScalar(a+"Child","Count").GetInt64()==9&&ws.ReadScalar(a+"Base","Count").GetInt64()==4,"local override preserves parent value");
            Check(ws.Inspect().Elements.Single(x=>x.Declaration.Id==a+"ChildSame").Declaration.Data["Count"].Origin==a+"ChildSame","explicit same-inherited-value override is materialized only locally");
            Check(!ws.ReadScalar(a+"Empty","Unset").GetBoolean()&&ws.ReadScalar(a+"Base","Unset").GetBoolean(),"explicit unset/default field values reopened");
            Check(ws.ReadReference(a+"Empty","Link").Target==l+"Foreign","new previously unset reference reopened");
            Check(!ws.Inspect().Elements.Single(x=>x.Declaration.Id==a+"Child").Declaration.Data.ContainsKey("Unset"),"inherited field not silently materialized");
        }
        Check(!Directory.Exists(Path.Combine(app,".confectory","cache"))&&!Directory.Exists(Path.Combine(app,".confectory","outputs")),"no build artifacts");
        // Separate copied project for an ambiguous inherited schema field.
        string ambiguous=Path.Combine(root,"ambiguous");
        foreach(string name in new[]{"app","lib","other"})
        {
            string dir=Path.Combine(ambiguous,name);Directory.CreateDirectory(dir);
            foreach(string file in Directory.GetFiles(Path.Combine(root,name)))File.Copy(file,Path.Combine(dir,Path.GetFileName(file)));
        }
        string ambiguousPath=Path.Combine(ambiguous,"app","child.celem");
        File.WriteAllText(ambiguousPath,$"object {a}Child extends {a}Base {{ use schema {a}Derived; }}");
        string ambiguousManifest=Path.Combine(ambiguous,"app","project.cproj");
        var ambiguousBefore=Directory.GetFiles(ambiguous,"*",SearchOption.AllDirectories).ToDictionary(p=>p,File.ReadAllBytes);
        using(var ambiguousValue=JsonDocument.Parse("17"))
        {
            try{DirectDataSave.Save(ambiguousManifest,a+"Child","Count",ambiguousValue.RootElement,LegacyWorkspace.InspectSource(ambiguousManifest).Revision);throw new Exception("Expected ambiguity rejection");}
            catch(BuildError e){Check(e.Diagnostic.Code=="SCHEMA_AMBIGUITY","ambiguous effective schema rejected by legacy validator");}
        }
        Check(ambiguousBefore.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"ambiguous source files preserved");
        Console.WriteLine("PASS direct typed reference and explicit local field insertion");
    }
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
}
