using Confectory.Headless.Legacy;
using System.Text.Json;
using Confectory.Headless.Core;
using Confectory.Core;

internal sealed partial class TypedDataCatalog
{
    internal bool LocalMember(string id)=>PackPaths.Namespace(id)==registry.Project.Namespace;
}

internal sealed partial class TargetCollaborationProbe
{
    // Existing typed-data stores a whole ordered field. Never expose element
    // indices as revision targets, accept envelope metadata or clear inheritance.
    const int CollectionLimit=ValueArrayContract.Limit;
    bool DirectCollection(RevisionTarget t)=>creation?.DirectPair(t.ObjectId)==true&&
        descriptors.TryGetValue(t,out var field)&&ValueArrayContract.Supports(field.Type)&&
        CreatedValue.TryArray(field.Type,journal.Get(t).Value,out _);
    bool StateCollection(RevisionTarget t)=>t.FieldId=="Initial"&&functions?.GameObject(t.ObjectId)==true&&
        ValueArrayContract.Supports(functions.ValueType(t.ObjectId));
    JsonElement? CollectionItems(RevisionTarget t,JsonElement value)=>StateCollection(t)?value:TypedDataCatalog.EffectiveNative(value);
    string? CollectionType(RevisionTarget t)=>StateCollection(t)?functions!.ValueType(t.ObjectId)[..^2]:typedData?.Find(t) is
        {IsDefault:false,RawRoot:false,Contract:{Kind:"general",Cardinality:"multiple",Type:"int" or "string" or "bool"} c}
        &&t.FieldId.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)?c.Type:null;
    bool CanReplaceCollection(RevisionTarget t)
    {
        if(CollectionType(t)==null||!McpMetadataBase(t)||!journal.Contains(t))return false;
        if(StateCollection(t))return true;
        if(typedData!.IsGrouped(t))return false;
        var saved=journal.Get(t).Value;
        return TypedDataCatalog.Local(saved)&&TypedDataCatalog.EffectiveNative(saved) is {ValueKind:JsonValueKind.Array} a&&
            a.GetArrayLength()<=CollectionLimit;
    }
    // Existing whole-field review, without creating/removing any dependency.
    // Never look up an ID from a proposed permutation in the catalog.
    internal static string[]? ReferenceIds(JsonElement values)
    {
        if(values.ValueKind!=JsonValueKind.Array||values.GetArrayLength()>CollectionLimit)return null;
        var ids=new List<string>();
        foreach(var item in values.EnumerateArray())
        {
            if(item.ValueKind!=JsonValueKind.Object||item.EnumerateObject().Count()!=1||
               !item.TryGetProperty("$ref",out var id)||id.ValueKind!=JsonValueKind.String||
               id.GetString() is not {Length:>0} key)return null;
            ids.Add(key);
        }
        return ids.ToArray();
    }

    bool ReferenceOrder(RevisionTarget t,JsonElement? proposed=null)
    {
        if(typedData?.Find(t) is not {IsDefault:false,RawRoot:false,Contract:{Kind:"reference",Cardinality:"multiple"} c}||
           !t.FieldId.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)||typedData.IsGrouped(t)||
           !typedData.LocalMember(t.ObjectId)||!typedData.LocalMember(c.Type)||!McpMetadataBase(t))return false;
        var role=McpRole();
        var saved=journal.Get(t).Value;
        if(!TypedDataCatalog.Local(saved)||TypedDataCatalog.EffectiveNative(saved) is not {} current||
           ReferenceIds(current) is not {Length:>=2} ids||!ActiveEntry(role,c.Type))return false;
        var unique=ids.Distinct(StringComparer.Ordinal).ToArray();
        if(unique.Length<2||unique.Any(id=>!typedData.LocalMember(id)||!ActiveEntry(role,id)||
            Describe(role,id) is not {Kind:"object",Ownership:not "approved-candidate"}||!Applies(role,id,c.Type)))return false;
        if(proposed is null)return true;
        return ReferenceIds(proposed.Value) is {} next&&!ids.SequenceEqual(next,StringComparer.Ordinal)&&
            ids.Order(StringComparer.Ordinal).SequenceEqual(next.Order(StringComparer.Ordinal),StringComparer.Ordinal);
    }
    JsonElement ReorderedReferences(RevisionTarget t,JsonElement items)
    {
        if(!ReferenceOrder(t,items))throw new InvalidOperationException("Only a permutation of the confirmed references is allowed");
        var result=TypedDataCatalog.Envelope(true,JsonSerializer.Serialize(items));
        if(!Valid(t,result))throw new InvalidOperationException("Invalid reference list");
        return result;
    }
    bool McpMetadataBase(RevisionTarget t)
    {
        var role=McpRole();
        return FullRole(role)&&ActiveEntry(role,t.ObjectId)&&McpTargetVisible(role,t)&&
            descriptors[t].Writable&&MayWrite(new Session("",role),t)&&Basis(t).Length==0&&Affected(t).Length==0&&
            creation?.BlockReason(t,journal)==null;
    }
    object? CollectionInfo(RevisionTarget t,bool readOnly,bool read=false)
    {
        object[]? Choices()=>read&&!readOnly&&CanEditMembers(t)?MemberChoices(McpRole(),t,"",localOnly:true).Take(64).ToArray():null;
        if(AuthoredList(t) is {} schema&&VisibleList(McpRole(),t))
            return new{kind="stable-references",choices=Choices(),schema,ordered=true,duplicates=true,local=true,limit=CollectionLimit,
                unit="whole-field",canReplace=false,canEditMembers=!readOnly&&CanEditMembers(t),canReorder=false,
                canInvoke=false,items=read?ListValue(t):null,next="Inspect referenceList with field, version and proposed items. For approved public suppliers use collectionInput with listOwner after Build."};
        if(typedData?.Find(t) is {Contract:{Kind:"reference",Cardinality:"multiple"} contract})
        {
            var value=journal.Get(t).Value;
            bool direct=TypedDataCatalog.Local(value)&&t.FieldId.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)&&
                !typedData.IsPath(t)&&!typedData.IsGrouped(t);
            return new{kind="stable-references",choices=Choices(),unit="whole-field",canReplace=false,canEditMembers=!readOnly&&CanEditMembers(t),canReorder=!readOnly&&ReferenceOrder(t),canInvoke=false,ordered=true,duplicates=true,
                schema=contract.Type,limit=CollectionLimit,local=direct,items=read&&direct?TypedDataCatalog.EffectiveNative(value):null,
                next=direct?"To edit membership inspect referenceList with field, version and proposed items. After Build select the owner and all members. Query workspace_changes with referenceOwner, selection, revision, target. Match exact referenceArray schema, then choose explicit suppliers for $collection.":"An explicit direct field is required."};
        }
        if(CollectionType(t) is not {} elementType)return null;
        var saved=journal.Get(t).Value;
        var items=CollectionItems(t,saved);
        return new{kind="values",elementType,ordered=true,duplicates=true,empty=true,local=StateCollection(t)||TypedDataCatalog.Local(saved),length=items?.GetArrayLength(),
            limit=CollectionLimit,canReplace=!readOnly&&CanReplaceCollection(t),unit="whole-field",items=read?items:null};
    }
    JsonElement CollectionValue(RevisionTarget t,JsonElement items)
    {
        if(!CanReplaceCollection(t)||items.ValueKind!=JsonValueKind.Array||items.GetArrayLength()>CollectionLimit)
            throw new InvalidOperationException("A bounded direct collection is required");
        if(StateCollection(t)){
            if(!Valid(t,items)||JsonElement.DeepEquals(journal.Get(t).Value,items))throw new InvalidOperationException("Changed state array required");
            return items.Clone();
        }
        var type=CollectionType(t)!;
        var shape=ContextValueContract.Shape(type,[]);
        var values=items.EnumerateArray().Select(v=>shape.Normalize(v,[],false)).ToArray();
        var result=TypedDataCatalog.Envelope(true,JsonSerializer.Serialize(values));
        if(!Valid(t,result)||JsonElement.DeepEquals(TypedDataCatalog.EffectiveNative(journal.Get(t).Value)!.Value,items))
            throw new InvalidOperationException("Provide a changed ordered array of the declared type");
        return result;
    }
}
