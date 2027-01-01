using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// No object values, local paths or executable text are accepted as a receiver.
// The owner, nominal contract and operation are bound into the creation receipt.
internal sealed partial class TypedDataCatalog
{
    // Match the closure accepted by LegacyWorkspace.InvokeReferences.
    // A registry entry alone is not permission to use the pack.
    internal bool HasObjectFactory
    {
        get
        {
            const string pack="Confectory.ObjectModel";
            if(!registry.Project.Dependencies.TryGetValue(pack,out var use)||
                !registry.Packs.TryGetValue(pack,out var manifest)||manifest.Version!=use.Version)return false;
            bool Exact(string local,string signature)
            {
                var id=pack+"::"+local;
                var fn=registry.Get(id,"function");
                var body=registry.Get(id+"Body","implementation");
                return fn.Signature?.Format(false)==signature&&fn.Provides.GetValueOrDefault(id)?.Id==body.Id&&
                    body.Function==id&&fn.Signature.Matches(body.Signature)&&
                    body.Bodies.TryGetValue("common",out var common)&&common.SourceKind=="csharp";
            }
            try
            {
                return Exact("Create","(string, string[], object[]) -> object")&&
                    Exact("Access","(object, string, string, string, object, bool) -> object");
            }
            catch(BuildError){return false;}
        }
    }
    internal FunctionCreation.Definition? ReferenceDefinition(string owner,string schema,string op,string field,JsonElement value)
    {
        if(!HasObjectFactory||!PairLocked(schema)||DirectSchema(owner) is not {} direct||
            (op=="supply"&&!PairInstance(schema,owner))||!registry.Get(direct,"schema").Fields.TryGetValue(field,out var slot))return null;
        var link=new FunctionCreation.ReferenceLink(owner,direct,schema,field,op);
        string type=InformationReferences.Type(schema);
        if(op=="supply")
        {
            if(slot is not {Kind:"general",Cardinality:"single"}||!Literal(slot.Type,value,out var literal))return null;
            var metadata=RuntimeObjectContracts.Describe(registry,owner);
            var reference=RuntimeObjectContracts.DescribeReference(registry,schema);
            var key=metadata["fields"]!.AsArray().Single(f=>f!["name"]!.ToString()==field)!["id"]!.ToString();
            static string Quote(string text)=>JsonSerializer.Serialize(text);
            string source=$$"""
                var handle=calls.Create.Invoke({{Quote(metadata.ToJsonString())}},new[]{ {{Quote(key)}} },new object[]{ {{literal}} });
                return {{type}}.Bind(handle,{{Quote(reference.ToJsonString())}});
                """;
            return AuthoredSourceTarget.Valid(source)?new(new([],type),source,Reference:link):null;
        }
        if(slot is not {Kind:"reference",Cardinality:"multiple"}||slot.Type!=schema)return null;
        var items=new Parameter(type+"[]","items");
        return op switch{
            "length"=>new(new([items],"int"),"return items.Length;",Reference:link),
            "same"=>new(new([items,new("int","left"),new("int","right")],"bool"),
                "return object.ReferenceEquals(items[left].Target,items[right].Target);",Reference:link),
            _=>null
        };
    }
    internal static bool Literal(string type,JsonElement input,out string literal)
    {
        literal="";
        if(type=="int"&&input.ValueKind==JsonValueKind.Number&&input.TryGetInt32(out var i))literal=JsonSerializer.Serialize(i);
        else if(type=="bool"&&input.ValueKind is JsonValueKind.True or JsonValueKind.False)literal=input.GetBoolean()?"true":"false";
        else if(type=="string"&&input.ValueKind==JsonValueKind.String&&input.GetString() is {Length:<=512} text)literal=JsonSerializer.Serialize(text);
        return literal.Length>0;
    }
    internal NativeContextAction.Menu ReferenceMenu(FunctionCreation.ReferenceLink link,Element fn,Element impl)
    {
        var owner=new Parser($"object {link.Owner} {{ value editorContextMenu = true; provide {fn.Id} with {impl.Id}; }}","<reference-owner>").ParseElement();
        var local=new Dictionary<string,Element>(StringComparer.Ordinal){
            [owner.Id]=owner,[fn.Id]=fn,[impl.Id]=impl,[link.Schema]=registry.Get(link.Schema,"schema")};
        return NativeContextAction.Discover(registry.Project,local,id=>local[id]);
    }
}

