using System.Text.Json;
using Confectory.Headless.Core;

// The approval manifest proves creation. Later saves and builds always read
// the individual document fields, never values from the original proposal.
internal sealed partial class FunctionCreation
{
    const string WidgetMarker="$widget-document-v1";
    string Root(Panel p)=>Qualified("Widget__"+p.Screen);
    string Control(Panel p,Button b)=>Root(p)+"__"+b.Id;
    string WidgetEntry(Panel p)=>"// widget-document-v1 "+Root(p)+"\nreturn 0;";
    internal Dictionary<string,string> WidgetSchemas { get; private set; }=new(StringComparer.Ordinal);
    internal WidgetLayouts? GameWidgets {get;private set;}
    Panel? installed;

    // Generated buttons have a real Image slot. Accept only the same empty
    // or canonical managed reference as ButtonLayout. The host verifies the
    // referenced bytes independently of syntax on save and on build.
    static bool ManagedWidgetImage(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String||value.GetString()!.Length>128)return false;
        try{return value.GetString()==""||WidgetLayouts.Picture(value)!=null;}
        catch(Exception e)when(e is ArgumentException or InvalidOperationException or JsonException or KeyNotFoundException){return false;}
    }
    internal bool WidgetValue(RevisionTarget target,JsonElement value)
    {
        if(Archived(target.ObjectId))return false;
        if(instances.TryGetValue(target.ObjectId,out var state))
            return target.FieldId=="Initial"&&StateInitial(state.Type,value);
        if(!WidgetSchemas.TryGetValue(target.ObjectId,out var kind))return false;
        if(target.FieldId=="Action"&&Navigation(value) is {} dest)return AllPages().Any(page=>Root(page)!=dest&&PageButtons(page).Any(b=>Control(page,b)==target.ObjectId));
        if(target.FieldId=="Action"&&value.ValueKind==JsonValueKind.Object&&
            AllPages().Any(page=>(Root(page)==StringAt(value,"next")||Root(page)==StringAt(value,"nextElse")||Root(page)==StringAt(value,"onFault")||Root(page)==StringAt(value,"onCanceled"))&&
                PageButtons(page).Any(btn=>Control(page,btn)==target.ObjectId)))return false;
        if(LayoutSurface&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out var n)){
            if(target.FieldId is "Width" or "Height")return n is >=1 and <=8192;
            if(kind!=WidgetLayouts.Screen)switch(target.FieldId){
                case "X" or "Y":return n is >=-1040384 and <=1040384;
                case "AnchorX" or "AnchorY" or "PivotX" or "PivotY":return n is >=0 and <=100;
                case "Order":return true;
            }
        }
        if(kind==WidgetLayouts.Panel)return target.FieldId switch{
            DisplayField=>Displays(value)!=null,
            "Initial"=>StateInitial(ValueType(target.ObjectId),value),
            "DocumentTitle"=>value.ValueKind==JsonValueKind.String&&WidgetLayouts.ValidDocumentTitle(value.GetString())&&
                value.GetString()!.IndexOfAny(['\u2028','\u2029'])<0,_=>false};
        return kind==WidgetLayouts.Button&&(target.FieldId switch{
            "Panel"=>GameWidgets?.NestedOnly==true&&value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==1&&
                value.TryGetProperty("$ref",out var panel)&&panel.ValueKind==JsonValueKind.String&&GameWidgets.ButtonParents.Contains(panel.GetString()),
            "Action"=>ResolveCall(value)!=null||!RequiresBinding(target.ObjectId)&&value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==1&&
                value.TryGetProperty("$ref",out var id)&&id.ValueKind==JsonValueKind.String&&WidgetActions(target.ObjectId).Contains(id.GetString()),
            "InputAction" or "SoundCue"=>IOSurface&&GameWidgets!.AcceptsLink(target.FieldId,value),
            "KeyCode"=>value.ValueKind==JsonValueKind.String&&WidgetLayouts.TryRoutes(value.GetString(),out _),
            "Image"=>ManagedWidgetImage(value),
            "Text"=>value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0 and <=32} text&&
                !string.IsNullOrWhiteSpace(text)&&!text.Any(char.IsControl)&&text.IndexOfAny(['\u2028','\u2029'])<0,
            "Initial"=>Extra(target.ObjectId) is {Source:null} e&&InitialValue(e.Type,value),
            "Y"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int y)&&(Extra(target.ObjectId)!=null||DirectButton(target.ObjectId)?y is >=64 and <=264:y is >=80 and <=246),
            _=>false});
    }
    internal bool WidgetSlot(RevisionTarget t)=>t.ObjectId.StartsWith(projectNamespace+"::Widget__",StringComparison.Ordinal)&&
        t.ObjectId.Length<=projectNamespace.Length+80;
    internal string? ButtonPage(string id)=>AllPages().Where(p=>PageButtons(p).Any(b=>Control(p,b)==id)).Select(Root).SingleOrDefault();
    // Child placements reserve against their enclosing game canvas. This is
    // an object declaration receipt, never a mutable game property. The
    // object validator reconstructs every change (including Undo) on replay.
    internal bool PlacementReceipt(RevisionTarget t)=>PictureSurface&&IsGameRoot(t.ObjectId)&&
        ObjectCreationSpec.NewWidget(t)&&(t.FieldId.EndsWith(":new-ImageLayout",StringComparison.Ordinal)||
            GameWidgets?.NestedOnly==true&&(t.FieldId.EndsWith(":new-TextLayout",StringComparison.Ordinal)||t.FieldId.EndsWith(":new-EmbeddedLayout",StringComparison.Ordinal)||t.FieldId.EndsWith(":new-CanvasLayout",StringComparison.Ordinal)||t.FieldId.EndsWith(":new-ButtonLayout",StringComparison.Ordinal)));
    internal bool WidgetCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.Changes.Any(c=>IsMembership(c.Target)))
            return commit.Author=="owner"&&commit.Changes is [var op]&&op.BaseVersion==0&&
                (commit.WorkerOrigin is null or {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null})&&
                MembershipPlan(op.Target,op.Value,commit.Revision-1,t=>state[t])!=null;
        // Membership and subtree receipts are checked in full (including
        // each live button) by DeclarationReservations and CopyChanges.
        if(GameWidgets?.NestedOnly==true&&commit.WorkerOrigin==null&&commit.Author=="owner"&&
            (commit.Changes.All(c=>ObjectCreationSpec.RemovalTarget(c.Target))||
             ObjectCreationSpec.NewWidget(commit.Changes[0].Target)&&commit.Changes.Any(c=>IsButtonMarker(c.Target))))return true;
        if(commit.Changes.Any(c=>Archived(c.Target.ObjectId)))return false;
        if(Adoption(commit,state))return true;
        if(IsButtonMarker(commit.Changes[0].Target))return ValidButton(commit,state);
        if(commit.Changes.Any(c=>IsButtonMarker(c.Target)))return false;
        if(IsScreenMarker(commit.Changes[0].Target))return ValidScreen(commit,state);
        if(commit.Changes.Any(c=>IsScreenMarker(c.Target)))return false;
        if(IsStateMarker(commit.Changes[0].Target))return ValidState(commit,state);
        if(IsBinding(commit))return ValidBinding(commit,state);
        if(commit.Changes.Any(c=>IsStateMarker(c.Target)))return false;
        if(installed is not {} p){
            if(commit.Changes.Any(c=>WidgetSlot(c.Target)&&!state.ContainsKey(c.Target)))return ValidPanel(commit,state);
            return commit.Changes.Where(c=>instances.ContainsKey(c.Target.ObjectId)).All(c=>WidgetValue(c.Target,c.Value));
        }
        if(commit.Changes.Any(c=>c.Target==EntryBody))return false;
        bool creating=ObjectCreationSpec.NewWidget(commit.Changes[0].Target)&&commit.WorkerOrigin==null;
        var fields=commit.Changes.Where(c=>(GameObject(c.Target.ObjectId)||WidgetSlot(c.Target)&&!state.ContainsKey(c.Target))&&
            !(creating&&PlacementReceipt(c.Target))).ToArray();
        if(!ValidInputs(commit.Changes,t=>state[t].Value))return false;
        if(fields.Length==0)return true;
        if(fields.Any(c=>!state.ContainsKey(c.Target)||!WidgetValue(c.Target,c.Value)))return false;
        if(LayoutSurface){
            int Axis(string field){
                var key=new RevisionTarget(Root(installed!)+"__Viewport",field);
                return (fields.FirstOrDefault(c=>c.Target==key)?.Value??state[key].Value).GetInt32();
            }
            return (long)Axis("Width")*Axis("Height")<=8847360;
        }
        int Top(Panel p,Button b){
            RevisionTarget key=new(Control(p,b),"Y");
            return (fields.FirstOrDefault(c=>c.Target==key)?.Value??state[key].Value).GetInt32();
        }
        return AllPages().All(page=>{
            RevisionTarget key=new(Root(page),DisplayField);
            var tops=PageButtons(page).Select(b=>Top(page,b)).ToArray();
            return Separate(page,tops)&&DisplaySpace(page,fields.FirstOrDefault(c=>c.Target==key)?.Value??state[key].Value,tops);
        });
    }
    // Only the initial declaration carries the defaults. The journal's
    // ordinary Action field is the sole live binding after installation.
    object InitialCall(Button b,string root)
    {
        string id=ContractTarget(b.Function).ObjectId;
        if(b.Literals==null)return new Dictionary<string,string>{{"$ref",id}};
        var signature=Read(id,ButtonFunction(b))!.Signature.Format();
        return new Dictionary<string,object>{
            {"$ref",id},{"signature",signature},{"result",root},
            {"arguments",new object[]{new{name=b.Input,source=root}}.Concat(b.Literals.Select(p=>new{name=p.Name,literal=p.Literal}))}};
    }
    internal IEnumerable<RevisionChange> WidgetRows(Panel p,JsonElement? newAction=null,ScreenButton[]? seeds=null)
    {
        string root=Root(p);
        yield return new(new(root,WidgetMarker),0,JsonSerializer.SerializeToElement(p));
        static RevisionChange Item(string id,string field,object value)=>new(new(id,field),0,JsonSerializer.SerializeToElement(value));
        yield return Item(root+"__Viewport","Name",p.Screen);
        int width=LayoutSurface?640:480,height=LayoutSurface?360:PanelHeight;
        yield return Item(root+"__Viewport","Width",width);
        yield return Item(root+"__Viewport","Height",height);
        for(int i=0;i<=p.Buttons.Length;i++){
            if(newAction!=null&&i==1)continue; // DirectRows requests only slot 2.
            var b=i==0?null:p.Buttons[i-1];
            var id=b==null?root:Control(p,b);
            yield return Item(id,"Name",b?.Id??p.Screen);
            yield return Item(id,"Id",i+1);
            yield return Item(id,"Order",i);
            yield return Item(id,"Width",b==null?width:LayoutSurface?192:448);
            yield return Item(id,"Height",b==null?height:ButtonHeight);
            bool grid=LayoutSurface&&b!=null&&p.Buttons.Length>LegacyCapacity;
            yield return Item(id,"X",b==null?0:grid?16+(i-1)%3*208:16);
            yield return Item(id,"Y",grid?32+(i-1)/3*80:InitialTop(p.Buttons.Length,i));
            foreach(var key in new[]{"AnchorX","AnchorY","PivotX","PivotY"})yield return Item(id,key,0);
            if(b==null){
                yield return Item(id,"ParentId",0);
                yield return Item(id,"DocumentTitle",p.Screen);
                yield return Item(id,"State",p.State);
                yield return Item(id,"Initial",p.Initial);
            }else{
                yield return Item(id,"Panel",new Dictionary<string,string>{{"$ref",root}});
                yield return ((i==2?newAction:null)??seeds?[i-1].Binding) is {} call?new RevisionChange(new(id,"Action"),0,call):
                    Item(id,"Action",InitialCall(b,root));
                yield return Item(id,"KeyCode",b.Key);
                if(IOSurface){
                    yield return Item(id,"InputAction","");
                    yield return Item(id,"SoundCue","");
                }
                yield return Item(id,"Image","");
                yield return Item(id,"Text",b.Label);
            }
        }
    }
    void Install(Panel p)
    {
        installed=p;
        if(IOSurface){
            GameWidgets=referenceTypes!.Widgets!;
            GameWidgets.Game=this;
            if(GameWidgets.Spoken)GameWidgets.CaptionPins=this;
            WidgetSchemas=GameWidgets.GameIds;
        }
        WidgetSchemas.Add(Root(p),WidgetLayouts.Panel);
        foreach(var b in p.Buttons)WidgetSchemas.Add(Control(p,b),WidgetLayouts.Button);
        WidgetSchemas.Add(Root(p)+"__Viewport",WidgetLayouts.Screen);
        GameWidgets??=new(WidgetSchemas,[],false,false,false,false,new(),false){
            SizeToContent=PictureSurface,FirstDecorationId=PictureSurface?1024:1
        };
        if(PictureSurface&&!IOSurface)referenceTypes?.AttachImageLayout(GameWidgets);
        GameWidgets.DocumentRoots.Add(Root(p));
        foreach(var b in p.Buttons)GameWidgets.CaptionedButtons.Add(Control(p,b));
    }
    internal string? WidgetSource(RevisionTarget target,RevisionJournal journal,System.Text.Json.Nodes.JsonObject? publication=null)
    {
        if(installed is not {} p||target!=EntryBody)return null;
        if(PanelKeys(journal)==null)throw new InvalidDataException("Widget entry changed");
        JsonElement Read(string id,string name){
            RevisionTarget t=new(id,name);
            return GameWidgets?.IOTrack(t)==true?JsonSerializer.SerializeToElement(GameWidgets.PublishTrack(t,journal)):journal.Get(t).Value;
        }
        // The approval projection still shows the exact literal. Only after
        // snapshot verification do we emit a typed lookup in the verified data.
        string Published(string id,string type,JsonElement value)
        {
            bool array=Confectory.Headless.Legacy.ValueArrayContract.Supports(type);
            if(array)Confectory.Headless.Legacy.ValueArrayContract.Decode(type,value);
            else if(type=="layout"?value.ValueKind!=JsonValueKind.String||value.GetString()!.Length>1048576:type=="title"?value.ValueKind!=JsonValueKind.String||!WidgetLayouts.ValidDocumentTitle(value.GetString()):type=="digest"?value.ValueKind!=JsonValueKind.String||value.GetString()!.Length!=64:!InitialValue(type,value))throw new InvalidDataException("Invalid widget value");
            publication!.Add(id,array?System.Text.Json.Nodes.JsonNode.Parse(value.GetRawText()):System.Text.Json.Nodes.JsonValue.Create(value));
            if(array)return "global::System.Text.Json.JsonSerializer.Deserialize<"+type+">(((global::System.Text.Json.JsonElement)global::System.AppContext.GetData(\"Confectory.Publication.Values.v1\")!).GetProperty("+JsonSerializer.Serialize(id)+"))!";
            var getter=type switch{"int"=>"GetInt32()","bool"=>"GetBoolean()","string" or "digest" or "title" or "layout"=>"GetString()!",_=>throw new InvalidDataException()};
            return "((global::System.Text.Json.JsonElement)global::System.AppContext.GetData(\"Confectory.Publication.Values.v1\")!).GetProperty("+JsonSerializer.Serialize(id)+")."+getter;
        }
        string Initialize(string id)
        {
            var value=Read(id,"Initial");
            if(publication!=null)return Published(id,ValueType(id),value);
            return Confectory.Headless.Legacy.ValueArrayContract.Supports(ValueType(id))
                ?"new "+ValueType(id)+"{"+string.Join(",",value.EnumerateArray().Select(v=>JsonSerializer.Serialize(v)))+"}":JsonSerializer.Serialize(value);
        }
        Call? Route(string id,JsonElement value)=>publication==null?ResolveCall(value):
            ResolveCall(value,publish:(pin,type,literal)=>Published(id+"#argument:"+pin,type,literal));
        if(LayoutSurface||instances.Values.Any(s=>Confectory.Headless.Legacy.ValueArrayContract.Supports(s.Type))||p.ExistingSignature!=null||Buttons(p).Any(b=>Read(Control(p,b),"KeyCode").GetString()!=b.Key||b.Key is not ("Enter" or "Space" or "KeyA" or "KeyB"))||p.Buttons.Length==1||pages.Count!=0||directButtons.Count!=0||
            Buttons(p).Any(b=>Read(Control(p,b),"Action").TryGetProperty("waitMilliseconds",out _)||Read(Control(p,b),"Action").TryGetProperty("frameContract",out _))||Displays(Read(Root(p),DisplayField)) is {Length:>0})return EmitPages(Read,Initialize,Route,publication==null?null:Published);
        var calls=new List<string?>();
        var enabled=new List<string?>();
        var destinations=new List<StateDefinition?>();
        var buttons=Buttons(p).Select(b=>{
            string id=Control(p,b);
            var value=Read(id,"Action");
            var action=value.GetProperty("$ref").GetString();
            var route=Route(id,value);
            if(!WidgetValue(new(id,"Action"),value))throw new InvalidDataException("Widget function contract changed");
            calls.Add(route?.Code);enabled.Add(route?.Enabled);
            string? destination=route!=null?StringAt(value,"result"):Extra(id)?.Source;
            destinations.Add(destination==null?null:instances.GetValueOrDefault(destination));
            var selected=route?.Function??Buttons(p).Single(a=>ContractTarget(a.Function).ObjectId==action).Function;
            return b with{Literals=null,Label=Read(id,"Text").GetString()!,Function=selected};
        }).ToArray();
        var tops=Buttons(p).Select(b=>Read(Control(p,b),"Y").GetInt32()).ToArray();
        return EmitPanel(p with {Screen=Read(Root(p),"DocumentTitle").GetString()!,Initial=Read(Root(p),"Initial"),Buttons=buttons},tops,
            bindings.Select(b=>b with{State=StateName(b.Source??Control(p,b.Button),b.Type)!,
                Initial=Read(b.Source??Control(p,b.Button),"Initial")}).ToArray(),calls.ToArray(),
            instances.Where(kv=>!Archived(kv.Key)).Select(kv=>kv.Value with{Initial=Read(kv.Key,"Initial")}).ToArray(),destinations.ToArray(),enabled.ToArray(),publication==null?null:Initialize);
    }
    internal IEnumerable<TargetProjectObject> WidgetDocuments(RevisionJournal journal)
    {
        foreach(var state in StateObjects(journal))if(!Archived(state.Id))yield return state;
        if(installed is not {} p)yield break;
        foreach(var row in WidgetRows(p).Concat(AllPages().Select(page=>new RevisionChange(new(Root(page),DisplayField),0,default))).Concat(pages.SelectMany((page,i)=>PageRows(page,i,screenDeclarations[Root(page)]))).Concat(bindings.SelectMany((b,i)=>BindingRows(p,b,i+2)))
            .Concat(AllPages().SelectMany(page=>Additions(page).SelectMany((d,i)=>DirectRows(page,d,i)))).Where(c=>c.Target.FieldId is not (WidgetMarker or BindingMarker)).GroupBy(c=>c.Target.ObjectId)){
            if(Archived(row.Key))continue;
            yield return new(row.Key,row.Select(c=>{
                var value=journal.Get(c.Target).Value;
                string type=c.Target.FieldId=="Initial"?ValueType(row.Key):value.ValueKind switch{JsonValueKind.True or JsonValueKind.False=>"bool",JsonValueKind.Number=>"int",JsonValueKind.Object=>"reference",_=>"string"};
                return new TargetProjectField(c.Target.FieldId,type,WidgetValue(c.Target,value),value);
            }).ToArray());
        }
    }
}

internal sealed partial class TargetCollaborationProbe
{
    void PublishGameWidgets()
    {
        if(functions==null)return;
        foreach(var item in functions.WidgetDocuments(journal)){
            if(objectFields.ContainsKey(item.Id))continue;
            catalog.Register(item.Id,"object");
            objectFields.Add(item.Id,item.Fields);
            foreach(var field in item.Fields)descriptors.Add(new(item.Id,field.Name),field);
            foreach(var role in roles.Values.Where(FullRole))role.Read.Add(item.Id);
            foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(item.Id)))Advertise(recipient,item.Id);
        }
    }
}
