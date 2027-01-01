using System.Text.Json;
using Confectory.Headless.Legacy;
using Confectory.Core;
using Confectory.Headless.Core;

// Reuse the managed declaration, provider and module receipts. No helper may
// submit implementation paths, call scopes, arbitrary source or journal rows.
internal sealed partial class FunctionCreation
{
    internal string? AuthoredFeature(string id,RevisionJournal journal)
    {
        var feature=UnownedFeature(id)??id;
        return KeyForId(feature) is {} name&&CanName(name)&&journal.Contains(Marker(name))&&journal.Contains(ContractTarget(name))
            ?feature:null;
    }
    internal bool PublicStandalone(string feature)=>unbound.Contains(feature)&&!IsScopedProvider(feature)&&!references.ContainsKey(feature);
    internal string? UnownedFeature(string id)=>NameForImplementation(id) is {} name&&BodyTarget(name).ObjectId==id?Qualified(name):null;
    internal RevisionTarget SlotDeclaration(string pack,string name)=>ScopedMarker(pack==projectNamespace?name:pack+"/"+name);
    internal FunctionSignature? SlotSignature(string feature)=>scopedSignatures.GetValueOrDefault(feature);
    internal string? SlotFeature(string implementation)
    {
        if(NameForImplementation(implementation) is not {} name)return null;
        var feature=additionalProviders.GetValueOrDefault(name)?.Feature??Qualified(name);
        return IsScopedProvider(feature)&&PrivateSlots?.IsPrivate(implementation)!=true?feature:null;
    }
    // Only generate a typed call through an actual admitted interface.
    // The caller supplies a receiver, never a privileged object or file path.
    internal JsonElement? SlotForward(string module,string function)
    {
        if(moduleContracts?.IsModule(module)!=true||!moduleContracts.RequirementsOf(module).Contains(function)||
           SlotSignature(function) is not {} sig||sig.Args.Count>3||sig.Args.Any(a=>a.Mode!=null)||
           !PrimitiveSignature(sig)||sig.Return=="void")return null;
        var parameters=sig.Args.Select((a,i)=>new{name="arg"+i,type=a.Type}).ToArray();
        var args=string.Join(", ",parameters.Select(p=>p.name));
        return JsonSerializer.SerializeToElement(new{
            parameters=parameters.Prepend(new{name="receiver",type=InformationStructs.Type(module)}),
            returns=sig.Return,source="return receiver."+ModuleInterfaces.Member(function)+"("+args+");"});
    }
    internal bool ExactForward(RevisionTarget t,JsonElement v,Func<string,bool> visible)
    {
        if(MarkerName(t) is not {} name||Marker(name)!=t||!Shape(v,"parameters","returns","source")||
           v.GetProperty("parameters").ValueKind!=JsonValueKind.Array||v.GetProperty("parameters").GetArrayLength()==0||
           v.GetProperty("parameters")[0] is not {ValueKind:JsonValueKind.Object} input||
           !input.TryGetProperty("type",out var type)||type.ValueKind!=JsonValueKind.String||
           moduleContracts?.ModuleForType(type.GetString()!) is not {} module||!visible(module))return false;
        return moduleContracts.RequirementsOf(module).Any(fn=>visible(fn)&&SlotForward(module,fn) is {} expected&&JsonElement.DeepEquals(expected,v));
    }

