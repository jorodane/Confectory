using Confectory.Headless.Legacy;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// A typed transform of a call result or a local initial value. No source
// range, receiver, path, provider or statement can be supplied by a client.
internal sealed partial class FunctionCreation
{
    Dictionary<string,Import> entryImports=new(StringComparer.Ordinal);
    internal RevisionTarget EntryBody=>new(Anchor,"body:common");
    internal sealed record CallSite(string Id,string? Function,string? Alias,string? Scope,string Type,string State,
        int Line,int Offset,string Call)
    {
        public string Kind=>Function==null?"initial-value":"call-result";
        internal string Wrap(string name)=>"calls."+name+".Invoke("+Call+")";
    }

    internal IEnumerable<CallSite> GameSites(RevisionValue current)
    {
        if(current.Value.ValueKind!=JsonValueKind.String)return [];
        string text=current.Value.GetString()!;
        var tree=SyntaxFactory.ParseStatement("{\n"+text+"\n}",consumeFullText:true);
        if(tree.ContainsDiagnostics||tree.ContainsDirectives)return [];
        var sites=new List<CallSite>();
        string hash=WorkerSourceRecipe.Hash(text);
        foreach(var a in tree.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if(a.Kind()!=SyntaxKind.SimpleAssignmentExpression||a.Parent is not ExpressionStatementSyntax||
               a.Left is not IdentifierNameSyntax state||
               a.Right is not InvocationExpressionSyntax {Expression:MemberAccessExpressionSyntax
                   {Name.Identifier.Text:"Invoke",Expression:MemberAccessExpressionSyntax
                   {Expression:IdentifierNameSyntax {Identifier.Text:"calls"},Name:IdentifierNameSyntax alias}}} call||
               !entryImports.TryGetValue(alias.Identifier.Text,out var import)||
               import.Signature.Return is not ("int" or "bool")||
               import.Signature.Args is not [{Mode:null} arg]||arg.Type!=import.Signature.Return||
               call.ArgumentList.Arguments is not [{Expression:IdentifierNameSyntax value}]||
               state.Identifier.Text!=value.Identifier.Text||state.Identifier.Text.Length>64||
               call.ToString()!="calls."+alias.Identifier.Text+".Invoke("+value.Identifier.Text+")")continue;
            int offset=call.SpanStart-2;
            string id=WorkerSourceRecipe.Hash($"{Anchor}|{current.Version}|{hash}|{offset}|{import.Id}|{import.Scope}");
            sites.Add(new(id,import.Id,alias.Identifier.Text,import.Scope,arg.Type,value.Identifier.Text,
                call.GetLocation().GetLineSpan().StartLinePosition.Line,offset,call.ToString()));
            if(sites.Count==32)break;
        }
        // New projects may not import anything yet. A single, explicit,
        // non-const local declaration in the entry block is an unambiguous
        // first call. Do not infer var, fields, arbitrary expressions or return codes.
        if(tree is BlockSyntax block)
        foreach(var local in block.Statements.OfType<LocalDeclarationStatementSyntax>())
        {
            if(sites.Count==32)break;
            if(local.Modifiers.Count!=0||local.UsingKeyword.RawKind!=0||local.AttributeLists.Count!=0||
               local.Declaration.Type is not PredefinedTypeSyntax type||
               local.Declaration.Variables is not [{Initializer.Value:LiteralExpressionSyntax literal} variable]||
               variable.Identifier.Text.Length>64)continue;
            string kind=type.Keyword.Text;
            if(!(kind=="int"&&literal.Token.Value is int&&literal.Token.Text.All(char.IsAsciiDigit)||
                 kind=="bool"&&literal.Token.Value is bool))continue;
            int offset=literal.SpanStart-2;
            var id=WorkerSourceRecipe.Hash($"{Anchor}|{current.Version}|{hash}|{offset}|local|{kind}");
            sites.Add(new(id,null,null,null,kind,variable.Identifier.Text,
                literal.GetLocation().GetLineSpan().StartLinePosition.Line,offset,literal.Token.Text));
        }
        return sites;
    }

