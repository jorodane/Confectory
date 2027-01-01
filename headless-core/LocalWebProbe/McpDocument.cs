using System.Text.Json.Serialization;

internal sealed partial class TargetCollaborationProbe
{
    // The same visibility check governs inspection and document navigation.
    bool McpDocumentVisible(Role role,string id)=>
        role.Read.Contains(id)&&CatalogContains(id)&&semantic?.Retired(id)!=true;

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
