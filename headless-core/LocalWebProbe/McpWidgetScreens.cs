using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    // A document root is a CanvasLayout. The ScreenLayout is a resolution,
    // shared by every root. Never duplicate the viewport.
    internal sealed record ScreenButton(string Id,string Label,string Key,string? Function,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] JsonElement? Binding=null);
    internal sealed record ScreenDefinition(string Root,string Id,string Title,JsonElement? Initial,ScreenButton[] Buttons,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Type=null);
    readonly List<Panel> pages=[];
    // Only seed an Action from a receipt at creation. Later edits live in the journal.
    readonly Dictionary<string,ScreenDefinition> screenDeclarations=new(StringComparer.Ordinal);
    readonly HashSet<string> typedScreenControls=new(StringComparer.Ordinal);
    internal bool RequiresBinding(string id)=>DirectButton(id)||typedScreenControls.Contains(id);
    internal bool IsScreenMarker(RevisionTarget t)=>t.ObjectId==Anchor&&t.FieldId.StartsWith("$widget-screen-v1:",StringComparison.Ordinal);
    internal RevisionTarget ScreenMarker(ScreenDefinition s)=>new(Anchor,"$widget-screen-v1:"+s.Id);
    internal bool IsGameRoot(string id)=>installed!=null&&(Root(installed)==id||pages.Any(p=>Root(p)==id));
    string DefaultSymbol(Panel p)=>p==installed?p.State:"page_"+p.Screen;
    IEnumerable<Panel> AllPages()=>installed==null?[]:new[]{installed}.Concat(pages);
    IEnumerable<Button> PageButtons(Panel p)=>(p==installed?Buttons(p):p.Buttons).Concat(Additions(p).Select(ControlLayout).Where(b=>!Archived(Control(p,b))));
    static bool ScreenName(string? s)=>s is {Length:>=1 and <=32}&&char.IsAsciiLetterUpper(s[0])&&
        s.Skip(1).All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c));
    internal bool ExpandedDeclaration(RevisionCommit frame)=>UsesExistingAction(frame)||
        LayoutSurface&&frame.Changes is [var first,..]&&IsScreenMarker(first.Target);
    string ScreenPrefix=>Qualified("Widget__");
    internal bool CanAddScreen=>LayoutSurface&&installed!=null&&GameWidgets?.FitsNewDocument(0)==true;
    // Resolve a prospective page's own value only inside this declaration.
    // It is not a navigation destination or a visible instance until commit.
    internal string? ScreenVariable(ScreenDefinition page,string? id,string type)=>
        id==ScreenPrefix+page.Id?(page.Initial.HasValue&&type==(page.Type??"int")?"page_"+page.Id:null):StateName(id,type);
    internal object? NextScreen(RevisionJournal journal,Func<RevisionTarget,bool> visible)
    {
        if(!CanAddScreen||!HasWidgetScope(journal,visible))return null;
        return new{entry=Anchor,root=Root(installed!),editableDocument="workspace_stage_screen",keys=Keys,
            emptyDocument=IOSurface,functions=FirstContracts(visible),widgetButtonCounts=ScreenCounts,ownerPrefix=ScreenPrefix,stateTypes=StateTypes,stateLimit=0,
            states=StateIds(installed!).Select(id=>new{id,name=journal.Get(new(id,"State")).Value,type=ValueType(id)})};
    }
    Panel? MakePage(ScreenDefinition d)
    {
        if(installed==null||Root(installed)!=d.Root||!ScreenName(d.Id)||!WidgetLayouts.ValidDocumentTitle(d.Title)||
            d.Title.IndexOfAny(['\u2028','\u2029'])>=0||d.Buttons is not {Length:<=InitialCapacity}||
            (d.Initial is {} seed?
                !StateInitial(d.Type??"int",seed)||d.Buttons.Length==0&&(!IOSurface||d.Type==null):
                !IOSurface||d.Type!=null||d.Buttons.Length!=0)||
            d.Buttons.Length>CapacityAfterStates(0)||!LayoutSurface&&d.Buttons.Length>2||
            d.Buttons.Any(x=>x==null)||d.Buttons.Select(x=>x.Id).Distinct().Count()!=d.Buttons.Length||
            d.Buttons.Select(x=>x.Key).Distinct().Count()!=d.Buttons.Length)return null;
        var controls=new List<Button>();
        foreach(var spec in d.Buttons){
            if(!ScreenName(spec.Id)||d.Id.Length+spec.Id.Length>=60||spec.Id=="Viewport"||!SafeLabel(spec.Label)||string.IsNullOrWhiteSpace(spec.Label)||
                !Keys.Contains(spec.Key))return null;
            if(spec.Binding is {} binding){
                if(spec.Function!=null||Navigation(binding)==null&&
                    ResolveCall(binding,variable:(id,type)=>ScreenVariable(d,id,type))==null)return null;
                controls.Add(new(spec.Id,spec.Label,spec.Key,"","",""));
                continue;
            }
            if(spec.Function==null||d.Type is not (null or "int")||
                !WidgetActions(Root(installed)).Contains(spec.Function)||!widgetFunctions.TryGetValue(spec.Function,out var fn)||
                fn.Signature.Return!="int"||fn.Signature.Args.Count!=1||fn.Signature.Args[0].Type!="int")return null;
            controls.Add(new(spec.Id,spec.Label,spec.Key,fn.Name,fn.Signature.Args[0].Name,""));
        }
        return new(Anchor,d.Id,d.Initial==null?"":d.Id,d.Initial==null?"":d.Type??"int",JsonSerializer.SerializeToElement(d.Initial),controls.ToArray(),true);
    }
    IEnumerable<RevisionChange> PageRows(Panel p,int index,ScreenDefinition d)
    {
        foreach(var c in WidgetRows(p,seeds:d.Buttons)){
            if(c.Target.FieldId==WidgetMarker||c.Target.ObjectId==Root(p)+"__Viewport")continue;
            yield return c.Target.FieldId switch{
                "DocumentTitle"=>c with{Value=JsonSerializer.SerializeToElement(d.Title)},
                "Id" when c.Target.ObjectId==Root(p)=>c with{Value=JsonSerializer.SerializeToElement(100+index)},
                "Name" when c.Target.ObjectId==Root(p)=>c with{Value=JsonSerializer.SerializeToElement(p.Screen+".0")},
                "Name"=>c with{Value=JsonSerializer.SerializeToElement(p.Screen+"."+c.Value.GetString())},
                _=>c};
        }
    }
    internal RevisionChange[]? ScreenPlan(ScreenDefinition d,Func<RevisionTarget,bool> contains,Func<RevisionTarget,RevisionValue> get)
    {
        if(!CanAddScreen||MakePage(d) is not {} p||!GameWidgets!.FitsNewDocument(p.Buttons.Length)||get(EntryBody).Value.GetString()!=WidgetEntry(installed!)||
            IsGameRoot(Root(p))||contains(ScreenMarker(d)))return null;
        var rows=PageRows(p,pages.Count,d).ToArray();
        if(!AddKeys(get,p,p.Buttons)||rows.Any(r=>!WidgetSlot(r.Target)||contains(r.Target)||names.Contains(r.Target.ObjectId)||
           names.Contains(r.Target.ObjectId[(projectNamespace.Length+2)..])))return null;
        return [new(ScreenMarker(d),0,JsonSerializer.SerializeToElement(d)),..rows];
    }
    bool ValidScreen(RevisionCommit c,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(c.WorkerOrigin==null?!CanAddScreen||c.Author is not ("owner" or "writerA"):
            c.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null})return false;
        try{
            return c.Changes[0].Value.Deserialize<ScreenDefinition>() is {} d&&ScreenPlan(d,state.ContainsKey,t=>state[t]) is {} plan&&
                plan.Length==c.Changes.Length&&plan.Zip(c.Changes).All(x=>x.First.Target==x.Second.Target&&x.Second.BaseVersion==0&&
                    JsonElement.DeepEquals(x.First.Value,x.Second.Value));
        }catch(JsonException){return false;}
    }
    void InstallScreen(RevisionCommit c)
    {
        var declaration=c.Changes[0].Value.Deserialize<ScreenDefinition>()!;
        var p=MakePage(declaration)??throw new InvalidDataException();
        pages.Add(p);
        screenDeclarations.Add(Root(p),declaration);
        foreach(var seed in declaration.Buttons)
            if(seed.Binding!=null)typedScreenControls.Add(Root(p)+"__"+seed.Id);
        WidgetSchemas.Add(Root(p),WidgetLayouts.Panel);
        GameWidgets!.DocumentRoots.Add(Root(p));
        foreach(var b in p.Buttons){
            WidgetSchemas.Add(Control(p,b),WidgetLayouts.Button);
            GameWidgets.CaptionedButtons.Add(Control(p,b));
        }
    }
}
internal sealed partial class TargetCollaborationProbe
{
    internal WorkerScalarProposal McpScreen(FunctionCreation.ScreenDefinition screen,long revision)
    {
        lock(gate){
            if(functions==null||!McpName(screen.Id))throw new InvalidOperationException("Expected a document ID");
            return CaptureNativeMcp("widget-screen",functions.ScreenMarker(screen),JsonSerializer.SerializeToElement(screen),revision);
        }
    }
}

