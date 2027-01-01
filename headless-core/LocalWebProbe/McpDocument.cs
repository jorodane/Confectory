using System.Text.Json.Serialization;

internal sealed partial class TargetCollaborationProbe
{
    // The same visibility check governs inspection and document navigation.
    bool McpDocumentVisible(Role role,string id)=>
        role.Read.Contains(id)&&CatalogContains(id)&&semantic?.Retired(id)!=true;

    // An owner can follow a pending change to its existing document. A group
    // loses all locations as soon as any one of its targets stops matching.
    internal bool HasDocumentLocations(WorkerScalarProposal proposal)
    {
        lock(gate){
            if(!McpAvailable||journal.IsUncertain||!proposal.ExternalMcp||proposal.Native!=null||
               proposal.Media!=null||proposal.Results!=null||proposal.OutputSources!=null)return false;
            var role=McpRole();
            return proposal.Deltas.All(d=>McpDocumentVisible(role,d.Target.Id)&&
                McpTargetVisible(role,new(d.Target.Id,d.Target.Field)))&&CurrentWorker(proposal);
        }
    }

    internal long DocumentRevision(string id)
    {
        lock(gate){
            if(!McpDocumentVisible(McpRole(),id))throw new InvalidOperationException("Target unavailable");
            return journal.Revision;
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    // One transient navigation per foreground Home. No queued work, UI state,
    // selection, field values or window IDs are shared with the MCP client.
    sealed record DocumentVisit(string Client,string ObjectId,long Revision)
    {
        public readonly string Ticket=Guid.NewGuid().ToString("N");
        public readonly TaskCompletionSource<bool> Done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Claimed;
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record VisitResponse(string Id,string Ticket,bool? Opened);

    DocumentVisit RequestVisit(Scope grant,string client,string id)
    {
        if(!grant.AllowActions||grant.Channel!=null||grant.Visit!=null)throw new McpRefusal("operation_refused");
        return grant.Visit=new(client,id,grant.State.DocumentRevision(id));
    }

    async Task<object> WaitForVisit(DocumentVisit visit,CancellationToken token)
    {
        try{
            if(!await visit.Done.Task.WaitAsync(TimeSpan.FromSeconds(8),token))throw new McpRefusal("operation_refused");
            return new{opened=true,visit.ObjectId};
        }catch(TimeoutException){throw new McpRefusal("operation_refused");}
        finally{lock(gate){if(scope?.Visit==visit)scope.Visit=null;}}
    }

    // Only serialized to the local Home. No proposal contents, client
    // identifiers, chat, tool output or review capability enter the editor.
    object? OwnerLocations(Scope? current)
    {
        if(current is not {ReadOnly:false,Channel:null}||current.Proposals.Count==0)return null;
        var rows=current.Proposals.Values
            .Where(p=>!current.Rejected.Contains(p.Task)&&current.State.HasDocumentLocations(p))
            .SelectMany(p=>p.Deltas.Select(d=>new{assignment=p.Task,d.Target.Id,d.Target.Field,d.Target.Version}))
            .ToArray();
        return rows.Length==0?null:new{scopeVersion,expiresAt=current.Expires.ToUnixTimeMilliseconds(),rows};
    }

    internal object? PendingLocations(string id,TargetCollaborationProbe state)
    {
        lock(gate){
            Expire();
            return scope?.Project==id&&scope.State==state?OwnerLocations(scope):null;
        }
    }

    internal object? PendingVisit(string id,TargetCollaborationProbe state)
    {
        if(scope?.Visit==null)return null;
        lock(gate){
            Expire();
            if(scope is not {Visit:{Claimed:false} v} current||current.Project!=id||
               current.State!=state||v.Done.Task.IsCompleted)return null;
            return new{v.Ticket,v.ObjectId,v.Revision,scopeVersion};
        }
    }

    internal object AnswerVisit(VisitResponse reply,TargetCollaborationProbe state)
    {
        lock(gate){
            Expire();
            if(scope is not {Visit:{} v,Channel:null,AllowActions:true} current||current.Project!=reply.Id||
               current.State!=state||v.Ticket!=reply.Ticket||v.Done.Task.IsCompleted)
                throw new InvalidOperationException("Expired visit");
            if(reply.Opened==false)return v.Done.TrySetResult(false);
            if(v.Claimed!=(reply.Opened==true)||state.DocumentRevision(v.ObjectId)!=v.Revision)
                throw new InvalidOperationException("Document changed");
            if(v.Claimed)return v.Done.TrySetResult(true);
            return v.Claimed=true;
        }
    }
}
