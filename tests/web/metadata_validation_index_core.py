"""Exact metadata validation index vs full before/after semantic path on synthetic sources."""
import copy, json, os, pathlib, subprocess, sys, tempfile

repo=pathlib.Path(sys.argv[1]).resolve()
dotnet=os.environ["CONFECTORY_DOTNET"]
tool=pathlib.Path(os.environ.get("CONFECTORY_ELEMENT_AUTHORING_HOST",repo/"targets/element-authoring/bin/Release/net10.0/Confectory.ElementAuthoring.dll"))
ns="Owned.Index::"
with tempfile.TemporaryDirectory(prefix="confectory-validation-index-") as tmp:
    root=pathlib.Path(tmp)
    items={
        "Main":("function",f"function {ns}Main () -> int {{}}"),
        "Fn":("function",f"function {ns}Fn () -> int {{}}"),
        "M":("module",f"module {ns}M {{contain object {ns}A;}}"),
        "N":("module",f"module {ns}N {{include {ns}M;}}"),
        "Impl":("implementation",f'implementation {ns}Impl for {ns}Main () -> int {{import {ns}Fn as invoke () -> int in {ns}A;body common "Impl.csbody";}}'),
        "Info":("schema",f"schema {ns}Info {{field Count single general long;field Note single general string;}}"),
        "LinkInfo":("schema",f"schema {ns}LinkInfo {{field Target single reference {ns}Info;}}"),
        "PeerInfo":("schema",f"schema {ns}PeerInfo {{field Target single reference {ns}LinkInfo;}}"),
        "A":("object",f'object {ns}A {{use schema {ns}Info;data Count=1;data Note="old";}}'),
        "Child":("object",f"object {ns}Child extends {ns}A {{}}"),
        "Grandchild":("object",f"object {ns}Grandchild extends {ns}Child {{}}"),
        "Consumer":("object",f"object {ns}Consumer {{use schema {ns}LinkInfo;data Target={ns}Grandchild;}}"),
        "TargetOne":("object",f'object {ns}TargetOne {{use schema {ns}Info;data Count=2;data Note="one";}}'),
        "TargetTwo":("object",f'object {ns}TargetTwo {{use schema {ns}Info;data Count=3;data Note="two";}}'),
        "Link":("object",f"object {ns}Link {{use schema {ns}LinkInfo;data Target={ns}TargetOne;}}"),
        "LinkChild":("object",f"object {ns}LinkChild extends {ns}Link {{}}"),
        "LinkGrandchild":("object",f"object {ns}LinkGrandchild extends {ns}LinkChild {{}}"),
        "LinkConsumer":("object",f"object {ns}LinkConsumer {{use schema {ns}PeerInfo;data Target={ns}LinkGrandchild;}}"),
    }
    for i in range(390):items[f"Extra{i:04}"]=("object",f"object {ns}Extra{i:04} {{}}")
    manifest='project Owned.Index version "1" {standalone true;entry '+ns+"Main;"+"".join(f'element {key} {kind} "{key}.celem";' for key,(kind,text) in items.items())+"}"
    project=root/"project.cproj";project.write_text(manifest)
    for key,(kind,text) in items.items():(root/(key+".celem")).write_text(text)
    (root/"Impl.csbody").write_text("return 0;")
    baseline={p:p.read_bytes() for p in root.iterdir()}
    def invoke(request,ok=True):
        result=subprocess.run([dotnet,str(tool)],input=json.dumps(request),text=True,capture_output=True,env={**os.environ,"CONFECTORY_METADATA_REUSE_TRACE":"1"},timeout=60,check=True)
        body=json.loads(result.stdout);assert body["ok"]==ok,body
        traces=[json.loads(line.split(" ",1)[1]) for line in result.stderr.splitlines() if line.startswith("CONFECTORY_METADATA_REUSE ")]
        return body.get("result"),traces
    def request(owner,field,kind,typ,value):
        text=items[owner][1];ident=ns+owner
        return dict(operation="mixedOwnerCopyEdits",project=str(project),manifest=manifest,id=ident,text=text,drafts=[],units={ident:dict(draft=text,original=text)},reuseLongPreparation=True,reuseReferencePreparation=True,reuseStringPreparation=True,changes=[dict(type="data",path=[field],contract=dict(kind=kind,cardinality="single",type=typ),valueJson=json.dumps(value))])
    def compare(req,ok=True,indexed=True):
        plain=copy.deepcopy(req);plain.pop("units",None)
        expected,old_trace=invoke(plain,ok);actual,trace=invoke(req,ok)
        assert actual==expected,(actual,expected)
        if ok:
            assert len(trace)==1 and len(old_trace)==1,(trace,old_trace)
            assert old_trace[0]["indexed"]==old_trace[0]["revalidated"]==0,old_trace
            if indexed:
                assert trace[0]["indexed"]>=400 and trace[0]["revalidated"]==(7 if req["id"]==ns+"A" else 4) and trace[0]["deferred"]==trace[0]["rechecked"]>=400 and trace[0]["registrationReused"] is True,trace
            else:assert trace[0]["indexed"]==trace[0]["revalidated"]==trace[0]["deferred"]==trace[0]["rechecked"]==0,trace
        return trace
    scalar=request("A","Count","general","long",9)
    string=request("A","Note","general","string","새 값")
    reference=request("Link","Target","reference",ns+"Info",{"$ref":ns+"TargetTwo"})
    for name,req in [("long",scalar),("string",string),("reference",reference)]:
        print("PASS",name,"exact candidate and ancestry/reference reverse dependencies",compare(req),flush=True)
    # A different contract or malformed unrelated source must not be hidden
    # by the index, and no indexed result survives the next invocation.
    compare(request("Link","Target","reference",ns+"Info",{"$ref":ns+"Extra0000"}),False)
    compare(request("A","Count","general","long","not a number"),False)
    dirty=copy.deepcopy(scalar);dirty["drafts"]=[dict(id=ns+"Extra0000",text=f'object {ns}Extra0000 {{value editorName="dirty";}}')]
    compare(dirty,indexed=False)
    dirty_owner=copy.deepcopy(scalar);dirty_owner["units"][ns+"A"]["original"]="different original"
    compare(dirty_owner,indexed=False)
    unrelated=root/"Extra0000.celem";unrelated.write_text(f"object {ns}Extra0000 {{ broken }}")
    compare(scalar,False)
    unrelated.write_bytes(baseline[unrelated])
    assert all(p.read_bytes()==b for p,b in baseline.items())
    print("PASS invalid candidate, external unrelated source, dirty overlay and dirty owner fallback; no source writes",flush=True)