    internal RevisionChange[]? GamePlan(RevisionTarget marker,JsonElement value,Func<RevisionTarget,bool> contains,
        RevisionValue entry,CallSite site)
    {
        if(MarkerName(marker) is not {} name||Marker(name)!=marker||
           Plan(marker,value,contains) is not {Length:4} plan||
           Read(ContractTarget(name).ObjectId,value) is not {} def||
           def.Signature.Args is not [{Mode:null} arg]||arg.Type!=site.Type||def.Signature.Return!=site.Type||
           arg.Name=="calls"||!McpFunctionExpression.Accepts(def.Signature,def.Text))return null;
        var prior=entry.Value.GetString()!;
        var next=prior.Remove(site.Offset,site.Call.Length).Insert(site.Offset,site.Wrap(name));
        return AuthoredSourceTarget.Valid(next)?[..plan,new(EntryBody,entry.Version,JsonSerializer.SerializeToElement(next))]:null;
    }

    // Replay derives the fifth change, too. Never accept a worker-provided entry body.
    internal bool ValidGameCreation(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(Adoption(commit,state))return true;
        if(IsRewire(commit.Changes[0].Target))return ExactRewire(commit,state);
        if(commit.Changes is [var body]&&commit.WorkerOrigin is {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null})
            return ExpressionChange(body,t=>state.GetValueOrDefault(t));
        if(commit.Changes is [var supplier,_,_]&&commit.WorkerOrigin is {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}&&
            IsUnboundMarker(supplier.Target)&&Shape(supplier.Value,"reference")&&
            Plan(supplier.Target,supplier.Value,state.ContainsKey) is {Length:3} receipt)
            return receipt.Zip(commit.Changes).All(p=>p.First.Target==p.Second.Target&&p.Second.BaseVersion==0&&JsonElement.DeepEquals(p.First.Value,p.Second.Value));
        if(commit.Changes.Length==5&&commit.WorkerOrigin is {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}&&
           WidgetFunctionPlan(commit.Changes[0].Target,commit.Changes[0].Value,state.ContainsKey) is {Length:5} chain)
            return chain.Zip(commit.Changes).All(p=>p.First.Target==p.Second.Target&&p.Second.BaseVersion==0&&JsonElement.DeepEquals(p.First.Value,p.Second.Value));
        if(commit.Changes.Length==4&&commit.WorkerOrigin is {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}&&
            WidgetFunctionPlan(commit.Changes[0].Target,commit.Changes[0].Value,state.ContainsKey) is {Length:4} declared)
            return declared.Zip(commit.Changes).All(p=>p.First.Target==p.Second.Target&&p.Second.BaseVersion==0&&JsonElement.DeepEquals(p.First.Value,p.Second.Value));
        if(commit.Changes.Length>=9)return ValidPanel(commit,state);
        if(commit.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}||
           commit.Changes is not [var marker,_,_,_,var edit]||edit.Target!=EntryBody||
           MarkerName(marker.Target)==null||!state.TryGetValue(EntryBody,out var entry))return false;
        return GameSites(entry).Any(site=>GamePlan(marker.Target,marker.Value,state.ContainsKey,entry,site) is {} exact&&
            exact.Zip(commit.Changes).All(p=>p.First.Target==p.Second.Target&&p.First.BaseVersion==p.Second.BaseVersion&&
                JsonElement.DeepEquals(p.First.Value,p.Second.Value)));
    }

    // A private tool may reuse this ProjectPack self-provider only while
    // the exact reviewed implementation and contract remain in force.
    // Only confirmed project functions already indexed for this family of Actions.
    // Resolve the same provider and journal receipt the isolated runner will see.
    internal IEnumerable<(string Id,string Body)> ActionCandidates(string? only)
    {
        if(only!=null){
            if(TryExpression(only,out var one))yield return (only,BodyTarget(one.Name).ObjectId);
            yield break;
        }
        foreach(var row in widgetFunctions.Concat(arrayFunctions))
            yield return (row.Key,BodyTarget(row.Value.Name).ObjectId);
    }
    // Use the same dependency walk as the editor, including local calls,
    // module dispatch and reference suppliers. Do not use the last worker on
    // each dependency as a clock: owner saves and Undo have no worker ID.
    internal string? GraphContract(RevisionJournal journal,string root,long approval,string? target=null,Func<string,string>? packSource=null)
    {
        if(journal.IsUncertain||approval<1||approval>journal.Revision||!composed.ContainsKey(root))return null;
        var slots=new HashSet<RevisionTarget>();
        bool Track(RevisionTarget t){slots.Add(t);return true;}
        if(Dependencies(root,Track) is not {} dependencies)return null;
        var providers=new List<object>();
        foreach(var id in dependencies.Append(root)){
            if(packCalls.TryGetValue(id,out var pack)){
                if(target!=null){
                    if(!pack.Targets.TryGetValue(target,out var body))return null;
                    if(packSource!=null)providers.Add(packSource(PackPaths.Namespace(id)));
                    providers.Add(new{id,pack.Version,pack.Implementation,body,signature=pack.Signature.Format(),pack.Frame});
                }
                continue;
            }
            // Include the whole implementation, not just the graph topology.
            // Source cells and specializations can change independently.
            string name=id.Split("::").Last();
            if(Qualified(name)!=id)return null;
            Track(ContractTarget(name));
            Track(ImportTarget(name));
            foreach(var slot in journal.Targets(BodyTarget(name).ObjectId))Track(slot);
        }
        if(slots.Any(t=>journal.LastWriteRevision(t)>approval))return null;
        if(target==null)return root;
        if(packSource!=null){
            // Only rebase typed call identities. Code, literal values, receiver
            // scopes and foreign providers must never undergo text replacement.
            string prefix=PackPaths.Namespace(root)+"::";
            string Local(string id)=>id.StartsWith(prefix,StringComparison.Ordinal)?"$project::"+id[prefix.Length..]:id;
            var canonical=new Dictionary<RevisionTarget,string>();
            foreach(string id in dependencies.Append(root).Where(widgetFunctions.ContainsKey)){
                var fn=widgetFunctions[id];
                var import=ImportTarget(fn.Name);
                if(journal.Contains(import)&&journal.Get(import).Value.GetString()==ImportText(fn.Name,fn.Signature))
                    canonical[import]=Local(id)+" "+fn.Signature.Format();
                if(!composed.TryGetValue(id,out var calls))continue;
                // Contract hashes in the lowered graph include its namespace.
                // Use the recipe only if it regenerates the exact accepted graph.
                var slot=GraphTarget(fn.Name);
                if(Replacement(id,calls) is not {} definition||!journal.Contains(slot)||
                   Blueprint(fn.Name,definition).Graph.ToJsonString()!=journal.Get(slot).Value.GetString())return null;
                var rows=System.Text.Json.Nodes.JsonNode.Parse(calls.GetRawText())!.AsArray();
                void MapCalls(System.Text.Json.Nodes.JsonArray list){
                    foreach(var row in list)
                        if(row?["id"]?.GetValue<string>() is {} call&&widgetFunctions.ContainsKey(call))row["id"]=Local(call);
                }
                MapCalls(rows);
                if(rows[0]?["localFunctions"] is System.Text.Json.Nodes.JsonArray locals)
                    foreach(var def in locals)if(def?["calls"] is System.Text.Json.Nodes.JsonArray nested)MapCalls(nested);
                canonical[slot]=rows.ToJsonString();
            }
            var sources=slots.OrderBy(t=>Local(t.ObjectId),StringComparer.Ordinal).ThenBy(t=>t.FieldId,StringComparer.Ordinal)
                .Select(t=>new{id=Local(t.ObjectId),t.FieldId,content=canonical.TryGetValue(t,out string? value)?value:
                    journal.Contains(t)?JsonSerializer.Serialize(journal.Get(t).Value):null});
            return WorkerSourceRecipe.Hash(JsonSerializer.Serialize(new{root=Local(root),target,providers,sources}));
        }
        // Only a digest of the confirmed contract is included in a View.
        // The project baseline is pinned separately by the existing tool proof.
        return WorkerSourceRecipe.Hash(JsonSerializer.Serialize(new{root,target,providers,
            versions=slots.OrderBy(t=>t.ObjectId,StringComparer.Ordinal).ThenBy(t=>t.FieldId,StringComparer.Ordinal)
                .Select(t=>new{t.ObjectId,t.FieldId,revision=journal.LastWriteRevision(t)})}));
    }

    internal NativeContextAction? GameAction(RevisionJournal journal,string function,string worker)
    {
        // The receipt establishes the exact creation or rewire. Revalidate
        // its closure when unrelated confirmed changes have accumulated.
        if(journal.FindWorker(worker) is {WorkerOrigin.Helper:"local-mcp",Changes:var bundle,Revision:var approved}&&
           widgetFunctions.TryGetValue(function,out var fn)&&
           IsRewire(new(function,Rewire))&&fn.Signature.Return is "int" or "bool"&&
           fn.Signature.Args.All(x=>(x.Mode==null||x.IsOut)&&(x.Type is "int" or "bool"||x.Mode==null&&ValueArrayContract.Supports(x.Type))))
        {
            var outputs=fn.Signature.Args.Where(p=>p.IsOut).ToArray();
            var graph=GraphTarget(fn.Name);
            bool created=outputs.Length>0&&bundle.Select(c=>c.Target).SequenceEqual(new[]{
                Marker(fn.Name,true),ContractTarget(fn.Name),graph,NodeTarget(fn.Name),ImportTarget(fn.Name)})&&
                bundle.All(c=>c.BaseVersion==0&&journal.Contains(c.Target)&&
                    JsonElement.DeepEquals(journal.Get(c.Target).Value,c.Value));
            bool edited=bundle is [var command,var change]&&command.Target==new RevisionTarget(function,Rewire)&&
                change.Target==graph&&JsonElement.DeepEquals(journal.Get(graph).Value,change.Value);
            if((created||edited)&&journal.LastWriteRevision(graph)==approved&&
               (approved==journal.Revision||GraphContract(journal,function,approved)!=null)){
                var inputs=fn.Signature.Args.Where(p=>!p.IsOut).ToArray();
                return new(function,fn.Name,function,graph.ObjectId,fn.Signature.Format(),inputs,
                    fn.Signature.Return,true,null,inputs.Select(a=>ContextValueContract.ProjectInput(a.Type)).ToArray())
                    {Outputs=outputs,FrameMode=frameFunctions.GetValueOrDefault(function)?.Frame?.Mode};
            }
        }
        // Exact reviewed project expression, including a body-only revision.
        if(journal.FindWorker(worker) is {WorkerOrigin.Helper:"local-mcp",Changes:var rows}&&
           TryExpression(function,out var direct)&&!ArrayReturn(direct.Signature)&&(rows.Length is 1 or 4||
            PublishedGraphs(rows)&&rows.Skip(4).All(c=>journal.Contains(c.Target)&&journal.Get(c.Target).Version==c.BaseVersion+1&&
                JsonElement.DeepEquals(journal.Get(c.Target).Value,c.Value))||
            rows.Length>4&&rows.Skip(4).All(e=>e.Target.FieldId=="Action"&&StringAt(e.Value,"$ref")==function&&
                journal.Contains(e.Target)&&journal.Get(e.Target).Version==e.BaseVersion+1&&JsonElement.DeepEquals(journal.Get(e.Target).Value,e.Value)))){

            var field=BodyTarget(direct.Name);
            var change=rows.Length==1?rows[0]:rows[2];
            if(change.Target!=field||ExpressionContract(field,t=>journal.Contains(t)?journal.Get(t):null) is not {} sig||
               journal.Get(field).Version!=change.BaseVersion+1||!JsonElement.DeepEquals(journal.Get(field).Value,change.Value)||
               rows.Length>=4&&!rows.Take(4).Select(x=>x.Target).SequenceEqual(new[]{Marker(direct.Name),ContractTarget(direct.Name),field,ImportTarget(direct.Name)}))
                return null;
            var inputs=sig.Args.Where(p=>!p.IsOut).ToArray();
            return new(function,direct.Name,function,field.ObjectId,sig.Format(),inputs,sig.Return,true,null,
                inputs.Select(a=>ContextValueContract.ProjectInput(a.Type)).ToArray()){Outputs=sig.Args.Where(p=>p.IsOut).ToArray()};
        }
        if(journal.FindWorker(worker) is not {WorkerOrigin.Helper:"local-mcp",Changes:var changes}||
           changes.Length is not (4 or 5 or >=9)||
           (changes.Length!=4&&changes[^1].Target!=EntryBody&&changes[4].Target.FieldId!=BindingMarker))return null;
        int at=changes[^1].Target==EntryBody&&changes.Length>=9&&changes[5].Target.ObjectId==function?4:0;
        if(changes[at..(at+4)] is not [var marker,var spec,var impl,var import]||MarkerName(marker.Target) is not {} name||marker.Target!=Marker(name)||
           spec.Target!=ContractTarget(name)||function!=spec.Target.ObjectId||impl.Target!=BodyTarget(name)||
           import.Target!=ImportTarget(name)||Read(function,marker.Value) is not {} def||
           !McpFunctionExpression.Accepts(def.Signature,def.Text)||
           changes.Length==4&&(def.Signature.Return is not ("int" or "bool")||
               def.Signature.Args.Any(p=>p.Mode!=null||p.Type is not ("int" or "bool")))||
           new[]{marker,spec,impl,import}.Any(c=>!journal.Contains(c.Target)||journal.Get(c.Target).Version!=1||
               !JsonElement.DeepEquals(journal.Get(c.Target).Value,c.Value)))return null;
        return new(function,name,function,impl.Target.ObjectId,def.Signature.Format(),def.Signature.Args.ToArray(),
            def.Signature.Return,true,null,def.Signature.Args.Select(a=>ContextValueContract.Shape(a.Type,[])).ToArray());
    }
}

