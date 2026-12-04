using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

// One existing, explicitly admitted ordinary scalar. The Worker has no
// file path, write capability, browser draft or arbitrary source.
internal sealed record WorkerScalarTarget(string Id,string Field,string Type,long Version,long Revision,JsonElement Before,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] WorkerSourceProof? Source=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] RevisionWorkerDependency[]? Dependencies=null);
internal sealed record WorkerScalarDelta(WorkerScalarTarget Target,JsonElement After,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] JsonElement? Projection=null);
internal sealed record WorkerScalarProposal(string Task,string Worker,string Helper,WorkerScalarDelta Delta,string Status,WorkerScalarDelta[]? Group=null)
{
    internal WorkerScalarDelta[] Deltas=>Group??[Delta];
}
internal sealed record WorkerScalarReview(string Id,WorkerScalarProposal Proposal,long Expires,WorkerScalarDelta[]? Selection=null)
{
    internal WorkerScalarDelta[] Deltas=>Selection??Proposal.Deltas;
    internal WorkerScalarDelta First=>Deltas[0];
    internal RevisionWorkerOrigin Origin=>new(Proposal.Task,Proposal.Worker,Proposal.Helper,Id,First.Projection,First.Target.Dependencies);
}
internal static class WorkerScalar
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal static JsonElement Candidate(WorkerScalarTarget target)=>target.Type switch
    {
        "int" when target.Before.TryGetInt32(out int value)&&value<int.MaxValue=>JsonSerializer.SerializeToElement(value+1),
        "bool" when target.Before.ValueKind is JsonValueKind.True or JsonValueKind.False=>JsonSerializer.SerializeToElement(!target.Before.GetBoolean()),
        "string" when target.Before.GetString() is {Length:<=1000} text=>JsonSerializer.SerializeToElement(text+" [worker]"),
        "source" when target.Source is not null&&target.Before.ValueKind==JsonValueKind.String&&WorkerSourceRecipe.TryNext(target.Before.GetString()!,out var body)=>JsonSerializer.SerializeToElement(body),
        "compound" when target.Dependencies is {Length:>0}&&target.Before.ValueKind==JsonValueKind.True=>JsonSerializer.SerializeToElement(false),
        _=>throw new InvalidOperationException("Unsupported deterministic Worker proposal")
    };
    internal static bool ValidDelta(WorkerScalarDelta delta)
    {
        if(!JsonElement.DeepEquals(Candidate(delta.Target),delta.After))return false;
        if(delta.Target.Type=="source")return delta.Target.Source is { } proof&&delta.Projection is { } projection&&
            JsonElement.DeepEquals(WorkerSourceRecipe.Projection(proof,delta.After.GetString()!,checked(delta.Target.Version+1)),projection);
        return delta.Projection is null;
    }
    internal static WorkerScalarProposal? Read(JsonElement task)
    {
        try
        {
            var spec=task.GetProperty("specification");
            string status=task.GetProperty("status").GetString()!;
            if(status is not ("awaiting-verification" or "completed"))return null;
            if(spec.TryGetProperty("workerTargets",out var group))
            {
                var targets=group.Deserialize<WorkerScalarTarget[]>(Web);
                var groupDeltas=JsonSerializer.Deserialize<WorkerScalarDelta[]>(task.GetProperty("progress").GetString()!,Web);
                if(targets is not {Length:>=2 and <=8}||groupDeltas is null||groupDeltas.Length!=targets.Length||targets.Any(t=>t is null)||groupDeltas.Any(d=>d is null||d.Target is null)||
                    targets.Select(t=>(t.Id,t.Field)).Distinct().Count()!=targets.Length||
                    !targets.Zip(groupDeltas).All(pair=>JsonElement.DeepEquals(JsonSerializer.SerializeToElement(pair.First,Web),JsonSerializer.SerializeToElement(pair.Second.Target,Web))&&pair.First.Type is "int" or "bool" or "string"&&ValidDelta(pair.Second)))return null;
                return new(task.GetProperty("task").GetString()!,task.GetProperty("worker").GetString()!,task.GetProperty("ownerHelper").GetString()!,groupDeltas[0],status,groupDeltas);
            }
            if(!spec.TryGetProperty("workerTarget",out var basis)||
                basis.Deserialize<WorkerScalarTarget>(Web) is not { } target)return null;
            var progress=JsonDocument.Parse(task.GetProperty("progress").GetString()!);
            using(progress)
            {
                var delta=progress.RootElement.Deserialize<WorkerScalarDelta>(Web);
                if(delta is null||!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(delta.Target,Web),basis)||
                    !ValidDelta(delta))return null;
                return new(task.GetProperty("task").GetString()!,task.GetProperty("worker").GetString()!,
                    task.GetProperty("ownerHelper").GetString()!,delta,status);
            }
        }
        catch(Exception error) when(error is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException or FormatException){return null;}
    }
}