    // Persist the stable receiver and slot, never a provider implementation.
    // Planner.Bind resolves the effective override/default for each build.
    public sealed record ModuleCall(string Owner,string Origin,string Function,string Signature,string? Consumer=null);
    sealed record ConsumerSite(string Module,string Feature,FunctionSignature Signature);
    readonly Dictionary<string,ConsumerSite> moduleConsumers=new(StringComparer.Ordinal);
    void RememberConsumer(RevisionChange command)
    {
        if(!ExactForward(command.Target,command.Value,static _=>true))return;
        var name=MarkerName(command.Target)!;
        var sig=Read(Qualified(name),command.Value)!.Signature;
        var module=moduleContracts!.ModuleForType(sig.Args[0].Type)!;
        var feature=moduleContracts.RequirementsOf(module).Single(fn=>
            SlotForward(module,fn) is {} call&&JsonElement.DeepEquals(command.Value,call));
        moduleConsumers.Add(Qualified(name),new(module,feature,sig));
    }
    string ModuleImports(ModuleCall call,FunctionSignature signature)
    {
        if(call.Consumer is not {} id)return $"import {call.Function} as BoundSlot {signature.Format(false)} in {call.Owner}; ";
        var use=moduleConsumers[id];
        return $"import {id} as {ModuleInterfaces.ConsumerAlias(id)} {use.Signature.Format(false)}; "+
            string.Concat(moduleContracts!.RequirementsOf(use.Module).Order(StringComparer.Ordinal).Select(slot=>
                $"import {slot} as {ModuleInterfaces.Member(slot)} {SlotSignature(slot)!.Format(false)} in {call.Owner}; "));
    }
    internal bool AllowConsumer(ModuleCall call,RevisionJournal journal,Func<string,bool> see)
    {
        if(call.Consumer is not {} id)return true;
        if(!see(id)||!see(id+"_Body")||!moduleConsumers.TryGetValue(id,out var use)||!see(use.Module)||
           moduleContracts?.AttachedModule(call.Owner) is not {} attached||
           attached!=use.Module&&!moduleContracts.Descendants(use.Module).Contains(attached))return false;
        return moduleContracts.RequirementsOf(use.Module).All(fn=>see(fn)&&
            moduleContracts.PublicBinding(call.Owner,fn,journal,see)!=null);
    }
    internal IEnumerable<string> ConsumersFor(string owner,string feature,RevisionJournal journal,Func<string,bool> see)
    {
        for(var id=moduleContracts!.AttachedModule(owner);id!=null;id=moduleContracts.ParentOf(id))
            foreach(var p in moduleContracts.SchemaPorts(id).Where(p=>p.Position==0))
                if(SlotCall(owner,feature,p.Function) is {} v&&ReadModuleCall(v)?.Bound is {} call&&
                   AllowConsumer(call,journal,see))yield return p.Function;
    }
    readonly Dictionary<string,ModuleCall> boundSlots=new(StringComparer.Ordinal);
    internal ModuleCall? BoundSlot(string id)=>boundSlots.GetValueOrDefault(id);
    internal bool IsBoundBody(string id)=>id.EndsWith("_Body",StringComparison.Ordinal)&&boundSlots.ContainsKey(id[..^5]);
    internal FrameProvider? RecipeFrame(string feature)=>frameFunctions.GetValueOrDefault(feature)?.Frame;
    internal bool IsRecipe(string feature)=>composed.ContainsKey(feature);
    internal IEnumerable<string> CallersOf(string owner,string feature)
    {
        if(moduleContracts?.PublicPacks.GetValueOrDefault(feature)?.Frame!=null)
            return composed.Where(p=>RecipeSteps(p.Value).Any(step=>StringAt(step,"id")==feature&&
                step.TryGetProperty("receiverScope",out var scope)&&StringAt(scope,"owner")==owner)).Select(p=>p.Key);
        return boundSlots.Where(p=>p.Value.Owner==owner&&p.Value.Function==feature).Select(p=>p.Key);
    }
    bool VisibleModuleCall(string id,Func<RevisionTarget,bool>? visible)=>visible==null||BoundSlot(id) is not {} b||
        visible(new(b.Function,Contract))&&visible(new(b.Owner,ContractAuthoring.Attachment))&&
        (b.Consumer==null||VisibleReferenceFunction(b.Consumer,visible)&&
            moduleContracts!.RequirementsOf(moduleConsumers[b.Consumer].Module).All(fn=>visible(new(fn,Contract))));
    internal JsonElement? SlotCall(string owner,string feature,string? consumer=null)
    {
        if(moduleContracts?.SlotOrigin(owner,feature) is not {} origin||
           SlotSignature(feature) is not {} sig||!PrimitiveSignature(sig)||sig.Return=="void"||
           sig.Args.Any(p=>p.Mode!=null||p.Name=="calls"))return null;
        if(consumer!=null){
            if(!moduleConsumers.TryGetValue(consumer,out var use)||use.Feature!=feature||
               moduleContracts.AttachedModule(owner) is not {} attached||
               attached!=use.Module&&!moduleContracts.Descendants(use.Module).Contains(attached)||
               !moduleContracts.RequirementsOf(use.Module).All(fn=>SlotCall(owner,fn)!=null))return null;
            return JsonSerializer.SerializeToElement(new{moduleCall=new{owner,origin,function=feature,signature=sig.Format(),
                consumer,module=use.Module,contract=use.Signature.Format()}});
        }
        return JsonSerializer.SerializeToElement(new{moduleCall=new{owner,origin,function=feature,signature=sig.Format()}});
    }
    Definition? ReadModuleCall(JsonElement v)
    {
        if(!Shape(v,"moduleCall")||v.GetProperty("moduleCall") is not {ValueKind:JsonValueKind.Object} link||
           StringAt(link,"owner") is not {} owner||StringAt(link,"function") is not {} fn||
           SlotCall(owner,fn,StringAt(link,"consumer")) is not {} expected||!JsonElement.DeepEquals(expected,v))return null;
        var signature=SlotSignature(fn)!;
        if(StringAt(link,"consumer") is {} consumer){
            var args=string.Concat(signature.Args.Select(p=>", "+p.Name));
            return new(signature,$"return calls.{ModuleInterfaces.ConsumerAlias(consumer)}.Invoke(new BoundReceiver(calls){args});",
                Bound:new(owner,StringAt(link,"origin")!,fn,signature.Format(),consumer));
        }
        return new(signature,"return calls.BoundSlot.Invoke("+string.Join(", ",signature.Args.Select(p=>p.Name))+");",
            Bound:new(owner,StringAt(link,"origin")!,fn,signature.Format()));
    }
    internal ModuleCall? ExactCall(RevisionTarget t,JsonElement value)=>MarkerName(t) is {} name&&t==Marker(name)&&
        !ManagedName(name)?ReadModuleCall(value)?.Bound:null;

