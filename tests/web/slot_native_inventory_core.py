"""Compile actual SlotContextSnapshot and verify exact native inventory gating."""
import os,sys,tempfile,pathlib,subprocess
repo=pathlib.Path(sys.argv[1]).resolve()
with tempfile.TemporaryDirectory(prefix="cf-native-inventory-probe-") as tmp:
    root=pathlib.Path(tmp)
    (root/"probe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>')
    source=r'''
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
class Calls{
 public Func<string,string,string[]> Read=null!;
 public Func<string,string,string> DiscoverBodies=null!;
 public Func<string,string[]> Snapshot=null!;
}
class Program{
 static string Hash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
 static string Capture(string handle,string owner,Calls calls){ BODY }
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 static int Main(){
  string root=Path.Combine(Path.GetTempPath(),"cf-native-inventory-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  string h=Guid.NewGuid().ToString("N"),owner="Local::Owner",impl="Local::Impl",body=impl+"/body:common",manifest="Local::ProjectManifest",key="Confectory.EditWorkspace."+h,marker="Confectory.EditWorkspace.NativeInventory."+h;
  var units=new JsonObject();
  void Add(string id,string kind,string path,string text){File.WriteAllText(Path.Combine(root,path),text);units[id]=new JsonObject{["id"]=id,["kind"]=kind,["path"]=path,["draft"]=text,["original"]=text,["revision"]=1L,["baseline"]=Hash(text)};}
  Add(owner,"object","Owner.celem","owner");for(int i=0;i<255;i++)Add("Local::Extra"+i,"object","Extra"+i+".celem","extra"+i);
  Add(impl,"implementation","Impl.celem","implementation");Add(body,"body","Impl.csbody","original body");Add(manifest,"project","project.cpack","manifest");
  var state=new JsonObject{["project"]=Path.Combine(root,"project.cpack"),["root"]=root,["namespace"]="Local",["participant"]="p",["context"]="c",["units"]=units};
  AppDomain.CurrentDomain.SetData(key,state);
  int discovery=0,snapshots=0;bool blueprint=false;
  var calls=new Calls{Read=(a,b)=>Array.Empty<string>(),DiscoverBodies=(a,b)=>{discovery++;return new JsonObject{["implementation"]=b,["units"]=new JsonArray(new JsonObject{["id"]=body,["kind"]=blueprint?"blueprint":"body",["path"]="Impl.csbody"}),["retained"]=new JsonArray()}.ToJsonString();},
   Snapshot=path=>{snapshots++;if(!File.Exists(path))return new[]{"missing","","missing"};string text=File.ReadAllText(path);return new[]{"exists",text,Hash(text)};}};
  JsonArray Identity()=>new(new[]{"project","participant","context","root","namespace"}.Select(f=>state[f]?.DeepClone()).ToArray());
  try{
   AppDomain.CurrentDomain.SetData("Confectory.EditWorkspace.NativeInventoryOffer."+h,(owner,Environment.CurrentManagedThreadId));
   var proof=JsonNode.Parse(Capture(h,owner,calls))!;AppDomain.CurrentDomain.SetData("Confectory.EditWorkspace.NativeInventoryOffer."+h,null);Check(proof["nativeInventory"]!.GetValue<bool>()&&discovery==1,"full native inventory proof");
   void Bind(JsonNode original,JsonNode identity,int thread)=>AppDomain.CurrentDomain.SetData(marker,(owner,thread,original,identity));
   Bind(proof["units"]!,Identity(),Environment.CurrentManagedThreadId);
   units[owner]!["draft"]="candidate";units[owner]!["revision"]=2L;snapshots=0;
   var candidate=JsonNode.Parse(Capture(h,owner,calls))!;
   Check(candidate["nativeInventory"]!.GetValue<bool>()&&discovery==1&&snapshots>=units.Count,"candidate must reuse inventory but recheck all physical files");
   units[owner]!["draft"]="owner";units[owner]!["revision"]=1L;
   File.WriteAllText(Path.Combine(root,"Impl.csbody"),"external body");
   try{Capture(h,owner,calls);throw new Exception("changed body accepted");}catch(InvalidOperationException){}
   Check(discovery==1,"external source must fail physical check even when inventory is reused");
   File.WriteAllText(Path.Combine(root,"Impl.csbody"),"original body");
   Bind(proof["units"]!,Identity(),Environment.CurrentManagedThreadId+1);Capture(h,owner,calls);Check(discovery==2,"wrong thread must rediscover");
   Bind(proof["units"]!,new JsonArray("different project"),Environment.CurrentManagedThreadId);Capture(h,owner,calls);Check(discovery==3,"wrong identity must rediscover");
   Bind(proof["units"]!,Identity(),Environment.CurrentManagedThreadId);units[impl]!["revision"]=2L;Capture(h,owner,calls);Check(discovery==4,"changed implementation revision must rediscover");
   units[impl]!["revision"]=1L;blueprint=true;units[body]!["kind"]="blueprint";var graph=JsonNode.Parse(Capture(h,owner,calls))!;Check(!graph["nativeInventory"]!.GetValue<bool>()&&discovery==5,"blueprint inventory must not reuse");
   Console.WriteLine("PASS exact native inventory, physical body change, wrong thread/identity, changed header and blueprint fallback");
  }finally{AppDomain.CurrentDomain.SetData("Confectory.EditWorkspace.NativeInventoryOffer."+h,null);AppDomain.CurrentDomain.SetData(marker,null);AppDomain.CurrentDomain.SetData(key,null);Directory.Delete(root,true);}
  return 0;
 }
}
'''.replace("BODY",(repo/"packs/edit-workspace/SlotContextSnapshot.csbody").read_text())
    (root/"Program.cs").write_text(source)
    subprocess.run([os.environ["CONFECTORY_DOTNET"],"run","--project",str(root/"probe.csproj"),"-c","Release"],check=True,env={**os.environ,"DOTNET_CLI_HOME":os.environ.get("DOTNET_CLI_HOME","/tmp/confectory-context-test-dotnet")})
