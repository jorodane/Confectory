using Confectory.Core;
using System.Text.Json;
using Confectory.Headless.Core;

// A versioned compiler recipe for a blank desktop entry. The recipe is
// untrusted even during replay. Only exact regeneration admits the bundle.
internal sealed partial class FunctionCreation
{
    internal sealed record ButtonLiteral(string Name,int Literal);
    internal sealed record Button(string Id,string Label,string Key,string Function,string Input,string Expression,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ButtonLiteral[]? Literals=null);
    static JsonElement ButtonFunction(Button button)=>JsonSerializer.SerializeToElement(new{
        parameters=new[]{button.Input}.Concat((button.Literals??[]).Select(x=>x.Name)).Select(name=>new{name,type="int"}),
        returns="int",source="return "+button.Expression+";" });
    internal sealed record Panel(string Entry,string Screen,string State,string Type,JsonElement Initial,Button[] Buttons,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Widget=false,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? ExistingSignature=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] FirstWiring? Wiring=null)
    {
        // A View is allowed to have neither state nor any execution pins.
        // Derive this from its receipt. Do not add fields to older receipts.
        internal bool HasState=>State!="";
        internal bool Linked=>Wiring!=null||ExistingSignature!=null;
    }
    const string Header="// button-panel-v1 ";
    static readonly string[] Keys=["Enter","Space",..Enumerable.Range(0,26).Select(i=>"Key"+(char)('A'+i)),
        "ArrowLeft","ArrowRight","ArrowUp","ArrowDown",..Enumerable.Range(0,10).Select(i=>"Digit"+i),
        ..Enumerable.Range(1,12).Select(i=>"F"+i),..Enumerable.Range(0,5).Select(i=>"Mouse"+i),
        ..Enumerable.Range(0,17).Select(i=>"GamepadButton"+i),
        ..Enumerable.Range(0,4).SelectMany(i=>new[]{"GamepadAxis"+i+"Negative","GamepadAxis"+i+"Positive"})];
    static readonly Dictionary<string,string> Framework=new()
    {
        ["Label"]="Confectory.UIOrder::AlignedTextMask (string, int, bool) -> string",
        ["Open"]="Confectory.FrameControl::Open () -> string",
        ["Begin"]="Confectory.FrameControl::Begin (string) -> int",
        ["Complete"]="Confectory.FrameControl::Complete (string) -> void",
        ["Close"]="Confectory.FrameControl::Close (string) -> void",
        ["EnableInput"]="Confectory.FrameControl::EnableInput (string, string[]) -> void",
        ["EnableTap"]="Confectory.FrameControl::EnableTap (string) -> void",
        ["WaitInput"]="Confectory.FrameControl::WaitInput (string, int) -> void",
        ["TakeInput"]="Confectory.FrameControl::TakeInput (string) -> string",
        ["OpenSurface"]="Confectory.RunSurface::OpenCustom (string) -> string",
        ["ConfigureSize"]="Confectory.RunSurface::ConfigureSize (string, int, int) -> void",
        ["RequestedSize"]="Confectory.RunSurface::RequestedSize (string) -> int[]",
        ["Present"]="Confectory.RunSurface::PresentInteractive (string, int, int, string, string) -> long",
        ["CloseSurface"]="Confectory.RunSurface::Close (string) -> void",
    };
    static readonly Dictionary<string,string> WordFramework=new(Framework)
    {
        ["PresentWords"]="Confectory.RunSurface::PresentWords (string, int, int, int[], string, long) -> long",
    };
    static readonly Dictionary<string,string> LayoutFramework=new(WordFramework)
    {
        ["Arrange"]="Confectory.UIOrder::Arrange (string, int[], string[], string[]) -> string",
        ["Hit"]="Confectory.UIOrder::Hit (string, int, int) -> int[]",
    };
    static readonly Dictionary<string,string> PictureFramework=new(LayoutFramework)
    {
        ["Render"]="Confectory.RenderAuthoring::Command (string, string, string) -> string",
        ["ImageBounds"]="Confectory.UIOrder::ImageBounds (int[], int[], string, int[], double) -> int[]",
    };
    static readonly Dictionary<string,string> IOFramework=new(PictureFramework)
    {
        ["Audio"]="Confectory.RunAudio::Open (string) -> string",
        ["AppendAudio"]="Confectory.RunAudio::Append (string, string) -> long",
        ["CloseAudio"]="Confectory.RunAudio::Close (string) -> void",
        ["DecodeRegion"]="Confectory.RunAudio::DecodeRegion (string, string, int, int, int) -> string",
        ["TransformClip"]="Confectory.RunAudio::TransformClip (string, string, string) -> string",
        ["PlayClip"]="Confectory.RunAudio::PlayClip (string, string, bool) -> void",
        ["PrimeClip"]="Confectory.RunAudio::PrimeClip (string, int, int) -> void",
        ["PumpClip"]="Confectory.RunAudio::PumpClip (string, int) -> void"
    };
    internal static bool IOImports(Dictionary<string,Import> imports)=>imports.Count==IOFramework.Count&&
        IOFramework.All(p=>imports.TryGetValue(p.Key,out var i)&&i.Scope is null&&i.Id+" "+i.Signature.Format(false)==p.Value);
    static readonly Dictionary<string,string> CaptionFramework=new(IOFramework)
    {
        ["CaptionLines"]="Confectory.RunAudio::CaptionLines (string, string, int, int) -> string",
        ["PlayCaptioned"]="Confectory.RunAudio::PlayCaptioned (string, string, bool, string) -> void"
    };
    static readonly Dictionary<string,string> SpokenFramework=new(CaptionFramework)
    {
        ["FormatCaption"]="Confectory.Language::Format (string, string, string) -> string",
        ["RetimeLines"]="Confectory.RunAudio::RetimeLines (string, int, double) -> string"
    };
    internal static bool SpokenImports(Dictionary<string,Import> imports)=>imports.Count==SpokenFramework.Count&&
        SpokenFramework.All(p=>imports.TryGetValue(p.Key,out var i)&&i.Scope is null&&i.Id+" "+i.Signature.Format(false)==p.Value);
    internal static bool CaptionImports(Dictionary<string,Import> imports)=>imports.Count==CaptionFramework.Count&&
        CaptionFramework.All(p=>imports.TryGetValue(p.Key,out var i)&&i.Scope is null&&i.Id+" "+i.Signature.Format(false)==p.Value);
    bool SpokenSurface=>PictureSurface&&entryImports.Count==SpokenFramework.Count;
    bool CaptionSurface=>SpokenSurface||PictureSurface&&entryImports.Count==CaptionFramework.Count;
    bool IOSurface=>PictureSurface&&(CaptionSurface||entryImports.Count==IOFramework.Count);
    internal static bool PictureEntry(Element entry,Element body)=>entry.Provides.Count==2&&
        entry.Provides.GetValueOrDefault(entry.Id)?.Id==body.Id&&
        entry.Provides.GetValueOrDefault("Confectory.RenderAuthoring::Command")?.Id=="Confectory.RenderAuthoring::CommandBody"&&
        (PictureImports(body.Imports)||IOImports(body.Imports)||CaptionImports(body.Imports)||SpokenImports(body.Imports));
    static bool PictureImports(Dictionary<string,Import> imports)=>imports.Count==PictureFramework.Count&&
        PictureFramework.All(p=>imports.TryGetValue(p.Key,out var i)&&i.Scope is null&&i.Id+" "+i.Signature.Format(false)==p.Value);
    bool PictureSurface {get;set;}
    bool LayoutSurface=>entryImports.ContainsKey("Arrange")&&entryImports.ContainsKey("Hit")&&WordSurface;
    internal static string ViewImports(bool layout,bool pictures,bool io,bool captions,bool spoken)=>string.Concat((spoken?SpokenFramework:captions?CaptionFramework:io?IOFramework:pictures?PictureFramework:layout?LayoutFramework:WordFramework).Select(pair=>{
        int split=pair.Value.IndexOf(' ');
        return $" import {pair.Value[..split]} as {pair.Key}{pair.Value[split..]};";
    }));
    bool WordSurface=>entryImports.TryGetValue("PresentWords",out var words)&&words.Scope is null&&
        words.Id+" "+words.Signature.Format(false)==WordFramework["PresentWords"];
    Dictionary<string,string> PanelImports=>SpokenSurface?SpokenFramework:CaptionSurface?CaptionFramework:IOSurface?IOFramework:PictureSurface?PictureFramework:LayoutSurface?LayoutFramework:WordSurface?WordFramework:Framework;
    bool ValidPanelImports()=>entryImports.Count==PanelImports.Count&&
        PanelImports.All(p=>entryImports.TryGetValue(p.Key,out var i)&&i.Scope is null&&i.Id+" "+i.Signature.Format(false)==p.Value);
    internal bool EmptyPanel(RevisionValue current)=>current.Value.ValueKind==JsonValueKind.String&&
        current.Value.GetString()!.Trim()=="return 0;"&&ValidPanelImports();
    // Project-local widgets may coexist with managed declarations. Their fixed
    // framework imports must still be supplied by immutable dependencies.
    bool ProjectWidgetScope=>managed==null||ValidPanelImports()&&
        !entryImports.Values.Any(i=>managed.Owners().Contains(PackPaths.Namespace(i.Id)));
    internal string? EditableDocument=>ProjectWidgetScope?"workspace_stage_widget":null;
    internal IEnumerable<(string Name,string Input,string Signature)> FirstActions(Func<RevisionTarget,bool>? visible)
    {
        foreach(var (id,fn) in widgetFunctions.OrderBy(pair=>pair.Key,StringComparer.Ordinal)){
            if(!ScreenName(fn.Name)||fn.Signature.Args.Count!=1||fn.Signature.Args[0] is not {Type:"int",Mode:null} pin||
               fn.Signature.Return!="int"||frameFunctions.ContainsKey(id)||Dependencies(id,visible)==null)continue;
            yield return (fn.Name,pin.Name,fn.Signature.Format());
        }
    }
    internal object PanelSpec(Func<RevisionTarget,bool> visible)=>new{entry=Anchor,
        emptyDocument=IOSurface&&ProjectWidgetScope,functions=FirstContracts(visible),states=FirstStates(visible),stateTypes=StateTypes,stateLimit=managed==null?StateLimit-instances.Count:0,
        capacityByStateCount=LayoutSurface?Enumerable.Range(0,StateLimit+1).Select(CapacityAfterStates).ToArray():null,
        wiring="For typed buttons up to widgetButtonCounts (capacityByStateCount indexed by new state count when present) use binding {$ref, signature, packVersion for packs, arguments, result, outputs if declared}. Use local names or confirmed states[].id in source/result/state. For async bindings use frameContract from frame.contract and optional cancelOnRepeat or cancelAfterMilliseconds only for cooperative calls. Optional states [{id,label,type,initial}].",
        actions=FirstActions(visible).Select(f=>new{function=f.Name,input=f.Input,signature=f.Signature}),createState=NewStateSpec(),recipe="button-panel-v1",editableDocument=EditableDocument,type="int",buttons=2,widgetButtonCounts=ProjectWidgetScope?InitialCounts:null,keys=ProjectWidgetScope?Keys:Keys[..4],inlineKeys=Keys[..4],
        names="[A-Z][a-z0-9]{0,31} distinct within screen",input="[a-z][A-Za-z0-9_]{0,31}",
        expression="Named int inputs -> int. Decimal integers, (), + - * comparisons, bool tests and ?: only.",
        widgetInputs=ProjectWidgetScope?"workspace_stage_widget: use widgetButtonCounts for typed bindings or one or two inline buttons. Start with one to add existing project or pack actions via workspace_stage_button after approval. input reads state. Put editable numeric settings in buttons[].literals as [{name,literal}] (1-3 unique extra int32 arguments). Use their names in expression. After approval edit widget.controls[].binding.arguments via workspace_stage or Home.":null,
        imports=PanelImports};
    internal RevisionChange[]? PanelPlan(Panel panel,Func<RevisionTarget,bool> contains,RevisionValue entry)
    {
        if(!EmptyPanel(entry)||panel.Entry!=Anchor)return null;
        if(panel.Buttons is {Length:0})
            return IOSurface&&panel is {State:"",Type:"",ExistingSignature:null,Initial.ValueKind:JsonValueKind.Null,
                Wiring:{States.Length:0,Calls.Length:0} empty}?FirstPanelPlan(panel,empty,contains,entry):null;
        if(!StateInitial(panel.Type,panel.Initial)||panel.Wiring==null&&panel.Type!="int"||panel.Buttons is not {Length:>=1 and <=InitialCapacity}||!LayoutSurface&&panel.Buttons.Length>LegacyCapacity||panel.Wiring==null&&panel.Buttons.Length>2||
            (!panel.Widget&&panel.Buttons.Length!=2)||panel.Buttons.Any(b=>b==null||(panel.Widget&&b.Id=="Viewport"))||
            panel.Buttons.Select(b=>b.Key).Distinct().Count()!=panel.Buttons.Length)return null;
        if(panel.Wiring!=null)return FirstPanelPlan(panel,panel.Wiring,contains,entry);
        var ids=new[]{panel.Screen,panel.State}.Concat(panel.Buttons.SelectMany(b=>new[]{b.Id,b.Function})).ToArray();
        if(ids.Any(s=>s is not {Length:>=1 and <=32}||!char.IsAsciiLetterUpper(s[0])||
            s.Skip(1).Any(c=>!char.IsAsciiLetterLower(c)&&!char.IsAsciiDigit(c)))||ids.Distinct().Count()!=ids.Length)return null;
        // A first runtime View can call a confirmed import. No new source,
        // implicit provider, or second copy of the function is created.
        if(panel.ExistingSignature is {} signature){
            if(!panel.Widget||!ProjectWidgetScope||installed!=null||
               panel.Buttons is not [{Expression:"",Literals:null} first]||
               !Keys.Contains(first.Key)||!SafeLabel(first.Label)||string.IsNullOrWhiteSpace(first.Label)||
               !FirstActions(null).Contains((first.Function,first.Input,signature)))return null;
            string root=Root(panel);
            var link=JsonSerializer.SerializeToElement(new Dictionary<string,object>{
                ["$ref"]=Qualified(first.Function),["signature"]=signature,["result"]=root,["arguments"]=new[]{new{name=first.Input,source=root}}});
            var rows=WidgetRows(panel,seeds:[new(first.Id,first.Label,first.Key,null,link)]).ToArray();
            if(rows.Any(c=>!WidgetSlot(c.Target)||contains(c.Target)||names.Contains(c.Target.ObjectId[(projectNamespace.Length+2)..])))return null;
            return [new(EntryBody,entry.Version,JsonSerializer.SerializeToElement(WidgetEntry(panel))),..rows];
        }
        List<RevisionChange> bundle=[];
        foreach(var button in panel.Buttons)
        {
            string name=button.Function;
            if(!CanName(name)||!Keys.Contains(button.Key)||!panel.Widget&&button.Key is not ("Enter" or "Space" or "KeyA" or "KeyB")||button.Label is not {Length:>=1 and <=32}||
               string.IsNullOrWhiteSpace(button.Label)||button.Label.Any(c=>char.IsControl(c)||c is '\u2028' or '\u2029')||
               button.Expression is not {Length:>=1 and <=512}||button.Expression.Any(char.IsControl)||
               button.Input is null or "calls"||!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(button.Input))return null;
            if(button.Literals is {} extra&&(!panel.Widget||extra.Length is <1 or >3||
               extra.Any(x=>x?.Name is null or "calls"||!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(x.Name))))return null;
            var value=ButtonFunction(button);
            if(Plan(Marker(name),value,contains) is not {Length:4} plan||Read(Qualified(name),value) is not {} def||
                !McpFunctionExpression.Accepts(def.Signature,def.Text))return null;
            bundle.AddRange(plan);
        }
        if(panel.Widget){
            if(installed!=null||!ProjectWidgetScope)return null;
            var rows=WidgetRows(panel).ToArray();
            if(rows.Any(c=>!WidgetSlot(c.Target)||contains(c.Target)||names.Contains(c.Target.ObjectId)||names.Contains(c.Target.ObjectId[(projectNamespace.Length+2)..])))return null;
            bundle.AddRange(rows);
        }
        var body=panel.Widget?WidgetEntry(panel):EmitPanel(panel);
        if(!AuthoredSourceTarget.Valid(body))return null;
        bundle.Add(new(EntryBody,entry.Version,JsonSerializer.SerializeToElement(body)));
        return bundle.ToArray();
    }
    // Each declared function contributes four records before the widget.
    // Regenerate the complete bundle below before trusting any receipt.
    static Panel? PanelReceipt(RevisionCommit commit)
    {
        int offset=commit.Changes[4].Target.FieldId==WidgetMarker?4:8;
        return commit.Changes[offset].Target.FieldId==WidgetMarker?
            commit.Changes[offset].Value.Deserialize<Panel>():null;
    }

    // Local creator initialization is never a Worker grant or a Helper receipt.
    // Only a new store's first exact editable declaration is eligible.
    internal const string TemplateAuthor="owner-template-v1";
    static bool InitialTemplate(RevisionCommit c)=>c is {Revision:1,Author:TemplateAuthor,WorkerOrigin:null,Changes.Length:>9};
    internal Panel? InitialWidget {get;private set;}
    internal bool UsesExistingAction(RevisionCommit c)=>c.Changes.Length>1&&c.Changes[0].Target==EntryBody&&c.Changes[1].Target.FieldId==WidgetMarker;
    internal bool ValidPanel(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.Changes.Length>0&&IsButtonMarker(commit.Changes[0].Target))return ValidButton(commit,state);
        if(commit.Changes.Length>0&&IsScreenMarker(commit.Changes[0].Target))return ValidScreen(commit,state);
        if(IsBinding(commit))return ValidBinding(commit,state);
        if(UsesExistingAction(commit)){
            if(commit.Author is not ("owner" or "writerA")||commit.WorkerOrigin is not (null or {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null})||
               !state.TryGetValue(EntryBody,out var current))return false;
            try{
                return commit.Changes[1].Value.Deserialize<Panel>() is {Linked:true} first&&
                    PanelPlan(first,state.ContainsKey,current) is {} rows&&rows.Length==commit.Changes.Length&&
                    rows.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&
                        JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
            }catch(JsonException){return false;}
        }
        if(!InitialTemplate(commit)&&commit.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}||
           commit.Changes.Length<9||commit.Changes[^1] is not {Value.ValueKind:JsonValueKind.String} last||
           last.Target!=EntryBody||!state.TryGetValue(EntryBody,out var entry))return false;
        string text=last.Value.GetString()!;
        if(commit.Changes.Length==9&&(!text.StartsWith(Header,StringComparison.Ordinal)||text.IndexOf('\n') is not (>0 and <12000)))return false;
        try
        {
            var recipe=commit.Changes.Length>9?PanelReceipt(commit):JsonSerializer.Deserialize<Panel>(text[Header.Length..text.IndexOf('\n')]);
            return recipe!=null&&(!InitialTemplate(commit)||recipe.Widget)&&PanelPlan(recipe,state.ContainsKey,entry) is {} exact&&exact.Length==commit.Changes.Length&&
                exact.Zip(commit.Changes).All(p=>p.First.Target==p.Second.Target&&p.First.BaseVersion==p.Second.BaseVersion&&
                    JsonElement.DeepEquals(p.First.Value,p.Second.Value));
        }
        catch(JsonException){return false;}
    }

    // Only an accepted bundle installs input routes. A lookalike comment
    // in a manually authored entry cannot grant player input.
    (string Body,string[] Keys)? approvedPanel;
    Panel? confirmedInlinePanel;
    void ObservePanel(RevisionCommit commit)
    {
        if(IsMembership(commit.Changes[0].Target)){ObserveMembership(commit.Changes[0].Value);return;}
        if(IsButtonMarker(commit.Changes[0].Target)){InstallButton(commit);return;}
        if(IsScreenMarker(commit.Changes[0].Target)){InstallScreen(commit);return;}
        if(IsStateMarker(commit.Changes[0].Target)){
            var state=commit.Changes[0].Value.Deserialize<StateDefinition>()!;
            instances.Add(InstanceId(state),state);return;
        }
        ObserveImports(commit);
        if(IsBinding(commit)){InstallBinding(commit.Changes[4].Value.Deserialize<Binding>()!);return;}
        if(UsesExistingAction(commit)){
            var linked=commit.Changes[1].Value.Deserialize<Panel>()!;
            Install(linked);
            foreach(var slot in linked.Wiring?.States??[])instances.Add(InstanceId(slot),slot);
            foreach(var b in linked.Buttons)typedScreenControls.Add(Control(linked,b));
            approvedPanel=(WidgetEntry(linked),linked.Buttons.Select(b=>b.Key).ToArray());return;
        }
        if(!InitialTemplate(commit)&&commit.WorkerOrigin?.Helper!="local-mcp"||commit.Changes.Length<9||commit.Changes[^1].Target!=EntryBody)return;
        string body=commit.Changes[^1].Value.GetString()!;
        var screen=commit.Changes.Length>9?PanelReceipt(commit)!:JsonSerializer.Deserialize<Panel>(body[Header.Length..body.IndexOf('\n')])!;
        if(InitialTemplate(commit))InitialWidget=screen;
        if(screen.Widget)Install(screen);
        confirmedInlinePanel=screen.Widget?null:screen;
        approvedPanel=(body,screen.Buttons.Select(b=>b.Key).ToArray());
    }
    internal string[]? PanelKeys(RevisionJournal journal)=>approvedPanel is {} p&&journal.Get(EntryBody).Value.GetString()==p.Body?
        (installed==null?p.Keys.ToArray():MapInputs(t=>journal.Get(t).Value)?.Actions):null;

    // Keep v1 byte-stable across Windows and Linux. User strings are literals,
    // function identifiers go through the same parser as ordinary creation.
    string EmitPanel(Panel panel,int[]? tops=null,Binding[]? extra=null,string?[]? routes=null,StateDefinition[]? states=null,StateDefinition?[]? destinations=null,string?[]? enabledStates=null,Func<string,string>? initialize=null)
    {
        var a=panel.Buttons[0];var b=panel.Buttons[1];
        Binding[] prepareLayout(Binding[] links)=>initialize==null?links:links.Select(b=>b with{Initial=null}).ToArray();
        string Dispatch(int index,string state)=>routes?[index]??state+"=calls."+panel.Buttons[index].Function+".Invoke("+state+");";
        string spec=tops==null?JsonSerializer.Serialize(panel):JsonSerializer.Serialize(new{panel=initialize==null?panel:panel with{Initial=JsonSerializer.SerializeToElement(0)},tops});
        string top=tops==null?"h*(i+1)/3":$"((i==0?{tops[0]}:{tops[1]})*(h-54)/246)";
        static string Q(string s)=>JsonSerializer.Serialize(s);
        string more="",keys="",labels="",ids="",cases="",summary="",lines="",height="54",offset="15",count="2";
        foreach(var slot in states??[]){
            string variable="state_"+Symbol(slot);
            more+=slot.Type+" "+variable+" = "+(initialize?.Invoke(InstanceId(slot))??JsonSerializer.Serialize(slot.Initial))+";\n";
            summary+="+"+Q(" / "+slot.Label+" ["+slot.Id+"] = ")+"+"+variable;
        }
        if(extra is {Length:>0}){
            spec+=JsonSerializer.Serialize(prepareLayout(extra));
            count=panel.Buttons.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
            more+="int[] positions={"+string.Join(",",tops!)+"};\n";top="(positions[i]*(h-54)/246)";
            height="(i<2?54:36)";offset="(i<2?15:6)";
            for(int i=0;i<extra.Length;i++){
                var link=extra[i];var btn=panel.Buttons[i+2];
                string state="state_"+link.State;
                if(link.Source==null){
                    more+=link.Type+" "+state+" = "+(initialize?.Invoke(Control(panel,btn))??JsonSerializer.Serialize(link.Initial!.Value))+";\n";
                    summary+="+"+Q(" / "+link.State+" = ")+"+"+state;
                }
                keys+=", "+Q(btn.Key);labels+=", "+Q(btn.Key+"  "+btn.Label);ids+=", "+Q(btn.Id);
                cases+="case "+Q(btn.Id)+": "+Dispatch(i+2,state)+"break;\n";
                if(destinations?[i+2]==null)lines+="if(i=="+(i+2)+")label+="+Q(" / "+link.State+" = ")+"+"+state+";";
            }
        }
        if(destinations!=null)
            for(int i=0;i<destinations.Length;i++)
                if(destinations[i] is {} slot)
                    lines+="if(i=="+i+")label+="+Q(" / "+slot.Label+" ["+slot.Id+"] = ")+"+state_"+Symbol(slot)+";";
        if(lines.Length!=0)lines=" {string label=labels[i];"+lines+"Text(label,"+top+"+"+offset+");}";
        var guard=ButtonGuard(enabledStates);
        string draw=lines.Length==0?"Text(labels[i],"+top+"+15);":lines;
        return (tops==null?Header+spec:"// widget-document-v1 compiled")+"\n"+($$"""
        {{more}}{{guard.Source}}int state_{{panel.State}} = {{initialize?.Invoke(Root(panel))??panel.Initial.GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture)}};
        var keys=new[]{ {{Q(a.Key)}}, {{Q(b.Key)}}{{keys}} };
        var labels=new[]{ {{Q(a.Key+"  "+a.Label)}}, {{Q(b.Key+"  "+b.Label)}}{{labels}} };
        string Caption()=>{{Q(panel.Screen+"  /  "+panel.State+" = ")}}+state_{{panel.State}}{{summary}};
        var ids=new[]{ {{Q(a.Id)}}, {{Q(b.Id)}}{{ids}} };
        void Press(string key)
        {
            int index=Array.IndexOf(keys,key);
            if(index<0)return;
            {{guard.BeforePress}}switch(ids[index])
            {
                case {{Q(a.Id)}}: {{Dispatch(0,"state_"+panel.State)}}break;
                case {{Q(b.Id)}}: {{Dispatch(1,"state_"+panel.State)}}break;
                {{cases}}default:return;
            }
            Console.WriteLine(Caption());
        }
        """).ReplaceLineEndings("\n")+"\n"+EmitPlayer(spec,count,top,height,draw,"state_"+panel.State,"keys","",mask:guard.Mask,ownedLoop:tops!=null);
    }

    // Keep the original player source byte-stable for the original single-screen v1
    // document. A tap captured before a change of enabled mask is stale.
    static (string Source,string BeforePress,string Mask) ButtonGuard(string?[]? states)
    {
        if(states==null||states.All(s=>s==null))return ("","","");
        var conditions=states.Select((s,i)=>(s,i)).Where(x=>x.s!=null).ToArray();
        string cases=string.Join("",conditions.Select(x=>x.i+"=>state_"+x.s+","));
        return ("bool ButtonEnabled(int i)=>i switch {"+cases+"_=>true};\n",
            "if(index<0||!ButtonEnabled(index))return;\n",
            string.Concat(conditions.Select(x=>" + \"|\" + ButtonEnabled("+x.i+")")));
    }

    static string EmitPlayer(string spec,string count,string top,string height,string draw,string gauge,string inputKeys,string layoutKey,string legend="string.Join(\" | \",labels)",string mask="",string status="Text(Caption(),h/6-12);",int[]? waits=null,string starts="",bool packed=false,string? normalize=null,bool ownedLoop=false,int[]? interruptible=null,string? layoutDigest=null,string? placement=null,bool io=false,bool spoken=false,bool scroll=false,bool references=false,bool layoutBounds=false)
    {
        static string Q(string s)=>JsonSerializer.Serialize(s);
        string hit=mask.Length==0?"i":"ButtonEnabled(i)?i:-2";
        // Parenthesize the selector: otherwise C# applies the switch to 2
        // and takes the remainder of a palette color.
        bool timed=waits!=null;
        packed &= timed;
        const string view="var pixels=System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.MemoryExtensions.AsSpan(scratch));";
        if(packed)status=status.Replace("void Status(string text,int x,int y,int width){","void Status(string text,int x,int y,int width){"+view,StringComparison.Ordinal);
        string index=mask.Length==0&&!timed?"Hit(x,y)":"buttonIndex";
        string color=(mask.Length==0?"":"buttonIndex==-2 ? 0x414952 : ")+
            (layoutKey.Length==0?index:"("+index+"%2)");
        // Store only owner-local button indices and monotonic deadlines. Never
        // capture a frame, controller, user callback or mutable output on a worker.
        // One accepted input per frame, one ordered continuation per frame.
        // Back pressure leaves the protocol slot untouched, so no false ack.
        // Only the frame owner reads or mutates game state. The Task keeps
        // no frame handle, controller, state reference or retained publish callback.
        bool asyncFrame=starts.Length>0;
        // Preserve the existing source for older synchronous documents.
        string scan=timed?$$"""
        int stride=checked(w*4),length=checked(stride*h);
            {{(packed?"if(scratch.Length!=length/4)scratch=new int[length/4];"+view:"if(scratch.Length!=length)scratch=new byte[length];\n    var pixels=scratch;")}}
            int fill=Math.Clamp({{gauge}},0,w/8)*8;
            // All bands share the same inset. Copy only a complete, identical
            // row before text compositing. Never reuse a submitted frame buffer.
            int previous=-1;
            for(int y=0;y<h;y++){
                int buttonIndex=Hit(16,y);
                int rowColor={{color}} switch{0=>0x185977,1=>0x704B94,_=>0x122431};
                int offset=y*stride;
                if(previous==rowColor&&y!=5){
                    {{(packed?"Buffer.BlockCopy(scratch,offset-stride,scratch,offset,stride);":"Buffer.BlockCopy(pixels,offset-stride,pixels,offset,stride);")}}
                    continue;
                }
                previous=rowColor;
                for(int x=0;x<w;x++){
                    int pos=offset+x*4;
                    int color=x<16||x>=w-16?0x122431:rowColor;
                    if(y<5&&x<fill)color=0x20D070;
                    pixels[pos]=(byte)(color>>16);pixels[pos+1]=(byte)(color>>8);pixels[pos+2]=(byte)color;pixels[pos+3]=255;
                }
            }
        """:$$"""
        var pixels=new byte[checked(w*h*4)];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int pos=(y*w+x)*4;
                {{(mask.Length==0?"":"int buttonIndex=Hit(x,y);")}}int color={{color}} switch{0=>0x185977,1=>0x704B94,_=>0x122431};
                if(y<5&&x<Math.Clamp({{gauge}},0,w/8)*8)color=0x20D070;
                pixels[pos]=(byte)(color>>16);pixels[pos+1]=(byte)(color>>8);pixels[pos+2]=(byte)color;pixels[pos+3]=255;
            }
        """;
        string lifetimeCode=!asyncFrame?"":$$"""
        System.Threading.Tasks.Task? outstanding=null,cancelling=null;
        System.Threading.CancellationTokenSource? lifetime=null;
        Action? publish=null;
        long generation=0,activeCall=0,deadline=long.MaxValue;
        int failurePage=-1,cancelPage=-1;
        int activeButton=-1,activePage=-1,ownerThread=Environment.CurrentManagedThreadId;
        void AssertOwner(){
            if(ownerThread!=Environment.CurrentManagedThreadId)throw new InvalidOperationException("Frame call owner changed");
        }
        void BeginFrame(int button){
            AssertOwner();
            if(outstanding!=null)throw new InvalidOperationException("Frame call already in progress");
            switch(button){
                {{starts}}
                default:{{(references?"PressIndex(button);":"Press(keys[button]);")}}return;
            }
            activeCall=checked(++generation);
            activeButton=button;activePage=page;
        }
        bool JoinFrame(out bool changed){
            changed=false;
            AssertOwner();
            var task=outstanding!;
            bool current=activeCall==generation&&activePage==page&&{{(references?"Available(activeButton,activePage,activePath)":"ButtonFor(keys[activeButton])==activeButton")}};
            if(!task.IsCompleted){
                if(lifetime!=null&&cancelling==null&&(!current||Environment.TickCount64>=deadline))
                    cancelling=lifetime.CancelAsync();
                return false;
            }
            if(cancelling is {IsCompleted:false})return false;
            string outcome;
            try{
                if(cancelling?.Exception!=null){_ = task.Exception;outcome="cancellation-handler-failed";}
                else if(task.IsFaulted){_ = task.Exception;outcome="faulted";}
                else if(task.IsCanceled){
                    // A request is not cancellation. Confirm the task and
                    // the identity of the token that stopped this invocation.
                    outcome="provider-canceled";
                    try{task.GetAwaiter().GetResult();}
                    catch(OperationCanceledException error){
                        if(lifetime?.IsCancellationRequested==true&&error.CancellationToken==lifetime.Token)
                            outcome="canceled";
                    }
                }
                else if(!current||cancelling!=null)outcome="completed-discarded";
                else { {{(references?"var restore=EnterView(activeButton,activePath);":"")}}publish!();{{(references?"restore?.Invoke(true);":"")}}changed=true;outcome="applied";Console.WriteLine(Caption());}
                // Only the terminal outcome routes. A cancellation request, a
                // discarded success or stale owner never publishes an edge.
                int destination=outcome switch{
                    "faulted" or "cancellation-handler-failed"=>failurePage,
                    "canceled" or "provider-canceled"=>cancelPage,
                    _=>-1
                };
                {{(spoken?"""if(outcome!="applied"&&audioButton==activeButton&&audioHandle.Length>0){calls.PlayClip.Invoke(audioHandle,"",false);calls.PumpClip.Invoke(audioHandle,1);audioDue=0;audioButton=-1;}""":"")}}
                if(current&&destination>=0){page=destination;changed=true;Console.WriteLine(Caption());}
                Console.WriteLine("FrameCall "+activeCall+" "+outcome);
            }finally{
                activeCall=0;{{(references?"activePath=string.Empty;":"")}}activeButton=-1;activePage=-1;
                outstanding=null;publish=null;cancelling=null;
                lifetime?.Dispose();lifetime=null;deadline=long.MaxValue;
            }
            return true;
        }
        """;
        // Only an explicitly opted-in, currently running cooperative call
        // consumes a second press. Do not enqueue it as another activation.
        bool manual=interruptible is {Length:>0};
        if(manual){
            if(!asyncFrame)throw new InvalidDataException("Cancellation requires a frame call");
            lifetimeCode+="\n"+$$"""
            bool CanInterrupt(int index)=>index is {{string.Join(" or ",interruptible!)}};
            string FrameLabel(int index{{(references?",string path":"")}})=>index==activeButton&&{{(references?"path==activePath&&":"")}}CanInterrupt(index)
                ?(cancelling==null?"[실행 중 · 다시 눌러 취소] ":"[취소 요청 중] ")+Label(index):Label(index);
            bool Interrupt(int index){
                if(index<0||activeButton!=index||activePage!=page||activeCall!=generation||
                    !CanInterrupt(index)||lifetime==null||outstanding==null)return false;
                if(cancelling==null&&!outstanding.IsCompleted){
                    cancelling=lifetime.CancelAsync();
                    Console.WriteLine("FrameCall "+activeCall+" cancel-requested");
                    return true;
                }
                // A completed task or an already pending cancellation cannot
                // consume another press. Queue that invocation normally.
                return false;
            }
            """;
            layoutKey+="+ \"|\" + activeCall + \"|\" + (cancelling!=null)";
        }
        string schedule=waits==null?"" :lifetimeCode+"\n"+$$"""
        var scratch=Array.Empty<{{(packed?"int":"byte")}}>();
        var profile=Environment.GetEnvironmentVariable("CONFECTORY_FRAME_TIMING");
        bool detailed=profile=="2",profileFrames=profile is "1" or "2";
        long Stamp()=>profileFrames?System.Diagnostics.Stopwatch.GetTimestamp():0;
        var waits=new int[]{ {{string.Join(",",waits)}} };
        int ButtonFor(string k){
            for(int i=0;i<keys.Length;i++)
                if(owners[i]==page&&keys[i]==k{{(mask.Length==0?"":"&&ButtonEnabled(i)")}})return i;
            return -1;
        }
        void ConsoleInput(string k){
            int button=ButtonFor(k);
            if(button<0)return;
            if(waits[button]>0)System.Threading.Tasks.Task.Delay(waits[button]).GetAwaiter().GetResult();
            {{(asyncFrame?"BeginFrame(button);while(outstanding!=null&&!JoinFrame(out _))System.Threading.Thread.Sleep(1);":references?"PressIndex(button);":"Press(k);")}}
        }
        var scheduled=new System.Collections.Generic.Queue<(int Button,long Due{{(references?",int Screen,string Path":"")}})>();
        bool AdvanceInput(string k{{(references?",(int Button,string Path) pointer":"")}}){
            long now=System.Environment.TickCount64;
            if(k.Length>0{{(references?"||pointer.Button>=0":"")}}){
                int index={{(references?"pointer.Button>=0?pointer.Button:":"")}}ButtonFor(k);
                if({{(references?"Available(index,page,pointer.Path)":"index>=0")}}{{(manual?references?"&&!(pointer.Path==activePath&&Interrupt(index))":"&&!Interrupt(index)":"")}})
                    scheduled.Enqueue((index,now+waits[index]{{(references?",page,pointer.Path":"")}}));
            }
            {{(asyncFrame?"if(outstanding!=null){if(!JoinFrame(out bool changed)||!changed)return false;}else":"")}}
            {
            if(!scheduled.TryPeek(out var first)||now<first.Due)return false;
            scheduled.Dequeue();
            {{(references?"if(!Available(first.Button,first.Screen,first.Path))return false;var restore=EnterView(first.Button,first.Path);":
                "string trigger=keys[first.Button];if(ButtonFor(trigger)!=first.Button)return false;")}}
            {{(io?"SoundFor(first.Button);":"")}}
            {{(asyncFrame?"BeginFrame(first.Button);":references?"PressIndex(first.Button);":"Press(trigger);")}}
            {{(references?asyncFrame?"restore?.Invoke(outstanding==null);if(outstanding!=null)activePath=first.Path;":"restore?.Invoke(true);":"")}}
            {{(asyncFrame?"if(outstanding!=null)return false;":"")}}
            }
            // A queued continuation belongs to its original live control.
            // Invalidate at the state commit that disables it, even if a
            // later input re-enables that same key before its deadline.
            for(int remaining=scheduled.Count;remaining>0;remaining--){
                var next=scheduled.Dequeue();
                if({{(references?"Available(next.Button,next.Screen,next.Path)":"ButtonFor(keys[next.Button])==next.Button")}})scheduled.Enqueue(next);
            }
            return true;
        }
        """+"\n";
        // Never add an entire idle interval on top of a busy frame. The
        // authenticated input slot wakes WaitInput earlier. When the FIFO
        // is full, leave that slot untouched and avoid spinning on its wake.
        string idle=waits==null?"calls.WaitInput.Invoke(loop,16);":$$"""
                long nowTicks=Environment.TickCount64;
                // Budget the work since Begin with a monotonic high-resolution
                // clock. Round down to WaitInput's millisecond resolution.
                var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(frameStart);
                int idleMs=(int)Math.Max(0,1000.0/60-elapsed.TotalMilliseconds);
                {{(asyncFrame?"if(!paused&&outstanding!=null){if(cancelling==null)idleMs=(int)Math.Min(idleMs,Math.Max(0L,deadline-nowTicks));}else":"")}}
                if(!paused&&scheduled.TryPeek(out var head))idleMs=(int)Math.Min(idleMs,Math.Max(0L,head.Due-nowTicks));
                long waiting=Stamp();
                if(!paused&&scheduled.Count==16)System.Threading.Thread.Sleep(idleMs);
                else calls.WaitInput.Invoke(loop,idleMs);
                frameStart=System.Diagnostics.Stopwatch.GetTimestamp();
        """;
        // The inline v1 receipt includes the generated source byte-for-byte.
        string consoleKeys=layoutKey.Length==0?"ConsoleKey.A=>\"KeyA\",ConsoleKey.B=>\"KeyB\",_=>code.ToString()":
            """ >=ConsoleKey.A and <=ConsoleKey.Z=>"Key"+code,>=ConsoleKey.D0 and <=ConsoleKey.D9=>"Digit"+((int)code-(int)ConsoleKey.D0),ConsoleKey.LeftArrow=>"ArrowLeft",ConsoleKey.RightArrow=>"ArrowRight",ConsoleKey.UpArrow=>"ArrowUp",ConsoleKey.DownArrow=>"ArrowDown",_=>code.ToString()""";
        string terminal=waits==null?"Press":"ConsoleInput";
        string take=waits==null?"calls.TakeInput.Invoke(loop)":"scheduled.Count<16?calls.TakeInput.Invoke(loop):\"{}\"";
        string pressed=waits==null?"if(key.Length>0)Press(key);":references?"bool advanced=AdvanceInput(key,pointer);":"bool advanced=AdvanceInput(key);";
        if(manual)pressed="long priorCall=activeCall;bool priorCancel=cancelling!=null;"+pressed+
            "advanced|=priorCall!=activeCall||priorCancel!=(cancelling!=null);";
        // Only the dedicated Play pipe carries EOF. Neither user input
        // nor a disconnected frame observer ends the independent game.
        string end=ownedLoop?"""
            var playEnd=Environment.GetEnvironmentVariable("CONFECTORY_FRAME_SHUTDOWN")=="stdin-eof-v1"
                ?System.Threading.Tasks.Task.Factory.StartNew(()=>{
                    try{using var reader=Console.OpenStandardInput();reader.ReadByte();}
                    catch(System.IO.IOException){}
                },System.Threading.CancellationToken.None,System.Threading.Tasks.TaskCreationOptions.LongRunning,System.Threading.Tasks.TaskScheduler.Default)
                :null;
            """:string.Empty;
        string dirty=waits==null?"key.Length>0":"advanced";
        if(scroll){
            layoutKey+=" + \"|\" + scrollRevision";
            dirty+="||scrolled";
        }
        string submit=packed?"basisRevision=calls.PresentWords.Invoke(surface,w,h,basisRevision==0?scratch:Array.Empty<int>(),layout,basisRevision);":"calls.Present.Invoke(surface,w,h,pixels,layout);";
        if(layoutBounds&&packed)submit="if(reportBounds)basisRevision=calls."+PackAlias(PresentLayout)+
            ".Invoke(surface,w,h,basisRevision==0?scratch:Array.Empty<int>(),layout,basisRevision,basisRevision==0?visibleBounds:Array.Empty<int>());else "+submit;
        var renderer=placement??$$"""
        int Hit(int x,int y){
            if(x<16||x>=w-16)return -1;
            for(int i=0;i<{{count}};i++)if(y>={{top}}&&y<{{top}}+{{height}})return {{hit}};
            return -1;
        }
        {{(packed?"void":"string")}} Draw(){
            {{scan}}
            void Text(string label,int top){{(packed?"{"+view:"{")}}
                var alpha=Convert.FromBase64String(calls.Label.Invoke(label,w-32,true));
                for(int i=0;i<alpha.Length;i++){
                    {{(timed?"if(alpha[i]==0)continue;":"")}}int pos=((top+i/(w-32))*w+16+i%(w-32))*4;
                    for(int c=0;c<3;c++)pixels[pos+c]+=(byte)((255-pixels[pos+c])*alpha[i]/255);
                }
            }
            {{status}}
            for(int i=0;i<{{count}};i++){{draw}}
            {{(packed?"if(!BitConverter.IsLittleEndian)for(int j=0;j<scratch.Length;j++)scratch[j]=System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(scratch[j]);":"return Convert.ToBase64String(pixels);")}}
        }
        """;
        return schedule+($$"""
        if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CONFECTORY_FRAME_PIPE")))
        {
            Console.WriteLine(Caption());Console.WriteLine({{legend}});
            if(Console.IsInputRedirected){while(Console.ReadLine() is string input){{terminal}}({{normalize??"input"}});}
            else while(true){
                var code=Console.ReadKey(true).Key;
                if(code==ConsoleKey.Escape)break;
                {{terminal}}(code switch{ConsoleKey.Spacebar=>"Space",{{consoleKeys}}});
            }
            return 0;
        }
        int w=0,h=0;
        string loop="",surface="",{{(packed?"":"pixels=\"\",")}}layout="";{{(packed?"long basisRevision=0;":"")}}
        {{renderer}}
        loop=calls.Open.Invoke();
        try{
            calls.EnableInput.Invoke(loop,{{inputKeys}});
            {{(scroll?"if("+inputKeys+".Length!=0||allowScroll)":"")}}calls.EnableTap.Invoke(loop);{{(scroll?"if(allowScroll)calls."+PackAlias(ScrollEnable)+".Invoke(loop);":"")}}
            surface=calls.OpenSurface.Invoke(loop);
            {{(io?"LoadSounds();if(sounds.Count>0){audioHandle=calls.Audio.Invoke(loop);calls.AppendAudio.Invoke(audioHandle,\"AAA=\");}":"")}}
            calls.ConfigureSize.Invoke(surface,{{(placement==null?"480,300":"initialWidth,initialHeight")}});
            {{(waits==null?"":"long frameStart=System.Diagnostics.Stopwatch.GetTimestamp();bool paused=false;")}}
            {{end}}while(true){
                {{idle}}{{(ownedLoop?"if(playEnd?.IsCompleted==true)return 0;":"")}}
                {{(waits==null?"if(calls.Begin.Invoke(loop)==0)continue;":"paused=calls.Begin.Invoke(loop)==0;if(paused)continue;")}}
                {{(timed?"long started=Stamp();":"")}}var size=calls.RequestedSize.Invoke(surface);
                {{(timed?"string raw="+take+";using var message=raw==\"{}\"?null:System.Text.Json.JsonDocument.Parse(raw);":"using var message=System.Text.Json.JsonDocument.Parse("+take+");")}}
                string key="";{{(references?"""(int Button,string Path) pointer=(-1,"");""":"")}}{{(scroll?"bool scrolled=false;":"")}}
                if({{(timed?"message!=null&&":"")}}message.RootElement.TryGetProperty("key",out var logical))key=logical.GetString()!;
                else if({{(timed?"message!=null&&":"")}}w>0&&w==size[0]&&h==size[1]&&message.RootElement.TryGetProperty("tap",out var tap)&&
                    tap.GetProperty("width").GetInt32()==w&&tap.GetProperty("height").GetInt32()==h&&
                    tap.TryGetProperty("layout",out var basis)&&basis.GetString()==layout{{(scroll?"&&!ScrollGesture(tap,out scrolled)":"")}}){
                    {{(references?"pointer=ResolveTap(tap);":"""
        int down=Hit(tap.GetProperty("x").GetInt32(),tap.GetProperty("y").GetInt32());
                    if(down>=0&&down==Hit(tap.GetProperty("upX").GetInt32(),tap.GetProperty("upY").GetInt32()))key=keys[down];
        """)}}
                }
                {{(timed?"long received=Stamp();":"")}}{{pressed}}
                {{(io?"if(audioDue!=0&&Environment.TickCount64>=audioDue){calls.PumpClip.Invoke(audioHandle,1200);audioDue=Environment.TickCount64+75;}":"")}}
                {{(timed?"long updated=Stamp();":"")}}if({{dirty}}||w!=size[0]||h!=size[1]){
                    w=size[0];h=size[1];
                    layout=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                        {{layoutDigest??Q(WorkerSourceRecipe.Hash(spec))}}{{layoutKey}}{{mask}}+"|"+w+"|"+h))).ToLowerInvariant();
                    {{(packed?"Draw();basisRevision=0;":"pixels=Draw();")}}
                }
                {{(timed?"long drawn=Stamp();":"")}}{{submit}}
                {{(timed?"long submitted=Stamp();":"")}}calls.Complete.Invoke(loop);{{(timed?"""
                if(profileFrames){
                    var end=Stamp();
                    if(detailed){
                        int seq=message!=null&&message.RootElement.TryGetProperty("sequence",out var sequence)?sequence.GetInt32():0;
                        Console.WriteLine($"FrameTicks {System.Diagnostics.Stopwatch.Frequency} {started} {received-started} {updated-received} {drawn-updated} {end-drawn} {idleMs} {waiting} {frameStart} {submitted} {seq} {(advanced?1:0)} {GC.GetTotalPauseDuration().Ticks} {GC.GetAllocatedBytesForCurrentThread()}");
                    }else Console.WriteLine($"FrameTicks {System.Diagnostics.Stopwatch.Frequency} {started} {received-started} {updated-received} {drawn-updated} {end-drawn}");
                }
                """:"")}}
            }
        }finally{
            {{(asyncFrame?"activeCall=0;publish=null;if(lifetime!=null&&cancelling==null)_=lifetime.CancelAsync();":"")}}
            {{(io?"if(audioHandle.Length>0)calls.CloseAudio.Invoke(audioHandle);":"")}}if(surface.Length>0)calls.CloseSurface.Invoke(surface);calls.Close.Invoke(loop);}
        """).ReplaceLineEndings("\n");
    }
}

