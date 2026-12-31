using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Captured native declaration metadata (presentation and object policy). Virtual first-write targets
// preserve old baseline/checkpoint digests; no independent metadata store.
internal sealed partial class NativePresentation
{
    public const string ModInheritance="$external-mod-inheritance";
    public const string Icon="$editor-icon",PinPrefix="$module-pin-icon:",NodePrefix="$node-icon:",
        ArgumentPrefix="$argument-label:",ReturnLabel="$return-label";
    public sealed record Spec(RevisionTarget Target,string Path,string Kind,string Key,string Initial,string Label,bool Writable,
        string? Function=null,string? Pin=null,string? Contract=null,string? Node=null,bool Dynamic=false,string? Argument=null,bool IsReturnLabel=false,string? SignatureText=null,string? SchemaField=null,string? FieldContract=null)
    {
        public bool ModPolicy=>Target.FieldId==ModInheritance;
        public string WireType=>ModPolicy?"bool":"string";
        public string Read(JsonElement value)=>ModPolicy?value.GetBoolean()?"true":"false":value.GetString()!;
        public bool FunctionLabel=>Argument is not null||IsReturnLabel;
        public string? DefaultLabel=>Argument??(IsReturnLabel?FunctionReturnName.Default:null);
    }
    public sealed record PinProjection(Parameter[] Args,string Return,Dictionary<string,string> ArgumentNames,string ReturnName);
    public sealed record Edit(Spec Spec,string Value);
    readonly Dictionary<RevisionTarget,Spec> specs=new();
    readonly Dictionary<RevisionTarget,RevisionValue> displayDefaults=new();
    readonly Dictionary<string,List<Spec>> byOwner=new(StringComparer.Ordinal);
    readonly HashSet<string> registeredGraphs=new(StringComparer.Ordinal);
    // Only canonical, directly owned native contracts. Observed malformed
    // historic labels are retained byte-for-byte, not guessed or repaired.
    readonly Dictionary<string,FunctionSignature> labelSignatures=new(StringComparer.Ordinal);
    readonly Dictionary<string,Spec> labelOwners=new(StringComparer.Ordinal);
    readonly Dictionary<string,Dictionary<string,RevisionTarget>> labelRoutes=new(StringComparer.Ordinal);
    readonly HashSet<RevisionTarget> explicitLabels=[];
    readonly HashSet<string> changedLabelContracts=new(StringComparer.Ordinal);
    readonly HashSet<string> invalidLabelOwners=new(StringComparer.Ordinal);
    readonly HashSet<RevisionTarget> added=[];
    public bool Added(RevisionTarget target)=>added.Contains(target);
    public Spec[] AllFields(string id)=>byOwner.GetValueOrDefault(id)?.ToArray()??[];
    ContractAuthoring? contracts;
    readonly BlueprintScopeIndex? graphIndex;
    readonly Dictionary<string,int> sourceSizes=new(StringComparer.Ordinal);
    readonly string? projectNamespace;
    public void Attach(ContractAuthoring? value,ObjectCreationSpec? objects=null,WidgetLayouts? widgets=null){contracts=value;schemaObjects=objects;AttachLanguage(widgets);}
    static bool Glyph(string value)=>value.Length is >0 and <=64&&value==value.Trim()&&
        System.Globalization.StringInfo.ParseCombiningCharacters(value).Length==1&&!value.Any(c=>char.IsControl(c)||c is '<' or '>' or '&');
    public static bool ValidIcon(string value)=>value==""||Glyph(value)||RasterIcon.IsImage(value);
    static string? Text(Element e,string key)=>e.Values.TryGetValue(key,out var datum)&&datum.Value.ValueKind==JsonValueKind.String?datum.Value.GetString():null;
    static JsonObject Signature(FunctionSignature s)=>new(){["args"]=new JsonArray(s.Args.Select(a=>(JsonNode)new JsonObject{["type"]=a.Type,["mode"]=a.Mode??""}).ToArray()),["return"]=s.Return};
    static string PinKey(string function,string pin)=>"editorModulePinIcon_f"+Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(function)).ToLowerInvariant()+"_"+pin;
    static string PinText(Spec spec,string icon)=>new JsonObject{["function"]=spec.Function,["pin"]=spec.Pin,["signature"]=JsonNode.Parse(spec.Contract!),["icon"]=icon}.ToJsonString();
    void Add(Spec spec){specs.Add(spec.Target,spec);added.Add(spec.Target);if(!byOwner.TryGetValue(spec.Target.ObjectId,out var fields))byOwner.Add(spec.Target.ObjectId,fields=[]);fields.Add(spec);}
    void AddModPolicy(string id,string path,bool allowed,bool writable,bool dynamicOwner=false)=>
        Add(new(new(id,ModInheritance),path,"object",Element.ModInheritanceKey,allowed?"true":"false","외부 모드 상속 허용",writable,Dynamic:dynamicOwner));
    public NativePresentation(ReconstructionInputs? inputs,BlueprintScopeIndex? graphs=null)
    {
        graphIndex=graphs;
        if(inputs?.Selection is not { } selection||!ObjectCreationSpec.Integrated(selection.ObjectSchema))return;
        projectNamespace=inputs.CatalogManifests().First().Manifest.Namespace;
        var managed=selection.ManagedAuthoring?ManagedPackScope.Admit(inputs):null;
        foreach(var row in inputs.CatalogManifests())
        foreach(var locator in row.Manifest.Elements.Values.Where(locator=>locator.Kind is "category" or "concept" or "object" or "schema" or "function" or "module" or "enum"))
        {
            var e=inputs.CatalogDeclaration(row.Path,locator);
            bool writable=row.Manifest.Kind=="project";
            string path=e.Loc.File;sourceSizes[path]=inputs.Files[path].Length;
            // Unknown historical metadata stays byte-exact, read-only and
            // not projected as an image or coerced to a new value.
            string? before=Text(e,"editorIcon");
            if(!e.Values.ContainsKey("editorIcon")||before is not null&&ValidIcon(before))
                Add(new(new(e.Id,Icon),path,e.Kind,"editorIcon",before??"","선언 아이콘",writable));
            if(writable&&e.Kind=="object"&&e.Uses is [{Kind:"schema",Id:WidgetLayouts.Button or WidgetLayouts.Text or "Confectory.Language::Sentence" or "Confectory.Language::Noun"}])
                foreach(var (field,item) in e.Data)
                    if(item.Scalar is {ValueKind:JsonValueKind.String} scalar&&(field=="Text"||WidgetLayouts.NamedFields.Contains(field)))
                        displayDefaults[new(e.Id,field)]=new(0,scalar);
            if(writable&&e.Kind=="object"&&e.Uses is [{Kind:"schema",Id:WidgetLayouts.Button or WidgetLayouts.Text}]&&
                (!e.Values.ContainsKey(DisplayKey)||Text(e,DisplayKey)!=null))
                surfaces.Add(new(new(e.Id,Display),path,e.Kind,DisplayKey,Text(e,DisplayKey)??"","실행 문장",true));
            if(writable&&e.Kind=="object"&&e.Uses is [{Kind:"schema",Id:WidgetLayouts.Press}]&&!e.Values.ContainsKey("editorCaptionValues"))
                captionOwners.Add(new(new(e.Id,CueField),path,e.Kind,"editorCaptionValues","","재생 자막 · 값 연결",true));
            if(writable&&(e.Kind is "concept" or "object" or "function")&&(!e.Values.ContainsKey(ConceptKey)||Text(e,ConceptKey)!=null))
                capturedLabels.Add(new(new(e.Id,ConceptLabels),path,e.Kind,ConceptKey,Text(e,ConceptKey)??"","표시 이름과 설명",true));
            if(writable&&e.Kind=="object"&&e.Uses is [{Kind:"schema"}]&&WidgetLayouts.DefinitionSchema(e.Uses[0].Id))
            {
                foreach(var key in WidgetLayouts.Translations.Skip(1)){
                    var slot=new Spec(PartsTarget(e.Id,key),path,"object","editorLanguageParts"+key,"","문장 구성과 단어 활용",true);
                    if(e.Values.ContainsKey(slot.Key)&&Text(e,slot.Key)==null)continue;
                    capturedStyles.Add(slot with{Initial=Text(e,slot.Key)??""});
                }
                if(e.Uses[0].Id=="Confectory.Language::Noun"&&(!e.Values.ContainsKey(NounKey)||Text(e,NounKey)!=null))
                    capturedStyles.Add(new(new(e.Id,NounLink),path,"object",NounKey,Text(e,NounKey)??"","가리키는 요소",true));
                foreach(var slot in StyleSlots(e.Id,path,false))
                    if(!e.Values.ContainsKey(slot.Key)||Text(e,slot.Key) is {} raw&&StyleValue(raw,out _))
                        capturedStyles.Add(slot with{Initial=Text(e,slot.Key)??""});
            }
            if(e.Kind=="object")AddModPolicy(e.Id,path,e.ExternalModInheritanceAllowed,writable||managed?.Owns(e.Id)==true);
            if(e.Kind=="schema")CaptureSchema(e,path,writable||managed?.Owns(e.Id)==true);
            if(e.Kind=="function"&&e.Parent is null&&e.Signature is { } nativeSignature)
            {
                try
                {
                    var labels=FunctionArgumentNames.Read(e);
                    string returnName=FunctionReturnName.Read(e);
                    if(e.Values.ContainsKey(FunctionReturnName.Key)&&Text(e,FunctionReturnName.Key)!=returnName)
                        throw new ArgumentException("Malformed preserved native return label");
                    RegisterLabels(new(new(e.Id,Icon),path,e.Kind,"editorIcon","","",writable),nativeSignature,labels,returnName);
                }
                catch(Exception error)when(error is ArgumentException or JsonException or InvalidOperationException or NullReferenceException)
                {invalidLabelOwners.Add(e.Id);}
            }
            if(e.Kind!="module")continue;
            foreach(var (function,requirement) in e.Requires.Where(pair=>pair.Value.Origin==e.Id))
            {
                var signature=Signature(requirement.Signature).ToJsonString();
                var pins=requirement.Signature.Args.Select((a,i)=>(Pin:"a"+i,Label:(a.Mode is null?"입력":a.Mode)+" "+a.Name+" : "+a.Type)).ToList();
                if(requirement.Signature.Return!="void")pins.Add(("return","반환 : "+requirement.Signature.Return));
                foreach(var pin in pins.Take(32))
                {
                    string key=PinKey(function,pin.Pin),initial="";
                    var spec=new Spec(new(e.Id,PinPrefix+key),path,e.Kind,key,initial,function.Split("::")[^1]+" · "+pin.Label,writable,function,pin.Pin,signature);
                    if(e.Values.ContainsKey(key))
                    {
                        var raw=Text(e,key);
                        if(raw is null)continue;
                        try
                        {
                            var doc=JsonNode.Parse(raw)?.AsObject();
                            if(doc?["icon"] is not JsonValue v||!v.TryGetValue<string>(out var icon)||!ValidIcon(icon)||!JsonNode.DeepEquals(doc,JsonNode.Parse(PinText(spec,icon))))continue;
                            initial=icon;
                        }
                        catch(Exception error)when(error is JsonException or InvalidOperationException){continue;}
                    }
                    Add(spec with{Initial=initial});
                }
            }
        }
        foreach(var scope in graphs?.Scopes??[])RegisterGraph(scope);
    }
    bool OwnsGraph(BlueprintScopeIndex.Scope scope)=>projectNamespace is not null&&!scope.ReadOnlyTopology&&
        scope.Observed is { } observed&&scope.Path is not null&&(scope.Created||PackPaths.Namespace(observed.Implementation)==projectNamespace);
    static bool EditableNode(JsonObject node)=>node["kind"]?.ToString() is "code" or "graph"||
        node["kind"]?.ToString()=="set"&&node["local"] is not null&&node["local"]!.ToString()==node["outputLocal"]?.ToString();
    void RegisterGraph(BlueprintScopeIndex.Scope scope)
    {
        if(!OwnsGraph(scope))return;
        registeredGraphs.Add(scope.Id);
        var observed=scope.Observed!;
        sourceSizes.TryAdd(scope.Path!,observed.GraphBytes.Length);
        // Actual installed graph topology is the authority for generated
        // slots and copies; never accept a client-supplied node identity.
        var graph=scope.Insertion?.Relocation.CurrentPresentation()??scope.Routes?.View()??scope.Insertion?.PresentationGraph()??ObservedBlueprint.ParseObject(observed.GraphBytes);
        foreach(var entry in BlueprintTree.Nodes(graph).Where(entry=>EditableNode(entry.Node)).Take(64))
        {
            var target=new RevisionTarget(scope.Id,NodePrefix+entry.Key);
            if(specs.ContainsKey(target))continue;
            Add(new(target,scope.Path!,"blueprint","icon",FeatureBlueprint.Icon(entry.Node)??"","셀 표시 · "+entry.Key,true,Node:entry.Key));
        }
        scope.Insertion?.Relocation.AttachPresentation((graph,get)=>ProjectGraph(scope.Id,graph,get));
    }
    public void ObserveGraph(RevisionCommit commit)
    {
        if(graphIndex is null||projectNamespace is null)return;
        // Only scopes whose exact commit changed their admitted topology
        // or initialized the graph, not all graphs in the project.
        foreach(string id in commit.Changes.Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal))
            if(graphIndex.FindScope(id) is { } scope&&
                (!registeredGraphs.Contains(id)||commit.Changes.Any(change=>change.Target.ObjectId==id&&
                    (graphIndex.IsRelocation(change.Target)||scope.Insertion?.Find(change.Target) is not null))))RegisterGraph(scope);
    }
    void RegisterDeclaration(string id,string kind)
    {
        if(projectNamespace is null||specs.ContainsKey(new(id,Icon)))return;
        // The actual native registration is resolved from the materialized
        // approved manifest only during explicit Build; no guessed file name.
        Add(new(new(id,Icon),id,kind,"editorIcon","","선언 아이콘",true,Dynamic:true));
        if(kind=="concept"&&language!=null&&PackPaths.Namespace(id)==projectNamespace)
            Add(new(new(id,ConceptLabels),id,kind,ConceptKey,"","표시 이름과 설명",true,Dynamic:true));
        if(kind=="object"&&language?.LanguageKind(id) is "Noun" or "Sentence"&&PackPaths.Namespace(id)==projectNamespace)
        {
            if(language.LanguageKind(id)=="Noun"){
                Add(new(new(id,NounLink),id,"object",NounKey,"","가리키는 요소",true,Dynamic:true));
                IndexLink(id,"");
            }
            foreach(var slot in StyleSlots(id,id,true))Add(slot);
            foreach(var key in WidgetLayouts.Translations.Skip(1))
                Add(new(PartsTarget(id,key),id,"object","editorLanguageParts"+key,"","문장 구성과 단어 활용",true,Dynamic:true));
        }
        if(kind=="object")AddModPolicy(id,id,false,true,true);
    }
    static bool LabelText(string value)=>value.Length is >=1 and <=60&&value==value.Trim()&&!value.Any(char.IsControl);
    void RegisterLabels(Spec declaration,FunctionSignature signature,JsonObject? labels=null,string? returnName=null,long revision=0,(string Old,string New)? rename=null)
    {
        if(signature.Args.Count>64)return;
        var id=declaration.Target.ObjectId;labelOwners[id]=declaration;
        if(!labelRoutes.TryGetValue(id,out var routes))labelRoutes.Add(id,routes=new(StringComparer.Ordinal));
        if(rename is { } moved&&routes.Remove(moved.Old,out var oldTarget)&&
            explicitLabels.Contains(oldTarget))
            routes.Add(moved.New,oldTarget);
        foreach(string key in routes.Keys.Where(key=>!signature.Args.Any(arg=>arg.Name==key)).ToArray())routes.Remove(key);
        if(labelSignatures.TryGetValue(id,out var previous)&&previous.Format()!=signature.Format())changedLabelContracts.Add(id);
        labelSignatures[id]=signature;
        void Install(Spec spec)
        {
            if(specs.TryGetValue(spec.Target,out var prior))
            {
                var next=prior with{Label=spec.Label,SignatureText=spec.SignatureText,Argument=spec.Argument};
                specs[spec.Target]=next;var list=byOwner[id];list[list.IndexOf(prior)]=next;
            }
            else {Add(spec);if(spec.Argument is { } arg&&spec.Initial!=arg)explicitLabels.Add(spec.Target);}
        }
        foreach(var arg in signature.Args)
        {
            if(!routes.TryGetValue(arg.Name,out var target))
            {
                target=new(id,ArgumentPrefix+arg.Name);
                // A name that was retired is not a new parameter identity.
                // Keep archived explicit aliases separate from new defaults.
                if(specs.ContainsKey(target))target=new(id,ArgumentPrefix+arg.Name+"@"+revision);
                routes.Add(arg.Name,target);
            }
            Install(new(target,declaration.Path,"function",FunctionArgumentNames.Key,
                labels?[arg.Name]?.GetValue<string>()??arg.Name,"표시 이름 · "+arg.Declaration(),declaration.Writable,
                Dynamic:declaration.Dynamic,Argument:arg.Name,SignatureText:signature.Format()));
        }
        // Retain the fixed return slot's native metadata while void. It
        // becomes visible again only when an actual value output exists.
        Install(new(new(id,ReturnLabel),declaration.Path,"function",FunctionReturnName.Key,
            returnName??FunctionReturnName.Default,"반환 표시 이름 · "+signature.Return,declaration.Writable,
            Dynamic:declaration.Dynamic,IsReturnLabel:true,SignatureText:signature.Format()));
    }
    JsonObject ArgumentNames(string id,Func<RevisionTarget,RevisionValue?> get,RevisionChange? edit=null)
    {
        var names=new JsonObject();
        foreach(var arg in labelSignatures[id].Args)
        {
            var target=labelRoutes[id][arg.Name];
            string label=edit?.Target==target?edit.Value.GetString()!:get(target)?.Value.GetString()??specs[target].Initial;
            if(label!=arg.Name)names[arg.Name]=label;
        }
        return names;
    }
    static Element LabelElement(string id,FunctionSignature signature)=>new(){Id=id,Kind="function",Signature=signature};
    public PinProjection? LabelsOf(string id,RevisionJournal journal)
    {
        if(!labelSignatures.TryGetValue(id,out var signature))return null;
        RevisionValue? Get(RevisionTarget target)=>journal.Contains(target)?journal.Get(target):null;
        return new(signature.Args.ToArray(),signature.Return,ArgumentNames(id,Get).ToDictionary(row=>row.Key,row=>row.Value!.GetValue<string>(),StringComparer.Ordinal),
            Get(new(id,ReturnLabel))?.Value.GetString()??specs[new(id,ReturnLabel)].Initial);
    }
    public void ObserveDeclarations(RevisionCommit commit,ObjectCreationSpec? objects,FunctionCreation? functions)
    {
        added.Clear();changedSchemaIcons.Clear();
        foreach(var change in commit.Changes)
            if(change.Target.FieldId==ConceptLabels&&Target(change.Target))
            {
                ObserveLabels(change);
                if(InlineFrame(commit))groupedLabels.Add(change.Target.ObjectId);else groupedLabels.Remove(change.Target.ObjectId);
            }
        foreach(var c in commit.Changes.Where(c=>CaptionTarget(c.Target))){
            if(c.Value.GetString()=="")activeCaptionOwners.Remove(c.Target.ObjectId);
            else activeCaptionOwners.Add(c.Target.ObjectId);
        }
        foreach(var c in commit.Changes.Where(c=>IsNounLink(c.Target)))IndexLink(c.Target.ObjectId,c.Value.GetString()!);
        foreach(var c in commit.Changes.Where(c=>BoundSurface(c.Target)))IndexDisplay(c.Target.ObjectId,c.Value.GetString()!);
        foreach(var change in commit.Changes.Where(c=>PartsKey(c.Target)&&Target(c.Target)))IndexParts(change.Target,change.Value.GetString()!);
        if(objects?.UnlinkedDefinition is {} removed)language!.UnregisterDefinition(removed);
        if(projectNamespace is null)return;
        foreach(var change in commit.Changes)
            if(specs.TryGetValue(change.Target,out var label)&&label.Argument is { } arg)
            {
                if(change.Value.GetString()==arg)explicitLabels.Remove(change.Target);else explicitLabels.Add(change.Target);
            }
        foreach(var change in commit.Changes.Where(change=>change.BaseVersion==0))
        {
            if(objects?.MarkerName(change.Target) is { } key&&!objects.IsField(key)&&!objects.IsPresence(key)&&
                commit.Changes.Any(c=>c.Target==new RevisionTarget(objects.Id(key),"$declaration")&&c.BaseVersion==0))
            {
                RegisterDeclaration(objects.Id(key),"object");
                if(!objects.IsReuse(key))RegisterDeclaration(objects.SchemaFor(key),"schema");
            }
            if(functions?.MarkerName(change.Target) is { } name&&commit.Changes.Any(c=>c.Target==functions.ContractTarget(name)))
                RegisterDeclaration(functions.ContractTarget(name).ObjectId,"function");
            if(change.Target.FieldId!="$declaration"||change.Value.ValueKind!=JsonValueKind.String)continue;
            string? kind=change.Value.GetString() switch {"semantic:category"=>"category","semantic:concept"=>"concept",
                "kind:enum"=>"enum","contract:schema"=>"schema","contract:module"=>"module",_=>null};
            if(kind is not null)RegisterDeclaration(change.Target.ObjectId,kind);
        }
        foreach(var change in commit.Changes.Where(change=>change.Target.FieldId=="$contract"&&change.Value.ValueKind==JsonValueKind.String))
            if((labelOwners.GetValueOrDefault(change.Target.ObjectId)??specs.GetValueOrDefault(new(change.Target.ObjectId,Icon))) is {Kind:"function"} declaration&&
                !invalidLabelOwners.Contains(change.Target.ObjectId)&&FunctionCreation.ParseSignature(change.Target.ObjectId,change.Value.GetString()!) is { } signature)
                RegisterLabels(declaration,signature,revision:commit.Revision,rename:ProvenLabelRename(commit.Changes,change.Target.ObjectId,signature));
        ObserveSchemaIcons(commit);
    }
    public void ObserveContracts(RevisionCommit commit)
    {
        if(contracts is null)return;
        // Only the newly created or explicitly changed direct module,
        // never an inventory scan during ordinary Save.
        var ids=commit.Changes.Where(change=>change.Target.FieldId==ContractAuthoring.Requirements||
            change.Target.FieldId=="$declaration"&&change.Value.ValueKind==JsonValueKind.String&&change.Value.GetString()=="contract:module")
            .Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal);
        foreach(string id in ids)
        {
            if(!specs.TryGetValue(new(id,Icon),out var declaration)||!declaration.Dynamic||declaration.Kind!="module")continue;
            foreach(var (function,requirement) in contracts.DirectRequirements(id))
            {
                if(requirement.Origin!=id)continue;
                var signature=Signature(requirement.Signature).ToJsonString();
                var pins=requirement.Signature.Args.Select((arg,index)=>(Pin:"a"+index,Label:(arg.Mode??"입력")+" "+(index+1)+" : "+arg.Type)).ToList();
                if(requirement.Signature.Return!="void")pins.Add(("return","반환 : "+requirement.Signature.Return));
                foreach(var pin in pins.Take(32))
                {
                    string key=PinKey(function,pin.Pin);
                    var target=new RevisionTarget(id,PinPrefix+key);
                    if(specs.ContainsKey(target))continue; // retained old exact contract, never remapped
                    Add(new(target,id,"module",key,"",function.Split("::")[^1]+" · "+pin.Label,true,function,pin.Pin,signature,Dynamic:true));
                }
            }
        }
    }
    bool GraphAvailable(Spec spec,Func<RevisionTarget,RevisionValue?>? get)
    {
        if(spec.Node is not { } node)return true;
        if(graphIndex?.FindScope(spec.Target.ObjectId) is not { } scope||!graphIndex.TargetGraphs.ActiveScope(scope.Id))return false;
        if(get is null)return true;
        if(scope.Insertion is { } insertion)return insertion.ContainsPresentationNode(node,get);
        if(scope.Routes is { } routes)return BlueprintTree.Nodes(routes.View()).Any(entry=>entry.Key==node);
        if(scope.Compound is not null&&(node==scope.ViewTarget.FieldId||node.StartsWith(scope.ViewTarget.FieldId+"/",StringComparison.Ordinal))&&get(scope.ViewTarget)?.Value.GetBoolean()!=true)return false;
        string path=node;
        while(path.Length!=0)
        {
            if(get(new(scope.Id,"cell:presence:"+path))?.Value.ValueKind==JsonValueKind.False)return false;
            int split=path.LastIndexOf('/');path=split<0?"":path[..split];
        }
        return true;
    }
    public bool CanEdit(RevisionTarget target,RevisionJournal journal)=>CanEdit(target)&&GraphAvailable(specs[target],key=>journal.Contains(key)?journal.Get(key):null);
    public JsonObject ProjectGraph(string id,JsonObject graph,RevisionJournal journal)=>
        ProjectGraph(id,graph,key=>journal.Contains(key)?journal.Get(key):null);
    JsonObject ProjectGraph(string id,JsonObject graph,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!byOwner.TryGetValue(id,out var fields))return graph;
        // Copy projects only the confirmed value of every original node
        // present in this bounded graph. New native IDs inherit that exact
        // snapshot in the existing relocation transaction.
        var edits=fields.Where(spec=>spec.Node is not null).Select(spec=>(spec.Node,Value:get(spec.Target)))
            .Where(row=>row.Value is not null).ToDictionary(row=>row.Node!,row=>row.Value!.Value.GetString()!,StringComparer.Ordinal);
        if(edits.Count==0)return graph;
        var copy=graph.DeepClone().AsObject();
        foreach(var entry in BlueprintTree.Nodes(copy))if(edits.TryGetValue(entry.Key,out var icon))
        {if(icon.Length==0)entry.Node.Remove("icon");else entry.Node["icon"]=icon;}
        return copy;
    }
    bool Available(Spec spec)=>spec.SchemaField is not null?FieldActive(spec):spec.FunctionLabel?
        labelSignatures.TryGetValue(spec.Target.ObjectId,out var signature)&&(spec.Argument is { } argument?
            labelRoutes[spec.Target.ObjectId].GetValueOrDefault(argument)==spec.Target:signature.Return!="void"):
        spec.Function is null||contracts?.IsModule(spec.Target.ObjectId)!=true||
        contracts.DirectRequirement(spec.Target.ObjectId,spec.Function) is { } req&&Signature(req).ToJsonString()==spec.Contract;
    public bool Target(RevisionTarget target)=>specs.ContainsKey(target);
    public bool CanEdit(RevisionTarget target)=>specs.TryGetValue(target,out var spec)&&spec.Writable&&Available(spec);
    public bool Valid(RevisionTarget target,JsonElement value)=>CanEdit(target)&&
        (specs[target].ModPolicy?value.ValueKind is JsonValueKind.True or JsonValueKind.False:
        value.ValueKind==JsonValueKind.String&&(IsNounLink(target)?
        language?.LanguageKind(target.ObjectId)=="Noun"&&value.GetString() is {} link&&(link.Length==0||link!=target.ObjectId&&LinkableElement(link)):
        CaptionTarget(target)?CueShape(value.GetString()!):target.FieldId==Display?ValidDisplay(target,value.GetString()!):PartsKey(target)?ReadParts(target,value.GetString()!,out _):IsStyle(target)?StyleValue(value.GetString()!,out _):target.FieldId==ConceptLabels?TryReferences(value.GetString()!,out _):specs[target].FunctionLabel?LabelText(value.GetString()!):ValidIcon(value.GetString()!)));
    public Spec[] Fields(string id)=>byOwner.GetValueOrDefault(id)?.Where(Available).ToArray()??[];
    public RevisionValue Value(RevisionTarget target,RevisionJournal journal)=>journal.Contains(target)?journal.Get(target):
        new(0,specs[target].ModPolicy?JsonSerializer.SerializeToElement(specs[target].Initial=="true"):JsonSerializer.SerializeToElement(specs[target].Initial));
    public string? IconOf(string id,RevisionJournal journal)=>Target(new(id,Icon))?Value(new(id,Icon),journal).Value.GetString():null;
    // Captured presentation uses virtual version zero until its first
    // explicit Save. A Worker removal may bind precisely those admitted
    // descendant icon targets without manufacturing a journal change.
    // Unknown virtual fields and other structural operations remain refused.
    public bool WorkerVirtualCompoundDependency(RevisionTarget group,RevisionWorkerDependency dependency)=>
        dependency.Version==0&&dependency.Target.ObjectId==group.ObjectId&&dependency.Target!=group&&
        graphIndex?.FindScope(group.ObjectId) is {Compound:not null} scope&&scope.ViewTarget==group&&
        specs.TryGetValue(dependency.Target,out var spec)&&spec.Writable&&spec.Node is not null&&
        Affected(group).Contains(dependency.Target);
    public bool WorkerVirtualCompoundDependency(RevisionCommit commit,RevisionWorkerDependency dependency)=>
        commit.Changes is [var change]&&change.Value.ValueKind==JsonValueKind.False&&WorkerVirtualCompoundDependency(change.Target,dependency);
    public IEnumerable<RevisionTarget> Affected(RevisionTarget target)
    {
        var fields=Fields(target.ObjectId).Where(spec=>spec.Writable);
        if(target.FieldId==SemanticDeclarationCreation.Presence)return fields.Select(spec=>spec.Target);
        if(schemaObjects?.MarkerName(target) is { } schemaKey&&schemaObjects.IsField(schemaKey))
        {
            string id=schemaObjects.SchemaFor(schemaKey);
            var parts=schemaKey.Split(':');
            var names=schemaObjects.IsRename(schemaKey)?new[]{parts[2],parts[^1]}:new[]{parts[^1]};
            return AllFields(id).Where(spec=>spec.SchemaField is { } name&&names.Contains(name,StringComparer.Ordinal)&&spec.Writable).Select(spec=>spec.Target);
        }
        if(target.FieldId==ContractAuthoring.Fields)return fields.Where(spec=>spec.SchemaField is not null).Select(spec=>spec.Target);
        if(target.FieldId is FunctionCreation.ContractEdit or FunctionCreation.ContractReorder)
            return fields.Where(spec=>spec.FunctionLabel).Select(spec=>spec.Target);
        if(target.FieldId.StartsWith(ContractAuthoring.MemberPrefix,StringComparison.Ordinal))
            return fields.Where(spec=>spec.Function==target.FieldId[ContractAuthoring.MemberPrefix.Length..]).Select(spec=>spec.Target);
        if(target.FieldId is ContractAuthoring.Requirements or ContractAuthoring.Parent or ContractAuthoring.Includes)
            return fields.Where(spec=>spec.Function is not null).Select(spec=>spec.Target);
        if(graphIndex?.FindScope(target.ObjectId) is not { } scope)return [];
        string? node=target.FieldId.StartsWith("cell:presence:",StringComparison.Ordinal)?target.FieldId["cell:presence:".Length..]:
            scope.Compound is not null&&target==scope.ViewTarget?scope.ViewTarget.FieldId:null;
        if(node is not null)return fields.Where(spec=>spec.Node is { } key&&(key==node||key.StartsWith(node+"/",StringComparison.Ordinal))).Select(spec=>spec.Target);
        if(graphIndex.IsRelocation(target)||scope.Routes?.IsTransfer(target)==true||target.FieldId=="$serial-group"||graphIndex.TargetGraphs.Lifecycle(target))
            return fields.Where(spec=>spec.Node is not null).Select(spec=>spec.Target);
        return [];
    }
    string? DisplayBlocker(RevisionChange edit,Func<RevisionTarget,RevisionValue?> get,(string Id,string Kind)? staged=null)
    {
        if(!(staged==null?Valid(edit.Target,edit.Value):JournalLabel(edit.Target,edit.Value)&&TryReferences(edit.Value.GetString()!,out _,staged))||!GraphAvailable(specs[edit.Target],get))
            return "Native presentation target is not active or the icon is invalid";
        var spec=specs[edit.Target];
        if((get(edit.Target) is { } current?spec.Read(current.Value):spec.Initial)==spec.Read(edit.Value))return "No net metadata change";
        if(spec.FunctionLabel)
        {
            try
            {
                var native=LabelElement(spec.Target.ObjectId,labelSignatures[spec.Target.ObjectId]);
                FunctionArgumentNames.Set(native,ArgumentNames(native.Id,get,edit));
                var returns=new RevisionTarget(native.Id,ReturnLabel);
                FunctionReturnName.Set(native,spec.IsReturnLabel?edit.Value.GetString()!:
                    get(returns)?.Value.GetString()??specs[returns].Initial);
                long labelBudget=spec.Dynamic?262144:sourceSizes.GetValueOrDefault(spec.Path);
                foreach(var (key,metadata) in native.Values)
                    labelBudget+=JsonSerializer.SerializeToUtf8Bytes(metadata.Value.GetString()).Length+key.Length+128;
                if(get(new(native.Id,Icon))?.Value.GetString() is {Length:>0} icon)
                    labelBudget+=JsonSerializer.SerializeToUtf8Bytes(icon).Length+256;
                return labelBudget>1048576?"Native presentation source budget exceeded; draft retained":null;
            }
            catch(ArgumentException){return "Native pin display names must be distinct on each input/output side";}
        }
        // Bound the final native read unit conservatively using the
        // admitted file's byte count and the per-owner presentation index.
        if(spec.Node is not null&&graphIndex?.FindScope(spec.Target.ObjectId)?.Insertion is { } insertion)
        {
            var candidate=ProjectGraph(spec.Target.ObjectId,insertion.PresentationGraph(get),
                key=>key==edit.Target?new RevisionValue(edit.BaseVersion+1,edit.Value):get(key));
            return System.Text.Encoding.UTF8.GetByteCount(candidate.ToJsonString())>1048576?
                "Native presentation graph budget exceeded; draft retained":null;
        }
        long size=spec.Dynamic?262144:sourceSizes.GetValueOrDefault(spec.Path);
        foreach(var item in Fields(spec.Target.ObjectId).Where(item=>item.Path==spec.Path))
        {
            string? value=item.Target==edit.Target?item.Read(edit.Value):get(item.Target) is { } stored?item.Read(stored.Value):null;
            if(value is not {Length:>0})continue;
            string literal=item.Function is null?value:PinText(item,value);
            size+=JsonSerializer.SerializeToUtf8Bytes(literal).Length+item.Key.Length+128;
        }
        return size>1048576?"Native presentation source budget exceeded; draft retained":null;
    }
    (string Old,string New)? ProvenLabelRename(IReadOnlyList<RevisionChange> changes,string id,FunctionSignature next)
    {
        // Only the existing connected contract planner has a validated
        // exact positional native-body and call-site rename. Its full
        // receipt is independently replay-validated by BlueprintScopeIndex.
        if(!labelOwners.TryGetValue(id,out var declaration)||!declaration.Writable||
            changes.Count<2||changes[0].Target!=new RevisionTarget(id,FunctionCreation.ContractReorder)||
            !labelSignatures.TryGetValue(id,out var old)||!FunctionCreation.MigrationShape(old,next,out var rename))return null;
        return rename;
    }
    public string? Blocker(IReadOnlyList<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> get)
    {
        if(CueBlocker(changes,get) is {} issue)return issue;
        if(language!=null&&changes.Any(c=>LanguageTarget(c.Target))){
            bool styled=changes.Any(c=>LanguageMetadata(c.Target));
            var blocker=StyleBlocker(changes,get,styled);
            if(styled||blocker!=null)return blocker;
        }
        if(changes.Count==1&&changes[0] is var label&&label.Target.FieldId==ConceptLabels&&objectUses.ContainsKey(label.Target.ObjectId)){
            if(DisplayBlocker(label,get) is {} conceptIssue)return conceptIssue;
            RevisionValue? CandidateLabel(RevisionTarget t)=>t==label.Target?new(label.BaseVersion+1,label.Value):get(t);
            return PartsBlocker(changes,CandidateLabel)??DisplayLinks(changes,CandidateLabel);
        }
        if(changes.Any(change=>Target(change.Target)))
            return changes.Count!=1?"A native presentation edit must be one exact metadata target":DisplayBlocker(changes[0],get);
        if(displayUses.Count>0&&changes.Any(c=>c.Target.FieldId is "Name" or "Text"&&displayUses.ContainsKey(c.Target.ObjectId))){
            var edits=changes.ToDictionary(c=>c.Target);
            if(DisplayLinks(changes,t=>edits.TryGetValue(t,out var c)?new RevisionValue(c.BaseVersion+1,c.Value):get(t)) is {} problem)return problem;
        }
        if(SchemaIconBlocker(changes) is { } schemaBlocker)return schemaBlocker;
        // A signature edit may retain exactly named aliases (including
        // a reorder). Do not fabricate a new identity when a labeled
        // native argument disappears, or silently drop malformed metadata.
        foreach(var change in changes.Where(change=>change.Target.FieldId=="$contract"&&change.Value.ValueKind==JsonValueKind.String))
        {
            string id=change.Target.ObjectId;
            if(invalidLabelOwners.Contains(id))return "Preserved malformed native pin metadata prevents automatic contract rewriting";
            if(!labelSignatures.ContainsKey(id))continue;
            var next=FunctionCreation.ParseSignature(id,change.Value.GetString()!);
            if(next is null)return "Native pin display contract cannot be proven";
            try
            {
                var names=ArgumentNames(id,get);
                if(ProvenLabelRename(changes,id,next) is { } rename&&labelRoutes[id].TryGetValue(rename.Old,out var oldTarget)&&explicitLabels.Contains(oldTarget))
                {
                    string alias=get(oldTarget)?.Value.GetString()??specs[oldTarget].Initial;
                    names.Remove(rename.Old);if(alias!=rename.New)names[rename.New]=alias;
                }
                FunctionArgumentNames.Set(LabelElement(id,next),names);
            }
            catch(ArgumentException){return "Clear an incompatible or removed argument display name before changing its native contract";}
        }
        foreach(var change in changes.Where(change=>change.Target.FieldId.StartsWith(ContractAuthoring.MemberPrefix,StringComparison.Ordinal)&&change.Value.ValueKind==JsonValueKind.False))
            if(Fields(change.Target.ObjectId).Any(spec=>spec.Function==change.Target.FieldId[ContractAuthoring.MemberPrefix.Length..]&&
                get(spec.Target)?.Value.GetString() is {Length:>0}))return "Clear the confirmed direct module pin icon before removing its exact requirement";
        return null;
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        InlineFrame(commit)?ValidateInline(commit,state):
        (!commit.Changes.Any(change=>Target(change.Target))||commit.WorkerOrigin is null||ReviewedLanguage(commit))&&Blocker(commit.Changes,key=>state.GetValueOrDefault(key)) is null;
    public Edit[] Edits(RevisionJournal journal,ISet<string> deleted,bool runtime)
    {
        RevisionValue? Get(RevisionTarget target)=>journal.Contains(target)?journal.Get(target):null;
        var edits=specs.Values.Where(spec=>!spec.FunctionLabel&&spec.SchemaField is null&&spec.Writable&&spec.Node is null&&!deleted.Contains(spec.Target.ObjectId)&&Available(spec)&&journal.Contains(spec.Target))
            .Select(spec=>new Edit(spec,spec.Read(journal.Get(spec.Target).Value))).ToList();
        if(runtime)foreach(var id in activeCaptionOwners.Where(k=>!deleted.Contains(k))){
            var spec=specs[new(id,CueField)];
            edits.RemoveAll(e=>e.Spec==spec);
            edits.Add(new(spec,ResolveCuePlan(id,Get(spec.Target)!.Value.GetString()!,Get,true)));
        }
        if(runtime)foreach(var spec in surfaces.Where(s=>BoundSurface(s.Target)&&!deleted.Contains(s.Target.ObjectId))){
            var raw=Get(spec.Target)?.Value.GetString()??spec.Initial;
            if(raw.Length==0)continue;
            edits.RemoveAll(e=>e.Spec==spec);
            edits.Add(new(spec,RenderDisplay(spec,raw,Get)));
        }
        foreach(var (id,signature) in labelSignatures)
        {
            if(deleted.Contains(id))continue;
            var fields=AllFields(id).Where(spec=>spec.FunctionLabel&&spec.Writable).ToArray();
            if(fields.FirstOrDefault(spec=>spec.Argument is not null&&(journal.Contains(spec.Target)||changedLabelContracts.Contains(id))) is { } argument)
            {
                // One native JSON string metadata map, assembled only at
                // explicit Build from the independently confirmed labels.
                var element=LabelElement(id,signature);
                FunctionArgumentNames.Set(element,ArgumentNames(id,Get));
                edits.Add(new(argument with{SignatureText=signature.Format()},FunctionArgumentNames.Read(element).ToJsonString()));
            }
            if(fields.FirstOrDefault(spec=>spec.IsReturnLabel&&journal.Contains(spec.Target)) is { } returns)
                edits.Add(new(returns with{SignatureText=signature.Format()},journal.Get(returns.Target).Value.GetString()!));
        }
        edits.AddRange(SchemaIconEdits(journal,deleted));
        return edits.ToArray();
    }
    static string? Literal(Edit edit)=>edit.Spec.Argument is not null?edit.Value=="{}"?null:edit.Value:
        edit.Spec.IsReturnLabel?edit.Value==FunctionReturnName.Default?null:edit.Value:
        edit.Value.Length==0?null:edit.Spec.Function is null?edit.Value:PinText(edit.Spec,edit.Value);

    public static void VerifyMaterialized(Registry registry,Edit[] edits)
    {
        foreach(var edit in edits)
        {
            var spec=edit.Spec;var declaration=registry.Get(spec.Target.ObjectId,spec.Kind);
            string? expected=Literal(edit);
            VerifySchemaField(declaration,spec,expected);
            if(expected is null?declaration.Values.ContainsKey(spec.Key):
                !declaration.Values.TryGetValue(spec.Key,out var actual)||actual.Origin!=declaration.Id||
                spec.Read(actual.Value)!=expected)
                throw new InvalidDataException("Reconstructed exact native presentation differs");
            if(spec.FunctionLabel&&declaration.Signature?.Format()!=spec.SignatureText)
                throw new InvalidDataException("Reconstructed exact function label contract differs");
            if(spec.Function is { } function&&(!declaration.Requires.TryGetValue(function,out var req)||req.Origin!=declaration.Id||
                Signature(req.Signature).ToJsonString()!=spec.Contract))throw new InvalidDataException("Reconstructed native presentation contract differs");
        }
    }
    static readonly Regex Tokens=new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*|[{};=]|[^\s]",RegexOptions.CultureInvariant);
    public static void Materialize(string root,string manifestPath,Dictionary<string,byte[]> files,Edit[] edits)
    {
        // Resolve generated owners from the reconstructed registry, not
        // guessed output names. Only explicit Build runs this read.
        var resolver=edits.Any(edit=>edit.Spec.Dynamic)?new LegacyRead(true,manifestPath,rawReader:path=>files[path],memo:new(),memoryInputs:true):null;
        foreach(var edit in edits)
        {
            var spec=edit.Spec;
            string path;
            if(spec.Dynamic)path=resolver!.ElementPath(spec.Target.ObjectId);
            else path=Path.GetFullPath(Path.Combine(root,spec.Path));
            var original=files[path];string text=LegacyRead.Decode(original);
            var before=new Parser(text,path).ParseElement();
            if(before.Id!=spec.Target.ObjectId||before.Kind!=spec.Kind)throw new InvalidDataException("Native presentation owner differs");
            if(spec.FunctionLabel&&before.Signature?.Format()!=spec.SignatureText)
                throw new InvalidDataException("Native presentation function signature differs");
            if(spec.Function is { } function&&(!before.Requires.TryGetValue(function,out var req)||req.Origin!=before.Id||
                Signature(req.Signature).ToJsonString()!=spec.Contract))throw new InvalidDataException("Native pin signature differs");
            string? next=Literal(edit);
            VerifySchemaField(before,spec,next);
            string Encode(string value)=>!spec.ModPolicy?JsonSerializer.Serialize(value):
                value is "true" or "false"?value:throw new InvalidDataException("Boolean object policy required");
            if(before.Values.TryGetValue(spec.Key,out var old))
            {
                var tokens=Tokens.Matches(text).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).ToArray();
                int index=Array.FindIndex(tokens,token=>token.Index==LegacyScalarEdit.Offset(text,old.Loc));
                if(index<0||index+4>=tokens.Length||tokens[index].Value!="value"||tokens[index+1].Value!=spec.Key||tokens[index+2].Value!="="||
                    tokens[index+4].Value!=";"||spec.Read(JsonSerializer.Deserialize<JsonElement>(tokens[index+3].Value))!=spec.Read(old.Value))
                    throw new InvalidDataException("Exact native presentation literal not proven");
                if(next is null)for(int i=index+4;i>=index;i--)text=text.Remove(tokens[i].Index,tokens[i].Length);
                else text=text[..tokens[index+3].Index]+Encode(next)+text[(tokens[index+3].Index+tokens[index+3].Length)..];
            }
            else if(next is not null)text=LegacyDirectDataEdit.InsertStatement(text,$"value {spec.Key} = {Encode(next)};");
            var after=new Parser(text,path).ParseElement();
            if(after.Id!=before.Id||after.Kind!=before.Kind||(after.Values.TryGetValue(spec.Key,out var written)?spec.Read(written.Value):null)!=next)throw new InvalidDataException("Native presentation reconstruction differs");
            byte[] bytes=LegacyRead.Encode(text,LegacyRead.HasBom(original));if(bytes.Length>1048576)throw new InvalidDataException("Presentation source exceeds native read budget");
            File.WriteAllBytes(path,bytes);files[path]=bytes;
        }
    }
}
