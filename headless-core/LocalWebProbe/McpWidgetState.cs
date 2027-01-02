using System.Text.Json;
using Confectory.Headless.Core;

// Independently declared, project-owned typed state. Its creation receipt
// is on the game entry, while later edits target only the object's Initial.
// A label is never an identifier, including in the compiled player.
internal sealed partial class FunctionCreation
{
    const string StatePrefix="$widget-state-v1:";
    internal sealed record StateDefinition(string Root,string Id,string Label,string Type,JsonElement Initial);
    internal const int StateLimit=16;
    // Only data with a supported Play ABI can be materialized from a value.
    // A reference needs a live supplier, never a string containing its ID.
    internal static readonly string[] StateTypes=["int","bool","string","int[]","bool[]","string[]"];
    static bool StateInitial(string type,JsonElement value)
    {
        if(!StateTypes.Contains(type))return false;
        if(InitialValue(type,value))return true;
        if(!Confectory.Headless.Legacy.ValueArrayContract.Supports(type))return false;
        try{ContextValueContract.ProjectInput(type).Normalize(value,[],false);return true;}
        catch(InvalidDataException){return false;}
    }
    static string StateText(string expression,string type)=>Confectory.Headless.Legacy.ValueArrayContract.Supports(type)
        ?"global::System.Text.Json.JsonSerializer.Serialize("+expression+")":expression;
    readonly Dictionary<string,StateDefinition> instances=new(StringComparer.Ordinal);
    internal bool GameObject(string id)=>IsGameRoot(id)||WidgetSchemas.GetValueOrDefault(id) is WidgetLayouts.Screen or WidgetLayouts.Button||instances.ContainsKey(id);
    internal string? InstanceLabel(string id)=>instances.GetValueOrDefault(id)?.Label;
    internal bool IsStateMarker(RevisionTarget target)=>target.ObjectId==Anchor&&target.FieldId.StartsWith(StatePrefix,StringComparison.Ordinal);
    internal RevisionTarget StateMarker(StateDefinition d)=>new(d.Root,StatePrefix+d.Id);
    string InstanceId(StateDefinition d)=>Qualified("Widget__State___"+d.Id);
    static string Symbol(StateDefinition d)=>"instance_"+d.Id;

    internal bool CanDeclareState=>installed!=null&&IOSurface&&managed==null&&instances.Count<StateLimit;
    internal object? NewStateSpec()=>managed==null&&instances.Count<StateLimit?new{
        tool="workspace_stage_state",root=Anchor,types=StateTypes,remaining=StateLimit-instances.Count,
        rule="Supply this root, revision, id [A-Z][a-z0-9]{0,31}, display label and typed initial. Read widget.states[].id after approval for connections."}:null;

    internal RevisionChange[]? StatePlan(StateDefinition d,Func<RevisionTarget,bool> contains,Func<RevisionTarget,RevisionValue> get)
    {
        if(managed!=null||d.Root!=Anchor||instances.Count>=StateLimit||
            (installed is {} p?get(EntryBody).Value.GetString()!=WidgetEntry(p):!EmptyPanel(get(EntryBody)))||d.Id is not {Length:>=1 and <=32}||
            !char.IsAsciiLetterUpper(d.Id[0])||!d.Id.Skip(1).All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c))||
            !SafeLabel(d.Label)||string.IsNullOrWhiteSpace(d.Label)||!StateInitial(d.Type,d.Initial))return null;
        string id=InstanceId(d);
        if(GameObject(id)||names.Contains(id)||names.Contains(id[(projectNamespace.Length+2)..]))return null;
        RevisionChange[] changes=[
            new(StateMarker(d),0,JsonSerializer.SerializeToElement(d)),
            new(new(id,"State"),0,JsonSerializer.SerializeToElement(d.Label)),
            new(new(id,"Type"),0,JsonSerializer.SerializeToElement(d.Type)),
            new(new(id,"Initial"),0,d.Initial.Clone())];
        return changes.All(c=>(IsStateMarker(c.Target)||WidgetSlot(c.Target))&&!contains(c.Target))?changes:null;
    }

    bool ValidState(RevisionCommit c,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(c.Changes.Length!=4||(c.WorkerOrigin==null?
            !CanDeclareState||c.Author is not ("owner" or "writerA"):
            c.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}))return false;
        try{
            return c.Changes[0].Value.Deserialize<StateDefinition>() is {} d&&StatePlan(d,state.ContainsKey,t=>state[t]) is {} plan&&
                plan.Zip(c.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.Second.BaseVersion==0&&
                    JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }catch(JsonException){return false;}
    }

    IEnumerable<TargetProjectObject> StateObjects(RevisionJournal journal)
    {
        foreach(var (id,d) in instances)
            yield return new(id,[
                new("State","string",false,journal.Get(new(id,"State")).Value),
                new("Type","string",false,journal.Get(new(id,"Type")).Value),
                new("Initial",d.Type,true,journal.Get(new(id,"Initial")).Value)]);
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal WorkerScalarProposal McpState(FunctionCreation.StateDefinition state,long revision)
    {
        lock(gate){
            if(functions==null||!McpName(state.Id))throw new InvalidOperationException("Exact game state required");
            return CaptureNativeMcp("widget-state",functions.StateMarker(state),JsonSerializer.SerializeToElement(state),revision);
        }
    }
}
