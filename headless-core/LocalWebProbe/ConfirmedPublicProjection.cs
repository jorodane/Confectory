using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Source-free derived projection. No source IO or parser work in Observe:
// the accepted journal delta is the only input after admission.
internal sealed class ConfirmedPublicProjection : IDisposable
{
    internal sealed record Input(string Function,string Implementation,string Variant,string Contract,string Provider,
        string Body,long Version,long Revision);
    internal sealed record Key(string Function,string Implementation,string Variant);
    internal sealed record Request(string Id,string? Implementation=null,string? Variant=null);
    internal sealed record Help(string Origin,string Name,string Text,string? Tag=null,string? Parameter=null);
    sealed record PublicMetadata(string Id,string Kind,string Description,Help[] Help,string[] Tags,bool DirectOnly);
    readonly Dictionary<string,PublicMetadata> metadata=new(StringComparer.Ordinal);
    readonly HashSet<string> externalMetadata=new(StringComparer.Ordinal);
    bool externalMetadataChanged;
    readonly Dictionary<Key,Input> inputs=[];
    readonly Dictionary<RevisionTarget,Key> bodyTargets=[];
    readonly Dictionary<RevisionTarget,HashSet<string>> publicCalls=[];
    readonly Dictionary<string,HashSet<Key>> declarationTargets=new(StringComparer.Ordinal);
    readonly HashSet<Key> pending=[];
    readonly HashSet<Key> mockAuthoring=[];
    readonly Dictionary<Key,McpFunctionExpression> expressions=[];
    internal McpFunctionExpression? Expression(RevisionTarget target)=>
        bodyTargets.TryGetValue(target,out var key)&&!unsupported.Contains(key)&&expressions.TryGetValue(key,out var rule)&&
        rule.Accepts(inputs[key].Body)?rule:null;
    readonly Dictionary<Key,JsonElement> workerArtifacts=[];
    readonly HashSet<Key> unsupported=[];
    readonly TargetJournalDirectory directory;
    readonly string identity;
    FileStream? file;
    RevisionJournal? store;
    bool blocked;
    const string Name="projection.journal";
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);

    ConfirmedPublicProjection(TargetJournalDirectory directory,string identity)
    {this.directory=directory;this.identity=identity+":public-projection-v1";}
    static string Hash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    static IEnumerable<Help> DescribeHelp(Element declaration)
    {
        foreach(var (name,value) in declaration.Values.Where(pair=>pair.Key.StartsWith("editorHelp",StringComparison.Ordinal)||pair.Key.StartsWith("editorTag",StringComparison.Ordinal)))
        {
            if(value.Value.ValueKind!=JsonValueKind.String||value.Value.GetString() is not {Length:<=4096} text)continue;
            if(!text.TrimStart().StartsWith('<')){yield return new(value.Origin,name,text);continue;}
            // XML is metadata text, not executable markup. External entities,
            // DTD and external resources are never enabled.
            XElement[]? nodes=null;
            try
            {
                using var reader=XmlReader.Create(new StringReader("<help>"+text+"</help>"),new XmlReaderSettings{
                    DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8192});
                nodes=XElement.Load(reader).Elements().Take(32).ToArray();
            }
            catch(XmlException){}
            if(nodes is null){yield return new(value.Origin,name,"Invalid XML help; no markup rendered");continue;}
            foreach(var node in nodes)
                yield return new(value.Origin,name,node.Value,node.Name.LocalName,node.Attribute("name")?.Value);
        }
    }
    internal static ConfirmedPublicProjection? Admit(ReconstructionInputs? baseline,Dictionary<RevisionTarget,TargetProjectField> fields,
        TargetJournalDirectory directory,string identity)
    {
        if(baseline?.Selection is not { } selection||!ObjectCreationSpec.Integrated(selection.ObjectSchema))return null;
        var result=new ConfirmedPublicProjection(directory,identity);
        var declarations=new Dictionary<string,(Element Element,string Text,bool Local)>(StringComparer.Ordinal);
        foreach(var (manifest,path) in baseline.CatalogManifests())
            foreach(var locator in manifest.Elements.Values.Where(locator=>locator.Kind is "function" or "schema" or "implementation"))
            {
                var element=baseline.CatalogDeclaration(path,locator);
                if(element.Kind is not ("function" or "schema" or "implementation"))continue;
                // The admitted locator is already verified by CatalogDeclaration.
                string text=LegacyRead.Decode(baseline.Files[element.Loc.File]);
                declarations[element.Id]=(element,text,manifest.Kind=="project");
                if(element.Kind is "function" or "schema")
                {
                    var tags=element.Values.TryGetValue("editorTags",out var tag)&&tag.Value.ValueKind==JsonValueKind.String?
                        (tag.Value.GetString()??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Take(32).ToArray():[];
                    if(manifest.Kind!="project")result.externalMetadata.Add(element.Id);
                    result.metadata[element.Id]=new(element.Id,element.Kind,element.Description.Length<=4096?element.Description:"Description exceeds public help bound",DescribeHelp(element).Take(32).ToArray(),tags,true);
                }
            }
        foreach(var (provider,text,local) in declarations.Values)
        {
            if(!local||provider.Kind!="implementation"||provider.Parent is not null||provider.Function is null||
                !declarations.TryGetValue(provider.Function,out var feature)||feature.Element.Parent is not null||
                feature.Element.Signature is not { } contract||!contract.Matches(provider.Signature))continue;
            foreach(var (variant,body) in provider.Bodies)
            {
                var target=new RevisionTarget(provider.Id,"body:"+variant);
                if(body.SourceKind!="csharp"||!fields.TryGetValue(target,out var field)||field.Type!=AuthoredSourceTarget.Type)continue;
                var key=new Key(feature.Element.Id,provider.Id,variant);
                result.inputs.Add(key,new(key.Function,key.Implementation,key.Variant,feature.Text,text,field.Value.GetString()!,1,0));
                result.bodyTargets.Add(target,key);
                if(contract.Args.Count==0&&contract.Return=="int")result.mockAuthoring.Add(key);
                if(feature.Local&&variant=="common"&&provider.Bodies.Count==1&&provider.Imports.Count==0&&
                    provider.Options.Count==0&&feature.Element.Options.Count==0&&
                    feature.Element.Provides.GetValueOrDefault(key.Function)?.Id==key.Implementation&&
                    contract.Args.Count is >=1 and <=8&&contract.Return is "int" or "bool"&&
                    contract.Args.All(a=>a.Mode is null&&a.Type is "int" or "bool")&&
                    contract.Args.SequenceEqual(provider.Signature!.Args)&&
                    contract.Args.DistinctBy(a=>a.Name).Count()==contract.Args.Count)
                    result.expressions.Add(key,new(new(key.Function,key.Implementation,key.Variant,Hash(feature.Text),Hash(text)),contract));
                result.publicCalls.Add(target,provider.Imports.Values.Select(import=>import.Id).ToHashSet(StringComparer.Ordinal));
                foreach(string declaration in new[]{key.Function,key.Implementation})
                {
                    if(!result.declarationTargets.TryGetValue(declaration,out var indexed))result.declarationTargets.Add(declaration,indexed=[]);
                    indexed.Add(key);
                }
            }
        }
        result.OpenExisting();
        return result;
    }
    static bool Only(JsonElement item,params string[] names)=>item.ValueKind==JsonValueKind.Object&&
        item.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(names.Order(StringComparer.Ordinal));
    static bool Text(JsonElement item,string expected)=>item.ValueKind==JsonValueKind.String&&item.GetString()==expected;
    static bool Hex(JsonElement item,int length)=>item.ValueKind==JsonValueKind.String&&item.GetString() is { } value&&
        value.Length==length&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static readonly HashSet<string> Kinds=new(["unavailable","branch","else","finally","switch","case","lambda","local-function","loop","try","catch","throw","return","await","call","assignment","declaration","block","statement"],StringComparer.Ordinal);
    static readonly HashSet<string> Labels=new(["conditional branch","alternative branch","sequence","iteration","return","explicit exception","exception region",
        "exception handler","finalization","call","assignment; destination/alias effects unverified","local declaration","asynchronous suspension","deferred callable","syntax operation","analysis limit reached","Malformed selected body"],StringComparer.Ordinal);
    static readonly string[] Unknowns=["callee effects and dynamic dispatch","alias/data flow","termination and determinism","concurrency and cancellation correctness","pre/postcondition satisfaction"];
    bool ValidArtifact(RevisionTarget target,JsonElement value)
    {
        if(!bodyTargets.TryGetValue(target,out var key)||value.ValueKind!=JsonValueKind.Object||value.GetRawText().Length>240000||
            !Only(value,"function","implementation","variant","sourceVersion","sourceRevision","bodyHash","contractHash","implementationHash","status","claims","unknowns","diagnosticCodes","tree","truncated"))return false;
        if(!Text(value.GetProperty("function"),key.Function)||!Text(value.GetProperty("implementation"),key.Implementation)||!Text(value.GetProperty("variant"),key.Variant)||
            !value.GetProperty("sourceVersion").TryGetInt64(out long v)||v<=0||!value.GetProperty("sourceRevision").TryGetInt64(out long r)||r<0||
            !Hex(value.GetProperty("bodyHash"),64)||!Hex(value.GetProperty("contractHash"),64)||!Hex(value.GetProperty("implementationHash"),64)||
            !(Text(value.GetProperty("status"),"syntax-projected")||Text(value.GetProperty("status"),"invalid-syntax"))||
            value.GetProperty("truncated").ValueKind is not (JsonValueKind.True or JsonValueKind.False))return false;
        var claims=value.GetProperty("claims");var unknown=value.GetProperty("unknowns");var codes=value.GetProperty("diagnosticCodes");
        if(!Only(claims,"level","semanticReview","behaviorValidated")||!Text(claims.GetProperty("level"),"syntactic-outline")||
            !Text(claims.GetProperty("semanticReview"),"not-performed")||claims.GetProperty("behaviorValidated").ValueKind!=JsonValueKind.False||
            unknown.ValueKind!=JsonValueKind.Array||unknown.GetArrayLength()!=Unknowns.Length||!unknown.EnumerateArray().Zip(Unknowns).All(pair=>Text(pair.First,pair.Second))||
            codes.ValueKind!=JsonValueKind.Array||codes.GetArrayLength()>32||codes.EnumerateArray().Any(code=>code.ValueKind!=JsonValueKind.String||
                code.GetString() is not {Length:>=6 and <=10} text||!text.StartsWith("CS",StringComparison.Ordinal)||!text[2..].All(char.IsAsciiDigit)))return false;
        int remaining=192;
        bool Tree(JsonElement node,int depth)
        {
            if(--remaining<0||depth>8||!Only(node,"kind","label","callee","nodeID","certainty","children")||!Hex(node.GetProperty("nodeID"),24)||
                !Text(node.GetProperty("certainty"),"syntax only; behavior unverified"))return false;
            var kind=node.GetProperty("kind");var label=node.GetProperty("label");var callee=node.GetProperty("callee");var children=node.GetProperty("children");
            if(kind.ValueKind!=JsonValueKind.String||!Kinds.Contains(kind.GetString()!)||label.ValueKind!=JsonValueKind.String||
                children.ValueKind!=JsonValueKind.Array)return false;
            if(callee.ValueKind==JsonValueKind.Null){if(!Labels.Contains(label.GetString()!))return false;}
            else if(callee.ValueKind!=JsonValueKind.String||!publicCalls[target].Contains(callee.GetString()!)||!Text(label,"public call "+callee.GetString()))return false;
            return children.EnumerateArray().All(child=>Tree(child,depth+1));
        }
        return Tree(value.GetProperty("tree"),0);
    }
    void OpenExisting()
    {
        try{if(directory.JournalExists(Name))Open(false);}
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException){file?.Dispose();file=null;store=null;blocked=true;}
    }
    void Open(bool create)
    {
        file=directory.OpenJournal(create,Name);
        try
        {
            store=new RevisionJournal(file,create,identity,new Dictionary<RevisionTarget,RevisionValue>(),ValidArtifact,
                ()=>directory.VerifyJournal(file,Name),createTarget:ValidArtifact);
            if(create)directory.CompleteInitialization();
        }
        catch{file.Dispose();file=null;throw;}
    }
    internal WorkerSourceProof? WorkerProof(RevisionTarget target)
    {
        if(!bodyTargets.TryGetValue(target,out var key)||unsupported.Contains(key)||!mockAuthoring.Contains(key))return null;
        var input=inputs[key];
        return WorkerSourceRecipe.TryNext(input.Body,out _)?new(input.Function,input.Implementation,input.Variant,Hash(input.Contract),Hash(input.Provider)):null;
    }
    internal bool ValidateWorkerCommit(RevisionCommit commit)
    {
        if(commit.WorkerOrigin is not { } origin)return true;
        var authored=commit.Changes.Where(change=>change.Target.FieldId.StartsWith("body:",StringComparison.Ordinal)).ToArray();
        if(authored.Length==0)return origin.Projection is null;
        if(authored.Length!=1||commit.Changes.Length!=1||origin.Projection is not { } artifact)return false;
        var change=authored[0];
        // A pure expression has precisely the existing block/return outline.
        // Re-check its syntax and input types on replay, never trust caller metadata.
        if(origin.Helper=="local-mcp"&&Expression(change.Target) is {} rule&&
            bodyTargets.TryGetValue(change.Target,out var source)&&inputs[source].Version==change.BaseVersion&&
            change.Value.ValueKind==JsonValueKind.String&&change.Value.GetString() is {} body&&
            body!=inputs[source].Body&&rule.Accepts(body))
            return ValidArtifact(change.Target,artifact)&&JsonElement.DeepEquals(
                WorkerSourceRecipe.Projection(rule.Proof,body,change.BaseVersion+1),artifact);
        if(WorkerProof(change.Target) is not { } proof||!bodyTargets.TryGetValue(change.Target,out var key))return false;
        var before=inputs[key];
        return before.Version==change.BaseVersion&&WorkerSourceRecipe.TryNext(before.Body,out var expected)&&
            change.Value.ValueKind==JsonValueKind.String&&change.Value.GetString()==expected&&
            ValidArtifact(change.Target,artifact)&&JsonElement.DeepEquals(WorkerSourceRecipe.Projection(proof,expected,change.BaseVersion+1),artifact);
    }
    internal bool Tracks(RevisionTarget target)=>bodyTargets.ContainsKey(target)||declarationTargets.ContainsKey(target.ObjectId);
    internal bool Observe(RevisionCommit commit)
    {
        bool queued=false;
        foreach(var change in commit.Changes)
        {
            if((change.Target.FieldId is ProjectConfiguration.Field or ProjectConfiguration.ImportField)||ProjectConfiguration.IsReusableField(change.Target.FieldId))externalMetadataChanged=true;
            if(bodyTargets.TryGetValue(change.Target,out var key))
            {
                var prior=inputs[key];inputs[key]=prior with{Body=change.Value.GetString()!,Version=change.BaseVersion+1,Revision=commit.Revision};
                workerArtifacts.Remove(key);
                // A Worker authored body and its matching source-free
                // artifact are one confirmed journal transaction.
                if(commit.WorkerOrigin?.Projection is { } supplied)
                {
                    var node=JsonNode.Parse(supplied.GetRawText())!.AsObject();
                    node["sourceRevision"]=commit.Revision;
                    workerArtifacts[key]=JsonSerializer.SerializeToElement(node);
                    pending.Remove(key);
                }
                else if(commit.WorkerOrigin is null&&!unsupported.Contains(key)){pending.Add(key);queued=true;}
                else pending.Remove(key);
            }
            else if(declarationTargets.TryGetValue(change.Target.ObjectId,out var affected))
                foreach(var candidate in affected)
                {
                    unsupported.Add(candidate);pending.Remove(candidate);
                }
        }
        return queued;
    }
    bool Current(Input input,JsonElement artifact)=>artifact.GetProperty("sourceVersion").GetInt64()==input.Version&&
        artifact.GetProperty("sourceRevision").GetInt64()==input.Revision&&artifact.GetProperty("bodyHash").GetString()==Hash(input.Body)&&
        artifact.GetProperty("contractHash").GetString()==Hash(input.Contract)&&artifact.GetProperty("implementationHash").GetString()==Hash(input.Provider);
    static RevisionTarget Target(Input input)=>new(input.Implementation,"body:"+input.Variant);
    JsonElement? Artifact(Input input)
    {
        if(workerArtifacts.TryGetValue(new(input.Function,input.Implementation,input.Variant),out var supplied)&&Current(input,supplied))return supplied;
        if(blocked||store is null||!store.Contains(Target(input)))return null;
        var value=store.Get(Target(input)).Value;
        return Current(input,value)?value:null;
    }
    internal Key[] Pending()=>pending.Where(key=>!unsupported.Contains(key)&&Artifact(inputs[key]) is null).OrderBy(key=>key.Implementation,StringComparer.Ordinal).ThenBy(key=>key.Variant,StringComparer.Ordinal).Take(8).ToArray();
    internal Input[] Capture(Key? selected)
    {
        if(blocked)throw new InvalidOperationException("Projection cache is uncertain");
        if(selected is not null)
        {
            if(!inputs.TryGetValue(selected,out var value)||unsupported.Contains(selected))throw new InvalidOperationException("Exact admitted unchanged C# contract required");
            return Artifact(value) is null?[value]:[];
        }
        return Pending().Select(key=>inputs[key]).ToArray();
    }
    // Historical 9d1c85bb selected-function analyzer. It never compiles or
    // executes the authored body. Publish only source-free bounded results.
    internal static JsonElement Analyze(Input input)
    {
        var analysis=AlgorithmProjectionOperations.Execute(new JsonObject{["contract"]=input.Contract,["implementation"]=input.Provider,["body"]=input.Body});
        int remaining=192;bool truncated=false;
        JsonNode Prune(JsonNode original,int depth)
        {
            remaining--;
            var children=new JsonArray();
            foreach(var child in original["children"]!.AsArray())
            {
                if(remaining<=0||depth>=8){truncated=true;break;}
                children.Add(Prune(child!,depth+1));
            }
            return new JsonObject{["kind"]=original["kind"]!.DeepClone(),["label"]=original["label"]!.DeepClone(),
                ["callee"]=original["callee"]?.DeepClone(),["nodeID"]=original["nodeID"]!.DeepClone(),
                ["certainty"]="syntax only; behavior unverified",["children"]=children};
        }
        var root=Prune(analysis["tree"]!,0);
        return JsonSerializer.SerializeToElement(new{input.Function,input.Implementation,input.Variant,sourceVersion=input.Version,sourceRevision=input.Revision,
            bodyHash=Hash(input.Body),contractHash=Hash(input.Contract),implementationHash=Hash(input.Provider),
            status=analysis["status"],claims=analysis["claims"],unknowns=analysis["unknowns"],diagnosticCodes=analysis["diagnostics"]!.AsArray().Take(32).Select(n=>n!["code"]!.ToString()).ToArray(),
            tree=root,truncated},Web);
    }
    internal bool Publish(Input input,JsonElement artifact)
    {
        var key=new Key(input.Function,input.Implementation,input.Variant);
        if(blocked||unsupported.Contains(key)||!inputs.TryGetValue(key,out var now)||now!=input||
            !ValidArtifact(Target(input),artifact)||!Current(input,artifact))return false;
        if(Artifact(input) is not null){pending.Remove(key);return true;}
        try
        {
            if(store is null)Open(true);
            var target=Target(input);long version=store!.Contains(target)?store.Get(target).Version:0;
            store.Commit(Guid.NewGuid(),"local-projection",[new(target,version,artifact)]);
            pending.Remove(key);return true;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException){blocked=true;return false;}
    }
    internal object? Metadata(string id)=>metadata.TryGetValue(id,out var help)&&!(externalMetadataChanged&&externalMetadata.Contains(id))?help:null;
    internal object Read(Request request,Func<string,bool> visible)
    {
        if(!visible(request.Id)||externalMetadataChanged&&externalMetadata.Contains(request.Id)||!metadata.TryGetValue(request.Id,out var help))throw new InvalidOperationException("Public declaration unavailable");
        if(request.Implementation is null&&request.Variant is null)
            return new{metadata=help,variants=(declarationTargets.GetValueOrDefault(request.Id)??[]).Where(key=>key.Function==request.Id&&visible(key.Implementation)).Select(key=>new{key.Implementation,key.Variant}).ToArray()};
        var id=new Key(request.Id,request.Implementation??"",request.Variant??"");
        if(!visible(id.Implementation)||!inputs.TryGetValue(id,out var input))throw new InvalidOperationException("Admitted variant unavailable");
        var artifact=unsupported.Contains(id)?null:Artifact(input);
        return new{metadata=help,sourceVersion=input.Version,sourceRevision=input.Revision,
            status=unsupported.Contains(id)?"contract-changed":artifact is not null?"current":blocked?"cache-blocked":pending.Contains(id)?"pending":"not-projected",artifact};
    }
    public void Dispose()=>file?.Dispose();
}
