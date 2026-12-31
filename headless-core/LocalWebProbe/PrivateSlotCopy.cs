using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// One explicit owner slot + independently copied native implementation.
// The donor is a confirmed read basis, not a writable target. Retired
// bodies remain in the same journal and can be restored exactly; they
// must never be offered as a global provider, type reference or export.
internal sealed class PrivateSlotCopy(FunctionCreation functions,ContractAuthoring contracts,TypedDataCatalog typed,ObjectCreationSpec? creation,ReconstructionInputs? inputs)
{
    public const string Prefix="provider:private:";
    public const int MaxMixedCopies=8;
    public sealed record Address(string Owner,string Local);
    public sealed record Receipt(RevisionTarget Marker,string Owner,string Feature,string Name,string Implementation,string Module,string Previous,bool Active,long Version,long SlotVersion,long SourceBasis);
    public sealed record View(string Owner,string Name,string Implementation,bool Active,long Version);
    sealed record Prepared(Receipt Next,RevisionChange[] Changes);
    readonly Dictionary<RevisionTarget,Receipt> records=[];
    readonly Dictionary<RevisionTarget,Receipt> bySlot=[];
    readonly Dictionary<string,Receipt> byProvider=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> activeOwners=new(StringComparer.Ordinal),activeModules=new(StringComparer.Ordinal);
    (Guid Id,Prepared[] Plans)? prepared;
    PrivateOwnerStructure.Plan? preparedStructure;
    public PrivateOwnerStructure Structure{get;}=new(typed,contracts,creation,inputs);
    string? stagedOwner,stagedModule;
    string? Module(string owner,string feature)=>stagedOwner==owner&&stagedModule is not null?contracts.DirectPrivateSlot(owner,stagedModule,feature):contracts.PrivateSlot(owner,feature);
    public bool CanGroupCopy(RevisionTarget marker,Func<RevisionTarget,bool> contains)=>Structure.CanGroupCopy(marker)&&
        (records.TryGetValue(marker,out var old)?contains(marker)&&bySlot.GetValueOrDefault(Slot(old))==old:
            Read(marker) is { } address&&!contains(marker)&&!bySlot.ContainsKey(Slot(address.Owner,marker.ObjectId))&&functions.NewProviderAvailable(marker,contains));

