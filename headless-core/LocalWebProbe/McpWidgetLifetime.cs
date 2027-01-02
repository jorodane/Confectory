using System.Text.Json;
using Confectory.Headless.Core;

// Append a membership change, never rewrite a declaration, action or C# body.
// This closed Widget profile compiles state as lexical locals in WidgetEntry.
// A public function receives only its declared scalar arguments.
internal sealed partial class FunctionCreation
{
    const string PresencePrefix="$widget-presence-v1:";
    internal sealed record WidgetPresence(string Id,bool Active);
    sealed record Use(string Screen,string Button,string Function,string Slot,bool Active);
    readonly HashSet<string> archived=new(StringComparer.Ordinal);
    internal bool Archived(string id)=>archived.Contains(id);
    internal bool IsMembership(RevisionTarget t)=>t.ObjectId==Anchor&&t.FieldId.StartsWith(PresencePrefix,StringComparison.Ordinal);
    internal RevisionTarget Membership(long revision)=>new(Anchor,PresencePrefix+revision.ToString(System.Globalization.CultureInfo.InvariantCulture));

    // Include dormant calls too. Removing their state must not silently
    // invalidate a subsequent restore. A legacy StateOwner is immutable.
    Dictionary<string,List<Use>>? References(Func<RevisionTarget,RevisionValue> get)
    {
        if(installed==null||get(EntryBody).Value.GetString()!=WidgetEntry(installed))return null;
        var refs=new Dictionary<string,List<Use>>(StringComparer.Ordinal);
        foreach(var p in AllPages())
        foreach(var b in (p==installed?Buttons(p):p.Buttons).Concat(Additions(p).Select(ControlLayout))){
            string id=Control(p,b);
            var action=get(new(id,"Action")).Value;
            if(!archived.Contains(id)&&!WidgetValue(new(id,"Action"),action))return null;
            if(StringAt(action,"$ref") is not {} fn)return null;
            void Add(string? state,string slot){
                if(state==null)return;
                if(!refs.TryGetValue(state,out var list))refs.Add(state,list=[]);
                list.Add(new(Root(p),id,fn,slot,!Archived(id)));
            }
            if(Extra(id)?.Source is {} source)Add(source,"StateOwner");
            if(Navigation(action)!=null)continue;
            if(action.TryGetProperty("arguments",out var inputs)){
                if(ResolveCall(action)==null)return null;
                foreach(var input in inputs.EnumerateArray())Add(StringAt(input,"source"),"input/"+StringAt(input,"name"));
                Add(StringAt(action,"result"),"result");
                if(action.TryGetProperty("outputs",out var outs))
                    foreach(var pin in outs.EnumerateArray())Add(StringAt(pin,"state"),"out/"+StringAt(pin,"name"));
                Add(StringAt(action,"enabledWhen"),"enabledWhen");
                var after=StringAt(action,"nextWhen");
                Add(after=="$result"?StringAt(action,"result"):after,"nextWhen");
            }else{
                var owner=Extra(id) is {} extra?extra.Source??id:Root(p);
                Add(owner,"input");Add(owner,"result");
            }
        }
        foreach(var p in AllPages()){
            if(Displays(get(new(Root(p),DisplayField)).Value) is not {} labels)return null;
            foreach(var d in labels){
                if(!refs.TryGetValue(d.State,out var list))refs.Add(d.State,list=[]);
                list.Add(new(Root(p),Root(p),"",DisplayField+"/"+d.Id,true));
            }
        }
        return refs;
    }

