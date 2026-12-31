using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class TargetCollaborationProbe
{
    sealed record NodeLocationRequest(string Id,string Field);

    // Navigation rechecks the exact same journal contract as assignment.
    // Never inspect on the sidecar, return source, or store an editor location.
    IResult NodeLocation(Session session, NodeLocationRequest request)
    {
        var role=session.Role;
        if(homeApproval is null||role.Participant||!role.Write||role!=roles[Tokens["writerA"]]||
            string.IsNullOrEmpty(request.Id)||!role.Read.Contains(request.Id)||
            string.IsNullOrEmpty(request.Field)||request.Field.Length>128)
            return Results.StatusCode(403);
        try
        {
            var proof=CaptureWorkerNode(request.Id,request.Field);
            return Results.Json(new { version=proof.Version, assignmentHash=proof.Before.GetProperty("assignmentHash").GetString() });
        }
        catch(InvalidOperationException){return Results.Conflict();}
    }

    // ProjectAI.NodeTask's assignment identity over the exact owned record.
    // Only a planning receipt crosses the process boundary. No draft access,
    // source reader, supporting files, execution grant or adoption token.
    internal WorkerScalarTarget CaptureWorkerNode(string id,string field)
    {
        lock(gate)
        {
            var role=roles[Tokens["writerA"]];
            var target=new RevisionTarget(id,field);
            if(!enrolled||homeApproval is null||journal.IsUncertain||!field.StartsWith("node:",StringComparison.Ordinal)||
                !role.Read.Contains(id)||!journal.Contains(target)||Describe(role,id).Ownership!="local"||
                !descriptors.TryGetValue(target,out var descriptor)||descriptor.Type!=AuthoredSourceTarget.Type||
                !MayWrite(new Session("",role),target)||
                blueprints.FindScope(id) is not {Created:false,ReadOnlyTopology:false,Observed:{BodyTarget:"common"} observed} scope||
                observed.Implementation!=id||!observed.Sources.TryGetValue(field[5..],out var bytes))
                throw new InvalidOperationException("An owned, registered common Blueprint code cell is required");

            var graph=scope.View(journal);
            string key=field[5..];
            var node=BlueprintTree.Nodes(graph).SingleOrDefault(entry=>entry.Key==key)?.Node;
            var record=ObservedBlueprint.ParseObject(bytes);
            if(graph["profile"]?.ToString() is not (FeatureBlueprint.Profile or FeatureBlueprint.NestedProfile)||
                node?["kind"]?.ToString()!="code"||node["implementation"] is null||record.Count!=4||
                !JsonNode.DeepEquals(node,BlueprintTree.Nodes(ObservedBlueprint.ParseObject(observed.GraphBytes)).Single(entry=>entry.Key==key).Node))
                throw new InvalidOperationException("Inspect a current synchronous registered code cell");
            // Re-resolve the selected node's contract against the confirmed
            // graph, never against a projected browser document or source file.
            var implementation=new Parser(observed.ImplementationSource,"<confirmed-implementation>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject{
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,
                ["graph"]=graph.DeepClone(),["featureContracts"]=observed.Contracts(graph),
                ["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget});
            if(definitions["nodes"] is not JsonArray root||
                root.Concat(definitions["nestedNodes"]?.AsArray()??[]).SingleOrDefault(item=>item?["id"]?.ToString()==key)
                    ?["definitionHash"]?.ToString() is not {Length:64} definitionHash||definitionHash!=record["definitionHash"]?.ToString())
                throw new InvalidOperationException("Current node contract cannot be established");
            var saved=journal.Get(target);
            var text=saved.Value.GetString()!;
            var confirmed=text==record["source"]?.ToString()?bytes:DirectNodeSave.ReplaceSource(bytes,text);
            string Hash(string value)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            var assignment=new JsonObject{["schema"]=1,["id"]=id+"/body:common/node:"+key.Replace("/","/node:",StringComparison.Ordinal),
                ["definitionHash"]=definitionHash,["sourceHash"]=Hash(LegacyRead.Decode(confirmed))};
            var intent=node["intent"]?.ToString();
            var plan=new{related=NodeSupport(target).Select(SupportBasis).ToArray(),
                assignment,assignmentHash=Hash(assignment.ToJsonString()),sourceRevision=saved.Version,
                definition=new{id=key,intent=intent is {Length:>0 and <=160}&&!intent.Any(char.IsControl)?intent:key,signature=node["signature"]}};
            return new(id,field,"blueprint-node",saved.Version,journal.Revision,JsonSerializer.SerializeToElement(plan));
        }
    }

    // Assignment is metadata only. Start requires a separate, task-bound
    // consent to the local literal-return recipe, never a general source grant.
    internal WorkerScalarTarget CaptureNodeWork(string id,string field,JsonElement assignment)
    {
        lock(gate)
        {
            var inspected=CaptureWorkerNode(id,field);
            var signature=assignment.GetProperty("definition").GetProperty("signature");
            var before=journal.Get(new(id,field)).Value;
            var expected=inspected.Before;
            // Assignments made before joint Review keep their original
            // cell-only scope, even if a new selection is now available.
            if(!assignment.TryGetProperty("related",out _))
            {
                var legacy=JsonNode.Parse(expected.GetRawText())!.AsObject();
                legacy.Remove("related");
                expected=JsonSerializer.SerializeToElement(legacy);
            }
            if(!JsonElement.DeepEquals(assignment,expected)||signature.GetProperty("return").GetString()!="int"||
                signature.GetProperty("args").GetArrayLength()!=0||!WorkerSourceRecipe.TryNext(before.GetString()!,out _))
                throw new InvalidOperationException("현재 배정과 일치하는 입력 없는 정수 상수 반환 셀만 제안할 수 있습니다");
            return inspected with{Type=AuthoredSourceTarget.Type,Before=before.Clone(),NodePlan=assignment.Clone()};
        }
    }
    bool CurrentWorkerNode(WorkerScalarTarget basis)
    {
        try
        {
            return basis.NodePlan is { } plan&&CaptureNodeWork(basis.Id,basis.Field,plan).Version==basis.Version;
        }
        catch(InvalidOperationException){return false;}
    }

    internal WorkerNodeCheck NodeForVerification(WorkerScalarProposal proposal)
    {
        lock(gate)
        {
            var target=proposal.Delta.Target;
            if(proposal.Status!="awaiting-verification"||target.NodePlan is not { } plan||
                WorkerReceipt(proposal) is not { } receipt||
                receipt.Changes.Skip(1).Any(change=>!journal.Contains(change.Target)||Version(change.Target)!=change.BaseVersion+1||
                    !JsonElement.DeepEquals(journal.Get(change.Target).Value,change.Value))||
                receipt.WorkerOrigin?.HumanSupport is not null&&NodeSupport(new(target.Id,target.Field)) is not [{Required:null}]||
                !JsonElement.DeepEquals(journal.Get(new(target.Id,target.Field)).Value,proposal.Delta.After))
                throw new InvalidOperationException("먼저 배정된 셀의 변경을 검토하고 확정하세요");
            var current=CaptureWorkerNode(target.Id,target.Field);
            var assigned=plan.GetProperty("assignment");
            var confirmed=current.Before.GetProperty("assignment");
            if(current.Version!=target.Version+1||assigned.GetProperty("definitionHash").GetString()!=confirmed.GetProperty("definitionHash").GetString()||
                assigned.GetProperty("id").GetString()!=confirmed.GetProperty("id").GetString())
                throw new InvalidOperationException("검토한 셀의 버전 또는 정의가 변경되었습니다");
            return new(proposal.Task,proposal.Worker,target.Id,target.Field,plan.GetProperty("assignmentHash").GetString()!,
                current.Version,receipt.Revision,current.Revision,confirmed.GetProperty("definitionHash").GetString()!,
                confirmed.GetProperty("sourceHash").GetString()!);
        }
    }
}

// Private Home Build evidence. The selected node is compiled even if a
// different implementation would win ordinary project target selection.
internal sealed record WorkerNodeCheck(string Task,string Worker,string Id,string Field,string AssignmentHash,
    long Version,long ConfirmedRevision,long BuildRevision,string DefinitionHash,string SourceHash)
{
    internal object Evidence(JsonNode report)
    {
        string node=Field[5..];
        string Digest(string name)=>report[name]?.GetValue<string>() is {Length:64} hash&&hash.All(char.IsAsciiHexDigit)?
            hash:throw new InvalidDataException("Missing node compiler digest");
        if(report["state"]?.ToString()!="node-compiled"||report["mode"]?.ToString()!="independent-node"||
            report["compiled"]?.GetValue<bool>()!=true||report["executed"]?.GetValue<bool>()!=false||
            report["target"]?.ToString()!="portable"||report["bodyTarget"]?.ToString()!="common"||
            report["implementation"]?.ToString()!=Id||report["node"]?.ToString()!=node||
            report["definitionHash"]?.ToString()!=DefinitionHash||report["compilerIdentity"] is null||
            report["sourceMap"]?.AsArray().SingleOrDefault(m=>m?["node"]?.ToString()==node)?["sourceSha256"]?.ToString()!=SourceHash)
            throw new InvalidDataException("Independent compiler receipt differs from confirmed node");
        return new{check=this,mode="independent-node",executed=false,compilerIdentity=report["compilerIdentity"],
            artifactKey=Digest("artifactKey"),assemblySha256=Digest("assemblySha256"),referenceSha256=Digest("referenceSha256")};
    }
}
