using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    // Only a reviewed live route can lend its exact declared public function.
    // Never evaluate the button, read game states or accept a provider path here.
    internal (PackCall Pack,NativeContextAction Action)? BoundPackCall(RevisionJournal journal,string owner,string worker,string target)
    {
        var field=new RevisionTarget(owner,"Action");
        if(!OperatingSystem.IsLinux()||target is not ("linux" or "portable")||
           installed==null||journal.IsUncertain||journal.LatestWorker(owner)?.Origin.Worker!=worker||
           journal.FindWorker(worker) is not {WorkerOrigin.Helper:"local-mcp",Changes:var changes,Revision:var revision}||
           revision!=journal.Revision||changes.Length is <1 or >4||!changes.Any(c=>c.Target==field)||
           changes.Any(c=>c.Target.FieldId!="Action"||!journal.Contains(c.Target)||
                journal.Get(c.Target).Version!=c.BaseVersion+1||!JsonElement.DeepEquals(journal.Get(c.Target).Value,c.Value))||
           !AllPages().Any(page=>PageButtons(page).Any(b=>Control(page,b)==owner)))return null;
        var value=journal.Get(field).Value;
        if(ResolveCall(value)==null||!packCalls.TryGetValue(StringAt(value,"$ref")!,out var pack)||
           binaryCalls.Contains(pack.Id)||pack.Frame!=null||!pack.Targets.ContainsKey(target)||!ApprovalPackCalls(journal).Contains(pack))return null;
        var sig=pack.Signature;
        var inputs=sig.Args.Where(p=>p.Mode==null).ToArray();
        var outputs=sig.Args.Where(p=>p.IsOut).ToArray();
        if(sig.Return is not ("int" or "bool")||inputs.Length==0||outputs.Length==0||
           sig.Args.Count>4||sig.Args.Count!=inputs.Length+outputs.Length||
           sig.Args.Any(p=>p.Type is not ("int" or "bool")))return null;
        return (pack,new NativeContextAction(owner,pack.Id,pack.Id,pack.Implementation,sig.Format(),inputs,
            sig.Return,true,null,inputs.Select(a=>ContextValueContract.Shape(a.Type,[])).ToArray()){Outputs=outputs});
    }
}

internal sealed partial class TargetCollaborationProbe
{
    HelperAction? CurrentPackAction(string owner,string worker,string target)
    {
        var role=McpRole();
        var field=new RevisionTarget(owner,"Action");
        if(!WidgetOwner(role)||functions==null||functions.GameWidgets!=Widgets||
           !CurrentHomeTargets().Contains(target,StringComparer.Ordinal)||!GameButton(field)||
           !McpTargetVisible(role,field)||functions.BoundPackCall(journal,owner,worker,target) is not {} bound||
           !functions.CanRoute(journal.Get(field).Value,t=>McpTargetVisible(role,t)))return null;
        var action=bound.Action;
        return new(owner,action.Function,action.Provider,action.Signature,journal.Revision,target,action,true,
            bound.Pack.Version,bound.Pack.Targets[target]);
    }
}
