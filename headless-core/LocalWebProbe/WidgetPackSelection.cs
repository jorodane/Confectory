using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// Only plan already captured declarations. Pending candidates are absent
// from the executable call tables, including during journal replay.
internal sealed partial class FunctionCreation
{
    readonly Dictionary<string,(PackCall Call,MediaContract? Media,string Text)> optionalCalls=new(StringComparer.Ordinal);
    static bool PortableClosure(Registry registry,string owner)
    {
        var path=new HashSet<string>(StringComparer.Ordinal);
        var done=new HashSet<string>(StringComparer.Ordinal);
        bool Visit(string ns)
        {
            if(done.Contains(ns))return true;
            if(!path.Add(ns)||path.Count+done.Count>16||!registry.Packs.TryGetValue(ns,out var pack)||
                pack.Kind!="pack"||pack.Entry!=null||pack.Targets.Count!=0||pack.Always.Count!=0||
                pack.Dependencies.Count>12||pack.Version.Length is 0 or >80)return false;
            foreach(var (dep,expected) in pack.Dependencies)
                if(!registry.Packs.TryGetValue(dep,out var child)||expected.Version!=child.Version||!Visit(dep))return false;
            path.Remove(ns);done.Add(ns);return true;
        }
        return Visit(owner);
    }
    internal bool PrepareOptional(ReconstructionInputs baseline,string owner)
    {
        if(!optionalCalls.Values.Any(x=>PackPaths.Namespace(x.Call.Id)==owner))
            AdmitPackCalls(baseline,owner);
        return optionalCalls.Values.Any(x=>PackPaths.Namespace(x.Call.Id)==owner);
    }
    internal string OptionalVersion(string owner)=>optionalCalls.Values.First(x=>PackPaths.Namespace(x.Call.Id)==owner).Call.Version;
    internal void SetOptional(string owner,bool enabled)
    {
        foreach(var (id,item) in optionalCalls.Where(x=>PackPaths.Namespace(x.Key)==owner)){
            if(enabled){
                packCalls[id]=item.Call;
                packDeclarations[id]=item.Text;
                if(item.Media!=null)referenceCalls[id]=item.Media;
            }else{
                packCalls.Remove(id);packDeclarations.Remove(id);referenceCalls.Remove(id);
            }
        }
    }
    internal record PublicWidgetCall(string Id,string Signature,string Implementation,SortedDictionary<string,string> Targets,MediaContract Contract);
    internal PublicWidgetCall[] PackContracts(string owner,bool candidate)
    {
        return packCalls.Values.Concat(optionalCalls.Values.Where(_=>candidate).Select(x=>x.Call))
            .Where(x=>PackPaths.Namespace(x.Id)==owner).DistinctBy(x=>x.Id).OrderBy(x=>x.Id,StringComparer.Ordinal)
            .Select(x=>new PublicWidgetCall(x.Id,x.Signature.Format(),x.Implementation,x.Targets,
                referenceCalls.GetValueOrDefault(x.Id)??optionalCalls.GetValueOrDefault(x.Id).Media??
                new(x.Signature.Args.Where(a=>!a.IsOut).Select(a=>new MediaPin(a.Name,a.Type)).ToArray(),
                    x.Signature.Args.Where(a=>a.IsOut).Select(a=>new MediaPin(a.Name,a.Type)).ToArray(),x.Signature.Return))).ToArray();
    }
}