internal sealed partial class FunctionCreation
{
    // Lower the confirmed documents to the same player loop. A transition
    // changes only the active document after the current call returns.
    string EmitPages(Func<string,string,JsonElement> read,Func<string,string> initialize,Func<string,JsonElement,Call?> route,Func<string,string,JsonElement,string>? publish)
    {
        static string Q(string text)=>JsonSerializer.Serialize(text);
        static string Strings(IEnumerable<string> values)=>string.Join(",",values.Select(Q));
        string Data(string id,string field,string type)=>publish?.Invoke(id+"#layout:"+field,type,read(id,field))??QRaw(read(id,field));
        static string QRaw(JsonElement value)=>JsonSerializer.Serialize(value);
        var docs=AllPages().ToArray();
        var inputMap=MapInputs(t=>read(t.ObjectId,t.FieldId))??throw new InvalidDataException("Invalid input actions");
        var aliases=inputMap.Physical.Routes.Where(pair=>pair.Key!=pair.Value).Select(pair=>Q(pair.Key)+"=>"+Q(pair.Value)).ToArray();
        string? normalize=aliases.Length==0?null:"input switch{"+string.Join(",",aliases)+",_=>input}";
        var buttons=docs.SelectMany((page,n)=>PageButtons(page).Select((b,i)=>
            (id:Control(page,b),owner:page,n,b,height:Height(page,i)))).ToArray();
        var vars=new System.Text.StringBuilder();
        var caption=new System.Text.StringBuilder();
        void Variable(string id,string name,string type,string? label){
            vars.AppendLine(type+" state_"+name+"="+initialize(id)+";");
            if(label!=null)caption.Append("+"+Q(" / "+label+" = ")+"+"+StateText("state_"+name,type));
        }
        foreach(var page in docs)if(page.HasState)Variable(Root(page),DefaultSymbol(page),page.Type,null);
        foreach(var (id,d) in instances)if(!Archived(id))Variable(id,Symbol(d),d.Type,d.Label==d.Id?d.Id:d.Label+" ["+d.Id+"]");
        foreach(var link in bindings.Where(b=>b.Source==null))
            Variable(Control(installed!,link.Button),link.State,link.Type,link.State);
        var routes=new Call?[buttons.Length];
        var enabledStates=new List<string?>();
        var actions=new System.Text.StringBuilder();
        var starts=new System.Text.StringBuilder();
        var labels=new List<string>();
        for(int index=0;index<buttons.Length;index++){
            var (id,page,_,b,_)=buttons[index];
            string logical=inputMap.Logical[id];
            b=b with{Key=logical.StartsWith("tap:",StringComparison.Ordinal)?"":logical};
            var value=read(id,"Action");
            if(!WidgetValue(new(id,"Action"),value))throw new InvalidDataException("Invalid screen action");
            string source=Extra(id) is {} extra?extra.Source??id:Root(page);
            if(Navigation(value) is {} screen){
                int location=Array.FindIndex(docs,p=>Root(p)==screen);
                if(location<0||location==buttons[index].n)throw new InvalidDataException("Unknown navigation");
                enabledStates.Add(null);
                actions.AppendLine($"case {index}: page={location};break;");
                labels.Add(LayoutSurface?Data(id,"Text","string"):Q(b.Key+"  ")+"+"+Data(id,"Text","string"));
                continue;
            }
            var action=routes[index]=route(id,value);
            enabledStates.Add(action?.Enabled);
            string result=StringAt(value,"result")??source;
            var symbol="state_"+StateName(result,ValueType(result));
            string code=action?.Async!=null?"":action?.Code??symbol+"=calls."+widgetFunctions[value.GetProperty("$ref").GetString()!].Name+".Invoke("+symbol+");";
            string transition="";
            if(StringAt(value,"next") is {} next){
                int dest=Array.FindIndex(docs,d=>Root(d)==next);
                if(dest<0)throw new InvalidDataException("Unknown screen");
                if(StringAt(value,"nextElse") is {} other){
                    int fallback=Array.FindIndex(docs,d=>Root(d)==other);
                    if(fallback<0||action?.NextCondition==null)throw new InvalidDataException("Unknown false branch");
                    transition="page=state_"+action.NextCondition+"?"+dest+":"+fallback+";";
                }else transition=(action?.NextCondition is {} flag?"if(state_"+flag+")":"")+"page="+dest+";";
            }
            if(action?.Async!=null){
                int Route(string name){
                    if(StringAt(value,name) is not {} target)return -1;
                    int destination=Array.FindIndex(docs,d=>Root(d)==target);
                    return destination>=0?destination:throw new InvalidDataException("Missing asynchronous outcome screen");
                }
                starts.AppendLine(action.BeginFrame(index,transition,Route("onFault"),Route("onCanceled")));
            }
            else actions.AppendLine("case "+index+": "+code+transition+"break;");
            labels.Add(LayoutSurface?Data(id,"Text","string")+"+\"  \"+"+StateText(symbol,ValueType(result)):
                Q(b.Key+"  ")+"+"+Data(id,"Text","string")+"+"+Q(" / "+read(result,"State").GetString()+
                (instances.TryGetValue(result,out var state)&&state.Label!=state.Id?" ["+state.Id+"]":"")+" = ")+"+"+symbol);
        }
        string Each(Func<Panel,string> value)=>string.Join(",",docs.Select((p,i)=>i+" => "+value(p)));
        var guard=ButtonGuard(enabledStates.ToArray());
        string spec=JsonSerializer.Serialize(buttons.Select(b=>new{b.id,b.n,key=read(b.id,"KeyCode"),y=read(b.id,"Y"),call=read(b.id,"Action")}));
        var display=DisplayCode(docs,read,publish);
        int[]? waits=buttons.Select(b=>read(b.id,"Action").TryGetProperty("waitMilliseconds",out var ms)?ms.GetInt32():0).ToArray();
        if(!LayoutSurface&&starts.Length==0&&!waits.Any(ms=>ms>0))waits=null;
        var interruptible=buttons.Select((b,i)=>(b.id,i)).Where(b=>read(b.id,"Action").TryGetProperty("cancelOnRepeat",out var flag)&&flag.ValueKind==JsonValueKind.True)
            .Select(b=>b.i).ToArray();
        var bands=LayoutSurface?"":$$"""
        int[] positions={ {{string.Join(",",buttons.Select(x=>Data(x.id,"Y","int")))}} };
        int[] heights={ {{string.Join(",",buttons.Select(x=>x.height))}} };
        int Current()=>page switch { {{Each(p=>p.Type=="int"?"state_"+DefaultSymbol(p):"0")}}, _=>throw new InvalidOperationException() };
        """;
        string inputs=IOSurface?EmitIO(buttons.Select(x=>x.id).ToArray(),routes,inputMap,read,publish,ref spec):$$"""
        var keys=new[]{ {{Strings(buttons.Select(x=>inputMap.Logical[x.id]))}} };
        var enabled=new[]{ {{Strings(inputMap.Logical.Values.Distinct())}} };
        """;
        if(IOSurface)normalize="LogicalKey(input)";
        var codeText=$$"""
        // widget-document-v1 compiled
        {{vars}}{{guard.Source}}int page=0;
        {{inputs}}
        int[] owners={ {{string.Join(",",buttons.Select(x=>x.n))}} };
        {{bands}}
        {{(ReferenceSurface?ViewScopes(docs,guard.Mask.Length!=0):"")}}
        string Caption()=>(page switch { {{Each(p=>!p.HasState?Data(Root(p),"DocumentTitle","title"):Data(Root(p),"DocumentTitle","title")+"+"+Q((docs.Length==1?"  /  "+p.State+" = ":" ["+p.Screen+"] = "))+"+"+StateText("state_"+DefaultSymbol(p),p.Type))}}, _=>"" }){{caption}}{{display.Extra}};
        string Label(int i)=>i switch { {{string.Concat(labels.Select((s,i)=>i+" => "+s+", "))}}_=>"" };
        string Legend(){
            string line="";
            for(int i=0;i<keys.Length;i++)if(owners[i]==page)line+=(line.Length==0?"":" | ")+Label(i);
            return line;
        }
        {{(ReferenceSurface?"void PressIndex(int index){":"""
        void Press(string key){
            int index=-1;
            for(int i=0;i<keys.Length;i++)if(owners[i]==page&&keys[i]==key){index=i;break;}
        """)}}
            {{guard.BeforePress}}switch(index){
                {{actions}}default:return;
            }
            {{(actions.Length==0?"":"Console.WriteLine(Caption());")}}
        }
        """;
        string top="(owners[i]==page?positions[i]*(h-54)/246:-500)";
        string buttonLabel=interruptible.Length==0?"Label(i)":ReferenceSurface?"FrameLabel(i,path)":"FrameLabel(i)";
        string? placement=LayoutSurface?EmitPlacement(docs,read,publish,buttonLabel,guard.Mask.Length!=0,display.Render,ref spec):null;
        return codeText.ReplaceLineEndings("\n")+"\n"+EmitPlayer(spec,"keys.Length",top,"heights[i]",
            "if(owners[i]==page)Text("+buttonLabel+","+top+"+(heights[i]-24)/2);","Current()","enabled","+ \"|\" + page","Legend()",guard.Mask,display.Render,waits,starts.ToString(),WordSurface,normalize,ownedLoop:true,interruptible:interruptible,
            layoutDigest:publish?.Invoke("#layout","digest",JsonSerializer.SerializeToElement(WorkerSourceRecipe.Hash(spec))),placement:placement,io:IOSurface,spoken:SpokenSurface,scroll:ScrollSurface,references:ReferenceSurface,layoutBounds:LayoutBounds);
    }
}
