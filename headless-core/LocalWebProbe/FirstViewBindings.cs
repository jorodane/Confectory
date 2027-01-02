using Confectory.Headless.Legacy;
using Confectory.Core;
using Confectory.Headless.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class FunctionCreation
{
    // Only the first declaration uses local state names. Once admitted, ordinary
    // Action fields contain stable object IDs and are edited by the usual tools.
    internal sealed record FirstWiring(StateDefinition[] States,JsonElement[] Calls);

    IEnumerable<(string Id,FunctionSignature Signature,PackCall? Provider)> FirstFunctions(Func<RevisionTarget,bool>? visible)
    {
        foreach(var (id,provider) in packCalls.OrderBy(p=>p.Key,StringComparer.Ordinal))
            if(!referenceCalls.ContainsKey(id)&&!virtualTables.ContainsKey(id)&&Dependencies(id,visible)!=null)
                yield return (id,provider.Signature,provider);
        foreach(var (id,fn) in widgetFunctions.OrderBy(p=>p.Key,StringComparer.Ordinal))
            if(Dependencies(id,visible)!=null&&
               fn.Signature.Args.All(a=>Primitive(a.Type)||composed.ContainsKey(id)&&ValueArrayContract.Supports(a.Type)))
                yield return (id,fn.Signature,null);
    }
    object[] FirstContracts(Func<RevisionTarget,bool> visible)=>FirstFunctions(visible).Select(f=>(object)new{
        id=f.Id,signature=f.Signature.Format(),packVersion=f.Provider?.Version,targets=f.Provider?.Targets,
        frame=(f.Provider??frameFunctions.GetValueOrDefault(f.Id))?.Frame,
        inputs=f.Signature.Args.Where(a=>!a.IsOut).Select(a=>new{a.Name,a.Type}),
        outputs=f.Signature.Args.Where(a=>a.IsOut).Select(a=>new{a.Name,a.Type}),result=f.Signature.Return
    }).ToArray();

    // Expose only previously admitted state declarations, never arbitrary
    // object IDs or drafts. Names are local to this one declaration.
    bool StateVisible(string id,Func<RevisionTarget,bool> visible)=>
        visible(new(id,"Initial"))&&visible(new(id,"State"))&&visible(new(id,"Type"));
    object[] FirstStates(Func<RevisionTarget,bool> visible)=>instances
        .Where(row=>!Archived(row.Key)&&StateVisible(row.Key,visible))
        .Select(row=>(object)new{id=row.Key,name=row.Value.Label+" ["+row.Value.Id+"]",type=row.Value.Type}).ToArray();

    internal bool VisibleFirstPanel(Panel p,Func<RevisionTarget,bool> visible)=>
        p.Wiring!=null?instances.Keys.All(id=>Archived(id)||StateVisible(id,visible))&&p.Buttons.All(b=>FirstFunctions(visible).Any(f=>f.Id==b.Function)):
        p.Buttons is [var first]&&FirstActions(visible).Contains((first.Function,first.Input,p.ExistingSignature!));

    RevisionChange[]? FirstPanelPlan(Panel p,FirstWiring wiring,Func<RevisionTarget,bool> contains,RevisionValue entry)
    {
        if(!ProjectWidgetScope||!p.Widget||installed!=null||p.HasState&&p.ExistingSignature==null||
           wiring.Calls==null||wiring.Calls.Length!=p.Buttons.Length||wiring.States==null||
           wiring.States.Length+instances.Count>StateLimit||!ScreenName(p.Screen)||p.HasState&&!ScreenName(p.State))return null;
        var namesUsed=new HashSet<string>(StringComparer.Ordinal){p.Screen};
        var slots=new Dictionary<string,(string Id,string Type,string Symbol)>(StringComparer.Ordinal);
        if(p.HasState){
            if(!namesUsed.Add(p.State))return null;
            slots.Add(p.State,(Root(p),p.Type,p.State));
        }
        foreach(var (id,prior) in instances)
            if(!Archived(id)&&contains(new(id,"Initial")))slots.Add(id,(id,prior.Type,Symbol(prior)));
        List<RevisionChange> stateRows=[];
        foreach(var state in wiring.States){
            if(state==null||!namesUsed.Add(state.Id)||StatePlan(state,contains,_=>entry) is not {} plan)return null;
            // The Panel marker already owns the complete declaration receipt.
            stateRows.AddRange(plan.Skip(1));
            slots.Add(state.Id,(InstanceId(state),state.Type,Symbol(state)));
        }
        string? Variable(string? id,string type)=>slots.Values.FirstOrDefault(s=>s.Id==id&&s.Type==type).Symbol;
        bool Expand(JsonObject? row,string field){
            if(row?[field] is not JsonValue value||!value.TryGetValue<string>(out var name)||!slots.TryGetValue(name,out var slot))return false;
            row[field]=slot.Id;return true;
        }
        var seeds=new List<ScreenButton>();
        for(int i=0;i<p.Buttons.Length;i++){
            var b=p.Buttons[i];var binding=wiring.Calls[i];
            if(!ScreenName(b.Id)||!namesUsed.Add(b.Id)||!SafeLabel(b.Label)||string.IsNullOrWhiteSpace(b.Label)||
               !Keys.Contains(b.Key)||b.Input!=""||b.Expression!=""||b.Literals!=null||
               binding.ValueKind!=JsonValueKind.Object||StringAt(binding,"$ref")!=b.Function||
               !FirstFunctions(null).Any(f=>f.Id==b.Function)||i==0&&StringAt(binding,"signature")!=p.ExistingSignature||
               binding.EnumerateObject().Any(x=>x.Name is not ("$ref" or "signature" or "packVersion" or "arguments" or "outputs" or "result" or "frameContract" or "cancelOnRepeat" or "cancelAfterMilliseconds" or "waitMilliseconds" or "enabledWhen")))return null;
            var call=JsonSerializer.SerializeToNode(binding)!.AsObject();
            if(call.ContainsKey("enabledWhen")&&!Expand(call,"enabledWhen"))return null;
            if(!Expand(call,"result")||call["arguments"] is not JsonArray args)return null;
            foreach(var input in args)
                if(input is not JsonObject arg||arg.ContainsKey("source")&&!Expand(arg,"source"))return null;
            if(call["outputs"] is JsonArray outputs)
                foreach(var pin in outputs)if(!Expand(pin as JsonObject,"state"))return null;
            var action=JsonSerializer.SerializeToElement(call);
            if(ResolveCall(action,variable:Variable)==null)return null;
            seeds.Add(new(b.Id,b.Label,b.Key,null,action));
        }
        var rows=WidgetRows(p,seeds:seeds.ToArray()).Concat(stateRows).ToArray();
        if(rows.Length+1>Confectory.Headless.Core.RevisionJournal.MaxDeclarationRows||rows.Any(c=>!WidgetSlot(c.Target)||contains(c.Target)||names.Contains(c.Target.ObjectId[(projectNamespace.Length+2)..]))||
           rows.Select(c=>c.Target).Distinct().Count()!=rows.Length)return null;
        return [new(EntryBody,entry.Version,JsonSerializer.SerializeToElement(WidgetEntry(p))),..rows];
    }
}
