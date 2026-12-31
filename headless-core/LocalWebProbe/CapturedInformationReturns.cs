using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Captured native Information function/implementation/import closure. This
// is deliberately a positive source subset, not inference over arbitrary C#.
// Only declared direct common C# consumers are admitted in this first slice.
// All original bytes remain immutable; native headers are reconstructed only
// for explicit Build from the exact confirmed semantic return choices.
internal sealed class CapturedInformationReturns
{
    public const string Prefix="$information-returns:",Type="information-return-contract";
    sealed record Declaration(Element Element,string Path,string Manifest,byte[] Bytes);
    sealed record Body(Declaration Declaration,RevisionTarget Target,string Path,string Text);
    sealed record Feature(string Id,string Owner,Declaration Declaration,Body Implementation);
    internal sealed record Group(RevisionTarget Target,string[] Features,RevisionTarget[] Bodies,string[] Types);
    internal sealed record Header(string Path,byte[] Before,byte[] After);
    sealed record ReturnRow(string Id,string Type);
    sealed record BodyRow(string Id,long Version,string Source);
    sealed record Form(ReturnRow[] Returns,BodyRow[] Bodies);
    sealed record Archive(ReturnRow[] Returns,BodyRow[] Bodies,long Version);
    sealed record Prepared(Group Group,Form Prior,Form Next,RevisionChange[] Changes);
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static readonly Regex Ids=new(@"\b[A-Za-z_][A-Za-z_0-9.]*::[A-Za-z_][A-Za-z_0-9]*\b",RegexOptions.CultureInvariant);
    static readonly Regex Name=new(@"\A[A-Za-z_][A-Za-z_0-9]{0,63}\z",RegexOptions.CultureInvariant);
    static readonly Regex Call=new(@"\Acalls\.([A-Za-z_][A-Za-z_0-9]*)\.Invoke\(([^()]*)\)\z",RegexOptions.CultureInvariant);
    static readonly Regex Declare=new(@"\A(var|[A-Za-z_][A-Za-z_0-9.]*)\s+([A-Za-z_][A-Za-z_0-9]*)\s*=\s*(.+)\z",RegexOptions.CultureInvariant);
    static readonly Regex Assign=new(@"\A([A-Za-z_][A-Za-z_0-9]*)\s*=\s*(.+)\z",RegexOptions.CultureInvariant);
    static readonly Regex Print=new(@"\A(?:global::System\.)?Console\.WriteLine\((.+)\)\z",RegexOptions.CultureInvariant);
    readonly Dictionary<string,Declaration> declarations=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,Body> bodies=new();
    readonly Dictionary<string,Feature> features=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,Group> groups=new();
    readonly Dictionary<string,string> currentReturns=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,Archive> archives=new();
    readonly Dictionary<string,NominalTypeCatalog.Kind> kinds=new(StringComparer.Ordinal);
    readonly HashSet<string> protectedIds=new(StringComparer.Ordinal);
    bool enabled,admitted;
    readonly Dictionary<RevisionTarget,Group[]> byBody=new();
    readonly HashSet<RevisionTarget> updates=new();
    (Guid Id,Prepared Plan)? prepared;
    static bool Primitive(string type)=>type is "int" or "long" or "double" or "bool" or "string";
    bool KnownType(string type)=>Primitive(type)||kinds.ContainsKey(type);
    bool SupportedSignature(FunctionSignature sig)=>sig.Args.All(p=>KnownType(p.Type)&&p.Mode is null or "out")&&(sig.Return=="void"||KnownType(sig.Return));
    static bool Basic(Element e)=>e.Parent is null&&e.Modules.Count==0&&e.Includes.Count==0&&e.Requires.Count==0&&e.Defaults.Count==0&&
        e.Uses.Count==0&&e.Contains.Count==0&&e.Fields.Count==0&&e.Data.Count==0&&e.Values.Count==0&&e.Options.Count==0&&e.Tool is null&&!e.DescriptionPresent;
    static bool DirectImplementation(Element e)=>e.Kind=="implementation"&&Basic(e)&&e.Function is not null&&e.Signature is not null&&
        e.Provides.Count==0&&e.Imports.Values.All(i=>i.Scope is null&&i.Origin==e.Id)&&
        e.Bodies.Count==1&&e.Bodies.GetValueOrDefault("common") is {SourceKind:"csharp"} body&&body.Origin==e.Id;
    static string Relative(string declaration,string path)
    {
        string dir=DeclarationInventory.DirectoryPart(declaration);
        return dir.Length==0?path:dir+"/"+path;
    }
    public static CapturedInformationReturns Admit(ReconstructionInputs? inputs,NominalTypeCatalog? nominal)
    {
        var result=new CapturedInformationReturns();
        if(inputs?.Selection is not {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope}||nominal is null)return result;
        try
        {
            var manifests=inputs.CatalogManifests().ToArray();if(manifests.Length==0)return result;
            string project=manifests[0].Manifest.Namespace;
            foreach(var (manifest,path) in manifests)
            foreach(var locator in manifest.Elements.Values)
            {
                var e=inputs.CatalogDeclaration(path,locator);
                string relative=Relative(path,locator.Path);
                if(!inputs.Files.TryGetValue(relative,out var bytes))return result;
                result.declarations.Add(e.Id,new(e,relative,path,bytes));
            }
            foreach(var kind in nominal.BindingKinds(id=>nominal.Accessible(InformationStructs.Type(id),project+"::TypeOwner")))
                result.kinds.Add(kind.ClrType,kind);
            var owned=result.declarations.Values.Where(d=>PackPaths.Namespace(d.Element.Id)==project).ToArray();
            if(!owned.Any(d=>d.Element.Kind=="schema"&&d.Element.Contains.Any(e=>e.Kind=="function")))return result;
            var authored=inputs.AuthoredTargets().Where(s=>s.Node is null).ToDictionary(s=>s.Target);
            var direct=owned.Where(d=>DirectImplementation(d.Element)).ToDictionary(d=>d.Element.Id,StringComparer.Ordinal);
            foreach(var (id,d) in direct)
            {
                var key=new RevisionTarget(id,"body:common");
                if(!authored.TryGetValue(key,out var s)||!result.SupportedSignature(d.Element.Signature!))continue;
                result.bodies.Add(key,new(d,key,s.Path,s.Text));
            }
            foreach(var owner in owned.Where(d=>d.Element.Kind=="schema"&&d.Element.Parent is null))
            foreach(var edge in owner.Element.Contains.Where(e=>e.Kind=="function"&&e.Origin==owner.Element.Id))
            {
                if(!edge.Id.StartsWith(owner.Element.Id+"_Function_",StringComparison.Ordinal)||
                    !result.declarations.TryGetValue(edge.Id,out var feature)||feature.Element.Kind!="function"||!Basic(feature.Element)||
                    feature.Element.Signature is not { } signature||!result.SupportedSignature(signature)||signature.Return=="void"||
                    feature.Element.Provides.Count!=1||feature.Element.Provides.GetValueOrDefault(edge.Id) is not { } provider||
                    !result.bodies.TryGetValue(new(provider.Id,"body:common"),out var implementation)||
                    implementation.Declaration.Element.Function!=edge.Id||!signature.Matches(implementation.Declaration.Element.Signature)||
                    result.declarations.Values.Count(d=>d.Element.Kind=="implementation"&&d.Element.Function==edge.Id)!=1)continue;
                result.features.Add(edge.Id,new(edge.Id,owner.Element.Id,feature,implementation));
                result.currentReturns.Add(edge.Id,signature.Return);
            }
            if(result.features.Count==0)return result;
            // Native ID census: exact owner/header/provider/import occurrences
            // only. A graph, metadata, other owner, override or external
            // consumer with any extra occurrence vetoes the affected group.
            var census=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var row in inputs.Files.Where(row=>row.Key.EndsWith(".celem")||row.Key.EndsWith(".cproj")||row.Key.EndsWith(".cpack")||row.Key.EndsWith(".json")))
                foreach(Match m in Ids.Matches(LegacyRead.Decode(row.Value)))
                    census[m.Value]=census.GetValueOrDefault(m.Value)+1;
            bool Exact(Feature f)
            {
                var consumers=result.declarations.Values.Where(d=>d.Element.Imports.Values.Any(i=>i.Id==f.Id)).ToArray();
                if(consumers.Any(d=>!result.bodies.ContainsKey(new(d.Element.Id,"body:common"))||
                    d.Element.Imports.Values.Any(i=>i.Id==f.Id&&!i.Signature.Matches(f.Declaration.Element.Signature))))return false;
                return census.GetValueOrDefault(f.Id)==4+consumers.Sum(d=>d.Element.Imports.Values.Count(i=>i.Id==f.Id))&&
                    census.GetValueOrDefault(f.Implementation.Target.ObjectId)==2;
            }
            // Connected components of same-owner functions. A direct
            // consumer may lie elsewhere, but its complete authored body
            // participates in the same exact versioned group.
            foreach(var ownerGroup in result.features.Values.GroupBy(f=>f.Owner,StringComparer.Ordinal))
            {
                var remaining=ownerGroup.ToDictionary(f=>f.Id,StringComparer.Ordinal);
                while(remaining.Count!=0)
                {
                    var members=new HashSet<string>(StringComparer.Ordinal){remaining.Keys.Order(StringComparer.Ordinal).First()};
                    bool expanded=true;
                    while(expanded)
                    {
                        expanded=false;
                        foreach(var f in remaining.Values)
                            if(!members.Contains(f.Id)&&(f.Implementation.Declaration.Element.Imports.Values.Any(i=>members.Contains(i.Id))||
                                members.Any(id=>remaining[id].Implementation.Declaration.Element.Imports.Values.Any(i=>i.Id==f.Id))))
                            {members.Add(f.Id);expanded=true;break;}
                    }
                    var component=members.Order(StringComparer.Ordinal).Select(id=>remaining[id]).ToArray();
                    foreach(var id in members)remaining.Remove(id);
                    if(component.Length>8||component.Any(f=>!Exact(f)))continue;
                    var affected=component.Select(f=>f.Implementation.Target).Concat(result.bodies.Values.Where(b=>
                        b.Declaration.Element.Imports.Values.Any(i=>members.Contains(i.Id))).Select(b=>b.Target)).Distinct()
                        .OrderBy(t=>t.ObjectId,StringComparer.Ordinal).ToArray();
                    if(affected.Length>16)continue;
                    string key=JsonData.HashBytes(Encoding.UTF8.GetBytes(string.Join("\n",members.Order(StringComparer.Ordinal)))).ToLowerInvariant()[..16];
                    var target=new RevisionTarget(ownerGroup.Key,Prefix+key);
                    string[] types=new[]{"int","long","double","bool","string"}.Concat(result.kinds.Keys.Order(StringComparer.Ordinal)).ToArray();
                    result.groups.Add(target,new(target,component.Select(f=>f.Id).ToArray(),affected,types));
                }
            }
            if(result.groups.Count==0)return result;
            // Reject unknown code dependencies before exposing any marker.
            // All captured C# and code records, including read-only packs,
            // must fall within the positive source subset. No filesystem
            // access or compiler is used here or in the save planner.
            var capturedBodies=new Dictionary<string,(FunctionSignature Signature,Dictionary<string,Import> Imports)>(StringComparer.Ordinal);
            foreach(var d in result.declarations.Values.Where(d=>d.Element.Kind=="implementation"&&d.Element.Signature is not null))
            foreach(var body in d.Element.Bodies.Values.Where(b=>b.SourceKind=="csharp"))
            {
                string path=Relative(d.Manifest,body.Path);
                if(!capturedBodies.TryAdd(path,(d.Element.Signature!,d.Element.Imports)))return result;
            }
            foreach(var row in inputs.Files)
            {
                if(row.Key.EndsWith(".csbody",StringComparison.OrdinalIgnoreCase))
                {
                    if(!capturedBodies.TryGetValue(row.Key,out var known)||!result.Prove(LegacyRead.Decode(row.Value),known.Signature,known.Imports))return result;
                }
                else if(row.Key.EndsWith(".node.json",StringComparison.OrdinalIgnoreCase))
                {
                    using var doc=JsonDocument.Parse(row.Value);
                    if(doc.RootElement.TryGetProperty("helpers",out var helper)&&helper.GetString()!=""||
                        !doc.RootElement.TryGetProperty("source",out var text)||text.ValueKind!=JsonValueKind.String||!SafeNode(text.GetString()!))return result;
                }
            }
            foreach(var row in inputs.Files.Where(row=>row.Key.EndsWith(".json",StringComparison.OrdinalIgnoreCase)))
            {
                using var doc=JsonDocument.Parse(row.Value);
                if(ClosedContractProof.HasOpaqueGraphSource(doc.RootElement))return result;
            }
            foreach(var targets in result.groups.Values.SelectMany(g=>g.Bodies.Select(t=>(Target:t,Group:g))).GroupBy(row=>row.Target))
                result.byBody.Add(targets.Key,targets.Select(row=>row.Group).ToArray());
            result.enabled=result.admitted=true;return result;
        }
        catch(Exception e)when(e is InvalidDataException or InvalidOperationException or ArgumentException or JsonException or BuildError or KeyNotFoundException)
        {return result;}
    }
    static bool SafeNode(string text)=>Regex.IsMatch(text.Trim(),@"\Areturn(?: (?:-?[0-9]{1,18}[lL]?|-?[0-9]{1,12}\.[0-9]{1,12}[dD]?|true|false))?;\z",RegexOptions.CultureInvariant);
    string? Literal(string expression)
    {
        if(expression is "true" or "false")return "bool";
        if(Regex.IsMatch(expression,@"\A-?[0-9]{1,10}\z")&&int.TryParse(expression,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out _))return "int";
        if(Regex.IsMatch(expression,@"\A-?[0-9]{1,19}[lL]\z")&&long.TryParse(expression[..^1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out _))return "long";
        if(Regex.IsMatch(expression,@"\A-?[0-9]{1,12}\.[0-9]{1,12}[dD]?\z")&&double.TryParse(expression.TrimEnd('d','D'),NumberStyles.Float,CultureInfo.InvariantCulture,out double number)&&double.IsFinite(number))return "double";
        if(Regex.IsMatch(expression,"\\A\"[A-Za-z0-9 _.,:-]{0,256}\"\\z",RegexOptions.CultureInvariant))return "string";
        foreach(var kind in kinds.Values)
            if(kind.Members.Any(member=>member.ClrMember is { } name&&(expression=="global::"+kind.ClrType+"."+name||expression==kind.ClrType+"."+name)))return kind.ClrType;
        return null;
    }
    bool Prove(string text,FunctionSignature signature,IReadOnlyDictionary<string,Import> imports)
    {
        if(text.Length>8192||!SupportedSignature(signature))return false;
        var vars=signature.Args.ToDictionary(a=>a.Name,a=>(a.Type,Assigned:!a.IsOut),StringComparer.Ordinal);
        string? Atom(string expr)
        {
            expr=expr.Trim();
            return vars.TryGetValue(expr,out var value)&&value.Assigned?value.Type:Literal(expr);
        }
        string? Expression(string expr)
        {
            expr=expr.Trim();var match=Call.Match(expr);
            if(match.Success)
            {
                if(!imports.TryGetValue(match.Groups[1].Value,out var import)||!SupportedSignature(import.Signature))return null;
                var args=match.Groups[2].Value.Trim().Length==0?[]:match.Groups[2].Value.Split(',').Select(s=>s.Trim()).ToArray();
                if(args.Length!=import.Signature.Args.Count)return null;
                var outputs=new List<(string Name,string Type)>();
                for(int i=0;i<args.Length;i++)
                {
                    var p=import.Signature.Args[i];string arg=args[i];
                    if(p.IsOut)
                    {
                        if(!arg.StartsWith("out ",StringComparison.Ordinal))return null;
                        string address=arg[4..].Trim();string[] tokens=address.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                        if(tokens is [var existing]&&vars.TryGetValue(existing,out var stored)&&stored.Type==p.Type)outputs.Add((existing,p.Type));
                        else if(tokens is [var type,var name]&&type==p.Type&&Name.IsMatch(name)&&!vars.ContainsKey(name)&&!outputs.Any(o=>o.Name==name))outputs.Add((name,p.Type));
                        else return null;
                    }
                    else if(p.Mode is not null||Atom(arg)!=p.Type)return null;
                }
                foreach(var o in outputs)vars[o.Name]=(o.Type,true);
                return import.Signature.Return;
            }
            var atom=Atom(expr);if(atom is not null)return atom;
            // Deliberately homogeneous arithmetic only; no implicit casts.
            var math=Regex.Match(expr,@"\A(.+?)\s*([+*])\s*(.+)\z",RegexOptions.CultureInvariant);
            if(!math.Success)return null;
            var left=Atom(math.Groups[1].Value);var right=Atom(math.Groups[3].Value);
            return left is "int" or "long" or "double"&&left==right?left:null;
        }
        var statements=text.Split(';',StringSplitOptions.TrimEntries);
        if(statements.Length is <2 or >33||statements[^1].Length!=0)return false;
        for(int i=0;i<statements.Length-1;i++)
        {
            string s=statements[i];
            if(s=="return"||s.StartsWith("return ",StringComparison.Ordinal))
            {
                if(i!=statements.Length-2)return false;
                string? type=s=="return"?"void":Expression(s[7..]);
                return type==signature.Return&&signature.Args.Where(a=>a.IsOut).All(a=>vars[a.Name].Assigned);
            }
            var printed=Print.Match(s);
            if(printed.Success){if(Expression(printed.Groups[1].Value) is not { } type||type=="void")return false;continue;}
            var declared=Declare.Match(s);
            if(declared.Success)
            {
                string type=declared.Groups[1].Value,name=declared.Groups[2].Value;
                if(vars.ContainsKey(name)||Expression(declared.Groups[3].Value) is not { } actual||actual=="void"||
                    type!="var"&&type!=actual)return false;
                vars[name]=(actual,true);continue;
            }
            var assigned=Assign.Match(s);
            if(assigned.Success)
            {
                string name=assigned.Groups[1].Value;
                if(!vars.TryGetValue(name,out var old)||Expression(assigned.Groups[2].Value)!=old.Type)return false;
                vars[name]=(old.Type,true);continue;
            }
            if(!Call.IsMatch(s)||Expression(s) is null)return false;
        }
        return signature.Return=="void"&&signature.Args.Where(a=>a.IsOut).All(a=>vars[a.Name].Assigned);
    }
    public bool IsMarker(RevisionTarget target)=>admitted&&groups.ContainsKey(target);
    public bool Available(RevisionTarget target)=>enabled&&groups.ContainsKey(target);
    public IEnumerable<Group> Groups(string owner)=>groups.Values.Where(g=>g.Target.ObjectId==owner&&admitted);
    public IEnumerable<Group> AllGroups()=>groups.Values.Where(g=>admitted);
    public RevisionTarget[] Affected(RevisionTarget target)=>groups.TryGetValue(target,out var g)?
        g.Bodies.Concat(g.Features.Select(id=>new RevisionTarget(id,"$contract"))).Distinct().ToArray():[];
    public bool HasEdits=>archives.Count!=0;
    public bool IsChangedFeature(string id)=>features.TryGetValue(id,out var f)&&currentReturns[id]!=f.Declaration.Element.Signature!.Return;
    public FunctionSignature? CurrentSignature(string id)=>features.TryGetValue(id,out var f)&&admitted?Signature(f.Declaration.Element,currentReturns):null;
    public Group[] DrainUpdates(){var result=updates.Select(key=>groups[key]).ToArray();updates.Clear();return result;}
    public bool CanReceiveGroup(Group group,Func<RevisionTarget,bool> canReceive)=>Affected(group.Target).All(canReceive);
    public bool Shape(RevisionTarget target,JsonElement value)=>IsMarker(target)&&Read(value) is not null;
    static Form? Read(JsonElement value)
    {
        try
        {
            if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=131072} text)return null;
            using var doc=JsonDocument.Parse(text);
            if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]{"bodies","returns"})||
                doc.RootElement.GetProperty("returns").ValueKind!=JsonValueKind.Array||doc.RootElement.GetProperty("bodies").ValueKind!=JsonValueKind.Array)return null;
            var returns=doc.RootElement.GetProperty("returns").EnumerateArray().ToArray();var bodies=doc.RootElement.GetProperty("bodies").EnumerateArray().ToArray();
            if(returns.Length is <1 or >8||bodies.Length is <1 or >16||
                returns.Any(row=>row.ValueKind!=JsonValueKind.Object||!row.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]{"id","type"}))||
                bodies.Any(row=>row.ValueKind!=JsonValueKind.Object||!row.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]{"id","source","version"})))return null;
            var form=JsonSerializer.Deserialize<Form>(text,Web);
            return form is not null&&form.Returns.All(r=>r.Id is {Length:>0 and <=256}&&r.Type is {Length:>0 and <=256})&&
                form.Bodies.All(b=>b.Id is {Length:>0 and <=256}&&b.Version>=0&&b.Source is not null&&AuthoredSourceTarget.Valid(b.Source))?form:null;
        }
        catch(Exception e)when(e is JsonException or InvalidOperationException or ArgumentException or NullReferenceException){return null;}
    }
    static JsonElement Value(Form form)=>JsonSerializer.SerializeToElement(JsonSerializer.Serialize(form,Web));
    Form Current(Group group,Func<RevisionTarget,RevisionValue?> get)=>new(group.Features.Select(id=>new ReturnRow(id,currentReturns[id])).ToArray(),
        group.Bodies.Select(target=>{var v=get(target)??throw new InvalidDataException("Missing approved body");return new BodyRow(target.ObjectId,v.Version,v.Value.GetString()!);}).ToArray());
    public RevisionValue View(Group group,RevisionJournal journal)=>new(journal.Contains(group.Target)?journal.Get(group.Target).Version:0,
        Value(Current(group,key=>journal.Contains(key)?journal.Get(key):null)));
    public JsonElement? Previous(Group group,RevisionJournal journal)
    {
        if(!enabled||!archives.TryGetValue(group.Target,out var archive)||!journal.Contains(group.Target)||journal.Get(group.Target).Version!=archive.Version)return null;
        if(archive.Bodies.Any(b=>!journal.Contains(new(b.Id,"body:common"))||journal.Get(new(b.Id,"body:common")).Version!=b.Version+1))return null;
        return Value(new(archive.Returns,archive.Bodies.Select(b=>b with{Version=journal.Get(new(b.Id,"body:common")).Version}).ToArray()));
    }
    FunctionSignature Signature(Element e,IReadOnlyDictionary<string,string> returns)
    {
        var sig=e.Signature!;
        string id=e.Kind=="implementation"?e.Function!:e.Id;
        return returns.TryGetValue(id,out var type)?new(sig.Args.ToList(),type):sig;
    }
    Dictionary<string,Import> Imports(Element e,IReadOnlyDictionary<string,string> returns)=>e.Imports.ToDictionary(row=>row.Key,
        row=>returns.TryGetValue(row.Value.Id,out var type)?row.Value with{Signature=new(row.Value.Signature.Args.ToList(),type)}:row.Value,StringComparer.Ordinal);
    Prepared? Prepare(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!Available(target)||!groups.TryGetValue(target,out var group)||Read(value) is not { } next||
            !next.Returns.Select(r=>r.Id).SequenceEqual(group.Features)||!next.Bodies.Select(b=>b.Id).SequenceEqual(group.Bodies.Select(t=>t.ObjectId))||
            next.Returns.Any(r=>!group.Types.Contains(r.Type,StringComparer.Ordinal)))return null;
        var prior=Current(group,get);
        if(next.Returns.Select(r=>r.Type).SequenceEqual(prior.Returns.Select(r=>r.Type))||
            !next.Bodies.Select(b=>b.Version).SequenceEqual(prior.Bodies.Select(b=>b.Version)))return null;
        var returns=new Dictionary<string,string>(currentReturns,StringComparer.Ordinal);
        foreach(var r in next.Returns)returns[r.Id]=r.Type;
        foreach(var row in next.Bodies)
        {
            var body=bodies[new(row.Id,"body:common")];var e=body.Declaration.Element;
            if(!Prove(row.Source,Signature(e,returns),Imports(e,returns)))return null;
        }
        var changes=new[]{new RevisionChange(target,get(target)?.Version??0,value.Clone())}
            .Concat(next.Bodies.Select(b=>new RevisionChange(new(b.Id,"body:common"),b.Version,JsonSerializer.SerializeToElement(b.Source)))).ToArray();
        return new(group,prior,next,changes);
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>Prepare(target,value,key=>journal.Contains(key)?journal.Get(key):null)?.Changes;
    public bool Validate(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        prepared=null;
        if(!admitted&&!HasEdits)return !commit.Changes.Any(c=>IsMarker(c.Target));
        if(commit.Changes.Any(c=>IsMarker(c.Target)))
        {
            if(commit.WorkerOrigin is not null||Prepare(commit.Changes[0].Target,commit.Changes[0].Value,key=>state.GetValueOrDefault(key)) is not { } plan||
                plan.Changes.Length!=commit.Changes.Length||!plan.Changes.Zip(commit.Changes).All(p=>p.First.Target==p.Second.Target&&p.First.BaseVersion==p.Second.BaseVersion&&JsonElement.DeepEquals(p.First.Value,p.Second.Value)))return false;
            prepared=(commit.Id,plan);return true;
        }
        // Once a captured header has changed, disallow other structural
        // mutations on its exact owner/feature/implementation closure.
        if(commit.Changes.Any(c=>BlueprintInsertion.IsCallValue(c.Value)&&c.Value.TryGetProperty("feature",out var id)&&id.ValueKind==JsonValueKind.String&&IsChangedFeature(id.GetString()!)))return false;
        return !commit.Changes.Any(c=>protectedIds.Contains(c.Target.ObjectId)&&!c.Target.FieldId.StartsWith("body:",StringComparison.Ordinal)&&
            (c.Target.FieldId.StartsWith('$')||c.Target.FieldId.Contains(':')));
    }
    public bool AllowsTouch(RevisionCommit commit,RevisionTarget target)=>groups.TryGetValue(commit.Changes[0].Target,out var group)&&group.Bodies.Contains(target);
    public void ObserveApplied(RevisionCommit commit)
    {
        updates.Clear();
        if(prepared is { } applied&&applied.Id==commit.Id)
        {
            var plan=applied.Plan;
            foreach(var row in plan.Next.Returns){currentReturns[row.Id]=row.Type;protectedIds.Add(row.Id);protectedIds.Add(features[row.Id].Owner);
                if(kinds.TryGetValue(row.Type,out var kind))protectedIds.Add(kind.Id);}
            foreach(var body in plan.Group.Bodies)protectedIds.Add(body.ObjectId);
            archives[plan.Group.Target]=new(plan.Prior.Returns,plan.Prior.Bodies,commit.Changes[0].BaseVersion+1);
            foreach(var body in plan.Group.Bodies)
                if(byBody.TryGetValue(body,out var linked))foreach(var group in linked)updates.Add(group.Target);
            updates.Add(plan.Group.Target);
            prepared=null;return;
        }
        if(!enabled)return;
        // Any new opaque source or unknown structural receipt invalidates
        // later contract mutation/Undo. Independent ordinary data writes
        // never trigger admission or a full source scan.
        foreach(var c in commit.Changes)
        {
            if(byBody.TryGetValue(c.Target,out var linked))foreach(var group in linked)updates.Add(group.Target);
            if(c.Target.FieldId.StartsWith("body:",StringComparison.Ordinal))
            {
                if(!bodies.TryGetValue(c.Target,out var body)||c.Value.ValueKind!=JsonValueKind.String||
                    !Prove(c.Value.GetString()!,Signature(body.Declaration.Element,currentReturns),Imports(body.Declaration.Element,currentReturns)))enabled=false;
            }
            else if(c.Target.FieldId.StartsWith("node:",StringComparison.Ordinal))
            {
                if(c.Value.ValueKind!=JsonValueKind.String||!SafeNode(c.Value.GetString()!))enabled=false;
            }
            else if(c.Target.FieldId.StartsWith('$')||c.Target.FieldId.Contains(':'))enabled=false;
        }
        if(!enabled)updates.UnionWith(groups.Keys);
    }
    string? HeaderText(Declaration d)
    {
        var e=d.Element;
        if(e.Kind=="function"&&IsChangedFeature(e.Id))
        {
            var provider=e.Provides.Single();
            return $"function {e.Id} {Signature(e,currentReturns).Format()} {{ provide {provider.Key} with {provider.Value.Id}; }}";
        }
        if(e.Kind=="implementation"&&(e.Function is not null&&IsChangedFeature(e.Function)||e.Imports.Values.Any(i=>IsChangedFeature(i.Id))))
        {
            if(!DirectImplementation(e))throw new InvalidDataException("Captured consumer declaration no longer exact");
            string imports=string.Join(" ",Imports(e,currentReturns).Select(row=>$"import {row.Value.Id} as {row.Key} {row.Value.Signature.Format(false)};"));
            return $"implementation {e.Id} for {e.Function} {Signature(e,currentReturns).Format()} {{ {imports} body common {JsonSerializer.Serialize(e.Bodies["common"].Path)}; }}";
        }
        return null;
    }
    public string? CurrentDefinition(string id)=>HasEdits&&declarations.TryGetValue(id,out var d)?HeaderText(d):null;
    public Header[] Headers()
    {
        if(!HasEdits)return [];
        var result=new List<Header>();
        foreach(var d in declarations.Values)
        {
            var e=d.Element;
            if(HeaderText(d) is not { } source)continue;
            var verify=new Parser(source,"<captured-return-materialization>").ParseElement();
            if(verify.Id!=e.Id||verify.Signature?.Format()!=Signature(e,currentReturns).Format())throw new InvalidDataException("Captured native return materialization differs");
            result.Add(new(d.Path,d.Bytes,LegacyRead.Encode(source,LegacyRead.HasBom(d.Bytes))));
        }
        return result.ToArray();
    }
}