    // A reviewed provider is not a source projection or an arbitrary code
    // change. Recompute every dependent row and validate the expression on
    // replay as well as on initial capture. Target availability and epoch
    // are independently checked by the journal and TargetBodySpec.
    internal bool ReviewedSlot(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null} origin||
           origin.Task!="mcp-"+origin.Worker||commit.Author!="owner")return false;
        var c=commit.Changes[0];
        var t=c.Target;
        if(commit.Changes.Length==1)return t.FieldId is "body:linux" or "body:windows"&&
            SlotFeature(t.ObjectId) is {} feature&&SlotSignature(feature) is {} signature&&
            c.Value.ValueKind==JsonValueKind.String&&ExpressionBody(signature,c.Value.GetString()!);
        RevisionChange[]? plan=null;
        if((commit.Changes.Length==3&&SlotExpression(t,c.Value))||(commit.Changes.Length==4&&(ExactForward(t,c.Value,static _=>true)||ExactCall(t,c.Value)!=null)))
            plan=Plan(t,c.Value,state.ContainsKey);
        if(commit.Changes.Length==2&&!PrivateSlotCopy.Target(t)&&ProviderText(t,c.Value) is {} source&&
           SlotSignature(t.ObjectId) is {} sig&&ExpressionBody(sig,source))
            plan=PlanNewProvider(t,c.Value,key=>state.GetValueOrDefault(key));
        return plan!=null&&plan.Length==commit.Changes.Length&&plan.Zip(commit.Changes).All(p=>
            p.First.Target==p.Second.Target&&p.First.BaseVersion==p.Second.BaseVersion&&JsonElement.DeepEquals(p.First.Value,p.Second.Value));
    }

    internal bool SlotExpression(RevisionTarget marker,JsonElement data)=>
        IsScopedMarker(marker)&&MarkerName(marker) is {} name&&Read(Qualified(name),data) is {} def&&
        ExpressionBody(def.Signature,def.Text);
}

internal sealed partial class TargetCollaborationProbe
{
    object? SlotSites(Role role)=>MenuOwner(role)&&contracts!=null&&functions is {SupportsScopedProvider:true} f&&
        ActiveEntry(role,f.Anchor)&&ActiveEntry(role,contracts.Anchor)?
        new{tool="workspace_stage_method",declarationSite=f.Anchor,moduleSite=contracts.Anchor,
            packs=f.ManagedOwners().Intersect(contracts.ManagedOwners()).ToArray(),
            projectPack=contracts.ProjectOwner,
            frameRequirements=contracts.PublicPacks.Values.Where(p=>p.Frame!=null&&ActiveEntry(role,p.Id)&&ActiveEntry(role,p.Implementation))
                .Select(p=>new{function=p.Id,provider=p.Implementation,signature=p.Signature.Format(),p.Version,p.Frame,p.Targets}),
            rule="Use projectPack or a listed writable pack for declare and module. Only managed packs support additional providers. Declare a module slot with a separate common body. No global provider for authored sync slots. For an approved async requirement use projectPack with module and one frameRequirements pair, then widget.receiverScopes and the frameContract on a linear call. Inspect methodScope on the function, implementation, module or owner. Use exact revision and signature. Only explicit object attachments choose overrides. With methodSearch choose an existing standalone public function by its declaration, never its body. Inspect publicUses for reverse links. New implementation bodies use int/bool expressions, no calls or statements. Review and Build are separate."}:null;

