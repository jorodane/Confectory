using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// A closed public function as emitted by SharedLegacyExecution. No Action
// registration, approval basis, source paths, project ids or argument values.
internal sealed record CompiledProvider(string Namespace,string Version,string Name,string Implementation,
    string Contract,string TargetId,string TargetSource,string Compiler,string? Tool,string Abi,
    Parameter[] Inputs,SharedLegacyClosure Closure)
{
    [JsonIgnore] internal string Function=>Namespace+"::"+Name;
    [JsonIgnore] internal string Provider=>Namespace+"::"+Implementation;
    [JsonIgnore] internal string Target=>Closure.Target;
    [JsonIgnore] internal FunctionSignature Signature=>new([..Inputs,..Closure.Outputs!],Closure.ReturnType);
    internal string PathFor(SharedLegacyBinary b)=>$"artifacts/{Namespace}/{Target}/{b.Name}.dll";
    internal NativeContextAction Action()=>new(Function,Name,Function,Provider,Signature.Format(),Inputs,Closure.ReturnType,
        true,null,Inputs.Select(i=>ContextValueContract.ProjectInput(i.Type)).ToArray()){Outputs=Closure.Outputs!};

    static SharedLegacyClosure ExportAbi(string function,string provider,string target,Parameter[] inputs,Parameter[] outputs,
        string result,SharedLegacyBinary[] rows)
    {
        var binaries=rows.Select(b=>b with{Owner=b.Role switch{
            "contract"=>PackPaths.Namespace(function),"implementation"=>provider,"link"=>function,
            _=>throw new InvalidDataException("Unexpected assembly role")}}).OrderBy(b=>b.Id,StringComparer.Ordinal).ToArray();
        var link=binaries.Single(b=>b.Role=="link");
        return new(JsonData.Digest(new{function,target,entry=link.Id,binaries}),function,target,link.Name,
            inputs.Select(i=>i.Type).ToArray(),result,binaries,Outputs:outputs);
    }

    internal static CompiledProvider? From(HelperAction tool,ToolProof proof,string contract,string targetSource,
        string version,ActionUnits.Packet? code)
    {
        var d=tool.Declaration;
        if(tool.Blueprint||d.HasReferences||d.FrameMode!=null||d.Outputs.Length==0||tool.Owner!=tool.Function||
           code is not {Units.Length:3,Prepared:{Typed:null,References:null,Tool:null,Shared:{} shared} entry}||
           shared.Function!=tool.Function||shared.Target!=tool.Target||shared.Module!=null||
           shared.ReturnType!=d.ReturnType||shared.Outputs==null||!shared.Outputs.SequenceEqual(d.Outputs)||
           !shared.Parameters.SequenceEqual(d.Inputs.Select(i=>i.Type))||
           !shared.Binaries.Select(b=>(b.Role,b.Owner)).Order().SequenceEqual(new[]{
               ("contract",PackPaths.Namespace(tool.Function)),("implementation",tool.Provider),("link",tool.Function)}))return null;
        string name=tool.Function.Split("::").Last(),impl=tool.Provider.Split("::").Last();
        string ns="Functions.P"+JsonData.Digest(new{contract,version,shared.Id})[..24];
        var abi=ExportAbi(ns+"::"+name,ns+"::"+impl,tool.Target,d.Inputs,d.Outputs,d.ReturnType,shared.Binaries);
        return new(ns,version,name,impl,contract,proof.TargetId,targetSource,entry.Compiler,null,Generation.Abi,d.Inputs,abi);
    }

    internal void Check()
    {
        if(Abi!=Generation.Abi||Target is not ("linux" or "portable" or "windows")||Tool!=null||
           Compiler.Length!=64||Contract.Length!=64||TargetSource.Length!=64||
           !PortableEditorPack.Symbol(Name)||!PortableEditorPack.Symbol(Implementation)||
           Inputs.Length<1||Closure.Outputs is not {Length:>0} outputs||Signature.Args.Count>4||
           Inputs.Any(p=>p.Mode!=null)||outputs.Any(o=>!o.IsOut)||Closure.ReturnType is not ("int" or "bool")||
           Signature.Args.Any(p=>!PortableEditorPack.Symbol(p.Name)||p.Type is not ("int" or "bool")&&
               (p.IsOut||!ValueArrayContract.Supports(p.Type)))||
           Closure.Binaries.Length!=3||Closure.Binaries.Any(b=>b.Id.Length!=64||!b.Id.All(char.IsAsciiHexDigit)||
               b.Name!="HC_"+b.Id||b.Hash.Length!=64)||
           !Closure.Binaries.Select(b=>b.Role).Order().SequenceEqual(new[]{"contract","implementation","link"})||
           JsonData.Digest(Closure)!=JsonData.Digest(ExportAbi(Function,Provider,Target,Inputs,outputs,Closure.ReturnType,Closure.Binaries)))
            throw new InvalidDataException("Invalid compiled function package");
    }
    internal ActionUnits.Unit[] Units(IReadOnlyDictionary<string,byte[]> files)
    {
        var units=Closure.Binaries.Select(b=>new ActionUnits.Unit(b.Id,b.Hash,files[PathFor(b)])).ToArray();
        ActionUnits.Check(units);
        return units;
    }
}

