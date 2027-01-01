using Confectory.Headless.Legacy;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// The primitive C# subset uses the same ABI as shared execution. Outputs are
// trailing out pins, never inputs to one another. Validate again on replay.
internal sealed partial class FunctionCreation
{
    static bool ExpressionPin(Parameter p)=>p.Type is "bool" or "int"||p.Mode==null&&ValueArrayContract.Supports(p.Type);
    internal static bool ExpressionBody(FunctionSignature sig,string source)
    {
        if(sig.Args.Count is <1 or >4||sig.Args[0].Mode!=null||sig.Args.Any(a=>a.Mode!=null&&!a.IsOut)||
           sig.Args.SkipWhile(a=>a.Mode==null).Any(a=>!a.IsOut))return false;
        var outputs=sig.Args.Where(a=>a.IsOut).ToArray();
        if(outputs.Length==0)return McpFunctionExpression.Accepts(sig,source);
        if(sig.Return is not ("bool" or "int")||sig.Args.Any(a=>!ExpressionPin(a))||
            source.Length>2304||source.Any(c=>c>127||char.IsControl(c)&&c is not ('\t' or '\n' or '\r')))return false;
        var inputs=sig.Args.Where(a=>!a.IsOut).ToList();
        var pieces=source.Trim().Split(';');
        if(pieces.Length!=outputs.Length+2||pieces[^1]!="")return false;
        for(int i=0;i<outputs.Length;i++){
            var assignment=pieces[i].Split('=',2);
            if(assignment.Length!=2||assignment[0].Trim()!=outputs[i].Name||
               !McpFunctionExpression.Accepts(new(inputs,outputs[i].Type),"return "+assignment[1].Trim()+";"))return false;
        }
        return McpFunctionExpression.Accepts(new(inputs,sig.Return),pieces[^2].Trim()+";");
    }

    internal static (JsonElement Parameters,string Body) Expressions(JsonElement parameters,JsonElement? outputs,string expression)
    {
        if(parameters.ValueKind!=JsonValueKind.Array||parameters.GetArrayLength() is <1 or >4||
           expression.Any(char.IsControl)||expression.Contains(';'))throw new InvalidDataException();
        var pins=parameters.EnumerateArray().ToList();
        if(pins.Any(p=>!Shape(p,"name","type")))throw new InvalidDataException();
        var lines=new List<string>();
        if(outputs is {} list){
            if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength()<1||list.GetArrayLength()+pins.Count>4)
                throw new InvalidDataException("One to four parameters including outputs");
            foreach(var item in list.EnumerateArray()){
                if(!Shape(item,"name","type","expression")||StringAt(item,"name") is not {} name||
                   StringAt(item,"type") is not ("int" or "bool")||
                   StringAt(item,"expression") is not {Length:>0 and <=512} code||code.Any(char.IsControl)||code.Contains(';'))
                    throw new InvalidDataException("Named typed output expression required");
                pins.Add(JsonSerializer.SerializeToElement(new{name,type=StringAt(item,"type"),mode="out"}));
                lines.Add(name+" = "+code+";");
            }
        }
        lines.Add("return "+expression+";");
        return (JsonSerializer.SerializeToElement(pins),string.Join("\n",lines));
    }

    internal FunctionSignature? ExpressionContract(RevisionTarget t,Func<RevisionTarget,RevisionValue?> get)
    {
        if(NewBody(t) is not {} name||t!=BodyTarget(name)||!TryExpression(Qualified(name),out var f)||
           f.Name!=name||composed.ContainsKey(Qualified(name))||get(Marker(name)) is not {Version:1}||
           get(ContractTarget(name)) is not {Version:1} contract||contract.Value.GetString()!=f.Signature.Format()||
           get(ImportTarget(name)) is not {Version:1} import||import.Value.GetString()!=ImportText(name,f.Signature)||
           f.Signature.Return is not ("int" or "bool")&&!ArrayReturn(f.Signature)||f.Signature.Args.Any(a=>!ExpressionPin(a)||a.Name=="calls")||
           get(t) is not {} body||!ExpressionBody(f.Signature,body.Value.GetString()!))return null;
        return f.Signature;
    }

    internal bool ExpressionChange(RevisionChange c,Func<RevisionTarget,RevisionValue?> get)=>
        c.Target.FieldId=="body:common"&&get(c.Target) is {} saved&&c.BaseVersion==saved.Version&&
        c.Value.ValueKind==JsonValueKind.String&&!JsonElement.DeepEquals(c.Value,saved.Value)&&
        ExpressionContract(c.Target,get) is {} sig&&ExpressionBody(sig,c.Value.GetString()!);

    internal object? ExpressionInfo(string id,RevisionJournal journal,Func<RevisionTarget,bool> visible,Func<RevisionTarget,bool> editable)
    {
        if(!TryExpression(id,out var f)||composed.ContainsKey(id))return null;
        var body=BodyTarget(f.Name);
        if(!visible(body)||!visible(ContractTarget(f.Name)))return null;
        var saved=journal.Get(body);
        var sig=f.Signature;
        var sites=installed==null?[]:AllPages().SelectMany(page=>PageButtons(page)
            .Select(b=>new{screen=Root(page),button=Control(page,b)}))
            .Where(x=>visible(new(x.button,"Action"))&&StringAt(journal.Get(new(x.button,"Action")).Value,"$ref")==id)
            .Select(x=>(object)new{x.screen,x.button,version=journal.Get(new(x.button,"Action")).Version,
                mapped=journal.Get(new(x.button,"Action")).Value.TryGetProperty("arguments",out _)}).ToArray();
        // The inline panel has no Widget object. Report its exact declared
        // button key only while the confirmed generated entry still matches.
        if(confirmedInlinePanel is {} panel&&approvedPanel is {} original&&visible(EntryBody)&&
           journal.Get(EntryBody).Value.GetString()==original.Body)
            sites=panel.Buttons.Where(b=>Qualified(b.Function)==id)
                .Select(b=>(object)new{entry=Anchor,screen=panel.Screen,button=b.Id,kind="inline"}).ToArray();
        var callers=composed.Where(p=>RecipeSteps(p.Value).Any(step=>StringAt(step,"id")==id)&&CanUseFunction(p.Key,visible))
            .Select(p=>p.Key).ToArray();
        return new{function=id,name=f.Name,site=body.ObjectId,field=body.FieldId,bodyVersion=saved.Version,signature=sig.Format(),
            parameters=sig.Args.Where(a=>!a.IsOut).Select(a=>new{a.Name,a.Type,collection=HelperAction.ArraySpec(a.Type)}),type=sig.Return,
            outputs=sig.Args.Where(a=>a.IsOut).Select(a=>new{a.Name,a.Type}),buttons=sites,compositions=callers,
            versionedChange=installed!=null&&BoundSlot(id)==null&&sig.Args.All(p=>Primitive(p.Type))&&!frameFunctions.ContainsKey(id)?new{
                tool="workspace_stage_function",site=WidgetRoot,
                rule="Declare a fresh public name and expression. Choose one adopt[] format per proposal: mapped widget.controls {id,version,function,signature,pins} or up to 30 widget.compositions {body:id,version,signature,uses}. Select uses from adoptable by lexical owner and cell. Include pins {oldName:newName} on each use. Each body is one review unit. Complete typed permutation, including outputs. Other callers, modules, packs and private tools stay on original contract. Undo restores links only. After full acceptance and approved Build check workspace_changes(task).actionAdoption to register a separate personal Action."}:null,
            coverage="Confirmed direct Widget, exact inline panel and composition references only. Read common body using workspace_read(site,field).",
            edit=editable(body)?"workspace_stage_function with function, site, name, signature, revision, bodyVersion, type, expression and all outputs in order (omit if none). Only the common body changes.":null};
    }
}