    Dictionary<string,string>? MethodTargets(string provider)=>targetBodies?.Slots(contracts?.Standalone(provider)?.Id??provider,journal)
        .ToDictionary(t=>t.Variant,t=>journal.Contains(t.Target)&&targetBodies.IsPresent(t,k=>journal.Contains(k)?journal.Get(k):null)?t.Variant:"common");

    Dictionary<string,string> SlotTargets(string provider)
    {
        var targets=contracts!.SlotVariants(contracts.Standalone(provider)?.Id??provider);
        if(MethodTargets(provider) is {} active)
            foreach(var (os,variant) in active)targets[os]=variant;
        return targets;
    }

    internal object McpMethodSearch(string id,string query,int offset,long? revision,bool readOnly)
    {
        lock(gate)return MethodSearch(McpRole(),id,query,offset,revision,readOnly)??throw new InvalidOperationException("Receiver or revision unavailable");
    }

    // A bounded, on-demand projection. Never attach a module just to inspect
    // its ABI. The normal Plan/Stage paths recheck all assignments on save.
    object? MethodSearch(Role role,string id,string query,int offset,long? revision,bool readOnly,string? editorField=null)
    {
        var attachment=new RevisionTarget(id,ContractAuthoring.Attachment);
        if(!MenuOwner(role)||journal.IsUncertain||!ActiveEntry(role,id)||functions==null||contracts==null||
           (!contracts.IsModule(id)&&!contracts.IsAttachment(attachment))||functions.PrivateSlots?.IsPrivate(id)==true||
           query.Length>256||string.IsNullOrWhiteSpace(query)||offset<0||offset>0&&revision==null||
           revision!=null&&revision!=journal.Revision)return null;
        bool See(string key)=>ActiveEntry(role,key)&&functions.PrivateSlots?.IsPrivate(key)!=true;
        bool definition=contracts.IsModule(id);
        string? current=definition?id:contracts.AttachedModule(id);
        bool linking=editorField==ContractAuthoring.Attachment;
        if(editorField!=null){
            var target=new RevisionTarget(id,editorField);
            if(editorField.Length>512||!CanReceive(role,target)||
                !(definition?contracts.DirectRequirements(id).Any(r=>editorField==ContractAuthoring.ProviderPrefix+r.Key):
                    linking?contracts.IsAttachment(target):contracts.IsOverride(target)))return null;
        }
        if(current!=null&&!See(current))return null;
        // The Home editor can also edit captured contracts that have no MCP
        // authoring site. Never issue those commands to a worker.
        bool author=!readOnly&&(editorField!=null||SlotSites(role)!=null);
        bool Edit(RevisionTarget key,string value)=>contracts.CanEdit(key)&&functions.PrivateSlots?.BlocksContract(key)!=true&&MayWrite(new Session("",role),key)&&
            contracts.ValidEdit(key,JsonSerializer.SerializeToElement(value));
        var words=query.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        string Label(string key)=>Describe(role,key).DisplayName??key.Split("::").Last();
        IEnumerable<object> Matches()
        {
            foreach(var module in contracts.Modules().Where(See).OrderByDescending(m=>m==current)){
                if((definition||editorField!=null&&!linking)&&module!=current)continue;
                bool attached=module==current;
                bool? attachable=null;
                foreach(var function in contracts.RequirementsOf(module).Order(StringComparer.Ordinal)){
                    var key=new RevisionTarget(id,(definition?ContractAuthoring.ProviderPrefix:ContractAuthoring.OverridePrefix)+function);
                    if(editorField!=null&&!linking&&key.FieldId!=editorField)continue;
                    if(!See(function)||contracts.ModuleChoice(function) is not {} choice||
                       contracts.PreviewSlot(id,module,function,journal,See) is not {} slot)continue;
                    var requirement=contracts.PublicPacks.GetValueOrDefault(function);
                    var scoped=functions.SlotSignature(function)??requirement?.Signature;
                    var signature=scoped?.Format()??choice.Signature;
                    var chosen=slot.Selected??slot.Inherited;
                    var existing=!definition&&!linking&&attached&&(scoped!=null||editorField!=null)?contracts.PublicChoices(key).Where(p=>
                        contracts.Standalone(p) is {} body&&See(body.Id)):Enumerable.Empty<string>();
                    foreach(var provider in choice.Providers.Concat(existing).Where(See)
                        .OrderByDescending(p=>p==chosen).ThenBy(p=>p,StringComparer.Ordinal)){
                        var source=contracts.Standalone(provider);
                        if(linking&&provider!=chosen)continue;
                        var targets=SlotTargets(provider);
                        var text=string.Join(" ",module,Label(module),function,Label(function),slot.Origin,provider,Label(provider),signature,
                            string.Join(" ",targets.Select(p=>p.Key+"="+p.Value)));
                        if(words.Any(w=>w!="*"&&!text.Contains(w,StringComparison.OrdinalIgnoreCase)))continue;
                        if(!attached&&!(attachable??=contracts.ValidEdit(attachment,JsonSerializer.SerializeToElement(module))))break;
                        bool inherit=provider==slot.Inherited&&slot.Selected!=null;
                        object? command=null;
                        if(author){
                            if(definition){
                                if(slot.Origin==id&&provider!=chosen&&(editorField!=null||functions.SlotSignature(function)!=null)&&Edit(key,provider))
                                    command=new{revision=journal.Revision,operation="default",site=id,function,signature,destination=provider};
                            }
                            else if(!attached&&provider==chosen&&MayWrite(new Session("",role),attachment))
                                command=new{revision=journal.Revision,operation="attach",site=id,destination=module};
                            else if(!linking&&(scoped!=null||editorField!=null)&&attached&&inherit&&Edit(key,""))
                                command=new{revision=journal.Revision,operation="inherit",site=id,function,signature};
                            else if(!linking&&(scoped!=null||editorField!=null)&&attached&&provider!=chosen&&Edit(key,provider))
                                command=new{revision=journal.Revision,operation="override",site=id,function,signature,destination=provider};
                        }
                        yield return new{module,moduleLabel=Label(module),attached,function,functionLabel=Label(function),signature,
                            origin=slot.Origin,provider,providerLabel=Label(provider),
                            publicBody=source?.Id,publicSignature=source?.Signature?.Format(),targets,
                            execution=requirement?.Frame?.Mode??"sync",cancellation=requirement?.Frame?.Mode=="cooperative",
                            packVersion=contracts.PublicPacks.GetValueOrDefault(provider)?.Version??
                                (requirement?.Implementation==provider?requirement.Version:null),composition=functions.IsRecipe(provider),effective=provider==chosen,
                            inherited=provider==slot.Inherited,overridden=provider==slot.Selected,command};
                    }
                }
            }
        }
        const int size=12;
        var items=Matches().Skip(offset).Take(size+1).ToArray();
        return new{revision=journal.Revision,site=id,current,items=items.Take(size),next=items.Length>size?offset+size:(int?)null};
    }