    string? MembershipBlock(string id,Dictionary<string,List<Use>>? refs,Func<RevisionTarget,RevisionValue> get)
    {
        if(refs==null)return "전체 연결을 확인할 수 없습니다.";
        if(instances.ContainsKey(id))return refs.ContainsKey(id)?"사용 중인 상태입니다. 보관된 버튼도 확인하세요.":null;
        if(!directButtons.TryGetValue(id,out var b))return "화면 또는 기존 선언에 포함된 항목입니다.";
        if(!Archived(id))return null;
        if(CopiedButton(id)&&WidgetSchemas.Any(p=>p.Value is WidgetLayouts.Button or WidgetLayouts.Image&&
            get(new(p.Key,"Id")).Value.GetInt32()==get(new(id,"Id")).Value.GetInt32()))
            return "기존 버튼의 입력 번호가 사용 중입니다.";
        if(GameWidgets?.NestedOnly==true&&GameWidgets.ScreenRoot(
            get(new(id,"Panel")).Value.GetProperty("$ref").GetString()!,t=>get(t).Value)!=b.Screen)
            return "원래 화면의 부모 배치를 먼저 복원하세요.";
        var page=AllPages().Single(x=>Root(x)==b.Screen);
        var live=PageButtons(page).ToArray();
        if(!AddKeys(get,page,ControlLayout(b) with{Key=get(InputSource(id,t=>get(t).Value)).Value.GetString()!})||!Separate(page,[..live.Select(x=>get(new(Control(page,x),"Y")).Value.GetInt32()),get(new(id,"Y")).Value.GetInt32()]))
            return "기존 키 또는 복원 위치가 사용 중입니다.";
        if(!DisplaySpace(page,get(new(Root(page),DisplayField)).Value,[..live.Select(x=>get(new(Control(page,x),"Y")).Value.GetInt32()),get(new(id,"Y")).Value.GetInt32()]))return "상태 표시와 복원 위치가 겹칩니다.";
        return !BoundAction(get(new(id,"Action")).Value)?"기존 함수 연결을 확인할 수 없습니다.":null;
    }
    internal RevisionChange[]? MembershipPlan(RevisionTarget t,JsonElement value,long revision,Func<RevisionTarget,RevisionValue> get)
    {
        if(t!=Membership(revision)||value.ValueKind!=JsonValueKind.Object||!Shape(value,"Id","Active")||
           StringAt(value,"Id") is not {} id||value.GetProperty("Active").ValueKind!=(Archived(id)?JsonValueKind.True:JsonValueKind.False)||
           MembershipBlock(id,References(get),get)!=null)return null;
        return [new(t,0,value.Clone())];
    }
    void ObserveMembership(JsonElement v)
    {
        var d=v.Deserialize<WidgetPresence>()!;
        if(d.Active)archived.Remove(d.Id);else archived.Add(d.Id);
        if(DirectButton(d.Id))GameWidgets!.SetMembership(d.Id,d.Active);
    }
    object MembershipSpec(RevisionJournal journal)
    {
        var refs=References(journal.Get);
        var key=Membership(journal.Revision);
        return new{tool="workspace_stage_membership",revision=journal.Revision,anchor=Anchor,field=key.FieldId,
            items=instances.Keys.Concat(directButtons.Keys).Select(id=>{
                bool state=instances.ContainsKey(id);
                return new{id,active=!Archived(id),kind=state?"state":"button",type=state?instances[id].Type:null,
                    label=journal.Get(new(id,state?"State":"Text")).Value,screen=state?null:directButtons[id].Screen,
                    key=state?null:journal.Get(InputSource(id,t=>journal.Get(t).Value)).Value.GetString(),action=state?(JsonElement?)null:journal.Get(new(id,"Action")).Value,
                    uses=refs?.GetValueOrDefault(id)??[],block=MembershipBlock(id,refs,journal.Get)};
            }).ToArray()};
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal WorkerScalarProposal McpMembership(string id,bool active,long revision)
    {
        lock(gate){
            if(functions==null)throw new InvalidOperationException("Expected a game document");
            return CaptureNativeMcp("widget-presence",functions.Membership(revision),
                JsonSerializer.SerializeToElement(new FunctionCreation.WidgetPresence(id,active)),revision);
        }
    }
}
