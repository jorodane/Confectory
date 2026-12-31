using System.Text.Json;
using System.Text.Json.Serialization;

// Only the local deterministic adapter supports a conversation with no owner
// history. Never forward peer messages to a signed-in account or a Worker.
internal sealed partial class LocalSupervisionHost
{
    internal IResult WithSequence(Func<int,IResult> act){lock(gate)return act(sequence);}
    internal sealed record TaskSummary(string Status,string[] Targets);
    internal sealed record Listing(string Id,string Name,TaskSummary[] Tasks);
    internal volatile Listing[] Listed=[];
    internal Func<bool> PermitSharedChat=()=>false;
    TaskCompletionSource<string?>? shared;
    string? nonce;
    void PublishListings(JsonElement root)
    {
        if(global||chatFixture)return;
        var tasks=new List<(string? Owner,TaskSummary Task)>();
        foreach(var t in root.GetProperty("tasks").EnumerateArray())
        {
            if(!t.TryGetProperty("specification",out var spec)||spec.ValueKind!=JsonValueKind.Object)continue;
            // A Worker card never includes its title, key, proposed value or rationale.
            // Unknown target shapes cannot be treated as a public task.
            JsonElement[] links=spec.TryGetProperty("blueprintNode",out _)&&spec.TryGetProperty("location",out var location)?[location]:
                spec.TryGetProperty("workerTargets",out var many)&&many.ValueKind==JsonValueKind.Array?
                many.EnumerateArray().ToArray():spec.TryGetProperty("workerTarget",out var one)?[one]:[];
            if(links.Length==0||links.Any(l=>l.ValueKind!=JsonValueKind.Object||!l.TryGetProperty("id",out var id)||id.ValueKind!=JsonValueKind.String))continue;
            tasks.Add((t.GetProperty("ownerHelper").GetString(),new(t.GetProperty("status").GetString()!,
                links.Select(l=>l.GetProperty("id").GetString()!).Distinct().ToArray())));
        }
        Listed=root.GetProperty("helpers").EnumerateArray().Where(h=>h.TryGetProperty("membership",out var m)&&
            m.ValueKind==JsonValueKind.Object&&m.TryGetProperty("kind",out var k)&&k.GetString()=="project")
            .Select(h=>{
                string id=h.GetProperty("helper").GetString()!;
                return new Listing(id,h.TryGetProperty("name",out var n)?n.GetString()??id:id,
                    tasks.Where(t=>t.Owner==id).Select(t=>t.Task).ToArray());
            }).ToArray();
    }
    internal Task<string?> SendShared(string actor,string text,Func<bool> authorized)
    {
        lock(gate)
        {
            if(global||chatFixture||!PermitSharedChat()||state!="ready"||pending!=null||shared!=null||!authorized())return Task.FromResult<string?>(null);
            var completion=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            nonce=Guid.NewGuid().ToString("N");shared=completion;
            try
            {
                child.StandardInput.WriteLine(JsonSerializer.Serialize(new{sequence,action="shared-talk",actor,text,nonce},Web));
                child.StandardInput.Flush();
            }
            catch(Exception ex) when(ex is IOException or InvalidOperationException)
            {FinishShared(null);TryKill();}
            return completion.Task;
        }
    }
    void FinishShared(string? result){shared?.TrySetResult(result);shared=null;nonce=null;}
    void ReceiveShared(string line)
    {
        if(line.Length>16384)throw new InvalidDataException();
        using var json=JsonDocument.Parse(line["SHARED_REPLY ".Length..]);
        var message=json.RootElement;
        lock(gate)
        {
            if(shared==null||message.GetProperty("nonce").GetString()!=nonce)throw new InvalidDataException();
            FinishShared(message.GetProperty("reply").GetString());
        }
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal volatile LocalSupervisionHost? SharedHost;
    LocalSupervisionHost.Listing[] AvailableHelpers()=>SharedHost?.Listed??[];
    sealed record Observation(string Id,string Name,bool Chat,bool Inspect,bool AssignTasks,string[] Statuses);
    Observation[] Observations(Role role)
    {
        var result=new List<Observation>();
        if(collaboration==null||!role.Participant||collaboration.FindMember(role.Name)?.Mode is not ("viewer" or "editor")||
           !collaboration.Directory.Sees(role.Name,"owner"))return [];
        foreach(var helper in AvailableHelpers())
        {
            var shares=collaboration.Policy.Helpers.Where(s=>s.Helper==helper.Id).ToArray();
            var all=shares.SingleOrDefault(s=>s.Subject=="everyone");
            var mine=shares.SingleOrDefault(s=>s.Subject=="member:"+role.Name);
            if(!(mine?.Observe??all?.Observe??false))continue;
            bool inspect=mine?.InspectTasks??all?.InspectTasks??true;
            result.Add(new(helper.Id,helper.Name,(mine?.Chat??all?.Chat??false)&&SharedHost?.PermitSharedChat()==true,inspect,
                role.Write&&(mine?.AssignTasks??all?.AssignTasks??false)&&SharedHost?.PermitSharedChat()==true,
                inspect?helper.Tasks.Where(t=>t.Targets.All(id=>role.Read.Contains(id)&&CatalogContains(id))).Select(t=>t.Status).ToArray():[]));
        }
        return result.ToArray();
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record PeerTalk(string Helper,string Text);
    sealed class PeerReply(Func<Task<IResult>> run):IResult
    {
        public async Task ExecuteAsync(HttpContext c)=>await (await run()).ExecuteAsync(c);
    }
    IResult SharedTalk(HttpContext c,Session session,PeerTalk input)
    {
        var host=SharedHost;
        if(host==null||collaboration==null||string.IsNullOrWhiteSpace(input.Text)||input.Text.Length>512||
           !Observations(session.Role).Any(h=>h.Id==input.Helper&&h.Chat))return Results.StatusCode(403);
        var version=collaboration.ContentVersion;
        bool Check()
        {
            lock(gate)
            {
                Expire();
                return !c.RequestAborted.IsCancellationRequested&&SharedHost==host&&version==collaboration.ContentVersion&&
                    Authenticate(c)==session.Role&&sessions.GetValueOrDefault(session.Id)==session&&
                    Observations(session.Role).Any(h=>h.Id==input.Helper&&h.Chat);
            }
        }
        // Execute outside the project lock: existing host commands lock host first.
        return new PeerReply(async ()=>{
            var reply=await host.SendShared(input.Helper,input.Text,Check);
            if(!Check())return Results.StatusCode(403);
            if(reply==null)return Results.StatusCode(409);
            return Results.Json(new{reply});
        });
    }
}