internal sealed partial class TargetCollaborationProbe
{
    // Private launcher pipe only, after verification of the local creator.
    // Reopening compares the immutable original recipe, not later field edits.
    internal void OwnerWidget(string encoded,bool create)
    {
        lock(gate){
            if(!McpAvailable||functions==null||encoded.Length is 0 or >16384||sessions.Count!=0)
                throw new InvalidOperationException("Local template unavailable");
            var options=new JsonSerializerOptions{UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow};
            var panel=JsonSerializer.Deserialize<FunctionCreation.Panel>(Convert.FromBase64String(encoded),options);
            if(panel is not {Widget:true,Buttons:[{} first,..]}||string.IsNullOrEmpty(first.Function))
                throw new InvalidDataException("Widget declaration required");
            var value=JsonSerializer.SerializeToElement(panel);
            if(create){
                if(journal.Revision!=0||NativeMcpPlan("game-panel",functions.Marker(first.Function),value,McpRole()) is not {} plan)
                    throw new InvalidOperationException("Fresh template required");
                journal.Commit(Guid.NewGuid(),FunctionCreation.TemplateAuthor,plan.Changes);
                foreach(var b in panel.Buttons)PublishFunction(b.Function);
                PublishGameWidgets();
            }
            if(!JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(functions.InitialWidget)))
                throw new InvalidDataException("Template mismatch");
        }
    }

    object? BlankPanel(Role role)
    {
        if(functions is null||Widgets?.Bindings.Any()==true||!MenuOwner(role)||!McpTargetVisible(role,functions.EntryBody)||
           !MayWrite(new Session("",role),functions.EntryBody)||Basis(functions.EntryBody).Length!=0||
           Affected(functions.EntryBody).Length!=0||targetBodies?.Slots(functions.Anchor,journal).Any(s=>journal.Contains(s.Target))==true||
           !functions.EmptyPanel(journal.Get(functions.EntryBody)))return null;
        return functions.PanelSpec(t=>McpTargetVisible(role,t));
    }
    internal WorkerScalarProposal McpPanel(FunctionCreation.Panel panel,long revision)
    {
        lock(gate)
        {
            if(functions is null||!panel.Linked&&panel.Buttons is not [{},..])throw new InvalidOperationException("Invalid screen declaration");
            return CaptureNativeMcp("game-panel",panel.Linked?functions.EntryBody:functions.Marker(panel.Buttons[0].Function),JsonSerializer.SerializeToElement(panel),revision);
        }
    }
}