# Compile the actual transaction class in a controlled harness. A source
# omitted from an after projection must still be rechecked before returning.
with tempfile.TemporaryDirectory(prefix="confectory-deferred-proof-") as tmp:
    root=pathlib.Path(tmp)
    source=repo/"targets/element-authoring/ExactMetadataReadPass.cs"
    dll=repo/"src/Confectory.Core/bin/Release/net10.0/Confectory.Core.dll"
    (root/"probe.csproj").write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><Compile Include="{source}" Link="ExactMetadataReadPass.cs"/><Reference Include="Confectory.Core"><HintPath>{dll}</HintPath></Reference></ItemGroup></Project>')
    (root/"Program.cs").write_text(r'''
string root=Path.Combine(Path.GetTempPath(),"cf-deferred-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try{
 string a=Path.Combine(root,"a"),b=Path.Combine(root,"b");
 File.WriteAllText(a,"before a");File.WriteAllText(b,"before b");
 var proof=new ExactMetadataReadPass();
 proof.Defer(new(StringComparer.Ordinal){{a,"before a"},{b,"before b"}});
 proof.Checked(a,File.ReadAllText(a));
 File.WriteAllText(b,"external b");
 try{proof.VerifyDeferred(File.ReadAllText);throw new Exception("omitted external change accepted");}
 catch(InvalidOperationException){}
 File.WriteAllText(b,"before b");proof.VerifyDeferred(File.ReadAllText);
 if(proof.Deferred!=2||proof.Rechecked!=2)throw new Exception("incomplete final read proof");
 var after=new ExactMetadataReadPass();after.Defer(new(StringComparer.Ordinal){{a,"before a"}});
 try{after.Checked(a,"different");throw new Exception("changed candidate observation accepted");}
 catch(InvalidOperationException){}
 if(!OperatingSystem.IsWindows()){
  File.Delete(a);File.CreateSymbolicLink(a,b);
  var link=new ExactMetadataReadPass();link.Defer(new(StringComparer.Ordinal){{a,"before b"}});
  try{link.VerifyDeferred(File.ReadAllText);throw new Exception("changed ownership accepted");}
  catch(InvalidOperationException){}
 }
 Console.WriteLine("PASS omitted source, changed observation and ownership reject deferred proof");
}finally{Directory.Delete(root,true);}
''')
    subprocess.run([dotnet,"run","--project",str(root/"probe.csproj"),"-c","Release"],env={**os.environ,"DOTNET_CLI_HOME":os.environ.get("DOTNET_CLI_HOME","/tmp/confectory-context-test-dotnet")},check=True)
