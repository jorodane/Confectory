using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class TypedDataCatalog
{
    static bool PlainStructureObject(Element e)=>e.Kind=="object"&&e.Parent is null&&e.Modules.Count==0&&e.Provides.Count==0&&
        e.Includes.Count==0&&e.Contains.Count==0&&e.Requires.Count==0&&e.Defaults.Count==0&&e.Imports.Count==0&&e.Bodies.Count==0&&e.Options.Count==0&&
        e.Values.Count==0&&e.Uses is [{Kind:"schema"}];
    bool DirectPrimitive(Element e)
    {
        if(!PlainStructureObject(e))return false;
        var fields=SchemaContracts.Fields(registry,e.Id);
        return fields.Count is >=1 and <=8&&fields.All(row=>row.Value.Kind=="general"&&row.Value.Cardinality=="single"&&
            row.Value.Type is "int" or "long" or "float" or "double" or "bool" or "string"&&e.Data.ContainsKey(row.Key))&&
            fields.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(e.Data.Keys);
    }
    internal Dictionary<string,PrivateOwnerStructure.Owner> PrivateStructureOwners()
    {
        var result=new Dictionary<string,PrivateOwnerStructure.Owner>(StringComparer.Ordinal);
        var local=capturedIds.Select(id=>registry.Get(id)).Where(e=>PackPaths.Namespace(e.Id)==registry.Project.Namespace&&PlainStructureObject(e)&&DirectPrimitive(e)).ToArray();
        var bySchema=local.ToLookup(e=>e.Uses[0].Id,StringComparer.Ordinal);
        foreach(var owner in local.Where(e=>CapturedModuleOwner(e.Id)))
        {
            string schema=owner.Uses[0].Id;var native=registry.Get(schema,"schema");
            if(PackPaths.Namespace(schema)!=registry.Project.Namespace||native.Parent is not null||native.Values.Count!=0)continue;
            var fields=SchemaContracts.Fields(registry,owner.Id).Keys.Order(StringComparer.Ordinal).ToArray();
            var parents=bySchema[schema].Where(e=>e.Id!=owner.Id).Select(e=>e.Id).Order(StringComparer.Ordinal).Take(16).ToArray();
            if(parents.Length!=0)result.Add(owner.Id,new(owner.Id,schema,fields,parents));
        }
        return result;
    }
    internal bool PrivateStructureStillDirect(PrivateOwnerStructure.Owner owner)=>registry.Get(owner.Id) is { } e&&DirectPrimitive(e)&&
        e.Uses[0].Id==owner.Schema&&SchemaContracts.Fields(registry,owner.Id).Keys.Order(StringComparer.Ordinal).SequenceEqual(owner.Fields);
    internal bool PrivateStructureSchemaFree(string id)=>!registry.Elements.ContainsKey(id)&&!registry.Project.Elements.ContainsKey(id[(registry.Project.Namespace.Length+2)..]);
    internal bool PrivateStructureCompatible(PrivateOwnerStructure.Owner owner,string parent,PrivateOwnerStructure.Receipt? prior)
    {
        try
        {
            var selected=registry.Get(parent,"object");
            if(!DirectPrimitive(selected)||selected.Uses[0].Id!=owner.Schema||
                !SchemaContracts.Fields(registry,parent).Keys.Order(StringComparer.Ordinal).SequenceEqual(owner.Fields))return false;
            if(prior is null)return PrivateStructureStillDirect(owner);
            var current=registry.Get(owner.Id,"object");
            return current.Parent==(prior.Active?parent:null)&&current.Modules.Count==(prior.Active?1:0)&&
                (!prior.Active||current.Modules[0].Id==prior.Address.Module)&&
                current.Uses.Any(edge=>edge.Id==owner.Schema);
        }
        catch(Exception e)when(e is BuildError or ArgumentException or InvalidOperationException or KeyNotFoundException){return false;}
    }
    internal Element? PrivateStructureCandidate(PrivateOwnerStructure.Owner owner,PrivateOwnerStructure.Address address,bool active,
        Element schema,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        try
        {
            var e=JsonData.Clone(registry.Get(owner.Id,"object"));
            // All pre-existing values are explicit local overrides. Parent
            // changes may not reinterpret, remove or introduce any of them.
            var effective=SchemaContracts.Fields(registry,address.Parent);
            foreach(string field in owner.Fields)
            {
                if(get(new(owner.Id,field)) is not { } saved||!effective.TryGetValue(field,out var contract)||contract.Kind!="general"||
                    contract.Cardinality!="single")return null;
                var raw=WideNumeric.ForBuild(contract.Type,saved.Value);
                e.Data[field]=SchemaContracts.FromTransport(raw,owner.Id);
            }
            e.Parent=active?address.Parent:null;
            e.Modules=active?[new(address.Module,new(),owner.Id,"module")]:[];
            e.Provides.Clear();
            e.Uses.RemoveAll(edge=>edge.Id==schema.Id);e.Data.Remove(address.Key);
            if(active){e.Uses.Add(new(schema.Id,new(),owner.Id,"schema"));e.Data[address.Key]=SchemaContracts.FromTransport(value,owner.Id);}
            return e;
        }
        catch(Exception error)when(error is BuildError or ArgumentException or InvalidOperationException or KeyNotFoundException or JsonException){return null;}
    }
    // Stage exact native owner, schema and all providers in the existing
    // captured registry. Never mutate the prior objects or retained cache.
    internal bool WithPrivateStructure(Element owner,Element? schema,IEnumerable<Element> providers,Func<bool> proof)
    {
        var previous=registry.Get(owner.Id,"object");var added=new List<Element>();
        try
        {
            if(schema is not null)
            {
                if(registry.Elements.TryGetValue(schema.Id,out var existing))
                {
                    if(!OwnedInformationIdentity.Matches(existing,owner.Id,OwnedInformationIdentity.Read(schema)!.Path)||
                        !existing.Fields.Keys.ToHashSet().SetEquals(schema.Fields.Keys)||
                        existing.Fields.Any(row=>schema.Fields[row.Key].Type!=row.Value.Type||schema.Fields[row.Key].Kind!=row.Value.Kind||
                            schema.Fields[row.Key].Cardinality!=row.Value.Cardinality))return false;
                }
                else{AddSynthetic(schema);added.Add(schema);}
            }
            foreach(var provider in providers)
            {
                if(registry.Elements.ContainsKey(provider.Id))continue;
                AddSynthetic(provider);added.Add(provider);
            }
            registry.Elements[owner.Id]=owner;registry.BeginReadProjection(_=>{});
            return proof();
        }
        catch(Exception e)when(e is BuildError or InvalidDataException or ArgumentException or InvalidOperationException or KeyNotFoundException or JsonException){return false;}
        finally
        {
            registry.Elements[owner.Id]=previous;
            foreach(var e in added.AsEnumerable().Reverse())RemoveSynthetic(e);
            registry.BeginReadProjection(_=>{});
        }
    }
    internal Element? PrivateStructureProvider(string id)=>registry.Elements.GetValueOrDefault(id);
    internal bool ValidatePrivateStructure(Element owner,IReadOnlyDictionary<string,string> expected)
    {
        _=SchemaContracts.Validate(registry,owner.Id);
        foreach(var use in owner.Uses.Where(use=>OwnedInformationIdentity.Read(registry.Get(use.Id,"schema")) is not null))
            _=InformationStructs.Describe(registry,use.Id);
        foreach(string target in targets)
        {
            var planner=new Planner(registry,target);var required=planner.ModulesFor(owner.Id).Required;
            if(expected.Keys.Any(fn=>!required.ContainsKey(fn)))return false;
            foreach(string fn in required.Keys)planner.Bind(owner.Id,fn);
            foreach(var pair in expected)
                if(!planner.Bindings.TryGetValue(new BindingKey(owner.Id,pair.Key),out var actual)||actual.Implementation!=pair.Value)return false;
        }
        return true;
    }
    internal void RegisterPrivateStructure(Element candidate,Element? schema,string schemaId)
    {
        if(schema is not null&&!registry.Elements.ContainsKey(schema.Id))
        {
            AddSynthetic(schema);
            var tag=OwnedInformationIdentity.Read(schema)!;ownedDefinitions.Register(schema.Id,new(tag.Owner,tag.Path,true));
        }
        else if(registry.Elements.TryGetValue(schemaId,out var existing))
        {
            var tag=OwnedInformationIdentity.Read(existing)!;ownedDefinitions.Register(schemaId,new(tag.Owner,tag.Path,schema is not null));
        }
        // Keep the actually confirmed provider registrations on the
        // candidate; declaration observation has already admitted them.
        registry.Elements[candidate.Id]=candidate;registry.BeginReadProjection(_=>{});
    }
    internal bool ValidatePrivateStructureValue(PrivateOwnerStructure.Address address,JsonElement value)
    {
        var owner=JsonData.Clone(registry.Get(address.Owner,"object"));
        owner.Data[address.Key]=SchemaContracts.FromTransport(value,address.Owner);
        return WithPrivateStructure(owner,null,[],()=>{_=SchemaContracts.Validate(registry,owner.Id);return true;});
    }
    internal void RegisterPrivateStructureValue(PrivateOwnerStructure.Address address,JsonElement value)
    {
        registry.Get(address.Owner,"object").Data[address.Key]=SchemaContracts.FromTransport(value,address.Owner);
        registry.BeginReadProjection(_=>{});
    }
}
