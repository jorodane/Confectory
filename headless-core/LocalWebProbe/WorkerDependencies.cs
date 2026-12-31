using System.Text.Json;
using Confectory.Headless.Core;

// Persist only the explicitly assigned public ABI alongside the existing task.
// Recompute notices from confirmed state; there is no draft mirror, delivery
// cursor or separate write/approval capability.
internal sealed record WorkerContract(string Id,string Kind,JsonElement Shape,long DescriptionVersion);
internal sealed record WorkerDependencies(int Format,long Revision,WorkerContract[] Entries);
internal sealed record WorkerNotice(string Id,string Field,string Kind);

internal sealed partial class TargetCollaborationProbe
{
    WorkerContract? PublicContract(Role role,string id)
    {
        if(!ActiveEntry(role,id))return null;
        var entry=Describe(role,id);
        if(entry.Ownership=="approved-candidate")return null;
        object shape;
        if(entry.Kind=="function"&&entry.Document is {} doc&&doc.Function==id)
            shape=new{doc.Function,doc.Signature,doc.Inputs,doc.ReturnType,doc.AsyncCompletion,doc.PublicBranches};
        else if(entry.Kind is "concept" or "category")
        {
            var t=new RevisionTarget(id,SemanticDeclarationCreation.Parent);
            if(!journal.Contains(t)||!CanReadField(role,t))return null;
            var parent=journal.Get(t).Value.GetString();
            if(!string.IsNullOrEmpty(parent)&&(!ActiveEntry(role,parent)||Describe(role,parent).Ownership=="approved-candidate"))return null;
            shape=new{parent};
        }
        else return null;
        var description=new RevisionTarget(id,SemanticDeclarationCreation.Description);
        return new(id,entry.Kind,JsonSerializer.SerializeToElement(shape,LocalSupervisionHost.DependencyJson),
            journal.Contains(description)&&CanReadField(role,description)?journal.Get(description).Version:-1);
    }

    WorkerDependencies CaptureDependencies(Role role,string[] selected,long revision)
    {
        var result=new WorkerDependencies(1,revision,selected.Select(id=>PublicContract(role,id)??
            throw new InvalidOperationException("Explicit public function or managed classification required")).ToArray());
        if(JsonSerializer.SerializeToUtf8Bytes(result).Length>8192)throw new InvalidOperationException("Dependency snapshot too large");
        return result;
    }

    IEnumerable<WorkerNotice> InterfaceChanges(Role role,WorkerDependencies basis)
    {
        if(basis.Format!=1||basis.Entries.Length is <1 or >8||basis.Revision>journal.Revision)
            throw new InvalidOperationException("Invalid task basis");
        foreach(var item in basis.Entries)
        {
            var current=PublicContract(role,item.Id);
            if(current==null||item.Kind!=current.Kind||!JsonElement.DeepEquals(item.Shape,current.Shape))
                yield return new(item.Id,item.Kind=="function"?"signature":SemanticDeclarationCreation.Parent,"contract-changed");
            else if(item.DescriptionVersion!=current.DescriptionVersion)
                yield return new(item.Id,SemanticDeclarationCreation.Description,"metadata-changed");
        }
    }
    internal Dictionary<string,List<WorkerNotice>> TaskSignals(JsonElement runtime)
    {
        lock(gate)
        {
            var role=roles[Tokens["writerA"]];
            var result=new Dictionary<string,List<WorkerNotice>>(StringComparer.Ordinal);
            if(!enrolled||!integrated||!MenuOwner(role)||journal.IsUncertain)return result;
            var writes=new Dictionary<RevisionTarget,List<string>>();
            foreach(var task in runtime.GetProperty("tasks").EnumerateArray())
            {
                if(task.GetProperty("status").GetString() is not ("ready" or "running" or "awaiting-verification")||
                    journal.FindWorker(task.GetProperty("worker").GetString()!)!=null)continue;
                string key=task.GetProperty("task").GetString()!;
                var spec=task.GetProperty("specification");
                var notices=result[key]=new();
                if(spec.TryGetProperty("publicDependencies",out var deps))
                    notices.AddRange(InterfaceChanges(role,deps.Deserialize<WorkerDependencies>(LocalSupervisionHost.DependencyJson)!));
                void Include(JsonElement target)
                {
                    var id=target.GetProperty("id").GetString()!;
                    var field=target.GetProperty("field").GetString()!;
                    var t=new RevisionTarget(id,field);
                    if(!McpTargetVisible(role,t)||journal.Get(t).Version!=target.GetProperty("version").GetInt64())
                    {
                        notices.Add(new(id,field,"target-changed"));
                        return;
                    }
                    if(!writes.TryGetValue(t,out var list))writes[t]=list=new();
                    list.Add(key);
                }
                if(spec.TryGetProperty("workerTarget",out var one))Include(one);
                if(spec.TryGetProperty("workerTargets",out var group))
                    foreach(var target in group.EnumerateArray())Include(target);
            }
            foreach(var (target,tasks) in writes)
                if(tasks.Count>1)foreach(var key in tasks)result[key].Add(new(target.ObjectId,target.FieldId,"overlap"));
            return result;
        }
    }
}

internal sealed partial class LocalSupervisionHost
{
    internal static readonly JsonSerializerOptions DependencyJson=new(JsonSerializerDefaults.Web);
    static bool Watching(JsonElement task)=>task.GetProperty("specification").TryGetProperty("publicDependencies",out _);
    internal object WorkerNotices(TargetCollaborationProbe project,string actor,string? key)
    {
        lock(gate)
        {
            if(!global&&!closing&&state=="ready"&&pending==null&&runtime is {} current&&
                current.GetProperty("leases").TryGetProperty(actor,out var lease)&&
                lease.GetProperty("connected").GetBoolean()&&lease.GetProperty("controller").GetString()==actor)
            {
                var signals=project.TaskSignals(current);
                var own=current.GetProperty("tasks").EnumerateArray()
                    .Where(task=>task.GetProperty("ownerHelper").GetString()==actor&&Watching(task))
                    .Select(task=>task.GetProperty("task").GetString()!).Where(signals.ContainsKey);
                if(key is null)return new{assigned=own.ToArray()};
                if(own.Contains(key,StringComparer.Ordinal))return new{notices=signals[key]};
            }
            throw new InvalidOperationException("Task unavailable");
        }
    }
}