    object? MethodScope(Role role,string id,bool readOnly,bool editor=false)
    {
        if(!ActiveEntry(role,id)||!MenuOwner(role)||functions==null||contracts==null)return null;
        bool See(string key)=>ActiveEntry(role,key)&&functions.PrivateSlots?.IsPrivate(key)!=true;
        bool Write(RevisionTarget target)=>!readOnly&&MayWrite(new Session("",role),target);
        string? module=contracts.IsModule(id)?id:contracts.Attachments.GetValueOrDefault(id);
        if(module!=null&&!See(module))return null;
        if(module!=null||contracts.IsAttachment(new(id,ContractAuthoring.Attachment))){
            var slots=module==null?[]:contracts.BoundMethods(module,id,functions,journal,See,Write);
            var forwardable=module==id&&!readOnly&&SlotSites(role)!=null?
                contracts.RequirementsOf(id).Where(fn=>See(fn)&&functions.SlotForward(id,fn)!=null).ToArray():[];
            return new{signatureUse=module!=null&&contracts.HasSignatureUse(module),
                forwardable,consumers=module==id?contracts.SchemaPorts(id).Where(p=>See(p.Function)).ToArray():[],
                templates=editor?forwardable.Select(fn=>new{feature=fn,anchor=functions.Anchor,call=functions.SlotForward(id,fn)}).ToArray():null,
                revision=journal.Revision,anchor=functions.Anchor,
                bindings=module==null||module==id?null:contracts.RequirementsOf(module).Where(fn=>
                    See(fn)&&(functions.SlotCall(id,fn)!=null||contracts.PublicPacks.GetValueOrDefault(fn)?.Frame!=null)&&
                    contracts.PublicBinding(id,fn,journal,See) is {} active&&
                    (contracts.Standalone(active) is not {} impl||See(impl.Id)))
                    .Select(fn=>{
                        var provider=contracts.PublicBinding(id,fn,journal,See)!;
                        var pack=contracts.PublicPacks.GetValueOrDefault(fn);
                        var targets=SlotTargets(provider);
                        return new{function=fn,signature=(functions.SlotSignature(fn)??pack!.Signature).Format(),provider,targets,
                            execution=pack?.Frame?.Mode??"sync",cancellation=pack?.Frame?.Mode=="cooperative",
                        consumers=functions.ConsumersFor(id,fn,journal,See).Select(consumer=>new{consumer,
                            command=!readOnly&&SlotSites(role)!=null?functions.SlotCall(id,fn,consumer):null}).ToArray(),
                        callers=functions.CallersOf(id,fn).Where(See).ToArray(),
                        command=!readOnly&&SlotSites(role)!=null?functions.SlotCall(id,fn):null};}).ToArray(),
                kind=module==id?"module":"receiver",module,slots,
                methodSearch=(module==id||contracts.IsAttachment(new(id,ContractAuthoring.Attachment)))&&functions.PrivateSlots?.IsPrivate(id)!=true?"workspace_inspect":null,
                canAttach=module!=id&&Write(new(id,ContractAuthoring.Attachment)),
                canExtend=module==id&&contracts.CanParent(id)&&Write(new(id,ContractAuthoring.Parent))};
        }
        var feature=functions.IsScopedProvider(id)?id:functions.SlotFeature(id);
        if(feature==null){
            if(functions.AuthoredFeature(id,journal) is {} publicId&&See(publicId)){
                var modules=contracts.ModuleInputs(publicId).Where(See).ToArray();
                if(functions.BoundSlot(publicId) is {} selected&&(!See(selected.Owner)||!See(selected.Origin)||!See(selected.Function)))return null;
                return new{kind="public",feature=publicId,modules,binding=functions.BoundSlot(publicId),
                    signature=journal.Get(new(publicId,FunctionCreation.Contract)).Value.GetString()};
            }
            if(contracts.Standalone(id) is {} source&&See(source.Id)){
                var pack=contracts.PublicPacks.GetValueOrDefault(id);
                return new{kind="public",feature=id,implementation=source.Id,signature=source.Signature!.Format(),
                    packVersion=pack?.Version,frame=pack?.Frame??functions.RecipeFrame(id),composition=functions.IsRecipe(id),
                    publicUses=contracts.Overrides.Where(p=>p.Value==id&&See(p.Key.ObjectId)&&
                        See(p.Key.FieldId[ContractAuthoring.OverridePrefix.Length..])&&contracts.AttachedModule(p.Key.ObjectId) is {} parent&&See(parent))
                        .Select(p=>new{owner=p.Key.ObjectId,function=p.Key.FieldId[ContractAuthoring.OverridePrefix.Length..]}).ToArray()};
            }
            var standalone=functions.IsUnbound(id)?id:functions.UnownedFeature(id);
            if(standalone==null||!See(standalone)||!functions.PublicStandalone(standalone)||
               !journal.Contains(new(standalone,FunctionCreation.Contract)))return null;
            var implementation=contracts.Standalone(standalone)?.Id;
            if(implementation!=null&&!See(implementation))return null;
            var publicUses=contracts.Overrides.Where(p=>p.Value==standalone&&See(p.Key.ObjectId)&&
                See(p.Key.FieldId[ContractAuthoring.OverridePrefix.Length..])&&contracts.AttachedModule(p.Key.ObjectId) is {} mod&&See(mod))
                .Select(p=>new{owner=p.Key.ObjectId,function=p.Key.FieldId[ContractAuthoring.OverridePrefix.Length..]}).ToArray();
            return new{kind="public",feature=standalone,implementation,publicUses,signature=journal.Get(new(standalone,FunctionCreation.Contract)).Value.GetString()};
        }
        if(!See(feature)||functions.SlotSignature(feature) is not {} sig||
           contracts.ModuleChoice(feature) is not {} choice||!choice.Providers.All(See))return null;
        if(feature==id)return new{kind="slot",feature,signature=sig.Format(),providers=choice.Providers,
            uses=contracts.SlotUses(feature,See),canAdd=!readOnly&&functions.CanAddProvider(id)};
        var variants=targetBodies?.Slots(id,journal).Select(s=>new{s.Variant,active=journal.Contains(s.Target)&&
            targetBodies.IsPresent(s,t=>journal.Contains(t)?journal.Get(t):null),canWrite=Write(s.Target),version=Version(s.Target)}).ToArray();
        return new{kind="implementation",feature,signature=sig.Format(),common=journal.Contains(new(id,"body:common")),variants};
    }