internal sealed partial class ProjectConfiguration
{
    FunctionCreation? widgetFunctions;
    internal void AttachWidgetFunctions(FunctionCreation? functions)=>widgetFunctions=functions;
    internal bool OptionalAvailable(string owner)=>root.Registry.ContainsKey(owner)&&!root.Dependencies.ContainsKey(owner)&&
        widgetFunctions?.PrepareOptional(baseline,owner)==true;
    // Retained edges must stay restorable. Never rewrite a caller or
    // cascade-delete it when a project owner withdraws optional pack use.
    string[] activeOptional=[];
    static bool Mentions(JsonElement v,string owner)=>v.ValueKind switch{
        JsonValueKind.String=>v.GetString()!.Contains(owner+"::",StringComparison.Ordinal),
        JsonValueKind.Object=>v.EnumerateObject().Any(p=>p.Name.Contains(owner+"::",StringComparison.Ordinal)||Mentions(p.Value,owner)),
        JsonValueKind.Array=>v.EnumerateArray().Any(x=>Mentions(x,owner)),
        _=>false
    };
    bool OptionalInUse(string owner,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        OptionalRetained(owner)||state.Any(x=>x.Key!=Target&&Mentions(x.Value.Value,owner));
}

internal sealed record WidgetPackOffer(string Pack,string Version,long Revision,string[] Targets,
    WidgetDependency[] Dependencies,FunctionCreation.PublicWidgetCall[] Functions,bool Active,bool Retained,string Proof);
internal sealed record WidgetDependency(string Namespace,string Version,string[] Parents,bool AlreadyRequired);

internal sealed partial class TargetCollaborationProbe
{
    string[] widgetCandidates=[];
    string? localImport;
    internal void SetPackPolicy(string[] candidates,string? import)
    {
        lock(gate){widgetCandidates=candidates;localImport=import;}
    }
    internal bool CanRequestPack=>widgetCandidates.Length!=0;
    internal WidgetPackOffer[] PackOffers()
    {
        lock(gate)return widgetCandidates.Select(PackOffer).OfType<WidgetPackOffer>().ToArray();
    }
    WidgetPackOffer? PackOffer(string ns)
    {
        lock(gate){
            if(!McpAvailable||journal.IsUncertain||!widgetCandidates.Contains(ns,StringComparer.Ordinal)||projectConfig==null||functions==null||
                projectConfig.Current(journal) is {Mode:not ("widget-use" or "widget-off" or "widget-set")}||
                projectConfig.Imported!=null||!projectConfig.OptionalAvailable(ns)||HomeSettings(ns) is not {} settings)return null;
            var pack=settings.Packs.SingleOrDefault(x=>x.Namespace==ns&&x.Registered);
            if(pack==null||pack.Version!=functions.OptionalVersion(ns))return null;
            var targets=CurrentHomeTargets().Order(StringComparer.Ordinal).ToArray();
            var calls=functions.PackContracts(ns,true);
            if(calls.Length is 0 or >32||calls.Any(x=>!targets.SequenceEqual(x.Targets.Keys)))return null;
            var dependencies=Dependencies(settings,pack);
            if(dependencies.Any(dep=>dep.Parents.Length==0))return null;
            var revision=journal.Revision;
            var proof=JsonData.Digest(new{homeApproval,revision,ns,pack.Version,dependencies,targets,calls});
            return new(ns,pack.Version,revision,targets,dependencies,calls,pack.Direct,projectConfig.OptionalRetained(ns),proof);
        }
    }
    static WidgetDependency[] Dependencies(HomeProjectSettings settings,HomeProjectSettings.Pack pack)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal){pack.Namespace};
        var queue=new Queue<HomeProjectSettings.Dependency>(pack.Dependencies);
        var result=new List<HomeProjectSettings.Dependency>();
        while(queue.TryDequeue(out var dep)){
            if(!seen.Add(dep.Namespace))continue;
            result.Add(dep);
            if(settings.Packs.SingleOrDefault(p=>p.Namespace==dep.Namespace&&p.Version==dep.Version&&p.Registered) is {} next)
                foreach(var child in next.Dependencies)queue.Enqueue(child);
        }
        return result.OrderBy(d=>d.Namespace,StringComparer.Ordinal).Select(d=>new WidgetDependency(d.Namespace,d.Version,
            settings.Packs.Where(p=>seen.Contains(p.Namespace)&&p.Dependencies.Any(edge=>edge.Namespace==d.Namespace&&edge.Version==d.Version))
                .Select(p=>p.Namespace).Order(StringComparer.Ordinal).ToArray(),
            settings.Packs.Any(p=>p.Namespace==d.Namespace&&p.Version==d.Version&&p.Required))).ToArray();
    }
    internal object PackLookup(string? query,string? selected,string? target,string? after,bool request)
    {
        lock(gate){
            if(!McpAvailable||journal.IsUncertain||HomeSettings(null) is not {} settings)
                throw new LocalMcpBridge.McpRefusal("operation_refused");
            var targets=CurrentHomeTargets();
            if(target!=null&&!targets.Contains(target,StringComparer.Ordinal))throw new LocalMcpBridge.McpRefusal("operation_refused");
            bool Match(string name)=>query==null||name.Contains(query,StringComparison.OrdinalIgnoreCase);
            if(selected!=null){
                var pack=settings.Packs.SingleOrDefault(x=>x.Namespace==selected&&x.Registered)
                    ??throw new LocalMcpBridge.McpRefusal("operation_refused");
                var offer=PackOffer(selected);
                bool candidate=offer!=null;
                var all=functions?.PackContracts(selected,candidate)??[];
                var calls=all.Where(c=>(target==null||c.Targets.ContainsKey(target))&&
                    (Match(c.Id)||c.Contract.Inputs.Any(a=>Match(a.Format??"")||Match(a.Name)))&&
                    (after==null||string.CompareOrdinal(c.Id,after)>0)).Take(9).ToArray();
                bool mayRequest=candidate&&!pack.Direct&&request&&calls.Length>0;
                return new{revision=journal.Revision,pack.Namespace,pack.Version,pack.Registered,pack.Direct,pack.Required,
                    targets,dependencies=Dependencies(settings,pack),functions=calls.Take(8),after=calls.Length>8?calls[7].Id:null,
                    proof=mayRequest?offer!.Proof:null,next=mayRequest?"workspace_request_pack":pack.Direct&&calls.Length>0?
                        "workspace_list":null,reason=all.Length==0?"No eligible Widget contract on every enabled target or operator approval unavailable":
                        candidate&&!pack.Direct?"Project approval required for all listed targets. Media links require separate grants.":null};
            }
            var rows=settings.Packs.Where(p=>p.Registered&&(after==null||string.CompareOrdinal(p.Namespace,after)>0))
                .Select(p=>new{pack=p,matches=Match(p.Namespace)||functions?.PackContracts(p.Namespace,PackOffer(p.Namespace)!=null)
                    .Any(f=>Match(f.Id)||f.Contract.Inputs.Any(a=>Match(a.Format??"")))==true})
                .Where(x=>x.matches).Select(x=>x.pack).OrderBy(p=>p.Namespace,StringComparer.Ordinal).Take(9).ToArray();
            return new{revision=journal.Revision,targets,packs=rows.Take(8).Select(p=>new{p.Namespace,p.Version,p.Registered,p.Direct,p.Required,
                    canRequest=request&&!p.Direct&&PackOffer(p.Namespace)!=null,
                    status=p.Direct?"direct":p.Required?"dependency":PackOffer(p.Namespace)!=null?"requestable":"registered"}),
                after=rows.Length>8?rows[7].Namespace:null,
                importOnly=localImport!=null&&Match(localImport)&&!settings.Packs.Any(p=>p.Registered&&p.Namespace==localImport)?
                    new{pack=localImport,operatorInspectionRequired=true}:null,
                next="workspace_list(packs=true,pack=namespace). Only approved Widget contracts. Import is operator-only."};
        }
    }
    internal object SetPackUse(string[] proofs,bool enable)
    {
        lock(gate){
            if(projectConfig is not {} config||proofs.Length is <1 or >8||!enable&&proofs.Length!=1||
                proofs.Distinct().Count()!=proofs.Length||proposals.Count!=0)throw new InvalidOperationException();
            var offers=PackOffers().Where(o=>proofs.Contains(o.Proof)).ToArray();
            if(offers.Length!=proofs.Length||offers.Any(o=>o.Active==enable||o.Retained))
                throw new InvalidOperationException("Refresh pack request or resolve retained references");
            var before=config.Current(journal)?.WidgetOwners()??[];
            var selected=offers.Select(o=>o.Pack);
            var after=(enable?before.Concat(selected):before.Except(selected)).Order(StringComparer.Ordinal).ToArray();
            if(after.Length>8)throw new InvalidOperationException();
            var choice=config.Encode(new(null,"widget-set",offers[0].Targets,after));
            if(!config.Valid(config.Target,choice))throw new InvalidOperationException();
            var commit=journal.Commit(Guid.NewGuid(),ProjectConfiguration.Author,[new(config.Target,config.Version(journal),choice)]);
            return new{commit.Revision,packs=after,enabled=enable,compiled=false,executed=false};
        }
    }
}