internal sealed partial class TargetCollaborationProbe
{
    FunctionSignature? EditableExpression(Role role,RevisionTarget body)
    {
        if(!MenuOwner(role)||journal.IsUncertain||functions?.NameForImplementation(body.ObjectId) is not {} name||
           !McpTargetVisible(role,functions.ContractTarget(name))||!McpTargetVisible(role,body)||
           !MayWrite(new Session("",role),body)||Basis(body).Length!=0||Affected(body).Length!=0||
           targetBodies?.Slots(body.ObjectId,journal).Any(s=>journal.Contains(s.Target))==true)return null;
        return functions.ExpressionContract(body,t=>journal.Contains(t)?journal.Get(t):null);
    }

    internal WorkerScalarProposal McpEditExpression(string function,string site,string name,string signature,
        long bodyVersion,string type,string expression,JsonElement? outputs,long revision)
    {
        lock(gate){
            var t=new RevisionTarget(site,"body:common");
            if(!McpName(name)||EditableExpression(McpRole(),t) is not {} sig||functions!.ContractTarget(name).ObjectId!=function||
               functions.BodyTarget(name)!=t||sig.Format()!=signature||sig.Return!=type||Version(t)!=bodyVersion)
                throw new InvalidOperationException("Inspect current common project expression and signature");
            var inputs=JsonSerializer.SerializeToElement(sig.Args.Where(a=>!a.IsOut).Select(a=>new{name=a.Name,type=a.Type}));
            var proposed=FunctionCreation.Expressions(inputs,outputs,expression);
            if(!JsonElement.DeepEquals(proposed.Parameters,JsonSerializer.SerializeToElement(FunctionCreation.ParameterDocument(sig))))
                throw new InvalidOperationException("Keep all named outputs and their declaration order");
            return CaptureNativeMcp("expression-edit",t,JsonSerializer.SerializeToElement(proposed.Body),revision);
        }
    }
}
