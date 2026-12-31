using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Closed captured native type components only. The journal records ownership
// decisions, not copied source or inferred CLR code. All source proof occurs
// at admission; explicit reconstruction alone moves native registrations.
internal sealed class TypedPackTransfer
{
    internal const string Prefix="$typed-pack:";
    internal sealed record Plan(string Root,string Pack,string Manifest,string[] Members,Dictionary<string,string> Map);
    internal sealed record Receipt(Plan Plan,long Revision,string Author);
    readonly Dictionary<(string Root,string Pack),Plan> plans=[];
    readonly HashSet<RevisionTarget> safeScalars=[];
    readonly HashSet<RevisionTarget> internalReferences=[];
    readonly Dictionary<string,Element> declarations=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> texts=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> destinations=new(StringComparer.Ordinal);
    readonly HashSet<string> reservedPaths=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,List<string>> dynamicSchemas=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> dynamicEdges=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> outgoing=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<RevisionTarget>> dynamicTargets=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> destinationDependencies=new(StringComparer.Ordinal);
    KindAuthoring? kinds;ContractAuthoring? contracts;
    internal void AttachNominal(KindAuthoring? kind,ContractAuthoring? contract){kinds=kind;contracts=contract;}
    ObjectCreationSpec? creation;
    ClosedContractProof? proof;
    string rootOwner="";
    bool enabled=true;
    Receipt? active;
    static bool Typed(Element element)=>element.Kind is "schema" or "object" or "enum" or "module";
    static string Owner(string id)=>PackPaths.Namespace(id);
    static string Name(string id)=>id.Split("::")[1];
    static bool Primitive(string type)=>type is "int" or "long" or "bool" or "string" or "float" or "double";
    static bool PrimitiveSignature(FunctionSignature sig)=>(sig.Return=="void"||Primitive(sig.Return))&&sig.Args.All(a=>Primitive(a.Type));
    static bool Eligible(Element e)=>(e.Parent is null||e.Kind is "schema" or "object" or "module")&&e.Contains.Count==0&&e.Provides.Count==0&&e.Options.Count==0&&
        e.Bodies.Count==0&&e.Imports.Count==0&&e.Tool is null&&e.Signature is null&&
        (e.Kind=="enum"?e.Values.Keys.All(key=>key is EnumDefinition.ProfileKey or EnumDefinition.MembersKey or EnumNumbers.Key):e.Values.Count==0)&&
        (e.Kind=="object"?e.Uses is [{Kind:"schema"}]||e.Parent is not null&&e.Uses.Count==0:e.Uses.Count==0&&e.Modules.Count==0)&&
        (e.Kind=="module"?e.Requires.Values.All(req=>PrimitiveSignature(req.Signature)):e.Requires.Count==0&&e.Defaults.Count==0&&e.Includes.Count==0);
    internal static TypedPackTransfer? Admit(ReconstructionInputs? inputs,ClosedContractProof proof,ObjectCreationSpec? creation)
    {
        if(inputs?.Selection is not {ManagedAuthoring:true,ManagedPacks:not null} select||!proof.Enabled)return null;
        var manifests=inputs.CatalogManifests().ToArray();
        if(manifests.Length==0)return null;
        var root=manifests[0].Manifest;
        var result=new TypedPackTransfer{creation=creation,proof=proof,rootOwner=root.Namespace};
        foreach(string path in inputs.Files.Keys)result.reservedPaths.Add(path);
        foreach(var (target,path) in manifests.Skip(1).Where(row=>select.ManagedPacks.Split(',').Contains(row.Manifest.Namespace,StringComparer.Ordinal)))
            if(target.Kind=="pack"&&root.Dependencies.TryGetValue(target.Namespace,out var dependency)&&dependency.Version==target.Version&&
                !string.Equals(DeclarationInventory.DirectoryPart(path),DeclarationInventory.DirectoryPart(select.Project),StringComparison.OrdinalIgnoreCase))
                {
                result.destinations.Add(target.Namespace,path);
                result.destinationDependencies.Add(target.Namespace,target.Dependencies.Where(dep=>manifests.Any(row=>row.Manifest.Namespace==dep.Key&&row.Manifest.Version==dep.Value.Version)).Select(dep=>dep.Key).Append(target.Namespace).ToHashSet(StringComparer.Ordinal));
            }
        foreach(var (manifest,path) in manifests)
        foreach(var locator in manifest.Elements.Values)
        {
            var e=inputs.CatalogDeclaration(path,locator);
            result.declarations.Add(e.Id,e);result.texts.Add(e.Id,LegacyRead.Decode(inputs.Files[e.Loc.File]));
        }
        // Bound the admission proof. This is not a per-Save scan.
        if(result.declarations.Count>1024)return null;
        var all=result.declarations.Values.ToArray();
        // Unknown metadata could introduce declaration identity without
        // a native reference edge. Only established primitive browser
        // classification and the explicit Kind metadata profile are known.
        if(all.Any(e=>e.Values.Any(pair=>!(e.Kind=="enum"&&pair.Key is EnumDefinition.ProfileKey or EnumDefinition.MembersKey or EnumNumbers.Key||
            e.Kind is "category" or "concept"&&pair.Key is "editorBrowserGroup" or "editorFolder"&&pair.Value.Value.ValueKind==JsonValueKind.String))))return null;
        var local=all.Where(e=>Owner(e.Id)==root.Namespace&&Typed(e)).ToArray();
        foreach(var e in all.Where(e=>e.Kind=="object"&&e.Parent is null&&e.Uses is [{Kind:"schema"}]&&
                    !all.Any(other=>other.Parent==e.Id||other.Parent==e.Uses[0].Id)))
            if(result.declarations.TryGetValue(e.Uses[0].Id,out var schema)&&schema.Parent is null)
                foreach(var (name,datum) in e.Data)
                    if(schema.Fields.TryGetValue(name,out var field)&&field.Cardinality=="single")
                    {
                        if(field.Kind=="general"&&Primitive(field.Type)&&datum.Kind=="general"||field.Kind=="enum"&&datum.Kind=="general")
                            result.safeScalars.Add(new(e.Id,name));
                        if(field.Kind=="reference"&&datum.Kind=="reference")
                            result.internalReferences.Add(new(e.Id,name));
                    }
        foreach(var start in local.Where(e=>e.Kind=="schema"))
        {
            var ids=new HashSet<string>(StringComparer.Ordinal){start.Id};
            var queue=new Queue<Element>();queue.Enqueue(start);
            while(queue.TryDequeue(out var e)&&ids.Count<=16)
                foreach(var other in local.Where(other=>!ids.Contains(other.Id)&&(ObjectCreationSpec.References(e,other.Id)||ObjectCreationSpec.References(other,e.Id))))
                    if(ids.Add(other.Id))queue.Enqueue(other);
            if(ids.Count is <2 or >16||ids.Select(Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=ids.Count||
                ids.Any(id=>!Eligible(result.declarations[id])||result.declarations[id].Parent is { } parent&&(!ids.Contains(parent)||result.declarations[parent].Kind!=result.declarations[id].Kind))||root.Entry is { } entry&&ids.Contains(entry)||
                root.Targets.Values.Any(target=>ids.Contains(target.Id)))continue;
            // Non-type declarations, external consumers, opaque serialized
            // references and generated CLR nominal identifiers veto the move.
            if(all.Any(e=>!ids.Contains(e.Id)&&ids.Any(id=>ObjectCreationSpec.References(e,id)))||
                manifests.Skip(1).Any(row=>row.Manifest.Always.Any(edge=>ids.Contains(edge.Id))))continue;
            bool Opaque(string id)
            {
                string info=InformationStructs.Type(id),reference=InformationReferences.Type(id);
                foreach(var file in inputs.Files)
                {
                    if(file.Key.EndsWith(".celem",StringComparison.OrdinalIgnoreCase))
                    {
                        string text=LegacyRead.Decode(file.Value);
                        if(text.Contains(info,StringComparison.Ordinal)||text.Contains(reference,StringComparison.Ordinal))return true;
                        // Qualified references in quoted strings are not
                        // semantic native edges; never infer their meaning.
                        if(Quoted.Matches(text).Any(m=>m.Value.Contains(id,StringComparison.Ordinal)))return true;
                        if(!ids.Any(member=>result.declarations[member].Loc.File==file.Key)&&ContainsToken(text,id))return true;
                    }
                    else if(file.Key!=select.Project&&(file.Key.EndsWith(".json",StringComparison.OrdinalIgnoreCase)||
                        file.Key.EndsWith(".cpack",StringComparison.OrdinalIgnoreCase)))
                    {
                        string text=LegacyRead.Decode(file.Value);
                        if(text.Contains(id,StringComparison.Ordinal)||text.Contains(info,StringComparison.Ordinal)||text.Contains(reference,StringComparison.Ordinal))return true;
                    }
                }
                return false;
            }
            if(ids.Any(Opaque))continue;
            foreach(var (target,path) in manifests.Skip(1).Where(row=>select.ManagedPacks.Split(',').Contains(row.Manifest.Namespace,StringComparer.Ordinal)))
            {
                if(target.Kind!="pack"||!root.Dependencies.TryGetValue(target.Namespace,out var dependency)||dependency.Version!=target.Version||
                    string.Equals(DeclarationInventory.DirectoryPart(path),DeclarationInventory.DirectoryPart(select.Project),StringComparison.OrdinalIgnoreCase)||
                    ids.Any(id=>target.Elements.Keys.Contains(Name(id),StringComparer.OrdinalIgnoreCase)))continue;
                var map=ids.ToDictionary(id=>id,id=>target.Namespace+"::"+Name(id),StringComparer.Ordinal);
                // Every outward reference must remain visible at the new
                // owner. In particular, no reverse dependency to ProjectPack.
                if(ids.Any(id=>all.Any(other=>!ids.Contains(other.Id)&&ObjectCreationSpec.References(result.declarations[id],other.Id)&&
                    Owner(other.Id)!=target.Namespace&&(!target.Dependencies.TryGetValue(Owner(other.Id),out var dep)||
                        !manifests.Any(row=>row.Manifest.Namespace==Owner(other.Id)&&row.Manifest.Version==dep.Version)))))continue;
                if(all.Any(e=>map.Values.Contains(e.Id,StringComparer.OrdinalIgnoreCase)))continue;
                string dir=DeclarationInventory.DirectoryPart(path).Replace('\\','/');
                if(ids.Any(id=>inputs.Files.Keys.Contains((dir.Length==0?"":dir+"/")+FileName(id),StringComparer.OrdinalIgnoreCase)))continue;
                var members=ids.Where(id=>id!=start.Id).Order(StringComparer.Ordinal).Prepend(start.Id).ToArray();
                result.plans.Add((start.Id,target.Namespace),new(start.Id,target.Namespace,path,members,map));
            }
        }
        if(result.plans.Count==0&&(creation is null||result.destinations.Count==0))return null;
        creation?.AttachTransferLifecycle(result.FieldLifecycle,result.FieldLifecycleMember);
        return result;
    }
    static readonly Regex Quoted=new(@"""(?:[^""\\]|\\.)*""",RegexOptions.CultureInvariant);
    static readonly Regex Tokens=new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9.]*::[A-Za-z_][A-Za-z_0-9]*",RegexOptions.CultureInvariant);
    static bool ContainsToken(string text,string id)=>Tokens.Matches(text).Any(m=>m.Value==id);
    internal static string Rewrite(string text,IReadOnlyDictionary<string,string> map)=>Tokens.Replace(text,m=>map.GetValueOrDefault(m.Value,m.Value));
    static string FileName(string id)=>"overlay-transfer-"+Name(id)+".celem";
    internal static bool IsTarget(RevisionTarget target)=>target.FieldId.StartsWith(Prefix,StringComparison.Ordinal);
    internal static string Pack(RevisionTarget target)=>target.FieldId[Prefix.Length..];
    internal static RevisionTarget[] Targets(Plan plan)=>plan.Members.Select(id=>new RevisionTarget(id,Prefix+plan.Pack)).ToArray();
    internal string[] Choices(string root)=>!enabled||active is not null?[]:plans.Keys.Where(key=>key.Root==root).Select(key=>key.Pack).Order(StringComparer.Ordinal).ToArray();
    internal Receipt? Active=>active;
    internal bool IsRoot(string root)=>active?.Plan.Root==root||Choices(root).Length!=0;
    internal Plan? Find(string root,string pack)=>plans.GetValueOrDefault((root,pack));
    internal bool Shape(RevisionTarget target,JsonElement value)=>IsTarget(target)&&value.ValueKind is JsonValueKind.True or JsonValueKind.False&&
        plans.Values.Any(plan=>plan.Pack==Pack(target)&&plan.Members.Contains(target.ObjectId,StringComparer.Ordinal));
    internal bool Blocks(RevisionTarget target)=>active is not null&&!Safe(target)&&!MovedFieldCommand(target);
    internal bool EditableSchema(string id)=>dynamicSchemas.TryGetValue(id,out var members)&&members.Count>0&&
        declarations[id].Fields.Values.All(field=>field.Kind=="general"&&field.Cardinality=="single"&&field.Type is "int" or "bool" or "string")&&
        dynamicEdges[id].SetEquals(members)&&members.All(member=>dynamicEdges[member].SetEquals([id])&&declarations[member].Modules.Count==0);
    bool FieldLifecycle(string id)=>enabled&&EditableSchema(id);
    bool FieldLifecycleMember(string id)=>enabled&&dynamicEdges.TryGetValue(id,out var edges)&&edges.Count==1&&
        edges.First() is { } schema&&EditableSchema(schema)&&dynamicSchemas[schema].Contains(id,StringComparer.Ordinal);
    internal bool MovedFieldCommand(RevisionTarget target)=>active is not null&&creation?.MarkerName(target) is { } key&&creation.IsField(key)&&
        EditableSchema(creation.SchemaFor(key))&&active.Plan.Map.ContainsKey(creation.SchemaFor(key));
    internal string? MovedSchema(RevisionTarget target)=>MovedFieldCommand(target)?Destination(creation!.SchemaFor(creation.MarkerName(target)!)):null;
    internal bool MovedFieldCommit(RevisionCommit commit)=>MovedFieldCommand(commit.Changes[0].Target)&&Lifecycle(commit) is not null&&
        active!.Plan.Members.Sum(id=>dynamicTargets[id].Count)+commit.Changes.Count(change=>active.Plan.Map.ContainsKey(change.Target.ObjectId)&&!dynamicTargets[change.Target.ObjectId].Contains(change.Target))<=64;
    internal bool InternalReference(RevisionTarget target)=>active?.Plan.Map.ContainsKey(target.ObjectId)==true&&internalReferences.Contains(target)&&
        declarations[target.ObjectId].Data[target.FieldId].Reference is { } original&&active.Plan.Map.ContainsKey(original);
    internal bool Safe(RevisionTarget target)=>safeScalars.Contains(target)||InternalReference(target);
    bool SafeChange(RevisionChange change)=>safeScalars.Contains(change.Target)||
        InternalReference(change.Target)&&change.Value.ValueKind==JsonValueKind.Object&&change.Value.EnumerateObject().Count()==1&&
        change.Value.TryGetProperty("$ref",out var reference)&&reference.ValueKind==JsonValueKind.String&&
        active!.Plan.Map.ContainsKey(reference.GetString()!);
    internal (Plan Plan,bool Move,long? UndoRevision,string? Author)? Current(string root,string? pack)
    {
        if(active is { } prior)return prior.Plan.Root==root&&(pack is null||pack==prior.Plan.Pack)?(prior.Plan,false,prior.Revision,prior.Author):null;
        return enabled&&pack is not null&&Find(root,pack) is { } plan?(plan,true,null,null):null;
    }
    internal bool Validate(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var first=commit.Changes[0].Target;
        if(!commit.Changes.Any(c=>IsTarget(c.Target)))return active is null||commit.Changes.All(SafeChange)||MovedFieldCommit(commit);
        if(!IsTarget(first)||commit.WorkerOrigin is not null||Current(first.ObjectId,Pack(first)) is not { } plan||
            (!plan.Move&&commit.Author!=plan.Author)||!Targets(plan.Plan).SequenceEqual(commit.Changes.Select(c=>c.Target)))return false;
        return commit.Changes.All(c=>c.Value.ValueKind is JsonValueKind.True or JsonValueKind.False&&c.Value.GetBoolean()==plan.Move&&
            c.BaseVersion==(state.GetValueOrDefault(c.Target)?.Version??0)&&
            (state.GetValueOrDefault(c.Target)?.Value.GetBoolean()??false)!=plan.Move);
    }
    // Only exact native declaration edges are admitted, never inferred
    // identifiers inside authored bodies or arbitrary metadata.
    static IEnumerable<string> ReferencesOf(Element e)
    {
        IEnumerable<string> Datum(SchemaDatum d)
        {
            if(d.Reference is { } reference)yield return reference;
            foreach(var child in (d.Items??[]).SelectMany(Datum).Concat((d.Members?.Values.AsEnumerable()??[]).SelectMany(Datum)))yield return child;
        }
        return e.Uses.Concat(e.Modules).Concat(e.Includes).Concat(e.Defaults.Values).Select(edge=>edge.Id)
            .Concat(e.Requires.Keys).Concat(e.Fields.Values.Where(field=>field.Kind!="general").Select(field=>field.Type))
            .Concat(e.Data.Values.SelectMany(Datum)).Concat(e.Parent is { } parent?[parent]:Array.Empty<string>()).Distinct(StringComparer.Ordinal);
    }
    bool AddDynamic(params (Element Element,string Text)[] additions)
    {
        var ids=additions.Select(row=>row.Element.Id).ToHashSet(StringComparer.Ordinal);
        if(declarations.Count+ids.Count>1024||ids.Count!=additions.Length||additions.Any(row=>Owner(row.Element.Id)!=rootOwner||
            !proof!.Allows(row.Element.Id)||declarations.Keys.Contains(row.Element.Id,StringComparer.OrdinalIgnoreCase)||!Eligible(row.Element)))return false;
        var edges=additions.ToDictionary(row=>row.Element.Id,row=>ReferencesOf(row.Element).ToHashSet(StringComparer.Ordinal),StringComparer.Ordinal);
        // Captured root declarations have a different admission proof.
        // Never extend their closure from an untracked dynamic consumer.
        if(edges.Values.SelectMany(x=>x).Any(id=>!ids.Contains(id)&&!dynamicEdges.ContainsKey(id)&&
            (!declarations.ContainsKey(id)||Owner(id)==rootOwner)))return false;
        foreach(var row in additions)
        {
            string id=row.Element.Id;declarations.Add(id,row.Element);texts.Add(id,row.Text);
            dynamicEdges.Add(id,new(StringComparer.Ordinal));outgoing.Add(id,edges[id]);dynamicTargets.Add(id,[]);
        }
        foreach(var (id,refs) in edges)
        foreach(string reference in refs.Where(dynamicEdges.ContainsKey))
        {dynamicEdges[id].Add(reference);dynamicEdges[reference].Add(id);}
        foreach(var row in additions.Where(row=>row.Element.Kind=="object"))
        {
            var e=row.Element;
            if(e.Uses is not [var use]||!declarations.TryGetValue(use.Id,out var schema))continue;
            foreach(var (name,datum) in e.Data)
                if(schema.Fields.TryGetValue(name,out var field)&&field is {Kind:"general",Cardinality:"single"}&&Primitive(field.Type)&&datum.Kind=="general")
                    safeScalars.Add(new(e.Id,name));
        }
        foreach(string id in ids)Replan(id);
        return true;
    }
    // Recompute only the connected dynamic component modified by the
    // current accepted receipt; capped by the admitted declaration bound.
    void Replan(string seed)
    {
        var members=new HashSet<string>(StringComparer.Ordinal){seed};var queue=new Queue<string>();queue.Enqueue(seed);
        while(queue.TryDequeue(out string? id))
            foreach(string edge in dynamicEdges[id])if(members.Add(edge))queue.Enqueue(edge);
        foreach(var key in plans.Keys.Where(key=>members.Contains(key.Root)).ToArray())plans.Remove(key);
        if(members.Count is <2 or >16||members.Select(Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=members.Count)return;
        foreach(var (pack,path) in destinations)
        {
            var map=members.ToDictionary(id=>id,id=>pack+"::"+Name(id),StringComparer.Ordinal);
            string dir=DeclarationInventory.DirectoryPart(path).Replace('\\','/');
            if(map.Values.Any(id=>!proof!.Allows(id)||declarations.Keys.Contains(id,StringComparer.OrdinalIgnoreCase))||
                members.Any(id=>reservedPaths.Contains((dir.Length==0?"":dir+"/")+FileName(id)))||
                members.SelectMany(id=>outgoing[id]).Any(id=>!members.Contains(id)&&!destinationDependencies[pack].Contains(Owner(id))))continue;
            foreach(string root in members.Where(id=>declarations[id].Kind=="schema"))
                plans.Add((root,pack),new(root,pack,path,members.Where(id=>id!=root).Order(StringComparer.Ordinal).Prepend(root).ToArray(),map));
        }
    }
    bool ObserveNominal(RevisionCommit commit)
    {
        if(!enabled||active is not null||commit.WorkerOrigin is not null)return false;
        var target=commit.Changes[0].Target;
        if(kinds?.Marker(target) is { } kind)
        {
            var element=kinds.TransferDeclaration(kinds.Id(kind));
            return AddDynamic((element,KindAuthoring.TransferSource(element)));
        }
        if(contracts?.Marker(target) is { } marker)
        {
            var element=contracts.TransferDeclaration(contracts.Id(marker.Name));
            if(!AddDynamic((element,ContractAuthoring.TransferSource(element))))return false;
            if(element.Kind=="schema")dynamicSchemas.Add(element.Id,[]);
            return true;
        }
        return false;
    }
    bool ObservePair(RevisionCommit commit)
    {
        if(!enabled||active is not null||creation?.ClosedTypedPair(commit) is not { } pair)return false;
        if(!AddDynamic((pair.Schema,pair.SchemaText),(pair.Object,pair.ObjectText)))return false;
        dynamicSchemas.Add(pair.Schema.Id,[pair.Object.Id]);return true;
    }
    bool ObserveConsumer(RevisionCommit commit)
    {
        if(!enabled||active is not null||creation?.MarkerName(commit.Changes[0].Target) is not { } key||
            !creation.IsReuse(key)||!dynamicSchemas.TryGetValue(creation.SchemaFor(key),out var consumers)||
            creation.ClosedTypedConsumer(commit,declarations[creation.SchemaFor(key)]) is not { } consumer)return false;
        if(!AddDynamic((consumer.Object,consumer.Text)))return false;
        consumers.Add(consumer.Object.Id);return true;
    }
    bool ObserveAttachment(RevisionCommit commit)
    {
        if(!enabled||active is not null||commit.WorkerOrigin is not null||commit.Changes is not [var change]||
            contracts?.IsAttachment(change.Target)!=true||!dynamicEdges.ContainsKey(change.Target.ObjectId)||
            change.Value.GetString() is not { } module||!dynamicEdges.ContainsKey(module))return false;
        string owner=change.Target.ObjectId;
        var obj=declarations[owner];
        if(obj.Kind!="object"||obj.Modules.Count!=0||declarations[module].Kind!="module"||contracts.AttachedModule(owner)!=module)return false;
        // Exact validated attachment is a native module edge. No arbitrary
        // source or provider override is introduced by the transfer proof.
        string text=texts[owner].TrimEnd();text=text[..text.LastIndexOf('}')]+$" module {module}; }}\n";
        var element=new Parser(text,"<confirmed-attachment>").ParseElement();
        declarations[owner]=element;texts[owner]=text;
        outgoing[owner].Add(module);dynamicEdges[owner].Add(module);dynamicEdges[module].Add(owner);
        Replan(owner);return true;
    }
    // The exact native field lifecycle plan has already enumerated all
    // consumers and the archive/schema state. Do not scan other declarations.
    (Element Schema,string SchemaText,(Element Object,string Text)[] Consumers,string[] Added,string[] Removed)? Lifecycle(RevisionCommit commit)
    {
        if(creation?.MarkerName(commit.Changes[0].Target) is not { } key||!creation.IsField(key)||
            !EditableSchema(creation.SchemaFor(key)))return null;
        string schema=creation.SchemaFor(key);
        return creation.ClosedPrimitiveLifecycle(commit,declarations[schema],dynamicSchemas[schema].Select(id=>declarations[id]).ToArray());
    }
    bool ObserveLifecycle(RevisionCommit commit)
    {
        if(!enabled||active is not null&&!MovedFieldCommand(commit.Changes[0].Target)||Lifecycle(commit) is not { } edit)return false;
        string schema=edit.Schema.Id;
        declarations[schema]=edit.Schema;texts[schema]=edit.SchemaText;
        foreach(var consumer in edit.Consumers)
        {
            string id=consumer.Object.Id;declarations[id]=consumer.Object;texts[id]=consumer.Text;
            foreach(string field in edit.Removed)safeScalars.Remove(new(id,field));
            foreach(string field in edit.Added)safeScalars.Add(new(id,field));
        }
        return true;
    }
    void ObserveTargets(RevisionCommit commit)
    {
        foreach(var change in commit.Changes)if(dynamicTargets.TryGetValue(change.Target.ObjectId,out var targets))targets.Add(change.Target);
    }
    internal bool Observe(RevisionCommit commit)
    {
        var first=commit.Changes[0].Target;
        if(IsTarget(first))
        {
            active=commit.Changes[0].Value.GetBoolean()?new(Find(first.ObjectId,Pack(first))!,commit.Revision,commit.Author):null;
            ObserveTargets(commit);return true;
        }
        if(commit.Changes.Any(c=>!SafeChange(c))&&!ObserveNominal(commit)&&!ObservePair(commit)&&!ObserveConsumer(commit)&&!ObserveAttachment(commit)&&!ObserveLifecycle(commit))enabled=false;
        ObserveTargets(commit);return false;
    }
    internal string? Source(string alias)=>active?.Plan.Map.FirstOrDefault(row=>row.Value==alias).Key;
    internal string? Destination(string id)=>active?.Plan.Map.GetValueOrDefault(id);
    internal string[] Aliases()=>active?.Plan.Map.Values.ToArray()??[];
    internal Element Declaration(string id)=>declarations[id];
    internal string Definition(string id)=>Rewrite(texts[id],active!.Plan.Map);
    internal string[] References(string id)=>declarations.Keys.Where(other=>other!=id&&ObjectCreationSpec.References(declarations[id],other))
        .Select(other=>Destination(other)??other).Order(StringComparer.Ordinal).ToArray();
    static void Verify(Element before,Element after,IReadOnlyDictionary<string,string> map)
    {
        string Remap(string id)=>map.GetValueOrDefault(id,id);
        bool SameRefs(IEnumerable<ElementReference> a,IEnumerable<ElementReference> b)=>a.Select(e=>(Remap(e.Id),e.Kind)).SequenceEqual(b.Select(e=>(e.Id,e.Kind)));
        bool SameDatum(SchemaDatum a,SchemaDatum b)=>a.Kind==b.Kind&&a.Origin==before.Id&&b.Origin==after.Id&&
            (a.Reference is null?b.Reference is null:Remap(a.Reference)==b.Reference)&&
            (a.Scalar is null?b.Scalar is null:b.Scalar is { } scalar&&JsonElement.DeepEquals(a.Scalar.Value,scalar))&&
            (a.Items is null?b.Items is null:b.Items is { } items&&a.Items.Count==items.Count&&a.Items.Zip(items).All(pair=>SameDatum(pair.First,pair.Second)))&&
            (a.Members is null?b.Members is null:b.Members is { } members&&a.Members.Count==members.Count&&
                a.Members.All(pair=>members.TryGetValue(pair.Key,out var member)&&SameDatum(pair.Value,member)));
        if(!Eligible(before)||!Eligible(after)||after.Id!=Remap(before.Id)||before.Kind!=after.Kind||before.Description!=after.Description||
            before.DescriptionPresent!=after.DescriptionPresent||(before.Parent is null?after.Parent is not null:Remap(before.Parent)!=after.Parent)||!SameRefs(before.Uses,after.Uses)||!SameRefs(before.Modules,after.Modules)||
            !SameRefs(before.Includes,after.Includes)||before.Fields.Count!=after.Fields.Count||
            before.Fields.Any(row=>!after.Fields.TryGetValue(row.Key,out var field)||field.Kind!=row.Value.Kind||field.Cardinality!=row.Value.Cardinality||field.Type!=Remap(row.Value.Type)||field.Origin!=after.Id)||
            before.Data.Count!=after.Data.Count||before.Data.Any(row=>!after.Data.TryGetValue(row.Key,out var value)||!SameDatum(row.Value,value))||
            before.Values.Count!=after.Values.Count||before.Values.Any(row=>!after.Values.TryGetValue(row.Key,out var value)||!JsonElement.DeepEquals(row.Value.Value,value.Value))||
            before.Requires.Count!=after.Requires.Count||before.Requires.Any(row=>!after.Requires.TryGetValue(Remap(row.Key),out var value)||row.Value.Signature.Format()!=value.Signature.Format())||
            before.Defaults.Count!=after.Defaults.Count||before.Defaults.Any(row=>!after.Defaults.TryGetValue(Remap(row.Key),out var value)||Remap(row.Value.Id)!=value.Id))
            throw new InvalidDataException("Typed transfer changed native declaration semantics");
    }
    internal static void Materialize(string root,string manifest,Dictionary<string,byte[]> files,Plan plan)
    {
        string targetPath=Path.GetFullPath(Path.Combine(root,plan.Manifest));
        var project=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        var target=new Parser(LegacyRead.Decode(files[targetPath]),targetPath).ParseManifest();
        if(target.Namespace!=plan.Pack)throw new InvalidDataException("Typed transfer destination differs");
        foreach(string id in plan.Members)
        {
            if(!project.Elements.Remove(Name(id),out var locator)||target.Elements.Keys.Contains(Name(id),StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Typed transfer registration differs");
            string from=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,locator.Path));
            string to=Path.Combine(Path.GetDirectoryName(targetPath)!,FileName(id));
            if(!files.TryGetValue(from,out var bytes)||files.ContainsKey(to))
                throw new InvalidDataException("Typed transfer source differs");
            var before=new Parser(LegacyRead.Decode(bytes),from).ParseElement();
            if(before.Id!=id||before.Kind!=locator.Kind)throw new InvalidDataException("Typed transfer source registration differs");
            var rewritten=LegacyRead.Encode(Rewrite(LegacyRead.Decode(bytes),plan.Map),LegacyRead.HasBom(bytes));
            var actual=new Parser(LegacyRead.Decode(rewritten),to).ParseElement();
            Verify(before,actual,plan.Map);
            using(var stream=new FileStream(to,FileMode.CreateNew,FileAccess.Write))stream.Write(rewritten);
            files.Add(to,rewritten);files.Remove(from);File.Delete(from);
            target.Elements.Add(Name(id),locator with{Path=FileName(id)});
        }
        project.Always=project.Always.Select(edge=>edge with{Id=plan.Map.GetValueOrDefault(edge.Id,edge.Id)}).ToList();
        OverlayBuild.WriteNativeManifest(manifest,files,project);
        OverlayBuild.WriteNativeManifest(targetPath,files,target);
    }
}
