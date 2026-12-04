using System.Text.Json;
using Confectory.Headless.Core;

// One existing, explicitly admitted ordinary scalar. The Worker has no
// file path, write capability, browser draft or arbitrary source.
internal sealed record WorkerScalarTarget(string Id,string Field,string Type,long Version,long Revision,JsonElement Before);
internal sealed record WorkerScalarDelta(WorkerScalarTarget Target,JsonElement After);
internal sealed record WorkerScalarProposal(string Task,string Worker,string Helper,WorkerScalarDelta Delta,string Status,WorkerScalarDelta[]? Group=null)
{
    internal WorkerScalarDelta[] Deltas=>Group??[Delta];
}
internal sealed record WorkerScalarReview(string Id,WorkerScalarProposal Proposal,long Expires,WorkerScalarDelta[]? Selection=null)
{
    internal WorkerScalarDelta[] Deltas=>Selection??Proposal.Deltas;
    internal WorkerScalarDelta First=>Deltas[0];
    internal RevisionWorkerOrigin Origin=>new(Proposal.Task,Proposal.Worker,Proposal.Helper,Id);
}
internal static class WorkerScalar
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal static JsonElement Candidate(WorkerScalarTarget target)=>target.Type switch
    {
        "int" when target.Before.TryGetInt32(out int value)&&value<int.MaxValue=>JsonSerializer.SerializeToElement(value+1),
        "bool" when target.Before.ValueKind is JsonValueKind.True or JsonValueKind.False=>JsonSerializer.SerializeToElement(!target.Before.GetBoolean()),
        "string" when target.Before.GetString() is {Length:<=1000} text=>JsonSerializer.SerializeToElement(text+" [worker]"),
        _=>throw new InvalidOperationException("Unsupported deterministic scalar proposal")
    };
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
                    !targets.Zip(groupDeltas).All(pair=>JsonElement.DeepEquals(JsonSerializer.SerializeToElement(pair.First,Web),JsonSerializer.SerializeToElement(pair.Second.Target,Web))&&JsonElement.DeepEquals(Candidate(pair.First),pair.Second.After)))return null;
                return new(task.GetProperty("task").GetString()!,task.GetProperty("worker").GetString()!,task.GetProperty("ownerHelper").GetString()!,groupDeltas[0],status,groupDeltas);
            }
            if(!spec.TryGetProperty("workerTarget",out var basis)||
                basis.Deserialize<WorkerScalarTarget>(Web) is not { } target)return null;
            var progress=JsonDocument.Parse(task.GetProperty("progress").GetString()!);
            using(progress)
            {
                var delta=progress.RootElement.Deserialize<WorkerScalarDelta>(Web);
                if(delta is null||!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(delta.Target,Web),basis)||
                    !JsonElement.DeepEquals(delta.After,Candidate(target)))return null;
                return new(task.GetProperty("task").GetString()!,task.GetProperty("worker").GetString()!,
                    task.GetProperty("ownerHelper").GetString()!,delta,status);
            }
        }
        catch(Exception error) when(error is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException or FormatException){return null;}
    }
}
