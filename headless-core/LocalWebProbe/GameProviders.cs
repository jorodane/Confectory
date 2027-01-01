using System.Text;
using Confectory.Core;
using Confectory.Headless.Legacy;

// An installed function is a normal pack call. Its public declaration is
// enough for cell planning. Activation does not load an assembly.
internal sealed partial class FunctionCreation
{
    readonly HashSet<string> binaryCalls=new(StringComparer.Ordinal);
    internal void SetProvider(ReusablePackExport.Admission admission,bool active)
    {
        if(admission.Binary is not {} p||!ProjectWidgetScope||!ValidPanelImports())return;
        if(!active){
            if(binaryCalls.Remove(p.Function)){
                packCalls.Remove(p.Function);packDeclarations.Remove(p.Function);
            }
            return;
        }
        string alias=PackAlias(p.Function);
        if(aliases.Contains(alias)||packCalls.Values.Any(c=>c.Alias==alias))return;
        var declaration=admission.Snapshot.Files["packs/"+p.Namespace+"/function.celem"];
        packDeclarations.Add(p.Function,LegacyRead.Decode(declaration));
        binaryCalls.Add(p.Function);
        packCalls.Add(p.Function,new(p.Function,p.Version,alias,p.Signature,p.Provider,
            new(StringComparer.Ordinal){[p.Target]=p.Target}));
    }
}

internal sealed partial class ProjectConfiguration
{
    internal ReusablePackExport.Admission? GameProvider(FunctionCreation.PackCall call)=>
        Reusable.Select(r=>r.Value).SingleOrDefault(a=>a.Binary?.Function==call.Id);

    internal bool MatchesProvider(CompiledProvider p,FunctionCreation.PackCall call,string target)=>
        p.Target==target&&call.Targets.Count==1&&call.Targets.GetValueOrDefault(target)==target&&
        root.Targets.TryGetValue(target,out var t)&&t.Id==p.TargetId&&
        TemplateSource(PackPaths.Namespace(t.Id))==p.TargetSource&&
        p.Function==call.Id&&p.Provider==call.Implementation&&p.Version==call.Version&&
        p.Signature.Format()==call.Signature.Format()&&call.Frame==null;

    internal ReusablePackExport.Admission[] GameProviders(FunctionCreation? functions,
        Confectory.Headless.Core.RevisionJournal journal,string target)
    {
        if(functions==null||!Reusable.Any(r=>r.Value.Binary!=null))return [];
        var result=new List<ReusablePackExport.Admission>();
        foreach(var call in functions.ApprovalPackCalls(journal)){
            if(GameProvider(call) is not {Binary:{} p} pack)continue;
            if(!MatchesProvider(p,call,target))throw new InvalidDataException("Exact target provider required");
            result.Add(pack);
        }
        return result.ToArray();
    }
}

internal sealed partial class TargetCollaborationProbe
{
    // Check the private publication even for exact cached application replay.
    // The child receives only identifiers of selected, locally trusted receipts.
    internal string? GamePublications(long revision,string target,LocalMcpBridge? profile)
    {
        lock(gate){
            if(projectConfig==null||!projectConfig.Reusable.Any(r=>r.Value.Binary!=null))return null;
            if(journal.Revision!=revision||journal.IsUncertain)throw new InvalidDataException("Stale build");
            var packs=projectConfig.GameProviders(functions,journal,target);
            if(packs.Length==0)return null;
            foreach(var pack in packs){
                var binary=pack.Binary!;
                if(profile==null||InstalledProvider(binary.Function,target)!=pack)
                    throw new InvalidDataException("Current local provider required");
                profile.CheckPublication(pack.Snapshot.Digest);
            }
            return string.Join(',',packs.Select(p=>p.Snapshot.Digest));
        }
    }
}

internal static class GameProviders
{
    internal const string Selected="CONFECTORY_HOME_PROVIDER_RECEIPTS_V1";

    // Create only the typed ABI forwarding method, in the isolated build.
    // Neither provider source nor caller values are reconstructed from a DLL.
    internal static Dictionary<string,Builder.ProviderReference> Materialize(string manifest,
        Dictionary<string,byte[]> files,ReusablePackExport.Admission[] providers,string? selected)
    {
        var result=new Dictionary<string,Builder.ProviderReference>(StringComparer.Ordinal);
        if(providers.Length==0)return result;
        if(selected!=string.Join(',',providers.Select(p=>p.Snapshot.Digest)))
            throw new InvalidDataException("Missing Home publication approval");
        var project=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        var compiler=new ActionUnits.Attestation().CompilerStamp();
        foreach(var pack in providers){
            var p=pack.Binary!;
            var snapshot=pack.Snapshot;
            p.Check();
            if(compiler!=p.Compiler||!project.Registry.TryGetValue(p.Namespace,out var registered)||
               registered.Path!=snapshot.DirectoryName+"/packs/"+p.Namespace+"/pack.cpack")
                throw new InvalidDataException("Provider compiler or registration changed");
            _=p.Units(snapshot.Files);
            var directory=Path.GetDirectoryName(Path.Combine(Path.GetDirectoryName(manifest)!,registered.Path))!;
            project.Dependencies.Add(p.Namespace,new(p.Version,project.Loc));
            void Create(string path,byte[] bytes){
                files.Add(path,bytes);
                using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                output.Write(bytes);
            }
            void Append(string name,string statement){
                var path=Path.Combine(directory,name);
                var text=LegacyDirectDataEdit.InsertStatement(LegacyRead.Decode(files[path]),statement);
                File.WriteAllBytes(path,files[path]=Encoding.UTF8.GetBytes(text));
            }
            Append("pack.cpack",$"element {p.Implementation} implementation \"adapter.celem\";");
            Append("function.celem",$"provide {p.Function} with {p.Provider};");
            Create(Path.Combine(directory,"adapter.celem"),Encoding.UTF8.GetBytes(
                $"implementation {p.Provider} for {p.Function} {p.Signature.Format()} {{ body {p.Target} \"adapter.csbody\"; }}\n"));
            var args=p.Signature.Args.Select(a=>(a.IsOut?"out ":"")+a.Name);
            Create(Path.Combine(directory,"adapter.csbody"),Encoding.UTF8.GetBytes(
                $"return global::SharedLegacyEntry.Invoke({string.Join(", ",args)});\n"));
            var dlls=p.Closure.Binaries.Select(b=>{
                var path=Path.Combine(directory,b.Name+".dll");
                Create(path,snapshot.Files[p.PathFor(b)]);
                return new Builder.ProviderFile(path,b.Hash);
            }).ToArray();
            result.Add(p.Namespace,new(p.Target,p.TargetId,p.Version,p.Function,p.Provider,p.Signature.Format(),
                snapshot.Digest,Path.Combine(directory,p.Closure.Entry+".dll"),dlls));
        }
        OverlayBuild.WriteNativeManifest(manifest,files,project);
        return result;
    }
}