internal sealed partial class TargetCollaborationProbe
{
    FunctionCreation.CallSite[] GameSites(Role role)
    {
        if(functions is null||!MenuOwner(role)||!McpTargetVisible(role,functions.EntryBody)||
           !MayWrite(new Session("",role),functions.EntryBody)||Basis(functions.EntryBody).Length!=0||
           Affected(functions.EntryBody).Length!=0||
           targetBodies?.Slots(functions.Anchor,journal).Any(s=>journal.Contains(s.Target))==true)return [];
        return functions.GameSites(journal.Get(functions.EntryBody)).ToArray();
    }
    object? GameSpec(Role role)=>GameSites(role) is {Length:>0} sites?
        new{entry=functions!.Anchor,version=Version(functions.EntryBody),sites,
            name="[A-Z][a-z0-9]{0,31}",input="[a-z][A-Za-z0-9_]{0,31}",
            rule="The selected site wraps one confirmed call result or typed local initial value. One int or bool input and same result type as site. Return expression only, max 512 characters: input, decimal integers, true, false, (), + - * < <= > >= == != ! && || ?:."}:null;
    internal WorkerScalarProposal McpGameFunction(string name,string site,string input,string type,string expression,long revision)
    {
        lock(gate)
        {
            if(functions is null||!McpName(name)||type is not ("int" or "bool")||expression.Any(char.IsControl))
                throw new InvalidOperationException("A typed local game function is required");
            return CaptureNativeMcp("game-function",functions.Marker(name),
                JsonSerializer.SerializeToElement(new{parameters=new[]{new{name=input,type}},returns=type,source="return "+expression+";"}),revision,site);
        }
    }
    NativeContextAction? CurrentGameAction(string function,string worker)
    {
        var role=McpRole();
        return functions?.GameAction(journal,function,worker) is {} action&&ActiveEntry(role,function)&&ActiveEntry(role,action.Provider)&&
            (!functions.IsRewire(new(function,FunctionCreation.Rewire))||functions.CanUseFunction(function,t=>McpTargetVisible(role,t)))&&
            targetBodies?.Slots(action.Provider,journal).Any(s=>journal.Contains(s.Target))!=true?action:null;
    }
}