    // Bound the proof to confirmed source changes, not a project scan.
    // The two most recent distinct opaque source owners suffice to
    // determine whether a different owner changed after this copy.
    long sourceEpoch;
    (string? Owner,long Epoch) newestOpaque,otherOpaque;
    bool ExternalSourceChanged(Receipt record)=>(newestOpaque.Owner==record.Implementation?otherOpaque.Epoch:newestOpaque.Epoch)>record.SourceBasis;
    void ObserveSource(RevisionCommit commit)
    {
        foreach(var change in commit.Changes)
        {
            if(!(change.Target.FieldId.StartsWith("body:",StringComparison.Ordinal)||change.Target.FieldId.StartsWith("node:",StringComparison.Ordinal)||change.Target.FieldId.StartsWith("node-helper:",StringComparison.Ordinal))||
                change.Value.ValueKind!=JsonValueKind.String||ClosedContractProof.LiteralBody(change.Value.GetString()!))continue;
            string sourceOwner=byProvider.TryGetValue(change.Target.ObjectId,out var record)?record.Implementation:change.Target.ObjectId;
            if(newestOpaque.Owner!=sourceOwner)otherOpaque=newestOpaque;
            newestOpaque=(sourceOwner,checked(++sourceEpoch));
        }
    }
    static JsonElement J<T>(T value)=>JsonSerializer.SerializeToElement(value);
    public static bool Target(RevisionTarget t)=>t.FieldId.StartsWith(Prefix,StringComparison.Ordinal);
    public static Address? Read(RevisionTarget t)
    {
        if(!Target(t)||t.FieldId[Prefix.Length..].Split('|') is not [var owner,var name]||
            owner.Length is <1 or >180||name.Length is <1 or >32||
            !System.Text.RegularExpressions.Regex.IsMatch(owner,@"\A[A-Za-z_][A-Za-z_0-9.]*::[A-Za-z_][A-Za-z_0-9]*\z")||
            !System.Text.RegularExpressions.Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z"))return null;
        return new(owner,name);
    }
    static RevisionTarget Slot(string owner,string feature)=>new(owner,ContractAuthoring.OverridePrefix+feature);
    RevisionTarget Slot(Receipt record)=>Slot(record.Owner,record.Feature);
    public bool IsActive(string implementation)=>!byProvider.TryGetValue(implementation,out var receipt)||receipt.Active;
    public bool IsPrivate(string implementation)=>byProvider.ContainsKey(implementation);
    public string? ActiveOwner(string scope)=>byProvider.TryGetValue(scope,out var row)&&row.Active?row.Owner:null;
    public bool LockedSlot(RevisionTarget slot)=>bySlot.TryGetValue(slot,out var receipt)&&receipt.Active;
    public bool BlocksContract(RevisionTarget t)=>Structure.LockedOwner(t.ObjectId)&&contracts.IsAttachment(t)||LockedSlot(t)||activeModules.ContainsKey(t.ObjectId)&&contracts.IsSpecial(t)||
        activeOwners.ContainsKey(t.ObjectId)&&contracts.IsAttachment(t);
    public string? ActiveProvider(RevisionTarget slot)=>bySlot.TryGetValue(slot,out var receipt)&&receipt.Active?receipt.Implementation:null;
    public bool Existing(RevisionTarget target)=>records.ContainsKey(target);
    public Receipt? Record(RevisionTarget target)=>records.GetValueOrDefault(target);
    public bool IsCreation(RevisionCommit c)=>Target(c.Changes[0].Target)&&c.Changes[0].Value.TryGetProperty("donor",out _);
    public bool Handles(RevisionCommit c)=>c.Changes.Any(change=>Target(change.Target));
    public string[] Owners(string feature)=>contracts.Attachments.Keys.Where(owner=>contracts.PrivateSlot(owner,feature) is not null&&!bySlot.ContainsKey(Slot(owner,feature))).Order(StringComparer.Ordinal).Take(128).ToArray();
    public string[] StructureOwners(string feature)=>StructureOwnersCore(feature);
    string[] StructureOwnersCore(string feature)=>typed.CapturedModuleOwners().Where(owner=>Structure.IsFormOwner(owner)&&!Structure.LockedOwner(owner)&&Structure.Modules(owner).Any(module=>contracts.DirectPrivateSlot(owner,module,feature) is not null)).Take(128).ToArray();
    public View[] Views(string feature)=>records.Values.Where(row=>row.Feature==feature).Select(row=>new View(row.Owner,ManagedDeclarationNames.Local(row.Name),row.Implementation,row.Active,row.Version)).OrderBy(row=>row.Owner,StringComparer.Ordinal).ToArray();
    public bool CanWrite(RevisionTarget marker,Func<RevisionTarget,bool> contains)
    {
        if(Read(marker) is not { } address||Structure.LockedOwner(address.Owner)&&stagedOwner!=address.Owner||!functions.IsScopedProvider(marker.ObjectId)||Module(address.Owner,marker.ObjectId) is null)return false;
        var slot=Slot(address.Owner,marker.ObjectId);
        return records.TryGetValue(marker,out var existing)?contains(marker)&&bySlot.GetValueOrDefault(slot)==existing:
            !contains(marker)&&!bySlot.ContainsKey(slot)&&functions.NewProviderAvailable(marker,contains);
    }
    public bool Shape(RevisionTarget target,JsonElement value)
    {
        if(Structure.Shape(target,value))return true;
        if(Target(target))return Read(target) is not null&&value.ValueKind==JsonValueKind.Object&&value.GetRawText().Length<=8192;
        if(byProvider.TryGetValue(target.ObjectId,out var archived))
            return functions.ValidProviderStructure(archived.Name,target,value)|| (functions.ProviderBinding(archived.Name,target)?value.ValueKind==JsonValueKind.Object&&value.GetRawText().Length<=2048:
                target.FieldId=="$graph"&&functions.ProviderGraphTargets(archived.Name).Contains(target)?value.ValueKind==JsonValueKind.String&&value.GetString()!.Length<=65536:
                functions.ProviderNode(archived.Name,target)&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!));
        // A new exact slot binding names a not-yet-registered provider.
        // This only admits its scalar storage shape. Ordinary override
        // validation remains authoritative; the grouped receipt below
        // must prove the full candidate before any frame is appended.
        if(!target.FieldId.StartsWith(ContractAuthoring.OverridePrefix,StringComparison.Ordinal)||value.ValueKind!=JsonValueKind.String||value.GetString() is not { } id||id.Length>256)return false;
        string feature=target.FieldId[ContractAuthoring.OverridePrefix.Length..];
        if(!functions.IsScopedProvider(feature)||contracts.PrivateSlot(target.ObjectId,feature) is null&&!(Structure.EligibleOwner(target.ObjectId)&&Structure.Modules(target.ObjectId).Any(m=>contracts.DirectPrivateSlot(target.ObjectId,m,feature) is not null)))return false;
        if(bySlot.TryGetValue(target,out var existing)&&(id==existing.Implementation||id==existing.Previous))return true;
        return id.Contains("::",StringComparison.Ordinal)&&id.EndsWith("_Body",StringComparison.Ordinal)&&PackPaths.Namespace(id)==PackPaths.Namespace(feature)&&
            functions.NameForImplementation(id) is not null;
    }
    public RevisionTarget[] Affected(RevisionTarget marker)
    {
        if(Read(marker) is not { } address)return [];
        // An archived structural owner is detached. Its exact archived module
        // and slot graph still belong to the consent basis for reactivation.
        string? module=records.GetValueOrDefault(marker)?.Module??contracts.PrivateSlot(address.Owner,marker.ObjectId);
        if(module is null)return [];
        var targets=new List<RevisionTarget>{Slot(address.Owner,marker.ObjectId),new(address.Owner,ContractAuthoring.Attachment),
            new(module,ContractAuthoring.ProviderPrefix+marker.ObjectId),new(module,ContractAuthoring.MemberPrefix+marker.ObjectId),
            new(module,ContractAuthoring.Requirements),new(module,ContractAuthoring.Parent),new(module,ContractAuthoring.Includes)};
        if(records.TryGetValue(marker,out var record))
        targets.AddRange(functions.ProviderGraphTargets(record.Name));
        return targets.Distinct().ToArray();
    }
    public RevisionChange[]? Plan(RevisionTarget marker,JsonElement command,Func<RevisionTarget,RevisionValue?> get)=>Prepare(marker,command,get)?.Changes;
    Prepared? Prepare(RevisionTarget marker,JsonElement command,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!CanWrite(marker,key=>get(key) is not null)||Read(marker) is not { } address||
            Module(address.Owner,marker.ObjectId) is not { } module||functions.ProviderMarker(marker) is not { } name)return null;
        var slot=Slot(address.Owner,marker.ObjectId);
        var prior=get(slot);
        long slotVersion=prior?.Version??0;
        string current=prior?.Value.GetString()??"";
        if(records.TryGetValue(marker,out var record))
        {
            if(command.ValueKind!=JsonValueKind.Object||command.EnumerateObject().Count()!=3||
                !command.TryGetProperty("owner",out var owner)||owner.ValueKind!=JsonValueKind.String||owner.GetString()!=address.Owner||
                !command.TryGetProperty("name",out var local)||local.ValueKind!=JsonValueKind.String||local.GetString()!=address.Local||
                !command.TryGetProperty("undo",out var undo)||undo.ValueKind!=JsonValueKind.Number||!undo.TryGetInt64(out long revision)||revision!=record.Version||
                ExternalSourceChanged(record)||record.Module!=module||slotVersion!=record.SlotVersion||current!=(record.Active?record.Implementation:record.Previous)||
                get(marker)?.Version!=record.Version||record.Version==long.MaxValue||slotVersion==long.MaxValue)return null;
            string next=record.Active?record.Previous:record.Implementation;
            if(!typed.ValidOverride(record.Owner,record.Feature,next))return null;
            var changes=new List<RevisionChange>{new(marker,record.Version,command),new(slot,slotVersion,J(next))};
            foreach(var key in functions.ProviderGraphTargets(name))
            {
                if(get(key) is not { } saved){if(functions.ProviderBinding(name,key)||functions.VirtualProviderStructure(name,key))continue;return null;}
                changes.Add(new(key,saved.Version,saved.Value.Clone()));
            }
            return new(record with{Active=!record.Active,Version=record.Version+1,SlotVersion=slotVersion+1},changes.ToArray());
        }
        if(functions.RequiredPrivateModule(marker,command) is { } required&&required!=module||
            functions.PlanNewProvider(marker,command,get) is not {Length:>=3} copyChanges||
            functions.ProviderCopyDeclaration(marker,command) is not { } implementation||
            !typed.ValidatePrivateProvider(address.Owner,marker.ObjectId,implementation)||slotVersion==long.MaxValue)return null;
        return new(new(marker,address.Owner,marker.ObjectId,name,implementation.Id,module,current,true,1,slotVersion+1,sourceEpoch),
            [..copyChanges,new(slot,slotVersion,J(implementation.Id))]);
    }
    // A bounded group of independently proven slots on the same owner
    // may accompany exactly one captured scalar/complete typed root.
    // No two owners, duplicate function slot or raw declaration change.
    public bool OwnerValue(RevisionTarget target)=>PrivateOwnerStructure.IsMarker(target)&&Structure.Available(target)||typed.MixedScalar(target)||
        typed.IsGroup(target)&&typed.Find(target) is {IsDefault:false,RawRoot:false}&&typed.OwnedTrees?.IsKnown(target)!=true;
    public bool MixedPrimary(IEnumerable<RevisionTarget> targets)
    {
        var keys=targets.ToArray();
        if(keys.Length<2||keys.Length>MaxMixedCopies+1||!OwnerValue(keys[^1]))return false;
        var markers=keys[..^1];
        if(PrivateOwnerStructure.IsMarker(keys[^1])&&markers.Any(marker=>!Structure.CanGroupCopy(marker)))return false;
        if(!PrivateOwnerStructure.IsMarker(keys[^1])&&markers.Any(marker=>Read(marker) is not { } address||Structure.LockedOwner(address.Owner)||contracts.PrivateSlot(address.Owner,marker.ObjectId) is null))return false;
        return markers.Select(marker=>marker.ObjectId).Distinct(StringComparer.Ordinal).Count()==markers.Length&&
            markers.All(marker=>Read(marker) is { } address&&address.Owner==keys[^1].ObjectId)&&
            markers.All(marker=>functions.ProviderMarker(marker) is not null)&&
            markers.Select(marker=>functions.ProviderMarker(marker)).Distinct(StringComparer.Ordinal).Count()==markers.Length;
    }
    public RevisionTarget[] Primary(IEnumerable<RevisionTarget> targets)
    {
        var keys=targets.ToArray();
        if(keys.Length<2||Read(keys[0]) is not { } address)return keys;
        var structure=keys.Where(PrivateOwnerStructure.IsMarker).ToArray();
        var tail=structure.Length!=0?structure:keys.Skip(1).Where(key=>key.ObjectId==address.Owner&&OwnerValue(key)).ToArray();
        var markers=keys.Where(Target).ToArray();
        return tail.Length==1?[..markers,tail[0]]:keys;
    }
    public bool MixedVerified(RevisionCommit commit)=>prepared is { } p&&p.Id==commit.Id&&p.Plans.Sum(plan=>plan.Changes.Length)<commit.Changes.Length;
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,Func<RevisionCommit,bool> validateOwner)
    {
        prepared=null;preparedStructure=null;if(commit.WorkerOrigin is not null||!Target(commit.Changes[0].Target))return false;
        try
        {
            if(commit.Changes.Any(c=>PrivateOwnerStructure.IsMarker(c.Target)))
            {
                var primary=commit.Changes.Where(c=>Target(c.Target)||PrivateOwnerStructure.IsMarker(c.Target)).ToArray();
                var exact=PlanStructure(primary,key=>state.GetValueOrDefault(key),true);
                if(exact is null||exact.Length!=commit.Changes.Length||!exact.Zip(commit.Changes).All(pair=>
                    pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value)))
                {preparedStructure=null;return false;}
                prepared=(commit.Id,lastStructurePlans!);lastStructurePlans=null;return true;
            }
            var plans=new List<Prepared>();int offset=0;
            while(offset<commit.Changes.Length&&Target(commit.Changes[offset].Target))
            {
                if(plans.Count==MaxMixedCopies)return false;
                var first=commit.Changes[offset];var plan=Prepare(first.Target,first.Value,key=>state.GetValueOrDefault(key));
                if(plan is null||plan.Changes.Length>commit.Changes.Length-offset||
                    !plan.Changes.Zip(commit.Changes.Skip(offset)).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value)))return false;
                plans.Add(plan);offset+=plan.Changes.Length;
            }
            if(plans.Count==0||plans.Select(plan=>plan.Next.Name).Distinct(StringComparer.Ordinal).Count()!=plans.Count||
                plans.Select(plan=>Slot(plan.Next)).Distinct().Count()!=plans.Count||
                // A lifecycle inverse changes all saved slots as a group;
                // never mix a new registered body with an old slot toggle.
                plans.Select(plan=>records.ContainsKey(plan.Next.Marker)).Distinct().Count()!=1||
                plans.Select(plan=>plan.Next.Active).Distinct().Count()!=1)return false;
            if(offset<commit.Changes.Length)
            {
                var tail=commit.Changes.Skip(offset).ToArray();
                if(!MixedPrimary([..plans.Select(plan=>plan.Next.Marker),tail[0].Target])||!state.ContainsKey(tail[0].Target)||
                    !typed.IsGroup(tail[0].Target)&&tail.Length!=1||
                    typed.OwnedTrees?.Handles(commit with{Changes=tail})==true)return false;
                var ownerCommit=commit with{Changes=tail};
                if(!validateOwner(ownerCommit)||!typed.ValidateCommit(ownerCommit,state))return false;
            }
            else if(plans.Count!=1)return false;
            prepared=(commit.Id,plans.ToArray());return true;
        }
        catch(Exception error)when(error is BuildError or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or JsonException){return false;}
    }
    Prepared[]? lastStructurePlans;
    public RevisionChange[]? PlanStructure(RevisionChange[] primary,Func<RevisionTarget,RevisionValue?> get,bool validation=false)
    {
        lastStructurePlans=null;if(validation)preparedStructure=null;
        if(primary.Length<2||!PrivateOwnerStructure.IsMarker(primary[^1].Target)||!MixedPrimary(primary.Select(c=>c.Target)))return null;
        try
        {
            var structure=Structure.Prepare(primary[^1].Target,primary[^1].Value,primary[..^1].Select(c=>c.Target).ToArray(),get);
            if(structure is null)return null;
            var plans=new List<Prepared>();
            bool PrepareCopies()
            {
                foreach(var change in primary[..^1])
                {
                    var plan=Prepare(change.Target,change.Value,get);
                    if(plan is null||plan.Next.Active!=structure.Next.Active||plan.Next.Module!=structure.Next.Address.Module||
                        plan.Next.Previous!=""||plan.Changes[0].BaseVersion!=change.BaseVersion)return false;
                    plans.Add(plan);
                }
                return true;
            }
            // A new/reactivated slot is resolved against the FINAL module
            // and parent, not a temporary commit of the attachment.
            stagedOwner=structure.Next.Address.Owner;stagedModule=structure.Next.Address.Module;
            bool valid=structure.Next.Active?
                typed.WithPrivateStructure(structure.Candidate,structure.Schema,[],PrepareCopies):PrepareCopies();
            if(!valid||plans.Select(p=>p.Next.Name).Distinct().Count()!=plans.Count||plans.Select(p=>Slot(p.Next)).Distinct().Count()!=plans.Count||
                structure.Changes[0].BaseVersion!=primary[^1].BaseVersion)return null;
            var providers=new List<Element>();var expected=new Dictionary<string,string>(StringComparer.Ordinal);
            if(structure.Next.Active)
                foreach(var plan in plans)
                {
                    var row=plan.Next;
                    var declaration=typed.PrivateStructureProvider(row.Implementation)??functions.ProviderCopyDeclaration(row.Marker,plan.Changes[0].Value);
                    if(declaration is null)return null;
                    providers.Add(declaration);expected.Add(row.Feature,row.Implementation);
                    structure.Candidate.Provides.Add(row.Feature,new(row.Implementation,new(),row.Owner,"implementation"));
                }
            // Resolve ALL slots, all imports and all admitted targets using
            // the staged final native owner/schema/provider closure.
            if(!typed.WithPrivateStructure(structure.Candidate,structure.Schema,providers,()=>typed.ValidatePrivateStructure(structure.Candidate,expected)))return null;
            if(validation){preparedStructure=structure;lastStructurePlans=plans.ToArray();}
            return plans.SelectMany(p=>p.Changes).Concat(structure.Changes).ToArray();
        }
        catch(Exception e)when(e is BuildError or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or JsonException){return null;}
        finally{stagedOwner=stagedModule=null;}
    }
    public bool AllowsTouch(RevisionCommit commit,RevisionTarget target)=>commit.Changes.Where(change=>Target(change.Target)).Any(change=>
        records.TryGetValue(change.Target,out var record)&&(target==record.Marker||target==Slot(record)||functions.ProviderGraphTargets(record.Name).Contains(target)));
    static void Count(Dictionary<string,int> map,string id,int delta){int next=map.GetValueOrDefault(id)+delta;if(next==0)map.Remove(id);else map[id]=next;}
    public void ObserveApplied(RevisionCommit commit)
    {
        if(!Target(commit.Changes[0].Target)){ObserveSource(commit);Structure.Observe(commit);return;}
        if(prepared is not { } p||p.Id!=commit.Id)throw new InvalidDataException("Missing exact private copy candidate");
        if(preparedStructure is {Next.Active:true} activation)Structure.Apply(activation);
        foreach(var plan in p.Plans)
        {
            var record=plan.Next;
            if(records.TryGetValue(record.Marker,out var prior)&&prior.Active)
            {Count(activeOwners,prior.Owner,-1);Count(activeModules,prior.Module,-1);}
            if(record.Active){Count(activeOwners,record.Owner,1);Count(activeModules,record.Module,1);}
            contracts.RegisterPrivateOverride(Slot(record),record.Active?record.Implementation:record.Previous);
            records[record.Marker]=record;bySlot[Slot(record)]=record;
            foreach(string scope in functions.ProviderScopeIds(record.Name))byProvider[scope]=record;
        }
        if(preparedStructure is {Next.Active:false} removal)Structure.Apply(removal);
        prepared=null;preparedStructure=null;
    }
    public bool AllowsIndependent(RevisionCommit commit,NativePresentation? presentation)
    {
        if(!Structure.AllowsIndependent(commit))return false;
        if(Handles(commit))return true;
        foreach(var change in commit.Changes)
        {
            var t=change.Target;
            if(byProvider.TryGetValue(t.ObjectId,out var provider)&&(!provider.Active||!functions.ProviderNode(provider.Name,t)&&!functions.ProviderBinding(provider.Name,t)&&!functions.ProviderStructureTarget(provider.Name,t)))return false;
            if(BlocksContract(t)||SemanticDeclarationCreation.IsRelation(t)&&byProvider.ContainsKey(SemanticDeclarationCreation.RelationDestination(t)))return false;
            if(activeOwners.ContainsKey(t.ObjectId)&&!Structure.CanValue(t)&&!typed.MixedScalar(t)&&typed.Find(t) is null&&presentation?.Target(t)!=true&&
                t.FieldId is not (SemanticDeclarationCreation.Description or SemanticDeclarationCreation.Group))return false;
        }
        return true;
    }
}