internal sealed partial class FunctionCreation
{
    public sealed record ReferenceLink(string Owner,string Direct,string Schema,string Field,string Operation,ReadPort? Port=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        RunSlot[]? Slots=null);
    TypedDataCatalog? referenceTypes;
    readonly Dictionary<string,Definition> references=new(StringComparer.Ordinal);
    internal Definition? Reference(string function)=>references.GetValueOrDefault(function);
    internal Definition? ReadReference(JsonElement request)
    {
        if(request.ValueKind==JsonValueKind.Object&&StringAt(request,"operation")=="list")return ProjectList(request);
        if(request.ValueKind==JsonValueKind.Object&&StringAt(request,"operation") is "read" or "method")return ProjectRead(request);
        if(Shape(request,"operation","owner","schema","lifetime","values")&&StringAt(request,"operation")=="supply"&&
           StringAt(request,"lifetime")=="run"&&StringAt(request,"owner") is {} owner&&StringAt(request,"schema") is {} schema)
            return RunSupplier(owner,schema,request.GetProperty("values"));
        if(!Shape(request,"owner","schema","operation","field","initial")&&!Shape(request,"owner","schema","operation","field"))return null;
        if(request.EnumerateObject().Any(p=>p.Name!="initial"&&p.Value.ValueKind!=JsonValueKind.String))return null;
        string Get(string key)=>request.GetProperty(key).GetString()!;
        if((Get("operation")=="supply")!=request.TryGetProperty("initial",out var initial))return null;
        return referenceTypes?.ReferenceDefinition(Get("owner"),Get("schema"),Get("operation"),Get("field"),initial);
    }
    internal void PublishReference(string name,NativeContextAction.Menu menu)
    {
        if(Reference(Qualified(name)) is not {Reference:{} link} def)return;
        var fn=new Parser(FeatureSource(name,def.Signature),"<reference-function>").ParseElement();
        var impl=new Parser(ImplementationSource(name,def),"<reference-implementation>").ParseElement();
        var slice=referenceTypes!.ReferenceMenu(link,fn,impl);
        menu.Scoped[link.Owner]=[..menu.Scoped.GetValueOrDefault(link.Owner)??[],..slice.Scoped[link.Owner]];
        if(slice.Suppliers.TryGetValue(link.Owner,out var suppliers))
            menu.Suppliers[link.Owner]=[..menu.Suppliers.GetValueOrDefault(link.Owner)??[],..suppliers];
        menu.BodyTargets[impl.Id]=slice.BodyTargets[impl.Id];
    }
    static void AttachReference(string manifest,Dictionary<string,byte[]> files,ReferenceLink link,string fn,string impl)
    {
        var path=Path.Combine(Path.GetDirectoryName(manifest)!,ObjectCreationSpec.FileName(link.Owner.Split("::").Last()));
        var bytes=files[path];
        string source=LegacyRead.Decode(bytes);
        var owner=new Parser(source,path).ParseElement();
        if(owner.Id!=link.Owner||owner.Kind!="object"||owner.Uses is not [{Kind:"schema"} use]||use.Id!=link.Direct||owner.Provides.ContainsKey(fn))
            throw new InvalidDataException("Reference ownership changed");
        if(!owner.Values.ContainsKey("editorContextMenu"))source=LegacyDirectDataEdit.InsertStatement(source,"value editorContextMenu = true;");
        source=LegacyDirectDataEdit.InsertStatement(source,$"provide {fn} with {impl};");
        var confirmed=new Parser(source,path).ParseElement();
        if(confirmed.Values["editorContextMenu"].Value.ValueKind!=JsonValueKind.True||confirmed.Provides[fn].Id!=impl)
            throw new InvalidDataException("Reference provider changed");
        File.WriteAllBytes(path,files[path]=LegacyRead.Encode(source,LegacyRead.HasBom(bytes)));
    }
}

internal sealed partial class TargetCollaborationProbe
{
    bool CanDeclareReference(Role role)=>functions is {SupportsBlueprint:true} f&&
        (f.WidgetRoot==null?IndependentDeclaration(role):WidgetOwner(role)&&f.GameWidgets==Widgets&&
            f.BindingSpec(journal,t=>McpTargetVisible(role,t),true)!=null);