internal sealed partial class LocalMcpBridge
{
    // The archive is not a trust root. The same private Home profile must
    // have emitted this exact receipt from an approved compiler inventory.
    // This marker contains only a digest. It grants no capability to a caller.
    internal void CheckPublication(string digest,bool publish=false)
    {
        PrivateDirectory(instances,false);
        if(digest.Length!=64||!digest.All(char.IsAsciiHexDigit))throw new InvalidDataException();
        string root=Path.Combine(instances,"published-pack-v1-"+digest);
        bool create=publish&&!Directory.Exists(root);
        using var dir=TargetJournalDirectory.Open(root,create);
        var marker=Encoding.ASCII.GetBytes("confectory-public-dll-v1/"+digest);
        var (bytes,verify)=dir.OpenBaseline(create?marker:null);
        if(!bytes.AsSpan().SequenceEqual(marker))throw new InvalidDataException("Local publication required");
        verify();
        if(create)dir.CompleteInitialization();
    }
}

internal sealed partial class TargetCollaborationProbe
{
    bool TargetMatches(CompiledProvider binary)=>projectConfig!=null&&
        CurrentHomeTargets().Contains(binary.Target,StringComparer.Ordinal)&&
        HomeSettings(null)?.Targets.Any(t=>t.Enabled&&t.Name==binary.Target&&t.Id==binary.TargetId)==true&&
        projectConfig.TemplateSource(PackPaths.Namespace(binary.TargetId))==binary.TargetSource;

    IEnumerable<ReusablePackExport.Admission> InstalledProviders()
    {
        if(projectConfig==null||!McpAvailable||journal.IsUncertain)yield break;
        var role=McpRole();
        foreach(var row in projectConfig.Reusable){
            var pack=row.Value;
            if(pack.Binary is {} binary&&FullRole(role)&&ActiveEntry(role,binary.Function)&&
               VisibleReference(role,binary.Function)&&TargetMatches(binary))yield return pack;
        }
    }
    ReusablePackExport.Admission? InstalledProvider(string function,string target)=>
        InstalledProviders().SingleOrDefault(p=>p.Binary!.Function==function&&p.Binary.Target==target);

    internal ActionUnits.Packet? ProviderUnits(HelperAction tool,ContextInvocation call,HomeSnapshot snapshot,
        string? source,LocalMcpBridge? profile)
    {
        lock(gate){
            if(InstalledProvider(tool.Function,tool.Target) is not {Binary:{} binary} pack)return null;
            if(profile==null||!tool.ExistingContext||journal.Revision!=snapshot.Revision||tool.Revision!=journal.Revision||
               tool.Owner!=binary.Function||tool.Provider!=binary.Provider||tool.Signature!=binary.Signature.Format()||
               call.Selected!=tool.Owner||!JsonElement.DeepEquals(binary.Action().Normalize(call).Args,call.Args))
                throw new InvalidOperationException("Reviewed binary function changed");
            profile.CheckPublication(pack.Snapshot.Digest);
            var entry=new ActionUnits.Entry(OverlayBuild.ActionBasis(call,snapshot.Revision,snapshot.Approval,source,
                tool.Target,snapshot.Digest),binary.Compiler,Shared:binary.Closure);
            return new(binary.Units(pack.Snapshot.Files),entry);
        }
    }
}