    IResult PreviousSlot(Session session,string owner,string field)
    {
        var t=new RevisionTarget(owner,field);
        if(!MenuOwner(session.Role)||contracts==null||!journal.Contains(t)||!MayWrite(session,t)||
           !ActiveEntry(session.Role,owner)||!contracts.IsOverride(t)&&
           !(contracts.IsModule(owner)&&field.StartsWith(ContractAuthoring.ProviderPrefix,StringComparison.Ordinal)))
            return Results.StatusCode(403);
        return PreviousStandalone(t,prior=>prior.ValueKind==JsonValueKind.String&&
            (prior.GetString()==""||ActiveEntry(session.Role,prior.GetString()!))&&contracts.ValidEdit(t,prior),
            contracts.IsOverride(t)?JsonSerializer.SerializeToElement(""):null);
    }
    RevisionChange[]? MethodPlan(string kind,RevisionTarget t,JsonElement v,Role role)
    {
        if(SlotSites(role)==null||contracts==null||functions==null||!ActiveEntry(role,t.ObjectId)||
           !MayWrite(new Session("",role),t)||!reservations.Available(t,journal.Contains))return null;
        RevisionValue? Get(RevisionTarget key)=>journal.Contains(key)?journal.Get(key):null;
        bool Read(string id)=>ActiveEntry(role,id)&&functions.PrivateSlots?.IsPrivate(id)!=true;
        switch(kind){
            case "method-bind":
                if(functions.ExactCall(t,v) is not {} link||!Read(link.Owner)||!Read(link.Function)||!Read(link.Origin)||
                   contracts.AttachedModule(link.Owner) is not {} attached||!Read(attached)||
                   contracts.PublicBinding(link.Owner,link.Function,journal,Read)==null||!functions.AllowConsumer(link,journal,Read))return null;
                return functions.Plan(t,v,journal.Contains);
            case "method-forward":
                return functions.ExactForward(t,v,Read)?functions.Plan(t,v,journal.Contains):null;
            case "method-slot":
                return functions.SlotExpression(t,v)?functions.Plan(t,v,journal.Contains):null;
            case "method-provider":
                if(PrivateSlotCopy.Target(t)||functions.SlotSignature(t.ObjectId) is not {} sig||
                    !functions.CanAddProvider(t.ObjectId)||
                    !v.TryGetProperty("source",out var source)||!FunctionCreation.ExpressionBody(sig,source.GetString()!))return null;
                return functions.PlanNewProvider(t,v,Get);
            case "method-target":
                if(t.FieldId is not ("body:linux" or "body:windows")||targetBodies?.Find(t)==null||!targetBodies.Available(t,journal)||
                    functions.SlotFeature(t.ObjectId) is not {} fn||!Read(fn)||functions.SlotSignature(fn) is not {} signature||
                    !FunctionCreation.ExpressionBody(signature,v.GetString()!)||!targetBodies.Valid(t,v)||
                    Get(t) is {} prior&&JsonElement.DeepEquals(prior.Value,v))return null;
                return [new(t,Version(t),v)];
            case "method-module":
                if(contracts.Marker(t) is not {Kind:"module"})return null;
                var plan=contracts.Plan(t,v,Get);
                return plan!=null&&plan.Skip(2).All(c=>Read(c.Target.FieldId[ContractAuthoring.ProviderPrefix.Length..])&&Read(c.Value.GetString()!))?plan:null;
            case "method-assign":
                if(!contracts.IsAttachment(t)&&!contracts.IsOverride(t)&&!contracts.IsParent(t)&&
                   !(contracts.IsModule(t.ObjectId)&&t.FieldId.StartsWith(ContractAuthoring.ProviderPrefix,StringComparison.Ordinal)))return null;
                if(contracts.IsOverride(t)&&(!Read(t.FieldId[ContractAuthoring.OverridePrefix.Length..])||
                     !Read(contracts.Attachments[t.ObjectId])))return null;
                if(v.GetString() is {Length:>0} next&&(!Read(next)||contracts.Standalone(next) is {} body&&!Read(body.Id))||JsonElement.DeepEquals(contracts.VirtualValue(t,journal).Value,v))return null;
                return contracts.Plan(t,v,Get);
            default:return null;
        }
    }
    internal WorkerScalarProposal StageMethod(long revision,string op,string site,string? pack,string? name,string? feature,
        string? signature,string? destination,string? variant,string? expression,string? result,JsonElement? parameters,JsonElement? members)
    {
        lock(gate){
            if(functions==null||contracts==null||revision!=journal.Revision)throw new InvalidOperationException();
            JsonElement J(object obj)=>JsonSerializer.SerializeToElement(obj);
            WorkerScalarProposal Stage(string kind,RevisionTarget t,JsonElement v)=>CaptureNativeMcp("method-"+kind,t,v,revision);
            if(name!=null&&!McpName(name)||pack!=null&&!(op is "module" or "declare"&&pack==contracts.ProjectOwner)&&!functions.ManagedOwners().Intersect(contracts.ManagedOwners()).Contains(pack))
                throw new InvalidDataException();
            if(op=="declare"&&site==functions.Anchor&&name!=null&&pack!=null&&parameters!=null&&result!=null&&expression!=null){
                var (pins,body)=FunctionCreation.Expressions(parameters.Value,null,expression);
                return Stage("slot",functions.SlotDeclaration(pack,name),J(new{parameters=pins,returns=result,source=body}));
            }
            if(op=="module"&&site==contracts.Anchor&&pack!=null&&name!=null&&members is {} list&&
               list.ValueKind==JsonValueKind.Array&&list.GetArrayLength()>0){
                return Stage("module",new(site,"contract:create:module:"+(pack==contracts.ProjectOwner?"":pack+"/")+name),J(list.GetRawText()));
            }
            if(op is "attach" or "extend"&&destination!=null)
                return Stage("assign",new(site,op=="attach"?ContractAuthoring.Attachment:ContractAuthoring.Parent),J(destination));
            if(feature==null||signature==null||(functions.SlotSignature(feature)??
                (op is "override" or "inherit"?contracts.PublicPacks.GetValueOrDefault(feature)?.Signature:null))?.Format()!=signature)throw new InvalidDataException();
            if(op is "bind" or "receive"&&name!=null&&(op=="bind"||destination!=null)&&functions.SlotCall(site,feature,destination) is {} bound)
                return Stage("bind",functions.Marker(name),bound);
            if(op=="forward"&&name!=null&&functions.SlotForward(site,feature) is {} call)
                return Stage("forward",functions.Marker(name),call);
            if(op=="provider"&&site==feature&&name!=null&&expression!=null)
                return Stage("provider",new(site,FunctionCreation.ProviderPrefix+name),J(new{name,source="return "+expression+";"}));
            if(op=="target"&&functions.SlotFeature(site)==feature&&variant is "linux" or "windows"&&expression!=null)
                return Stage("target",new(site,"body:"+variant),J("return "+expression+";"));
            if(op=="inherit"||op is "default" or "override"&&destination!=null)
                return Stage("assign",new(site,(op=="default"?ContractAuthoring.ProviderPrefix:ContractAuthoring.OverridePrefix)+feature),J(op=="inherit"?"":destination!));
            throw new InvalidDataException();
        }
    }
}
