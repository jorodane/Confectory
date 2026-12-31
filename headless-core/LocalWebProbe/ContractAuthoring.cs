using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// The Information and Module identities are native declarations, not a
// browser type system. All mutable facts derive from exact applied receipts.
internal sealed class ContractAuthoring
{
    public const string Form="contract:new",FormType="contract-create",Fields="$information-fields",FieldsType="information-fields",
        ProviderPrefix="$module-default:",ProviderType="module-provider",Requirements="$module-requirements",RequirementsType="module-requirements",Parent="$module-extends",ParentType="module-parent",Includes="$module-includes",IncludesType="module-includes",MemberPrefix="$module-member:",MemberType="module-member",OverridePrefix="$module-override:",OverrideType="module-override",Attachment="$module-attachment",AttachmentType="module-attachment";
    const string Prefix="contract:create:",Claim="$declaration";
    readonly string ns;
    ManagedDeclarationNames? managed;
    internal void GrantEmptyManaged(LiveManagedPack pack)=>(managed??=new ManagedDeclarationNames(ns)).GrantEmptyManaged(pack);
    public string[] ManagedOwners()=>managed?.Owners()??[];
    readonly HashSet<string> names,paths;
    readonly TypedDataCatalog typed;
    readonly ObjectCreationSpec creation;
    readonly Dictionary<string,Element> definitions=new(StringComparer.Ordinal);
    readonly HashSet<string> capturedModules=new(StringComparer.Ordinal);
    readonly Dictionary<string,Dictionary<string,string>> information=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> attachments=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> moduleOwners=new(StringComparer.Ordinal),moduleChildren=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,string> overrides=new();
    readonly Dictionary<RevisionTarget,(RequiredFunction Requirement,ElementReference Provider)> removedMembers=new();
    readonly Dictionary<string,HashSet<RevisionTarget>> removedByModule=new(StringComparer.Ordinal);
    readonly Dictionary<string,TypedDataCatalog.ModuleChoice> choices;
    readonly Dictionary<string,string> nominalTypes=new(StringComparer.Ordinal);
    readonly HashSet<string> activeEvolved=new(StringComparer.Ordinal);
    readonly HashSet<string> signatureUsers=new(StringComparer.Ordinal),signatureTransitions=new(StringComparer.Ordinal);
    readonly Dictionary<string,InformationStructs.Definition> moduleContracts=new(StringComparer.Ordinal);
    readonly Dictionary<string,ModuleContract> moduleBindings=new(StringComparer.Ordinal);
    public string[] DrainLocks()
    {
        var result=typed.DrainUses().Concat(signatureTransitions).Where(id=>IsInfo(id)||IsModule(id)&&signatureUsers.Contains(id)).Distinct(StringComparer.Ordinal).ToArray();
        signatureTransitions.Clear();return result;
    }
    public string Anchor=>creation.Anchor;
    internal string? DirectPrivateSlot(string owner,string module,string feature)
    {
        if(!typed.CapturedModuleOwner(owner)||!definitions.TryGetValue(module,out var declaration)||
            declaration.Kind!="module"||declaration.Parent is not null||declaration.Includes.Count!=0||
            !declaration.Requires.TryGetValue(feature,out var required)||required.Origin!=module)return null;
        return module;
    }
    internal string[] DirectPrivateModules()=>definitions.Values.Where(e=>e.Kind=="module"&&e.Parent is null&&e.Includes.Count==0&&
        e.Requires.Count is >=1 and <=16&&e.Requires.Values.All(r=>r.Origin==e.Id)).Select(e=>e.Id).Order(StringComparer.Ordinal).Take(64).ToArray();
    internal RevisionTarget[] DirectPrivateBasis(string owner,string module)=>!IsModule(module)?[]:
        [new(module,Requirements),new(module,Parent),new(module,Includes),
            ..definitions[module].Requires.Keys.Order(StringComparer.Ordinal).SelectMany(fn=>new[]{new RevisionTarget(owner,OverridePrefix+fn),
                new RevisionTarget(module,ProviderPrefix+fn),new RevisionTarget(module,MemberPrefix+fn)})];
    internal string? PrivateSlot(string owner,string feature)=>attachments.TryGetValue(owner,out var module)?DirectPrivateSlot(owner,module,feature):null;
    // Called only after the complete native wide candidate has been validated;
    // the typed registry already contains the exact final owner.
    internal void RegisterStructuralAttachment(string owner,string module)
    {
        if(attachments.Remove(owner,out var prior))moduleOwners[prior].Remove(owner);
        if(module.Length==0)
        {
            foreach(var key in overrides.Keys.Where(key=>key.ObjectId==owner).ToArray())overrides.Remove(key);
            return;
        }
        if(!IsModule(module))throw new InvalidDataException("Unadmitted mixed module");
        typed.RegisterAttachment(owner,module);
        attachments[owner]=module;
        if(!moduleOwners.TryGetValue(module,out var members))moduleOwners.Add(module,members=new(StringComparer.Ordinal));
        members.Add(owner);
    }
    internal void RegisterPrivateOverride(RevisionTarget target,string provider)
    {
        if(!IsOverride(target))throw new InvalidDataException("Private slot no longer exists");
        typed.RegisterOverride(target.ObjectId,OverrideFunction(target)!,provider);overrides[target]=provider;
    }
    ContractAuthoring(string ns,IEnumerable<string> names,IEnumerable<string> paths,ObjectCreationSpec creation,TypedDataCatalog typed)
    {
        this.ns=ns;this.creation=creation;this.typed=typed;
        this.names=names.ToHashSet(StringComparer.OrdinalIgnoreCase);this.paths=paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        choices=typed.ModuleChoices().ToDictionary(row=>row.Function,StringComparer.Ordinal);
    }
    public static ContractAuthoring? Admit(TargetProjectBaseline baseline,ObjectCreationSpec? creation,TypedDataCatalog? typed,SemanticDeclarationCreation? semantic)
    {
        if(!baseline.ContractAuthoring||creation is not {NominalAuthoring:true}||typed is null||baseline.Reconstruction?.Selection is not { } selection)return null;
        typed.AdmitModuleOwners(baseline.Objects.Where(row=>row.Fields.Any(field=>field.Writable)&&semantic?.HasRelationPanel(row.Id)!=true).Select(row=>row.Id));
        var inputs=baseline.Reconstruction;
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        string directory=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string prefix=directory.Length==0?"":directory+"/";
        var result=new ContractAuthoring(project.Namespace,project.Elements.Keys,inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]),creation,typed)
            {managed=selection.ManagedAuthoring?ManagedDeclarationNames.Admit(inputs):null};
        if(result.managed is not null)
        {
            var declarations=inputs.CatalogManifests().SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))).ToArray();
            var approved=result.ManagedOwners().ToHashSet(StringComparer.Ordinal);
            foreach(var element in declarations.Where(e=>e.Kind=="module"&&approved.Contains(PackPaths.Namespace(e.Id))&&
                e.Parent is null&&e.Includes.Count==0&&e.Requires.Count is >=1 and <=16&&e.Defaults.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(e.Requires.Keys)))
            {
                string owner=PackPaths.Namespace(element.Id);
                if(element.Requires.Keys.Any(fn=>PackPaths.Namespace(fn)!=owner||PackPaths.Namespace(element.Defaults[fn].Id)!=owner||
                    !result.Provider(fn,element.Defaults[fn].Id)))continue;
                var consumers=declarations.Where(e=>e.Id!=element.Id&&ObjectCreationSpec.References(e,element.Id)).ToArray();
                if(consumers.Any(e=>e.Kind!="object"||e.Parent is not null||e.Modules.Count!=1||e.Modules[0].Id!=element.Id||
                    e.Provides.Count!=0||PackPaths.Namespace(e.Id)!=project.Namespace&&!approved.Contains(PackPaths.Namespace(e.Id))||
                    declarations.Any(child=>child.Parent==e.Id)))continue;
                if(!ManagedCapturedContract.ModuleEligible(element,LegacyRead.Decode(inputs.Files[element.Loc.File]))||
                    typed.ValidateModule(element,true,consumers.Select(e=>e.Id)) is null)continue;
                result.definitions.Add(element.Id,element);result.capturedModules.Add(element.Id);
                result.moduleOwners.Add(element.Id,consumers.Select(e=>e.Id).ToHashSet(StringComparer.Ordinal));result.RefreshModule(element.Id,true);
            }
        }
        return result;
    }
    public string Id(string name)=>managed?.Id(name)??ns+"::"+name;
    static string FileName(string name)=>"overlay-contract-"+name+".celem";
    bool CanName(string name)=>managed?.Available(name,FileName)==true||Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&!names.Contains(name)&&!paths.Contains(FileName(name));
    bool CanId(string id)=>(managed?.Key(id)??(id.StartsWith(ns+"::",StringComparison.Ordinal)?id[(ns.Length+2)..]:null)) is { } key&&CanName(key);
    public (string Kind,string Name)? Marker(RevisionTarget target)
    {
        if(target.ObjectId!=Anchor||!target.FieldId.StartsWith(Prefix,StringComparison.Ordinal))return null;
        var parts=target.FieldId[Prefix.Length..].Split(':');
        return parts is [var kind,var name]&&kind is "schema" or "module"&&CanName(name)?(kind,name):null;
    }
    public RevisionTarget[] Affected(RevisionTarget target)=>target.FieldId==Fields&&IsInfo(target.ObjectId)?[new(target.ObjectId,"$schema-state")]:
        IsParent(target)?[new(target.ObjectId,Requirements),new(target.ObjectId,Includes),..MemberTargets(target.ObjectId)]:
        IsRequirements(target)?[new(target.ObjectId,Parent),new(target.ObjectId,Includes),..MemberTargets(target.ObjectId)]:
        IsIncludes(target)?[new(target.ObjectId,Requirements),new(target.ObjectId,Parent),..MemberTargets(target.ObjectId)]:
        IsMember(target)?[new(target.ObjectId,ProviderPrefix+MemberFunction(target)),new(target.ObjectId,Requirements),new(target.ObjectId,Parent),new(target.ObjectId,Includes)]:
        IsModule(target.ObjectId)&&ProviderFunction(target) is { } fn?[new(target.ObjectId,MemberPrefix+fn)]:
        IsAttachment(target)&&attachments.TryGetValue(target.ObjectId,out var module)?moduleBindings[module].Required.Keys.Order(StringComparer.Ordinal)
            .Select(function=>new RevisionTarget(target.ObjectId,OverridePrefix+function)).ToArray():
        IsOverride(target)?[new(target.ObjectId,Attachment)]:[];
    public RevisionTarget[] Claims(RevisionTarget target)=>Marker(target) is { } marker?[new(Id(marker.Name),Claim)]:[];
    public bool Known(string id)=>definitions.ContainsKey(id);
    public bool IsInfo(string id)=>information.ContainsKey(id);
    internal IReadOnlyDictionary<string,SchemaField>? DirectInformationFields(string id)=>IsInfo(id)?definitions[id].Fields:null;
    public bool CanEditInfo(string id)=>IsInfo(id)&&!signatureUsers.Contains(id)&&!typed.Used(id);
    public FunctionSignature? DirectRequirement(string id,string function)=>definitions.GetValueOrDefault(id)?.Requires.GetValueOrDefault(function) is { } requirement&&requirement.Origin==id?requirement.Signature:null;
    public IEnumerable<KeyValuePair<string,RequiredFunction>> DirectRequirements(string id)=>definitions.GetValueOrDefault(id)?.Requires
        .Where(row=>row.Value.Origin==id)??[];
    public bool IsModule(string id)=>definitions.TryGetValue(id,out var element)&&element.Kind=="module";
    public bool CanGrow(string id)=>IsModule(id)&&!capturedModules.Contains(id)&&!signatureUsers.Contains(id)&&moduleBindings[id].Required.Count<16;
    public bool IsRequirements(RevisionTarget target)=>target.FieldId==Requirements&&IsModule(target.ObjectId);
    public bool IsIncludes(RevisionTarget target)=>target.FieldId==Includes&&IsModule(target.ObjectId);
    public bool IsParent(RevisionTarget target)=>target.FieldId==Parent&&IsModule(target.ObjectId);
    public bool CanParent(string id)=>IsModule(id)&&!capturedModules.Contains(id)&&!signatureUsers.Contains(id)&&!typed.Used(id)&&definitions[id].Parent is null;
    public bool IsOverride(RevisionTarget target)=>OverrideFunction(target) is { } fn&&attachments.TryGetValue(target.ObjectId,out var module)&&moduleBindings[module].Required.ContainsKey(fn);
    static string? OverrideFunction(RevisionTarget target)=>target.FieldId.StartsWith(OverridePrefix,StringComparison.Ordinal)?target.FieldId[OverridePrefix.Length..]:null;
    static string? MemberFunction(RevisionTarget target)=>target.FieldId.StartsWith(MemberPrefix,StringComparison.Ordinal)?target.FieldId[MemberPrefix.Length..]:null;
    public bool IsMember(RevisionTarget target)=>IsModule(target.ObjectId)&&MemberFunction(target) is { } fn&&
        (definitions[target.ObjectId].Requires.ContainsKey(fn)||removedMembers.ContainsKey(target));
    public bool CanMember(RevisionTarget target)=>IsMember(target)&&!capturedModules.Contains(target.ObjectId)&&!typed.Used(target.ObjectId)&&
        (removedMembers.ContainsKey(target)?moduleBindings[target.ObjectId].Required.Count<16:definitions[target.ObjectId].Requires.Count>1);
    IEnumerable<RevisionTarget> RemovedTargets(string id)=>removedByModule.TryGetValue(id,out var members)?members:[];
    public RevisionTarget[] MemberTargets(string id)=>!IsModule(id)?[]:definitions[id].Requires.Keys.Select(fn=>new RevisionTarget(id,MemberPrefix+fn))
        .Concat(RemovedTargets(id)).Distinct().OrderBy(target=>target.FieldId,StringComparer.Ordinal).ToArray();
    public bool IsVirtual(RevisionTarget target)=>capturedModules.Contains(target.ObjectId)&&ProviderFunction(target) is { } capturedFunction&&definitions[target.ObjectId].Defaults.ContainsKey(capturedFunction)||IsRequirements(target)||IsOverride(target)||IsParent(target)||IsIncludes(target)||IsMember(target);
    public bool CanEdit(RevisionTarget target)=>IsMember(target)?CanMember(target):IsRequirements(target)||IsIncludes(target)?CanGrow(target.ObjectId):IsParent(target)?CanParent(target.ObjectId):target.FieldId!=Fields||CanEditInfo(target.ObjectId);
    public bool IsEdit(RevisionTarget target)=>IsVirtual(target)||IsInfo(target.ObjectId)&&target.FieldId==Fields||
        IsModule(target.ObjectId)&&ProviderFunction(target) is { } function&&definitions[target.ObjectId].Requires.ContainsKey(function);
    public bool IsAttachment(RevisionTarget target)=>target.FieldId==Attachment&&typed.IsModuleOwner(target.ObjectId);
    public bool CanAttach(RevisionTarget target)=>IsAttachment(target);
    public bool IsSpecial(RevisionTarget target)=>target.FieldId.StartsWith(Prefix,StringComparison.Ordinal)||target.FieldId==Fields||
        target.FieldId.StartsWith(ProviderPrefix,StringComparison.Ordinal)||target.FieldId.StartsWith(OverridePrefix,StringComparison.Ordinal)||target.FieldId.StartsWith(MemberPrefix,StringComparison.Ordinal)||target.FieldId==Requirements||target.FieldId==Parent||target.FieldId==Includes||target.FieldId==Attachment;
    static string? Text(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0 and <=16384} text?text:null;
    static bool Shape(JsonElement row,string first,string second)=>row.ValueKind==JsonValueKind.Object&&row.EnumerateObject().Count()==2&&
        row.TryGetProperty(first,out var a)&&a.ValueKind==JsonValueKind.String&&row.TryGetProperty(second,out var b)&&b.ValueKind==JsonValueKind.String;
    static Dictionary<string,string>? Rows(JsonElement value,string first,string second,int max)
    {
        if(Text(value) is not { } text)return null;
        try
        {
            using var doc=JsonDocument.Parse(text,new(){MaxDepth=4});
            if(doc.RootElement.ValueKind!=JsonValueKind.Array||doc.RootElement.GetArrayLength() is 0||doc.RootElement.GetArrayLength()>max)return null;
            var result=new Dictionary<string,string>(StringComparer.Ordinal);var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in doc.RootElement.EnumerateArray())
            {
                if(!Shape(row,first,second))return null;
                string key=row.GetProperty(first).GetString()!,item=row.GetProperty(second).GetString()!;
                if(!names.Add(key))return null;
                result.Add(key,item);
            }
            return result;
        }
        catch(JsonException){return null;}
    }
    Dictionary<string,string>? Info(string id,JsonElement value,bool edit)
    {
        var fields=Rows(value,"name","type",32);
        if(fields is null)return null;
        try
        {
            foreach(var (name,type) in fields)
            {
                if(!CreatedValue.Types.Contains(type)&&!CreatedValue.IsNominal(type))return null;
                CreatedValue.ValidateField(id,name,type);
            }
            if(edit&&(!information.TryGetValue(id,out var old)||signatureUsers.Contains(id)||typed.Used(id)||fields.Count<=old.Count||
                old.Any(row=>!fields.TryGetValue(row.Key,out var type)||type!=row.Value)))return null;
            return typed.StandaloneCandidate(id,fields,edit) is null?null:fields;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException){return null;}
    }
    bool Provider(string function,string provider)=>choices.TryGetValue(function,out var choice)&&choice.Providers.Contains(provider,StringComparer.Ordinal);
    Element? Module(string id,JsonElement value)
    {
        var slots=Rows(value,"function","provider",16);
        if(slots is null||slots.Any(row=>!Provider(row.Key,row.Value)||PackPaths.Namespace(id)!=ns&&
            (PackPaths.Namespace(row.Key)!=PackPaths.Namespace(id)||PackPaths.Namespace(row.Value)!=PackPaths.Namespace(id))))return null;
        var candidate=typed.ModuleCandidate(id,slots);
        return typed.ValidateModule(candidate,false) is null?null:candidate;
    }
    static string? ProviderFunction(RevisionTarget target)=>target.FieldId.StartsWith(ProviderPrefix,StringComparison.Ordinal)?target.FieldId[ProviderPrefix.Length..]:null;
    Element? ProviderEdit(RevisionTarget target,JsonElement value)
    {
        if(!IsModule(target.ObjectId)||ProviderFunction(target) is not { } function||Text(value) is not { } provider||
            !definitions[target.ObjectId].Requires.ContainsKey(function)||!Provider(function,provider)||
            PackPaths.Namespace(target.ObjectId)!=ns&&(PackPaths.Namespace(function)!=PackPaths.Namespace(target.ObjectId)||PackPaths.Namespace(provider)!=PackPaths.Namespace(target.ObjectId)))return null;
        var candidate=JsonData.Clone(definitions[target.ObjectId]);
        candidate.Defaults[function]=new(provider,new(),candidate.Id,"implementation");
        if(capturedModules.Contains(candidate.Id))
        {
            if(PackPaths.Namespace(provider)!=PackPaths.Namespace(candidate.Id)||Descendants(candidate.Id).Length!=0||
                typed.ValidateModule(candidate,true,Owners(candidate.Id)) is not { } proof||proof.ShapeHash!=moduleContracts[candidate.Id].ShapeHash)return null;
            return candidate;
        }
        return typed.ValidModuleDefault(candidate.Id,function,provider)?candidate:null;
    }
    Element? Extend(RevisionTarget target,JsonElement value)
    {
        if(!IsRequirements(target)||!CanGrow(target.ObjectId)||Rows(value,"function","provider",16) is not { } slots)return null;
        var old=definitions[target.ObjectId];
        var effective=moduleBindings[old.Id];
        if(slots.Count+effective.Required.Count>16||slots.Any(row=>effective.Required.ContainsKey(row.Key)||removedMembers.ContainsKey(new(old.Id,MemberPrefix+row.Key))||!Provider(row.Key,row.Value)||PackPaths.Namespace(old.Id)!=ns&&
            (PackPaths.Namespace(row.Key)!=PackPaths.Namespace(old.Id)||PackPaths.Namespace(row.Value)!=PackPaths.Namespace(old.Id))))return null;
        var candidate=typed.ModuleCandidate(old.Id,old.Defaults.ToDictionary(row=>row.Key,row=>row.Value.Id,StringComparer.Ordinal)
            .Concat(slots).ToDictionary(row=>row.Key,row=>row.Value,StringComparer.Ordinal));
        candidate.Parent=old.Parent;candidate.Includes=old.Includes.ToList();return typed.ValidateModule(candidate,true,Owners(old.Id)) is null?null:candidate;
    }
    Element? Inherit(RevisionTarget target,JsonElement value)
    {
        // Reparent only a fresh, unused child. The parent has a confirmed
        // typed signature user already, hence its requirement shape is
        // immutable and cannot be concurrently enlarged or reparented.
        if(!IsParent(target)||!CanParent(target.ObjectId)||Text(value) is not { } parent||
            !IsModule(parent)||parent==target.ObjectId||!signatureUsers.Contains(parent))return null;
        var old=definitions[target.ObjectId];var inherited=moduleBindings[parent];var current=moduleBindings[old.Id];
        if(inherited.Required.Count+current.Required.Count>16||current.Required.Keys.Any(inherited.Required.ContainsKey)||RemovedTargets(old.Id).Any(key=>inherited.Required.ContainsKey(MemberFunction(key)!)))return null;
        var candidate=JsonData.Clone(old);candidate.Parent=parent;
        return typed.ValidateModule(candidate,true) is null?null:candidate;
    }
    Element? Include(RevisionTarget target,JsonElement value)
    {
        if(!IsIncludes(target)||!CanGrow(target.ObjectId)||Text(value) is not { } text)return null;
        string[]? ids;
        try{ids=JsonSerializer.Deserialize<string[]>(text);}catch(JsonException){return null;}
        if(ids is not {Length:>0 and <=16}||ids.Any(id=>id is null||!IsModule(id)||id==target.ObjectId||!signatureUsers.Contains(id))||
            ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length)return null;
        var old=definitions[target.ObjectId];
        var previous=old.Includes.Select(edge=>edge.Id).ToArray();
        // Append-only edges to immutable-shape sources. No arbitrary
        // default conflict resolution, and no silent loss of a requirement.
        if(ids.Length<=previous.Length||!ids.Take(previous.Length).SequenceEqual(previous))return null;
        var slots=moduleBindings[old.Id].Required.Keys.ToHashSet(StringComparer.Ordinal);
        foreach(string id in ids.Skip(previous.Length))
            foreach(string fn in moduleBindings[id].Required.Keys)
                if(!slots.Add(fn)||slots.Count>16||removedMembers.ContainsKey(new(old.Id,MemberPrefix+fn)))return null;
        var candidate=JsonData.Clone(old);
        candidate.Includes=ids.Select(id=>new ElementReference(id,new(),old.Id,"module")).ToList();
        return typed.ValidateModule(candidate,true,Owners(old.Id)) is null?null:candidate;
    }
    Element? Member(RevisionTarget target,JsonElement value)
    {
        if(!CanMember(target)||value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||MemberFunction(target) is not { } fn)return null;
        var candidate=JsonData.Clone(definitions[target.ObjectId]);bool present=candidate.Requires.ContainsKey(fn);
        if(value.GetBoolean()==present)return null;
        if(present){candidate.Requires.Remove(fn);candidate.Defaults.Remove(fn);}
        else
        {
            if(!removedMembers.TryGetValue(target,out var archive)||moduleBindings[target.ObjectId].Required.ContainsKey(fn))return null;
            candidate.Requires.Add(fn,archive.Requirement);candidate.Defaults.Add(fn,archive.Provider);
        }
        return typed.ValidateModule(candidate,true) is null?null:candidate;
    }
    void LinkModule(string child,string parent)
    {
        if(!moduleChildren.TryGetValue(parent,out var children))moduleChildren.Add(parent,children=new(StringComparer.Ordinal));
        children.Add(child);
    }
    void RefreshModule(string id,bool shape)
    {
        moduleBindings[id]=typed.ModuleBindings(id);
        if(shape)moduleContracts[id]=typed.Generated(id);
        foreach(string child in Descendants(id))moduleBindings[child]=typed.ModuleBindings(child);
    }
    string[] Owners(string id)=>moduleOwners.TryGetValue(id,out var owners)?owners.ToArray():[];
    bool Override(RevisionTarget target,JsonElement value)=>IsOverride(target)&&value.ValueKind==JsonValueKind.String&&
        value.GetString() is { } provider&&OverrideFunction(target) is { } function&&
        (provider.Length==0||Provider(function,provider)||typed.Standalone(provider)!=null)&&typed.ValidOverride(target.ObjectId,function,provider);
    bool Attach(RevisionTarget target,JsonElement value)=>CanAttach(target)&&Text(value) is { } id&&IsModule(id)&&
        (!attachments.TryGetValue(target.ObjectId,out var prior)||prior!=id&&Descendants(prior).Contains(id,StringComparer.Ordinal)&&moduleBindings[prior].Required.Keys.All(moduleBindings[id].Required.ContainsKey))&&
        typed.ValidAttachment(target.ObjectId,id);
    public bool ValidEdit(RevisionTarget target,JsonElement value)=>target.FieldId==Fields&&IsInfo(target.ObjectId)?Info(target.ObjectId,value,true) is not null:
        IsAttachment(target)?Attach(target,value):IsRequirements(target)?Extend(target,value) is not null:IsParent(target)?Inherit(target,value) is not null:IsIncludes(target)?Include(target,value) is not null:IsMember(target)?Member(target,value) is not null:IsOverride(target)?Override(target,value):ProviderEdit(target,value) is not null;
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(Marker(target) is { } marker)
        {
            string id=Id(marker.Name);
            if(get(target) is not null||get(new(id,Claim)) is not null||get(new(id,"$contract")) is not null)return null;
            if(marker.Kind=="schema"&&Info(id,value,false) is { } fields)
                return [new(target,0,value),new(new(id,Claim),0,JsonSerializer.SerializeToElement("contract:schema")),new(new(id,Fields),0,value),
                    ObjectCreationSpec.StandaloneEvolution(id,0,fields)];
            if(marker.Kind=="module"&&Module(id,value) is { } module)
                return [new(target,0,value),new(new(id,Claim),0,JsonSerializer.SerializeToElement("contract:module")),
                    ..module.Defaults.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new RevisionChange(new(id,ProviderPrefix+row.Key),0,JsonSerializer.SerializeToElement(row.Value.Id)))];
            return null;
        }
        if(IsInfo(target.ObjectId)&&target.FieldId==Fields&&get(target) is { } prior&&Info(target.ObjectId,value,true) is { } next)
        {
            long version=ObjectCreationSpec.StandaloneVersion(target.ObjectId,get);
            if(version==0)return null;
            return [new(target,prior.Version,value),ObjectCreationSpec.StandaloneEvolution(target.ObjectId,version,next)];
        }
        if(IsRequirements(target)&&Extend(target,value) is { } grown)
            return [new(target,get(target)?.Version??0,value),..grown.Defaults.Where(row=>!definitions[target.ObjectId].Requires.ContainsKey(row.Key)).OrderBy(row=>row.Key,StringComparer.Ordinal)
                .Select(row=>new RevisionChange(new(target.ObjectId,ProviderPrefix+row.Key),0,JsonSerializer.SerializeToElement(row.Value.Id)))];
        if(IsParent(target)&&get(target) is null&&Inherit(target,value) is not null)return [new(target,0,value)];
        if(IsOverride(target)&&Override(target,value))return [new(target,get(target)?.Version??0,value)];
        if(IsIncludes(target)&&Include(target,value) is not null)return [new(target,get(target)?.Version??0,value)];
        if(IsMember(target)&&Member(target,value) is not null)return [new(target,get(target)?.Version??0,value)];
        if(IsAttachment(target)&&Attach(target,value))return [new(target,get(target)?.Version??0,value)];
        if(IsEdit(target)&&(get(target) is not null||capturedModules.Contains(target.ObjectId))&&ProviderEdit(target,value) is not null)return [new(target,get(target)?.Version??0,value)];
        return null;
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)
    {
        if(capturedModules.Contains(target.ObjectId)&&ProviderFunction(target) is { } fn)
            return ProviderEdit(target,value) is not null&&definitions[target.ObjectId].Defaults[fn].Id!=value.GetString();
        if(Marker(target) is { } marker)return marker.Kind=="schema"?Info(Id(marker.Name),value,false) is not null:Module(Id(marker.Name),value) is not null;
        if(IsAttachment(target))return Attach(target,value);
        if(IsRequirements(target))return Extend(target,value) is not null;
        if(IsOverride(target))return Override(target,value);
        if(IsParent(target))return Inherit(target,value) is not null;
        if(IsIncludes(target))return Include(target,value) is not null;
        if(IsMember(target))return Member(target,value) is not null;
        if(IsModule(target.ObjectId)&&ProviderFunction(target) is { } newFunction&&!definitions[target.ObjectId].Requires.ContainsKey(newFunction))
            return Text(value) is { } newProvider&&Provider(newFunction,newProvider);
        if(!CanId(target.ObjectId))return false;
        if(target.FieldId==Claim)return Text(value) is "contract:schema" or "contract:module";
        if(target.FieldId==Fields)return Info(target.ObjectId,value,false) is not null;
        return ProviderFunction(target) is { } function&&Text(value) is { } provider&&Provider(function,provider);
    }
    public bool Handles(RevisionCommit commit)=>commit.Changes.Any(change=>IsSpecial(change.Target)||
        change.Target.FieldId==Claim&&Text(change.Value) is "contract:schema" or "contract:module");
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        Plan(commit.Changes[0].Target,commit.Changes[0].Value,key=>state.TryGetValue(key,out var v)?v:null) is { } expected&&expected.Length==commit.Changes.Length&&
        expected.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&
            JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    public void ObserveApplied(RevisionCommit commit)
    {
        var change=commit.Changes[0];var target=change.Target;
        if(Marker(target) is { } marker)
        {
            string id=Id(marker.Name);
            if(marker.Kind=="schema")
            {
                var fields=Info(id,change.Value,false)!;var element=typed.StandaloneCandidate(id,fields,false)!;
                typed.RegisterStandalone(element,fields,false);information.Add(id,fields);definitions.Add(id,element);creation.RegisterStandalone(id);
                nominalTypes.Add(InformationStructs.Type(id),id);nominalTypes.Add(InformationReferences.Type(id),id);
            }
            else
            {
                var module=Module(id,change.Value)!;typed.RegisterModule(module,false);definitions.Add(id,module);RefreshModule(id,true);
                nominalTypes.Add(InformationStructs.Type(id),id);
            }
            return;
        }
        if(IsInfo(target.ObjectId)&&target.FieldId==Fields)
        {
            var fields=Info(target.ObjectId,change.Value,true)!;var element=typed.StandaloneCandidate(target.ObjectId,fields,true)!;
            typed.RegisterStandalone(element,fields,true);information[target.ObjectId]=fields;definitions[target.ObjectId]=element;
        }
        else if(IsAttachment(target))
        {
            string module=change.Value.GetString()!;typed.RegisterAttachment(target.ObjectId,module);
            if(attachments.TryGetValue(target.ObjectId,out var prior))moduleOwners[prior].Remove(target.ObjectId);
            attachments[target.ObjectId]=module;
            if(!moduleOwners.TryGetValue(module,out var owners))moduleOwners.Add(module,owners=new(StringComparer.Ordinal));
            owners.Add(target.ObjectId);
        }
        else if(IsParent(target))
        {
            var element=Inherit(target,change.Value)!;typed.RegisterModule(element,true);definitions[target.ObjectId]=element;LinkModule(element.Id,element.Parent!);RefreshModule(element.Id,true);
        }
        else if(IsIncludes(target))
        {
            var element=Include(target,change.Value)!;typed.RegisterModule(element,true);definitions[target.ObjectId]=element;
            foreach(var include in element.Includes)LinkModule(element.Id,include.Id);
            RefreshModule(element.Id,true);
        }
        else if(IsMember(target))
        {
            var element=Member(target,change.Value)!;var old=definitions[target.ObjectId];string fn=MemberFunction(target)!;
            if(change.Value.GetBoolean()){removedMembers.Remove(target);removedByModule[target.ObjectId].Remove(target);}
            else
            {
                removedMembers.Add(target,(old.Requires[fn],old.Defaults[fn]));
                if(!removedByModule.TryGetValue(target.ObjectId,out var removed))removedByModule.Add(target.ObjectId,removed=[]);
                removed.Add(target);
            }
            typed.RegisterModule(element,true);definitions[target.ObjectId]=element;RefreshModule(element.Id,true);
        }
        else if(IsRequirements(target))
        {
            var grown=Extend(target,change.Value)!;typed.RegisterModule(grown,true);definitions[target.ObjectId]=grown;RefreshModule(grown.Id,true);
        }
        else if(IsOverride(target))
        {
            string provider=change.Value.GetString()!;typed.RegisterOverride(target.ObjectId,OverrideFunction(target)!,provider);overrides[target]=provider;
        }
        else if(IsEdit(target))
        {
            var element=ProviderEdit(target,change.Value)!;typed.RegisterModule(element,true);definitions[target.ObjectId]=element;RefreshModule(element.Id,false);
        }
    }
    public bool FunctionType(string type)=>nominalTypes.ContainsKey(type);
    public object[] FunctionTypes()=>nominalTypes.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>(object)new{type=row.Key,id=row.Value,
        representation=IsModule(row.Value)?"interface":InformationReferences.IsType(row.Key)?"reference":"struct"}).ToArray();
    internal sealed record Port(string Function,string Mode,string Name,int Position,string Type);
    readonly Dictionary<string,Dictionary<string,List<Port>>> signaturePorts=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> portSchemas=new(StringComparer.Ordinal);
    internal IEnumerable<Port> SchemaPorts(string schema)=>signaturePorts.TryGetValue(schema,out var functions)
        ?functions.Values.SelectMany(rows=>rows):[];
    internal bool HasSignatureUse(string schema)=>signatureUsers.Contains(schema);
    void UpdatePorts(string function,FunctionSignature signature)
    {
        // Reorders/edit receipts replace this function's ports, not other
        // callers. The existing conservative lifetime guard is independent.
        if(portSchemas.Remove(function,out var prior))
            foreach(var id in prior)signaturePorts[id].Remove(function);
        void Include(string type,string mode,string name,int position)
        {
            if(!nominalTypes.TryGetValue(InformationStructs.BaseType(type),out var id)||(!IsInfo(id)&&!IsModule(id)))return;
            if(!portSchemas.TryGetValue(function,out var dependencies))portSchemas.Add(function,dependencies=new(StringComparer.Ordinal));
            dependencies.Add(id);
            if(!signaturePorts.TryGetValue(id,out var users))signaturePorts.Add(id,users=new(StringComparer.Ordinal));
            if(!users.TryGetValue(function,out var rows))users.Add(function,rows=[]);
            rows.Add(new(function,mode,name,position,type));
        }
        for(int i=0;i<signature.Args.Count;i++){
            var arg=signature.Args[i];
            Include(arg.Type,arg.IsOut?"out":arg.IsRef?"ref":"in",arg.Name,i);
        }
        Include(signature.Return,"return","",-1);
    }
    public void ObserveFunction(RevisionCommit commit,FunctionCreation? functions)
    {
        if(functions?.AdditionalProviderDeclarations(commit) is {Length:>0} additions)
        {
            bool privateSlot=PrivateSlotCopy.Target(commit.Changes[0].Target);
            foreach(var additional in additions)
            {
                typed.RegisterAdditionalProvider(additional,privateSlot);
                if(privateSlot)continue;
                var choice=choices[additional.Function!];
                choices[choice.Function]=choice with{Providers=choice.Providers.Append(additional.Id).Order(StringComparer.Ordinal).ToArray()};
            }
            return;
        }
        if(functions?.ConfirmedScopedProvider(commit) is { } scoped)
        {
            var choice=typed.RegisterScopedProvider(scoped.Feature,scoped.Implementation);
            choices.Add(choice.Function,choice);
            return;
        }
        if(functions?.ConfirmedCallContract(commit) is not { } contract)return;
        var feature=new Parser(contract.Source,"<confirmed-function>").ParseElement();
        var signature=feature.Signature!;
        if(functions.StandaloneImplementation(commit,feature) is {} body)typed.ObserveStandalone(feature,body);
        UpdatePorts(contract.Id,signature);
        foreach(string type in InformationStructs.SignatureTypes(signature))
            if(nominalTypes.TryGetValue(type,out var id)&&signatureUsers.Add(id)){signatureTransitions.Add(id);typed.MarkNominalConsumer(id);}
    }
    public void ObserveSchemaGrowth(RevisionCommit commit)
    {
        if(creation.StandaloneGrowth(commit) is not { } growth||!IsInfo(growth.Id))return;
        definitions[growth.Id]=typed.StandaloneDefinition(growth.Id);information[growth.Id]=growth.Fields;activeEvolved.Add(growth.Id);
    }
    public bool HasActiveGrowth(string id)=>activeEvolved.Contains(id);
    public RevisionValue InfoProjection(string id,RevisionJournal journal)=>!HasActiveGrowth(id)?journal.Get(new(id,Fields)):
        new(journal.Get(new(id,"$schema-state")).Version,JsonSerializer.SerializeToElement(JsonSerializer.Serialize(information[id].Select(row=>new{name=row.Key,type=row.Value}))));
    public TypedDataCatalog.ModuleChoice? ModuleChoice(string id)=>choices.GetValueOrDefault(id);
    public TypedDataCatalog.ModuleChoice[] ModuleChoices()=>choices.Values.OrderBy(row=>row.Function,StringComparer.Ordinal).ToArray();
    internal string ProjectOwner=>ns;
    internal readonly Dictionary<string,FunctionCreation.PackCall> PublicPacks=new(StringComparer.Ordinal);
    internal void AdmitProvider(FunctionCreation.PackCall call)
    {
        if(!typed.AdmitCaptured(call))return;
        PublicPacks.Add(call.Id,call);
        // Existing approved frame declarations carry the nominal result,
        // completion and cancellation ABI. Never infer this from a sync slot.
        if(call.Frame!=null)choices.Add(call.Id,new(call.Id,call.Signature.Format(false),[call.Implementation]));
    }
    internal void ObserveRecipe(Element feature,Element impl)=>typed.ObserveStandalone(feature,impl);
    internal bool UsesStandalone(string id)=>overrides.ContainsValue(id);
    internal Element? Standalone(string id)=>typed.Standalone(id);
    internal IEnumerable<string> PublicChoices(RevisionTarget target)=>IsOverride(target)?
        typed.CompatibleStandalone(OverrideFunction(target)!).Where(id=>typed.ValidOverride(target.ObjectId,OverrideFunction(target)!,id)):[];
    public string[] ProviderChoices(RevisionTarget target)=>IsParent(target)?Modules().Where(id=>id!=target.ObjectId).ToArray():(ProviderFunction(target)??OverrideFunction(target)) is { } fn&&choices.TryGetValue(fn,out var choice)?choice.Providers.Where(provider=>!IsModule(target.ObjectId)||PackPaths.Namespace(target.ObjectId)==ns||PackPaths.Namespace(provider)==PackPaths.Namespace(target.ObjectId)).ToArray():[];
    public string[] AttachedOwners(string module)=>Owners(module);
    public string? ParentOf(string id)=>IsModule(id)?definitions[id].Parent:null;
    public string[] IncludedBy(string id)=>IsModule(id)?definitions[id].Includes.Select(edge=>edge.Id).ToArray():[];
    public string[] Descendants(string module)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);var queue=new Queue<string>();
        if(moduleChildren.TryGetValue(module,out var direct))foreach(string id in direct)queue.Enqueue(id);
        while(queue.TryDequeue(out string? id))
            if(seen.Add(id)&&moduleChildren.TryGetValue(id,out var children))foreach(string child in children)queue.Enqueue(child);
        return seen.Order(StringComparer.Ordinal).ToArray();
    }
    public string[] CapturedOwners()=>typed.CapturedModuleOwners();
    public IReadOnlyDictionary<RevisionTarget,string> Overrides=>overrides;
    public TargetProjectField[] OwnerDescriptors(string owner,RevisionJournal journal)=>attachments.TryGetValue(owner,out var module)?
        moduleBindings[module].Required.Keys.Order(StringComparer.Ordinal).Select(fn=>VirtualDescriptor(new(owner,OverridePrefix+fn),OverrideType,journal,"")).ToArray():[];
    static TargetProjectField VirtualDescriptor(RevisionTarget target,string type,RevisionJournal journal,string initial)=>
        new(target.FieldId,type,true,journal.Contains(target)?journal.Get(target).Value:JsonSerializer.SerializeToElement(initial));
    public RevisionValue VirtualValue(RevisionTarget target,RevisionJournal journal)=>journal.Contains(target)?journal.Get(target):new(0,
        capturedModules.Contains(target.ObjectId)&&ProviderFunction(target) is { } fn&&definitions[target.ObjectId].Defaults.TryGetValue(fn,out var provider)?JsonSerializer.SerializeToElement(provider.Id):
        IsMember(target)?JsonSerializer.SerializeToElement(true):JsonSerializer.SerializeToElement(IsRequirements(target)||IsIncludes(target)?"[]":""));
    internal IEnumerable<string> ModuleInputs(string feature)=>portSchemas.TryGetValue(feature,out var ids)?
        ids.Where(IsModule).Order(StringComparer.Ordinal):[];
    internal bool ReviewedModule(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        commit.WorkerOrigin is {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null} origin&&
        origin.Task=="mcp-"+origin.Worker&&commit.Author=="owner"&&commit.Changes.Length<=18&&
        Marker(commit.Changes[0].Target) is {Kind:"module"}&&ValidateCommit(commit,state);
    internal string? ModuleForType(string type)=>nominalTypes.TryGetValue(type,out var id)&&IsModule(id)?id:null;
    internal string? PublicBinding(string owner,string feature,RevisionJournal journal,Func<string,bool> see)
    {
        if(SlotOrigin(owner,feature) is not {} origin||!see(origin))return null;
        var selected=VirtualValue(new(owner,OverridePrefix+feature),journal).Value.GetString();
        if(!string.IsNullOrEmpty(selected))return see(selected)?selected:null;
        return moduleBindings[attachments[owner]].Defaults.TryGetValue(feature,out var choices)&&choices.Count==1&&
            choices.Values.All(d=>see(d.Id)&&(d.Origin==null||see(d.Origin)))?choices.Values.Single().Id:null;
    }
    internal Dictionary<string,string> SlotVariants(string provider)=>typed.SlotVariants(provider);

    // Preview an attachment with exactly the overrides retained by the registry.
    internal (string Origin,string? Inherited,string? Selected)? PreviewSlot(string owner,string module,string feature,
        RevisionJournal journal,Func<string,bool> see)
    {
        var shape=moduleBindings[module];
        if(!see(feature)||shape.Required[feature].Origin is not {} origin||!see(origin))return null;
        var defaults=shape.Defaults.TryGetValue(feature,out var all)?all.Values.ToArray():[];
        if(defaults.Any(d=>!see(d.Id)||d.Origin!=null&&!see(d.Origin)))return null;
        string? selected=SlotOrigin(owner,feature)!=null?
            VirtualValue(new(owner,OverridePrefix+feature),journal).Value.GetString():null;
        if(!string.IsNullOrEmpty(selected)&&!see(selected))return null;
        return (origin,defaults.Length==1?defaults[0].Id:null,string.IsNullOrEmpty(selected)?null:selected);
    }
    internal string? SlotOrigin(string owner,string feature)=>
        attachments.TryGetValue(owner,out var id)&&moduleBindings[id].Required.TryGetValue(feature,out var slot)?slot.Origin:null;
    internal IEnumerable<string> RequirementsOf(string module)=>moduleBindings[module].Required.Keys;
    internal string[] SlotUses(string feature,Func<string,bool> visible)=>moduleBindings.Where(k=>k.Value.Required.ContainsKey(feature)&&visible(k.Key))
        .SelectMany(k=>attachments.Where(a=>a.Value==k.Key&&visible(a.Key)).Select(a=>a.Key).Prepend(k.Key))
        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    internal object[] BoundMethods(string module,string id,FunctionCreation functions,RevisionJournal journal,Func<string,bool> visible,Func<RevisionTarget,bool> writable)
    {
        var result=new List<object>();
        var m=moduleBindings[module];
        foreach(var (function,required) in m.Required.OrderBy(p=>p.Key,StringComparer.Ordinal)){
            if(!visible(function)||required.Origin is not {} origin||!visible(origin))continue;
            var t=new RevisionTarget(id,(module==id?ProviderPrefix:OverridePrefix)+function);
            var selected=module==id?"":VirtualValue(t,journal).Value.GetString();
            var defaults=m.Defaults.TryGetValue(function,out var all)?all.Values.ToArray():[];
            if(defaults.Any(d=>!visible(d.Id)||d.Origin!=null&&!visible(d.Origin))||
                !string.IsNullOrEmpty(selected)&&!visible(selected))continue;
            result.Add(new{function,signature=functions.SlotSignature(function)?.Format()??ModuleChoice(function)?.Signature,origin,field=t.FieldId,
                defaults=defaults.Select(d=>new{provider=d.Id,origin=d.Origin}),
                implementation=!string.IsNullOrEmpty(selected)?selected:defaults.Length==1?defaults[0].Id:null,
                overridden=!string.IsNullOrEmpty(selected),writable=writable(t)&&(module!=id||origin==id)});
        }
        return result.ToArray();
    }
    public string[] Modules()=>definitions.Values.Where(row=>row.Kind=="module").Select(row=>row.Id).Order(StringComparer.Ordinal).ToArray();
    public IReadOnlyDictionary<string,string> Attachments=>attachments;
    public string? AttachedModule(string id)=>attachments.GetValueOrDefault(id);
    public string[] Ids()=>definitions.Keys.Order(StringComparer.Ordinal).ToArray();
    public object Definition(string id)
    {
        var element=definitions[id];var generated=element.Kind=="module"?moduleContracts[id]:typed.Generated(id);
        if(element.Kind=="schema")
        {
            var reference=typed.Generated(id,true);
            return new {id,kind="schema",parent=(string?)null,nominal=NominalTypeCatalog.Information(id),
                shapeHash=generated.ShapeHash,referenceShapeHash=reference.ShapeHash,
                fields=element.Fields.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{name=row.Key,row.Value.Type,row.Value.Kind,row.Value.Cardinality}).ToArray()};
        }
        var effective=moduleBindings[id];
        return new {id,kind="module",parent=element.Parent,includes=IncludedBy(id),nominal=new {clrType=generated.ClrType,representation="interface",supported=true,generated.NativeProfile,generated.ShapeHash,
            methods=generated.Members,dependencies=generated.Dependencies},requirements=effective.Required.Select(row=>new{function=row.Key,signature=row.Value.Signature.Format(false),origin=row.Value.Origin}).ToArray(),
            defaults=effective.Defaults.SelectMany(row=>row.Value.Values.Select(provider=>new{function=row.Key,implementation=provider.Id,origin=provider.Origin})).ToArray()};
    }
    public TargetProjectField[] Descriptors(string id,RevisionJournal journal)=>IsInfo(id)?
        [new(Fields,FieldsType,true,journal.Get(new(id,Fields)).Value)]:
        capturedModules.Contains(id)?definitions[id].Requires.Keys.Order(StringComparer.Ordinal).Select(fn=>new TargetProjectField(ProviderPrefix+fn,ProviderType,true,VirtualValue(new(id,ProviderPrefix+fn),journal).Value)).ToArray():
        [VirtualDescriptor(new(id,Requirements),RequirementsType,journal,"[]"),VirtualDescriptor(new(id,Parent),ParentType,journal,""),VirtualDescriptor(new(id,Includes),IncludesType,journal,"[]"),..MemberTargets(id).Select(target=>new TargetProjectField(target.FieldId,MemberType,true,VirtualValue(target,journal).Value)),..definitions[id].Requires.Keys.Order(StringComparer.Ordinal).Select(function=>new TargetProjectField(ProviderPrefix+function,ProviderType,true,
            journal.Get(new(id,ProviderPrefix+function)).Value))];
    internal Element TransferDeclaration(string id)=>definitions[id];
    internal static string TransferSource(Element element)
    {
        string contents=element.Kind=="schema"?string.Join(" ",element.Fields.OrderBy(row=>row.Key,StringComparer.Ordinal)
            .Select(row=>$"field {row.Key} {row.Value.Cardinality} {row.Value.Kind} {row.Value.Type};")):
            string.Join(" ",element.Requires.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>$"require {row.Key} {row.Value.Signature.Format(false)}; default {row.Key} with {element.Defaults[row.Key].Id};"));
        if(element.Kind=="module")contents=string.Join(" ",element.Includes.Select(edge=>$"include {edge.Id};"))+" "+contents;
        return $"{element.Kind} {element.Id}{(element.Parent is null?"":" extends "+element.Parent)} {{ {contents} }}\n";
    }
    public Element[] Created()=>definitions.Values.OrderBy(row=>row.Id,StringComparer.Ordinal).ToArray();
    public static void Materialize(string manifest,Dictionary<string,byte[]> files,Element[] definitions)
    {
        foreach(var group in definitions.GroupBy(element=>PackPaths.Namespace(element.Id),StringComparer.Ordinal))
            MaterializeOwner(ManagedDeclarationNames.ManifestFor(manifest,files,group.Key),files,group.ToArray());
    }
    static void MaterializeOwner(string manifest,Dictionary<string,byte[]> files,Element[] definitions)
    {
        byte[] prior=files[manifest];string text=LegacyRead.Decode(prior);
        foreach(var element in definitions)
        {
            string name=element.Id.Split("::")[1],path=Path.Combine(Path.GetDirectoryName(manifest)!,FileName(name));
            var registered=new Parser(text,manifest).ParseManifest();
            if(registered.Elements.TryGetValue(name,out var original))
            {
                if(original.Kind!="module")throw new InvalidDataException("Captured Module locator differs");
                ManagedCapturedContract.MaterializeModule(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,original.Path)),files,element);
                continue;
            }
            string source=TransferSource(element);
            var parsed=new Parser(source,path).ParseElement();
            if(parsed.Id!=element.Id||parsed.Kind!=element.Kind||parsed.Parent!=element.Parent||!parsed.Includes.Select(edge=>edge.Id).SequenceEqual(element.Includes.Select(edge=>edge.Id))||parsed.Fields.Count!=element.Fields.Count||
                element.Fields.Any(row=>!parsed.Fields.TryGetValue(row.Key,out var field)||field.Type!=row.Value.Type||field.Kind!=row.Value.Kind||field.Cardinality!=row.Value.Cardinality)||
                parsed.Requires.Count!=element.Requires.Count||element.Requires.Any(row=>!parsed.Requires.TryGetValue(row.Key,out var req)||!req.Signature.Matches(row.Value.Signature)||
                    parsed.Defaults[row.Key].Id!=element.Defaults[row.Key].Id))
                throw new InvalidDataException("Reconstructed native contract differs");
            byte[] bytes=LegacyRead.Encode(source,false);
            if(files.ContainsKey(path))throw new InvalidDataException("Contract source path collision");
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {name} {element.Kind} {JsonSerializer.Serialize(FileName(name))};");
        }
        byte[] edited=LegacyRead.Encode(text,LegacyRead.HasBom(prior));File.WriteAllBytes(manifest,edited);files[manifest]=edited;
    }
    public static void MaterializeAttachments(string manifest,Dictionary<string,byte[]> files,IReadOnlyDictionary<string,string> attachments,IReadOnlyDictionary<RevisionTarget,string> overrides)
    {
        var project=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        string root=Path.GetDirectoryName(manifest)!;
        foreach(var (owner,module) in attachments)
        {
            if(PackPaths.Namespace(owner)!=project.Namespace||!project.Elements.TryGetValue(owner.Split("::")[1],out var locator)||locator.Kind!="object")
                throw new InvalidDataException("Missing native attachment owner registration");
            string path=Path.GetFullPath(Path.Combine(root,DeclarationInventory.OwnedRelative("",locator.Path,".celem")));
            if(!files.ContainsKey(path))throw new InvalidDataException("Attachment owner outside captured reconstruction");
            byte[] before=files[path];string text=LegacyRead.Decode(before);
            var parsed=new Parser(text,path).ParseElement();
            if(parsed.Id!=owner||parsed.Kind!="object"||parsed.Modules.Count!=0)throw new InvalidDataException("Module attachment owner differs");
            string edited=LegacyDirectDataEdit.InsertStatement(text,$"module {module};");
            var selected=overrides.Where(row=>row.Key.ObjectId==owner&&row.Value.Length!=0).ToArray();
            foreach(var row in selected)edited=LegacyDirectDataEdit.InsertStatement(edited,$"provide {OverrideFunction(row.Key)} with {row.Value};");
            var after=new Parser(edited,path).ParseElement();
            if(after.Modules is not [var reference]||reference.Id!=module||after.Provides.Count!=selected.Length||selected.Any(row=>!after.Provides.TryGetValue(OverrideFunction(row.Key)!,out var provider)||provider.Id!=row.Value))throw new InvalidDataException("Module attachment reconstruction differs");
            byte[] bytes=LegacyRead.Encode(edited,LegacyRead.HasBom(before));File.WriteAllBytes(path,bytes);files[path]=bytes;
        }
    }
}
