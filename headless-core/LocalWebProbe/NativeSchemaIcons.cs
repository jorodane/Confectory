using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// The native field declaration is the single owner of its presentation.
// A rename changes the native metadata key, not the underlying draft or
// confirmed presentation identity; explicit removal archives that identity.
internal sealed partial class NativePresentation
{
    public const string SchemaFieldPrefix="$field-icon:";
    public sealed record SchemaIcon(string Target,string Icon,bool CanWrite);
    readonly Dictionary<string,Dictionary<string,RevisionTarget>> activeFieldIcons=new(StringComparer.Ordinal);
    readonly Dictionary<(string Id,string Field),RevisionTarget> retiredFieldIcons=new();
    readonly Dictionary<(string Id,string Key),Spec> capturedFieldLiterals=new();
    readonly HashSet<(string Id,string Field)> malformedFieldIcons=[];
    readonly Dictionary<string,Spec> schemaOwners=new(StringComparer.Ordinal);
    readonly HashSet<string> changedSchemaIcons=new(StringComparer.Ordinal);
    ObjectCreationSpec? schemaObjects;
    public IEnumerable<string> ChangedSchemaIcons=>changedSchemaIcons;
    public bool IsDisplayReceipt(RevisionCommit commit)=>commit.Changes is [var change]&&Target(change.Target);
    internal static bool OnlyFieldIconMetadata(Element element)=>element.Kind=="schema"&&
        element.Values.All(row=>row.Key.StartsWith("editorFieldIcon_",StringComparison.Ordinal)&&
            element.Fields.TryGetValue(row.Key["editorFieldIcon_".Length..],out var field)&&field.Origin==element.Id&&
            row.Value.Origin==element.Id&&row.Value.Value.ValueKind==JsonValueKind.String&&ValidIcon(row.Value.Value.GetString()!));
    static string Shape(SchemaField field)=>field.Cardinality+"|"+field.Kind+"|"+field.Type;
    static SchemaField NativeField(string id,string type)=>new(CreatedValue.Cardinality(type),CreatedValue.Kind(type),CreatedValue.NativeType(type),id,new());
    void CaptureSchema(Element schema,string path,bool writable)
    {
        schemaOwners[schema.Id]=new(new(schema.Id,Icon),path,"schema","editorIcon","","",writable);
        var active=new Dictionary<string,RevisionTarget>(StringComparer.Ordinal);activeFieldIcons.Add(schema.Id,active);
        foreach(var (name,field) in schema.Fields.Where(row=>row.Value.Origin==schema.Id))
        {
            string key="editorFieldIcon_"+name;string? value=Text(schema,key);
            if(schema.Values.ContainsKey(key)&&(value is null||!ValidIcon(value)))
            {malformedFieldIcons.Add((schema.Id,name));continue;}
            var spec=new Spec(new(schema.Id,SchemaFieldPrefix+name),path,"schema",key,value??"","속성 아이콘 · "+name,writable,SchemaField:name,FieldContract:Shape(field));
            Add(spec);active.Add(name,spec.Target);
            if(schema.Values.ContainsKey(key))capturedFieldLiterals.Add((schema.Id,key),spec);
        }
    }
    bool FieldActive(Spec spec)=>spec.SchemaField is { } name&&activeFieldIcons.TryGetValue(spec.Target.ObjectId,out var active)&&active.GetValueOrDefault(name)==spec.Target;
    public Dictionary<string,SchemaIcon>? SchemaIconsOf(string id,RevisionJournal journal,bool writable)
    {
        if(!activeFieldIcons.TryGetValue(id,out var active))return null;
        return active.ToDictionary(row=>row.Key,row=>new SchemaIcon(row.Value.FieldId,Value(row.Value,journal).Value.GetString()!,writable&&CanEdit(row.Value)),StringComparer.Ordinal);
    }
    void ReplaceField(RevisionTarget target,string name,SchemaField shape)
    {
        var before=specs[target];
        var next=before with{SchemaField=name,Key="editorFieldIcon_"+name,Label="속성 아이콘 · "+name,FieldContract=Shape(shape)};
        specs[target]=next;var list=byOwner[target.ObjectId];list[list.IndexOf(before)]=next;
    }
    void UpdateSchema(string id,IReadOnlyDictionary<string,SchemaField> fields,long revision,string? from=null,string? to=null,string? restore=null)
    {
        if(!schemaOwners.TryGetValue(id,out var owner))
        {
            if(!specs.TryGetValue(new(id,Icon),out owner)||owner.Kind!="schema"||!owner.Dynamic)return;
            schemaOwners[id]=owner;
        }
        if(!owner.Writable)return;
        if(!activeFieldIcons.TryGetValue(id,out var active))activeFieldIcons.Add(id,active=new(StringComparer.Ordinal));
        if(from is not null&&to is not null&&active.Remove(from,out var moved)&&fields.TryGetValue(to,out var next))
        {active.Add(to,moved);ReplaceField(moved,to,next);}
        foreach(string removed in active.Keys.Where(name=>!fields.ContainsKey(name)).ToArray())
        {retiredFieldIcons[(id,removed)]=active[removed];active.Remove(removed);}
        foreach(var (name,field) in fields.Where(row=>row.Value.Origin==id))
        {
            if(malformedFieldIcons.Contains((id,name)))continue;
            if(active.TryGetValue(name,out var existing)){ReplaceField(existing,name,field);continue;}
            if(name==restore&&retiredFieldIcons.Remove((id,name),out var restored))
            {active.Add(name,restored);ReplaceField(restored,name,field);added.Add(restored);continue;}
            var target=new RevisionTarget(id,SchemaFieldPrefix+name);
            if(specs.ContainsKey(target))target=new(id,SchemaFieldPrefix+name+"@"+revision);
            Add(new(target,owner.Path,"schema","editorFieldIcon_"+name,"","속성 아이콘 · "+name,true,
                Dynamic:owner.Dynamic,SchemaField:name,FieldContract:Shape(field)));
            active.Add(name,target);
        }
        changedSchemaIcons.Add(id);
    }
    void ObserveSchemaIcons(RevisionCommit commit)
    {
        if(schemaObjects?.PresentationSchema(commit.Changes) is { } edit)
            UpdateSchema(edit.Id,edit.Fields.ToDictionary(row=>row.Key,row=>NativeField(edit.Id,row.Value),StringComparer.Ordinal),commit.Revision,edit.From,edit.To,edit.Restore);
        if(contracts is not null)
        {
            foreach(string id in commit.Changes.Where(change=>change.Target.FieldId==ContractAuthoring.Fields||
                change.Target.FieldId=="$declaration"&&change.Value.ValueKind==JsonValueKind.String&&change.Value.GetString()=="contract:schema")
                .Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal))
                if(contracts.DirectInformationFields(id) is { } fields)UpdateSchema(id,fields,commit.Revision);
        }
    }
    string? SchemaIconBlocker(IReadOnlyList<RevisionChange> changes)
    {
        if(malformedFieldIcons.Count==0)return null;
        if(schemaObjects?.PresentationSchema(changes) is { } edit&&malformedFieldIcons.Any(key=>key.Id==edit.Id&&!edit.Fields.ContainsKey(key.Field)))
            return "Preserved malformed field icon prevents unproved native field removal";
        if(changes.Any(change=>change.Target.FieldId==ContractAuthoring.Fields&&malformedFieldIcons.Any(key=>key.Id==change.Target.ObjectId)))
            return "Preserved malformed field icon prevents unproved schema rewrite";
        return null;
    }
    IEnumerable<Edit> SchemaIconEdits(RevisionJournal journal,ISet<string> deleted)
    {
        foreach(var (id,active) in activeFieldIcons)
        {
            if(deleted.Contains(id))continue;
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var target in active.Values)
            {
                var spec=specs[target];if(!spec.Writable)continue;
                keys.Add(spec.Key);
                string confirmed=Value(target,journal).Value.GetString()!;
                string? initial=capturedFieldLiterals.GetValueOrDefault((id,spec.Key))?.Initial;
                if(confirmed!=(initial??"")||initial is not null&&confirmed.Length==0&&journal.Contains(target))yield return new(spec,confirmed);
            }
            // Captured old metadata must not survive removal/rename. On
            // explicit Undo the same archived identity restores its value.
            foreach(var (key,spec) in capturedFieldLiterals.Where(row=>row.Key.Id==id))
                if(spec.Writable&&!keys.Contains(key.Key))yield return new(spec,"");
        }
    }
    static void VerifySchemaField(Element owner,Spec spec,string? value)
    {
        if(spec.SchemaField is not { } name)return;
        if(!owner.Fields.TryGetValue(name,out var field))
        {
            if(value is not null)throw new InvalidDataException("Native icon field is absent");
            return; // exact removal of archived native metadata
        }
        if(field.Origin!=owner.Id||Shape(field)!=spec.FieldContract)
            throw new InvalidDataException("Exact native icon field contract differs");
    }
}