    object? ReferenceAuthoring(Role role,string id,bool readOnly)
    {
        if(readOnly||typedData?.DirectSchema(id) is not {} direct||!ActiveEntry(role,id)||!ActiveEntry(role,direct)||
            !CanDeclareReference(role)||!typedData.HasObjectFactory||creation?.McpReusable(direct,journal) is not {} model)return null;
        var targets=CurrentHomeTargets().Where(ValueArrayContract.Target).ToArray();
        var fields=model.Fields.Where(p=>(p.Value is "int" or "string" or "bool")&&typedData.PairLocked(direct)&&typedData.PairInstance(direct,id)&&McpTargetVisible(role,new(id,p.Key)))
            .Select(p=>new{field=p.Key,type=p.Value}).ToArray();
        var lists=model.Fields.Keys.Where(key=>VisibleList(role,new(id,key))&&typedData.PairLocked(ListSchema(new(id,key))))
            .Select(key=>new{field=key,schema=ListSchema(new(id,key))}).ToArray();
        bool Visible(RevisionTarget t)=>McpTargetVisible(role,t);
        var initializers=new List<object>();
        if(typedData.RunOwner(id,direct))
            foreach(var (field,type) in model.Fields.Where(p=>Visible(new(id,p.Key))))
            {
                if(type is "int" or "string" or "bool"||ValueArrayContract.Supports(type)){initializers.Add(new{field,type});continue;}
                if(!CreatedValue.TryNominal(type,out var slot)||slot.Kind!="reference"||!ActiveEntry(role,slot.Id))continue;
                var suppliers=functions!.RunChoices(slot.Id,Visible).ToArray();
                if(suppliers.Length>0)initializers.Add(new{field,type=slot.Id,many=slot.Cardinality=="multiple",suppliers});
            }
        if(targets.Length==0||fields.Length+lists.Length+initializers.Count==0)return null;
        var receivers=functions!.ReadPorts(id,t=>McpTargetVisible(role,t)).ToArray();
        return new{receivers,initializers,revision=journal.Revision,
            collections=functions.ListOffers(id,Visible,t=>MayWrite(new Session("",role),t)),
            listUsage="Use a JSON array for primitive arrays. For resizable references explicitly use {items:[{supplier:id},...],sources:[{supplier:id},...]} instead of a fixed array. Sources supplement initial items. Choose 1..128 distinct run suppliers in all. Copy collections[].reference as offered. Zero-based index selects a current item, source selects a fixed supplier from the offered pool. get returns fallback and valid=false out of range. For replace with a nonempty member, index and value update just that live field, preserving the reference. An empty member replaces the slot. Mutations return current length or -1 without writing (invalid index/source or limit 128).",
            lifetime="For shared state use reference={operation:'supply',owner,schema,lifetime:'run',values:{fieldName:value,...}}. Select one or more initializers. Use a scalar literal, {supplier:id}, or an ordered array of 0..128 such suppliers from the field's choices. Declaration locks the schema. Same binding shares one instance until exit. For read/method use this root owner/schema and copy receiver field, supplier, fieldHash, version and route (when offered).",
            placed=functions.Readers(t=>McpTargetVisible(role,t),id),
            placement="Only on this exact owner. Use placed[].id, signature and typed pins for synchronous composition. Read/write operate on live instances only. A declaration does not execute it. No inferred provider from containment, inheritance or a data reference.",
            methods=functions.MethodChoices(receivers,t=>McpTargetVisible(role,t),t=>MayWrite(new Session("",role),t)),
            dispatch="Use the same receiver keys as read, operation:'method', plus method:{function,signature,input,write}. Copy an offered method including packVersion and binding for approved synchronous pack providers. write is $none for read-only or an explicit $return or named output. The selected input reads the live property on each invocation. A flat array is a fresh snapshot. Only a matching array return can replace that field. Order and duplicates are retained. For indexed writes use collections. Synchronous project cell bodies must not capture another receiver. Other parameters are ordinary cell pins. The written output is read back on that same instance. Never edits saved data. Use only the exact offered schema, field and route.",
            projection="For an approved receiver use reference={operation:'read',owner,schema,field,supplier,fieldHash,version}. For run suppliers also copy route exactly. Read-only scalar or flat array snapshot, no state write. Use widget.readers in linear calls after review.",tool="workspace_stage_function",site=functions!.Anchor,owner=id,schema=direct,targets,fields,lists,pack="Confectory.ObjectModel",
            reference="Use current revision and new name. reference={owner,schema,field,operation,initial}. supply: one explicit field literal, fresh instance, no saved values copied. For lists use element schema and omit initial: length(items) or same(items,left,right) by zero-based identity. Register separately via workspace_changes referenceOwner. No execution."};
    }
    // The same frozen owner, schema, provider, ABI and field-write checks
    // apply at submission. Never accept a supplied implementation or body.
    bool DirectReference(Session author,RevisionTarget target,JsonElement command,long? revision)
    {
        if(!MenuOwner(author.Role)||revision!=journal.Revision||functions?.MarkerName(target) is not {} name||
           !McpName(name)||target!=functions.UnboundMarker(name)||!command.TryGetProperty("reference",out var request)||
           request.ValueKind!=JsonValueKind.Object||!request.TryGetProperty("operation",out var op)||
           op.ValueKind!=JsonValueKind.String||op.GetString() is not ("supply" or "read" or "method" or "list"))return false;
        return NativeEditPlan("reference-function",target,command,author.Role)!=null;
    }
    internal WorkerScalarProposal McpReferenceFunction(string site,string name,JsonElement reference,long revision)
    {
        lock(gate){
            if(functions==null||site!=functions.Anchor||!McpName(name))throw new InvalidOperationException("Invalid project function");
            return CaptureNativeMcp("reference-function",functions.UnboundMarker(name),JsonSerializer.SerializeToElement(new{reference}),revision);
        }
    }
}
