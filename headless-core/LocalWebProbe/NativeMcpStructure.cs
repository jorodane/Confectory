using System.Text.Json;
using Confectory.Headless.Legacy;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;

// Local MCP proposals reuse native plans and the existing owner Review,
// target-only negotiation and journal commit paths. This record is in
// memory only. No tool may supply a journal frame or choose a subset of
// its dependent changes.
internal sealed partial class TargetCollaborationProbe
{
    internal sealed record McpNativePlan(string Kind,string Subject,RevisionChange[] Changes,JsonElement[] Before,
        TargetBasis[] Targets,TargetBasis[] Basis,TargetBasis[] Affected,FunctionCreation.CallSite? Site=null,FunctionCreation.Panel? Panel=null,FunctionCreation.Binding? Binding=null,JsonElement? Adoption=null);

    static bool SameChanges(RevisionChange[] a,RevisionChange[] b)=>a.Length==b.Length&&a.Zip(b).All(pair=>
        pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&
        JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    static TargetBasis BasisOf(RevisionChange change)=>new(change.Target.ObjectId,change.Target.FieldId,change.BaseVersion);
    static RevisionTarget Key(TargetBasis item)=>new(item.Id,item.Field);

    McpNativePlan? NativeMcpPlan(string kind,RevisionTarget target,JsonElement value,Role role,string? callSite=null,bool media=false)
        =>McpAvailable?NativeEditPlan(kind,target,value,role,callSite,media):null;

    // Owner submissions and reviewed proposals prove the same native rows.
    // Only the proposal channel requires an enrolled helper connection.
    McpNativePlan? NativeEditPlan(string kind,RevisionTarget target,JsonElement value,Role role,string? callSite=null,bool media=false)
    {
        if(journal.IsUncertain||!FullRole(role)||!role.Write||(semantic is null&&!kind.StartsWith("method-",StringComparison.Ordinal)&&kind is not ("script-region" or "script-field" or "script-batch" or "script-pin" or "motion" or "language" or "game-function" or "game-panel" or "widget-binding" or "composition-edit" or "composition-batch" or "widget-presence" or "widget-button" or "widget-screen" or "widget-state" or "widget-function" or "widget-call" or "reference-function" or "expression-edit")))return null;
        JsonElement? adoption=null;
        FunctionCreation.Binding? binding=null;
        FunctionCreation.Panel? panel=null;
        FunctionCreation.CallSite? site=null;
        var author=new Session("",role);
        RevisionChange[] changes;
        TargetBasis[] targets,basis,affected;
        string subject;
        switch(kind)
        {
            case "method-forward" or "method-bind" or "method-slot" or "method-provider" or "method-target" or "method-module" or "method-assign":
                if(MethodPlan(kind,target,value,role) is not {Length:>0} method)return null;
                changes=method;targets=[BasisOf(method[0])];basis=Basis(target);affected=Affected(target);
                subject=kind is "method-forward" or "method-bind" or "method-slot" or "method-module" or "method-provider"?method[1].Target.ObjectId:target.ObjectId;
                break;
            case "script-region":{
                if(!blueprints.IsRelocation(target)||!BlueprintRelocation.SequenceValue(value)||
                    blueprints.FindScope(target.ObjectId) is not {} scope||!PinScope(role,scope)||!MayWrite(author,target)||
                    !blueprints.Available(target,journal)||blueprints.Plan(target,value,journal) is not [var regionEdit])return null;
                changes=[regionEdit];targets=[BasisOf(regionEdit)];basis=Basis(target);affected=Affected(target);
                if(!affected.All(t=>CanReceive(role,Key(t))))return null;
                subject=scope.Id+" · "+scope.Insertion!.Relocation.ReviewTitle(value,scope.View(journal));
                break;
            }
            case "script-field":{
                if(blueprints.Find(target) is not {} edge||journal.Contains(target)||
                    blueprints.FindScope(target.ObjectId) is not {} scope||!PinScope(role,scope)||!MayWrite(author,target)||
                    scope.Insertion!.ReadField(edge,value,id=>ActiveEntry(role,id)&&FieldVisible(scope.Id,id),journal)?.Read is not {} read||
                    blueprints.Plan(target,value,journal) is not [var fieldEdit]||fieldEdit.Target!=target)return null;
                changes=[fieldEdit];targets=[BasisOf(fieldEdit)];basis=Basis(target);affected=Affected(target);
                if(!affected.All(t=>CanReceive(role,Key(t))))return null;
                subject=read.Label+" · "+edge.From+" → "+edge.To;
                break;
            }
            case "script-batch":{
                if(value.ValueKind!=JsonValueKind.Array||value.Deserialize<McpChange[]>() is not {Length:>=2 and <=8} pinRows)return null;
                changes=pinRows.Select(edit=>new RevisionChange(new(edit.Id,edit.Field),edit.Version,edit.Value)).ToArray();
                targets=changes.Select(BasisOf).ToArray();
                if(changes[0].Target!=target||!PinGroup(targets))return null;
                basis=PinBasis(targets);affected=[];
                if(!CurrentPinGroup(author,targets,basis)||!PinPlan(changes))return null;
                subject=CurrentPin(role,target)!.Caller+" · 연결 "+changes.Length+"개";
                break;
            }
            case "script-pin":{
                if(value.ValueKind!=JsonValueKind.Object||CurrentPin(role,target) is not {} pin||
                    blueprints.Plan(target,value,journal) is not [var pinEdit]||pinEdit.Target!=target||
                    pinEdit.BaseVersion!=pin.Version)return null;
                changes=[pinEdit];targets=[BasisOf(pinEdit)];basis=Basis(target);affected=Affected(target);
                if(!affected.All(t=>CanReceive(role,Key(t))))return null;
                subject=string.Join(" · ",new[]{pin.Caller,pin.Cell,pin.Function,pin.Name+" ("+pin.Type+")"}.Where(t=>t.Length!=0));
                break;
            }
            case "motion":{
                var pair=rigAssets?.Pair(target.ObjectId);
                if(pair?.Rig!=target||!pair!.ActionPlayback||!CanReadRig(role,pair)||!CanReceive(role,target)||
                    !MayWrite(author,target)||!pair.AcceptsMotion(value)||!RigAssetCatalog.Valid(RigAssetCatalog.RigType,value)||!Valid(target,value))return null;
                var basisDoc=JsonNode.Parse(journal.Get(target).Value.GetString()!)!;
                var next=JsonNode.Parse(value.GetString()!)!;
                var clips=next["actions"]!.AsArray();
                var initial=basisDoc["actions"]!.AsArray();
                if(initial.Count!=clips.Count)return null;
                string? changed=null;
                for(int i=0;i<clips.Count;i++){
                    var a=initial[i]!;var b=clips[i]!;
                    if(JsonNode.DeepEquals(a,b))continue;
                    if(changed!=null)return null;
                    changed=a["id"]!.ToString();
                    ApplyPlayback(a,b.AsObject());
                }
                if(changed==null||!JsonNode.DeepEquals(basisDoc,next))return null;
                changes=[new(target,Version(target),value)];targets=[BasisOf(changes[0])];
                basis=Basis(target);affected=Affected(target);subject=changed;break;
            }
            case "expression-edit":
                if(EditableExpression(role,target) is not {} sig||value.ValueKind!=JsonValueKind.String||
                    !FunctionCreation.ExpressionBody(sig,value.GetString()!)||!Valid(target,value)||
                    JsonElement.DeepEquals(journal.Get(target).Value,value))return null;
                changes=[new(target,Version(target),value)];targets=[BasisOf(changes[0])];basis=[];affected=[];
                subject=functions!.ContractTarget(functions.NameForImplementation(target.ObjectId)!).ObjectId;break;
            case "language":
                if(PlanLanguage(author,value) is not {} translations||translations[0].Target!=target)return null;
                changes=translations;targets=changes.Select(BasisOf).ToArray();basis=[];affected=[];
                subject=target.ObjectId;break;
            case "composition-batch":{
                if(functions==null||value.ValueKind!=JsonValueKind.Array||value.GetArrayLength() is <2 or >32)return null;
                var pairs=new List<RevisionChange>();
                foreach(var item in value.EnumerateArray()){
                    if(item.ValueKind!=JsonValueKind.Object||!item.TryGetProperty("function",out var id)||
                       id.ValueKind!=JsonValueKind.String||!item.TryGetProperty("version",out var version)||
                       version.ValueKind!=JsonValueKind.Number||!version.TryGetInt64(out var v)||
                       !item.TryGetProperty("edit",out var itemEdit)||item.EnumerateObject().Count()!=3)return null;
                    var t=new RevisionTarget(id.GetString()!,FunctionCreation.Rewire);
                    if(!functions.IsRewire(t)||Version(t)!=v||PlanChain(author,t,itemEdit) is not [var cmd,var graph])return null;
                    pairs.Add(cmd);pairs.Add(graph);
                }
                changes=pairs.ToArray();
                var commands=functions.FlowPairs(changes).Select(p=>p.Command).ToArray();
                targets=commands.Select(BasisOf).ToArray();basis=[];affected=[];
                if(changes[0].Target!=target||!CurrentFlowBundle(author,targets,basis)||!functions.SharedContracts(commands))return null;
                subject=string.Join(", ",targets.Select(t=>t.Id.Split("::").Last()));break;
            }
            case "composition-edit":
                if(functions?.IsRewire(target)!=true||PlanChain(author,target,value) is not {} edit)return null;
                changes=edit;targets=[BasisOf(changes[0])];basis=Basis(target);affected=Affected(target);
                subject=target.ObjectId;break;
            case "widget-presence":
                if(functions is null||!WidgetOwner(role)||functions.GameWidgets!=Widgets||
                    functions.BindingSpec(journal,t=>McpTargetVisible(role,t),true)==null||!MayWrite(author,target)||
                    functions.MembershipPlan(target,value,journal.Revision,journal.Get) is not {} membership)return null;
                changes=membership;targets=[BasisOf(changes[0])];basis=Basis(target);affected=Affected(target);
                subject=value.GetProperty("Id").GetString()!;break;
            case "widget-button":
                if(functions is null||!WidgetOwner(role)||functions.GameWidgets!=Widgets||
                    functions.BindingSpec(journal,t=>McpTargetVisible(role,t),true)==null||
                    value.Deserialize<FunctionCreation.ButtonDefinition>() is not {} button||
                    !functions.CanRoute(button.Action,t=>McpTargetVisible(role,t))||
                    functions.ButtonPlan(button,journal.Contains,journal.Get) is not {} controls||controls[0].Target!=target||
                    CatalogContains(controls[1].Target.ObjectId)||!MayWrite(author,target))return null;
                changes=controls;targets=[BasisOf(controls[0])];basis=Basis(target);affected=Affected(target);
                subject=controls[1].Target.ObjectId;break;
            case "widget-screen":
                if(functions is null||!WidgetOwner(role)||functions.GameWidgets!=Widgets||
                    functions.BindingSpec(journal,t=>McpTargetVisible(role,t),true)==null||
                    value.Deserialize<FunctionCreation.ScreenDefinition>() is not {} page||
                    functions.ScreenPlan(page,journal.Contains,journal.Get) is not {} rows||rows[0].Target!=target||
                    rows.Skip(1).Any(c=>CatalogContains(c.Target.ObjectId))||!MayWrite(author,target)||
                    page.Buttons.Any(b=>b.Binding is {} call?!functions.CanRoute(call,t=>McpTargetVisible(role,t),declaring:page):
                        !functions.VisibleScreenFunction(b.Function!,t=>McpTargetVisible(role,t))))return null;
                changes=rows;targets=[BasisOf(rows[0])];basis=Basis(target);affected=Affected(target);
                subject=rows[1].Target.ObjectId;break;
            case "widget-state":
                if(functions is null||!MenuOwner(role)||functions.GameWidgets!=Widgets&&!(functions.GameWidgets==null&&Widgets?.IOEnabled==true)||
                    (functions.GameWidgets==null?BlankPanel(role)==null:functions.BindingSpec(journal,t=>McpTargetVisible(role,t),true)==null)||
                    value.Deserialize<FunctionCreation.StateDefinition>() is not {} state||
                    functions.StatePlan(state,journal.Contains,journal.Get) is not {} slots||slots[0].Target!=target||
                    CatalogContains(slots[1].Target.ObjectId)||!MayWrite(author,target))return null;
                changes=slots;targets=[BasisOf(slots[0])];basis=Basis(target);affected=Affected(target);
                subject=slots[1].Target.ObjectId;break;
            case "reference-function":
                if(functions==null||!CanDeclareReference(role)||!value.TryGetProperty("reference",out var request)||
                    functions.ReadReference(request)?.Reference is not {} link||
                    ReferenceAuthoring(role,link.Owner,false)==null||!ActiveEntry(role,link.Schema)||
                    link.Operation=="supply"&&!functions.VisibleSupply(link,t=>McpTargetVisible(role,t))||
                    link.Operation is "read" or "method" or "list"&&(link.Port==null||!functions.CanReadPort(link.Port,t=>McpTargetVisible(role,t)))||
                    link.Port is {} change&&!FunctionCreation.ListWritable(change,t=>MayWrite(author,t))||
                    link.Port is {Method.Write:not "$none"} port&&!MayWrite(author,new(port.Owner,port.Field))||
                    link.Operation is not ("supply" or "read" or "method" or "list")&&!VisibleList(role,new(link.Owner,link.Field))||
                    functions.Plan(target,value,journal.Contains) is not {Length:3} provider||
                    !MayWrite(author,target)||!reservations.Available(target,journal.Contains))return null;
                changes=provider;targets=[BasisOf(changes[0])];basis=Basis(target);affected=Affected(target);
                subject=changes[1].Target.ObjectId;break;
            case "widget-function":
                if(value.TryGetProperty("adopt",out var selection)){
                    adoption=selection.Clone();
                    value=value.GetProperty("declaration");
                }
                if(functions is null||(functions.WidgetRoot==null
                    ?!IndependentDeclaration(role)
                    :!WidgetOwner(role)||functions.GameWidgets!=Widgets||functions.BindingSpec(journal,t=>McpTargetVisible(role,t),true)==null)||
                    functions.WidgetFunctionPlan(target,value,journal.Contains,t=>McpTargetVisible(role,t),t=>MayWrite(author,t)) is not {} declaration||
                    !MayWrite(author,target)||!reservations.Available(target,journal.Contains))return null;
                changes=declaration;targets=[BasisOf(changes[0])];basis=Basis(target);affected=Affected(target);
                subject=changes[1].Target.ObjectId;
                if(adoption is {} moves){
                    bool Allowed(RevisionTarget t)=>GameButton(t)&&MayWrite(author,t)&&McpTargetVisible(role,t)&&
                        journal.Contains(t)&&functions.CanRoute(journal.Get(t).Value,k=>McpTargetVisible(role,k));
                    if(functions.WidgetRoot==null||functions.MarkerName(target) is not {} created||
                       (FunctionCreation.GraphRows(moves)?
                            functions.AdoptGraphs(created,declaration,moves,journal.Revision,
                                t=>journal.Contains(t)?journal.Get(t):null,t=>McpTargetVisible(role,t),t=>MayWrite(author,t)):
                            functions.Adopt(created,declaration,moves,journal,Allowed)) is not {} edges)return null;
                    changes=[..declaration,..edges];
                    affected=[..affected,..edges.Select(BasisOf)];
                }
                break;
            case "widget-call":
                if(functions is null||!WidgetOwner(role)||functions.GameWidgets!=Widgets||
                    functions.BindingSpec(journal,t=>McpTargetVisible(role,t),true)==null||
                    value.Deserialize<McpChange[]>() is not {Length:>=1 and <=8} routes||(!media&&routes.Length>4))return null;
                changes=routes.Select(c=>new RevisionChange(new(c.Id,c.Field),c.Version,c.Value)).ToArray();
                if(changes[0].Target!=target||changes.Any(c=>media&&DirectMedia(c.Target)?
                    !MediaSlotAvailable(role,c.Target)||!Valid(c.Target,c.Value):
                    !(GameButton(c.Target)||!media&&GameInput(c.Target))||!McpTargetVisible(role,c.Target,media)||
                    !(GameInput(c.Target)|| (GameDisplay(c.Target)?functions.CanDisplay(c.Target.ObjectId,c.Value,journal):functions.CanRoute(c.Value,t=>McpTargetVisible(role,t),media)))||!Valid(c.Target,c.Value)||
                    JsonElement.DeepEquals(journal.Get(c.Target).Value,c.Value)))return null;
                targets=changes.Select(BasisOf).ToArray();basis=[];affected=[];
                if(!CurrentTableGroup(author,targets,basis)||!functions.ValidInputs(changes,t=>journal.Get(t).Value))return null;
                subject=functions.WidgetRoot!;break;
            case "widget-binding":
                if(functions is null||!WidgetOwner(role)||functions.GameWidgets!=Widgets||
                    (binding=value.Deserialize<FunctionCreation.Binding>())==null||
                    functions.BindingSpec(journal,t=>McpTargetVisible(role,t),true)==null||
                    functions.BindingPlan(binding,journal.Contains,journal.Get) is not {} addition||addition[0].Target!=target||
                    !MayWrite(author,target)||!reservations.Available(target,journal.Contains))return null;
                changes=addition;targets=[BasisOf(addition[0])];basis=Basis(target);
                affected=[..Affected(target),new(binding.Source??binding.Root,"Initial",Version(new(binding.Source??binding.Root,"Initial")))];
                subject=addition[1].Target.ObjectId;break;
            case "game-panel":
                if(functions is null||BlankPanel(role)==null||(panel=value.Deserialize<FunctionCreation.Panel>())==null||
                    functions.PanelPlan(panel,journal.Contains,journal.Get(functions.EntryBody)) is not {} bundle||
                    panel.Widget&&Widgets is not (null or {IOEnabled:true})||bundle[0].Target!=target)return null;
                if(panel.Linked){
                    if(!functions.VisibleFirstPanel(panel,t=>McpTargetVisible(role,t)))return null;
                    changes=bundle;targets=[BasisOf(bundle[0])];basis=[];affected=[];subject=panel.Screen;break;
                }
                if(panel.Buttons.Select((_,i)=>bundle[4*i]).Any(c=>!MayWrite(author,c.Target)||
                        !reservations.Available(c.Target,journal.Contains)))return null;
                changes=bundle;targets=[BasisOf(bundle[0])];basis=Basis(target);
                affected=panel.Buttons.Length==1?[..Affected(target),BasisOf(bundle[^1])]:[..Affected(target),BasisOf(bundle[4]),..Basis(bundle[4].Target),..Affected(bundle[4].Target),BasisOf(bundle[^1])];
                subject=panel.Screen;break;
            case "game-function":
                if(functions?.MarkerName(target) is not {} name||target!=functions.Marker(name)||
                    !MayWrite(author,target)||!reservations.Available(target,journal.Contains)||
                    GameSites(role).SingleOrDefault(c=>c.Id==callSite) is not {} selectedSite||
                    functions.GamePlan(target,value,journal.Contains,journal.Get(functions.EntryBody),selectedSite) is not {} game)return null;
                changes=game;targets=[BasisOf(game[0])];basis=Basis(target);
                affected=[..Affected(target),BasisOf(game[^1])];
                site=selectedSite;subject=game[1].Target.ObjectId;break;
            case "declaration":
            case "declaration-group":
                if(semantic!.Marker(target) is not { } marker||marker.Name.Contains('/')||semantic.Transfer(target) is not null||
                    (semantic.BundleChild(target) is not null)!=(kind=="declaration-group")||
                    !MayWrite(author,target)||!reservations.Available(target,journal.Contains)||Version(target)!=0||
                    semantic.Plan(target,value,key=>journal.Contains(key)?journal.Get(key):null) is not {Length:>=3 and <=8} creationPlan)return null;
                // A new declaration may select a proven existing direct
                // metadata-only parent. Its presence revision joins the
                // namespace claim preflight, but the engine retains the
                // complete ancestry proof at every stage.
                var parentGuard=new List<TargetBasis>();
                if(value.TryGetProperty("parent",out var selected))
                {
                    string parent=selected.GetString()!;
                    var parentTarget=new RevisionTarget(parent,SemanticDeclarationCreation.Presence);
                    if(!role.Read.Contains(parent)||!CanReceive(role,parentTarget))return null;
                    parentGuard.Add(new(parent,parentTarget.FieldId,Version(parentTarget)));
                }
                changes=creationPlan;targets=[BasisOf(changes[0])];basis=Basis(target);
                affected=Affected(target).Concat(parentGuard).Distinct().ToArray();
                subject=kind=="declaration-group"?marker.Name+" / "+semantic.BundleChild(target):marker.Name;break;
            case "view-group" or "view-layout" or "view-target":{
                if(PlanViewEdit(kind,role,target,value) is not {} layoutChanges)return null;
                changes=layoutChanges;targets=[BasisOf(changes[0])];basis=Basis(target);affected=Affected(target);
                subject=kind=="view-group"?changes[1].Target.ObjectId:target.ObjectId;break;
            }
            case "project-view":{
                var views=catalog.ViewSettings;
                if(views.Marker(target) is not {} local||!MayWrite(author,target)||!reservations.Available(target,journal.Contains)||
                    !CompatiblePlacement(role,target,value)||views.Plan(target,value,journal.Contains) is not {Length:2} viewChanges||
                    !value.TryGetProperty("target",out var obj)||obj.GetString() is not {} destination||
                    !ViewDestination(role,destination)||value.GetProperty("main").ValueKind!=JsonValueKind.Null)return null;
                if(value.TryGetProperty("tool",out var metadata)&&ResolveEditor(metadata.GetString(),destination,
                    value.GetProperty("name").GetString()!,value.GetProperty("menu").GetString()!)==null)return null;
                var template=value.GetProperty("template").GetString();
                if(template!=null&&(!VisibleReference(role,template)||views.Menu(template)==null||
                    value.GetProperty("menu").ValueKind!=JsonValueKind.Null))return null;
                changes=viewChanges;targets=[BasisOf(changes[0])];basis=Basis(target);affected=Affected(target);
                subject=views.Id(local);break;
            }
            case "schema-add":
                if(!McpSchemaAllowed(role)||creation!.MarkerName(target) is not {} addKey||!creation.IsAddField(addKey))return null;
                string addedTo=creation.SchemaFor(addKey);
                if(!VisibleReference(role,addedTo)||semantic?.TypedTransfer?.Destination(addedTo)!=null||
                    contracts?.HasSignatureUse(addedTo)==true||creation.McpFieldTarget(addedTo,value,journal)!=target||
                    !MayWrite(author,target)||!creation.Available(target,journal)||!reservations.Available(target,journal.Contains)||
                    creation.Plan(target,value,journal) is not {Length:>=3 and <=8} additionPlan||
                    additionPlan[1..^1].Any(c=>!VisibleReference(role,c.Target.ObjectId)||
                        semantic?.TypedTransfer?.Destination(c.Target.ObjectId)!=null||
                        creation.SchemaForObject(journal,c.Target.ObjectId)!=addedTo))return null;
                changes=additionPlan;targets=[new(target.ObjectId,target.FieldId,Version(target))];
                basis=Basis(target);affected=Affected(target);
                subject=addedTo+" · "+SchemaAddTarget.Read(value).Name;
                break;
            case "object":
                if(creation?.MarkerName(target) is {} key&&creation.McpPair(key,value)){
                    if(!MayWrite(author,target)||!creation.Available(target,journal)||!reservations.Available(target,journal.Contains)||
                        creation.Plan(target,value,journal) is not {Length:>=4 and <=8} pairPlan)return null;
                    changes=pairPlan;targets=[BasisOf(pairPlan[0])];basis=Basis(target);affected=Affected(target);
                    subject=creation.Id(key).Split("::").Last();break;
                }
                if(creation?.MarkerName(target) is not { } reuse||!creation.IsReuse(reuse)||reuse.Contains('/')&&!WidgetLayouts.IsIO(creation.SchemaFor(reuse))||
                    creation.McpReusable(creation.SchemaFor(reuse),journal) is not { } schema||
                    !role.Read.Contains(schema.Id)||semantic!.Retired(schema.Id)||
                    !MayWrite(author,target)||!creation.Available(target,journal)||!reservations.Available(target,journal.Contains)||
                    creation.Plan(target,value,journal) is not {Length:>=4 and <=11} objectPlan||objectPlan.Length>9&&schema.Id!=WidgetLayouts.SoundType)return null;
                changes=objectPlan;
                // The native reuse command's logical basis is the
                // current schema-state version, not the new marker's
                // journal base version (which is always zero).
                targets=[new(target.ObjectId,target.FieldId,Version(target))];basis=Basis(target);
                affected=Affected(target).Append(new(schema.Id,"$schema-state",schema.Version)).Distinct().ToArray();
                subject=creation.Id(reuse).Split("::").Last();break;
            case "relation":
                if(!SemanticDeclarationCreation.IsRelation(target)||!MayWrite(author,target)||journal.Contains(target)||
                    !semantic!.CanCreateRelation(target,value)||!semantic.ValidMetadata(target,value))return null;
                // New eligible root-owned relationship only. Endpoint
                // existence/cycle proof remains the native Save contract.
                changes=[new(target,0,value)];targets=[BasisOf(changes[0])];basis=Basis(target);
                affected=Affected(target);
                subject=target.ObjectId.Split("::").Last();break;
            case "remove-group":
                if(target.FieldId!=SemanticDeclarationCreation.Presence||semantic!.BundlePlan(target.ObjectId) is not {Restore:false}||
                    StructuralPlan(author,target.ObjectId) is not { } group||group.Targets.Length is <2 or >8||
                    group.Inverse.Any(change=>change.Value.ValueKind!=JsonValueKind.False))return null;
                // Only deletion of one exact admitted closure, not a
                // transfer, partial group, arbitrary mixed edit or
                // inferred dependency migration. Normal human Undo remains.
                changes=group.Inverse;targets=group.Targets;basis=group.Basis;affected=[];
                subject=target.ObjectId.Split("::").Last();break;
            default:return null;
        }
        if(changes.Length<1||changes.Length>(adoption!=null||kind=="composition-batch"?64:kind=="method-module"?18:kind=="widget-screen"?RevisionJournal.MaxDeclarationRows:kind=="widget-button"?22:kind=="object"?11:binding!=null?32:panel==null?8:panel.Wiring!=null?RevisionJournal.MaxDeclarationRows:panel.Widget?64:9)||targets.Length+basis.Length+affected.Length>64||
            changes.Select(c=>c.Target).Distinct().Count()!=changes.Length||
            !targets.All(t=>CanReceive(role,Key(t)))||!basis.All(t=>CanReceive(role,Key(t))))return null;
        if(creation?.Lifetime?.Valid(changes,creation)==false)return null;
        var before=changes.Select(change=>kind is "script-batch" or "script-pin"?CurrentPin(role,change.Target)!.Value:kind=="language"?presentation.Value(change.Target,journal).Value.Clone():kind is "view-layout" or "view-target"?catalog.ViewSettings.Value(change.Target,journal).Value.Clone():
            kind=="method-assign"?contracts!.VirtualValue(change.Target,journal).Value.Clone():
            journal.Contains(change.Target)?journal.Get(change.Target).Value.Clone():
            JsonSerializer.SerializeToElement<object?>(change.Target.FieldId==SemanticDeclarationCreation.Presence&&kind=="remove-group"?true:
                SemanticDeclarationCreation.IsRelation(change.Target)&&kind=="relation"?false:null)).ToArray();
        return new(kind,subject,changes,before,targets,basis,affected,site,panel,binding,adoption);
    }

    static JsonElement BatchValue(RevisionChange[] rows)=>JsonSerializer.SerializeToElement(
        rows.Where(c=>c.Target.FieldId==FunctionCreation.Rewire).Select(c=>new{function=c.Target.ObjectId,version=c.BaseVersion,edit=c.Value}));
    internal WorkerScalarProposal McpFlows(string site,string anchor,JsonElement rows,long revision)
    {
        lock(gate){
            if(functions==null||functions.WidgetRoot!=site||!McpName(anchor))throw new InvalidOperationException("Invalid screen contract");
            return CaptureNativeMcp("composition-batch",new(functions.ContractTarget(anchor).ObjectId,FunctionCreation.Rewire),rows,revision);
        }
    }
    WorkerScalarProposal SelectedFlows(WorkerScalarProposal proposal,int[]? selected)
    {
        var native=proposal.Native!;
        if(selected is not {Length:>0}||selected.Distinct().Count()!=selected.Length||
           selected.Any(i=>i<0||i>=native.Targets.Length)||!CurrentWorker(proposal))
            throw new InvalidOperationException("Current body selection required");
        var exact=selected.Order().SelectMany(i=>native.Changes.Skip(2*i).Take(2)).ToArray();
        var projected=CaptureNativeMcp(exact.Length==2?"composition-edit":"composition-batch",exact[0].Target,
            exact.Length==2?exact[0].Value:BatchValue(exact),proposal.Delta.Target.Revision);
        if(!SameChanges(projected.Native!.Changes,exact))throw new InvalidOperationException("Selected graph differs");
        WithdrawWorkerReviews(proposal.Task);
        return proposal with{Native=projected.Native,Delta=projected.Delta};
    }
    bool CurrentNativeMcp(WorkerScalarProposal proposal)
    {
        if(!proposal.ExternalMcp||proposal.Native is not { } captured||!McpAvailable||journal.IsUncertain)return false;
        var target=captured.Changes[0].Target;
        if(proposal.Media is {} plan&&(captured.Kind!="widget-call"||CurrentMediaCalls(plan) is not {} calls||
           !SameChanges(captured.Changes,calls.Select(c=>new RevisionChange(new(c.Id,c.Field),c.Version,c.Value)).ToArray())))return false;
        if((captured.Kind.StartsWith("method-",StringComparison.Ordinal)||captured.Binding!=null||captured.Kind=="object"&&
            (captured.Changes[0].Value.ValueKind==JsonValueKind.Array||captured.Changes.Any(c=>c.Target.FieldId=="$schema-state"&&creation?.McpReusable(c.Target.ObjectId,journal)?.Fields.Values.Any(creation.McpReference)==true))||captured.Kind is "script-region" or "script-field" or "script-batch" or "script-pin" or "motion" or "view-group" or "view-layout" or "view-target" or "project-view" or "language" or "schema-add" or "composition-edit" or "composition-batch" or "widget-presence" or "widget-button" or "widget-screen" or "widget-state" or "widget-call" or "widget-function" or "reference-function" or "expression-edit")&&proposal.Delta.Target.Revision!=journal.Revision)return false;
        var current=NativeMcpPlan(captured.Kind,target,captured.Adoption is {} adopt?JsonSerializer.SerializeToElement(new{declaration=captured.Changes[0].Value,adopt}):captured.Kind=="composition-batch"?BatchValue(captured.Changes):captured.Kind is "script-batch" or "language" or "widget-call"?
            JsonSerializer.SerializeToElement(captured.Changes.Select(c=>new McpChange(c.Target.ObjectId,c.Target.FieldId,c.BaseVersion,c.Value))):
            captured.Binding!=null?JsonSerializer.SerializeToElement(captured.Binding):captured.Panel==null?captured.Changes[0].Value:JsonSerializer.SerializeToElement(captured.Panel),roles[Tokens["writerA"]],captured.Site?.Id,proposal.Media!=null);
        return current is not null&&SameChanges(captured.Changes,current.Changes)&&
            captured.Targets.SequenceEqual(current.Targets)&&captured.Basis.SequenceEqual(current.Basis)&&
            captured.Affected.SequenceEqual(current.Affected)&&captured.Before.Zip(current.Before).All(pair=>JsonElement.DeepEquals(pair.First,pair.Second));
    }
    bool NativeReviewActive(WorkerScalarReview? review)=>review?.Proposal.Native is null||
        review.Expires>Now()&&workerReviews.ContainsKey(review.Id)&&CurrentWorker(review.Proposal);

    WorkerScalarProposal CaptureNativeMcp(string kind,RevisionTarget target,JsonElement value,long revision,string? callSite=null,bool media=false)
    {
        // Called under this project's normal gate. The MCP caller cannot
        // choose derived journal changes or preflight target lists.
        var role=McpRole();
        if(revision!=journal.Revision||NativeMcpPlan(kind,target,value,role,callSite,media) is not { } plan)
            throw new InvalidOperationException("Exact current native proposal unavailable");
        var primary=plan.Changes[0];
        var delta=new WorkerScalarDelta(new(primary.Target.ObjectId,primary.Target.FieldId,"native-mcp",
            plan.Targets[0].Version,revision,plan.Before[0]),primary.Value);
        string worker=Guid.NewGuid().ToString("N");
        return new("mcp-"+worker,worker,"local-mcp",delta,"awaiting-verification",ExternalMcp:true,Native:plan);
    }

    static object MotionSummary(JsonNode a)=>new{
        field=a["id"]!.ToString(),meaning=a["meaning"]?.ToString(),loop=a["loop"]?.GetValue<bool>(),
        frameRate=a["frameRate"]?.GetValue<int>()??a["jointTracksV1"]?.AsObject().FirstOrDefault().Value?["frameRate"]?.GetValue<int>(),
        duration=PlaybackSeconds(a)
    };
    internal object MotionChoices(string? id,bool readOnly)
    {
        lock(gate){
            var role=McpRole();
            var list=new List<object>();
            foreach(var pair in rigAssets?.Pairs??[]){
                if(!FullRole(role)||!CanReadRig(role,pair)||pair.Rig is not {} target||
                    !CanReceive(role,target)||id!=null&&target.ObjectId!=id)continue;
                var doc=journal.Get(target).Value.GetString();
                if(string.IsNullOrEmpty(doc))continue;
                list.Add(new{id=target.ObjectId,version=Version(target),playback=pair.ActionPlayback,
                    canStage=!readOnly&&pair.ActionPlayback&&MayWrite(new Session("",role),target),
                    actions=JsonNode.Parse(doc)!["actions"]!.AsArray().Select(a=>MotionSummary(a!)).ToArray()});
            }
            return new{revision=journal.Revision,rigs=list};
        }
    }
    static double PlaybackSeconds(JsonNode a)=>a["duration"]?.GetValue<double>()??
        a["deltas"]!.AsArray().Sum(d=>d!["duration"]!.GetValue<double>());
    static void ApplyPlayback(JsonNode action,JsonObject options)
    {
        if(options.ContainsKey("loop"))action["loop"]=options["loop"]?.GetValue<bool>()??throw new InvalidDataException();
        if(options.ContainsKey("frameRate")){
            int rate=options["frameRate"]?.GetValue<int>()??0;
            if(rate is <1 or >240)throw new InvalidDataException();
            action["frameRate"]=rate;
            double seconds=PlaybackSeconds(action),end=seconds;
            if(action["jointTracksV1"] is JsonObject lanes)foreach(var lane in lanes){
                lane.Value!["frameRate"]=rate;
                if(lane.Value!["keys"]!.AsArray().LastOrDefault() is {} key)
                    end=Math.Max(end,key["frame"]!.GetValue<int>()/(double)rate);
            }
            if(end>seconds)action["duration"]=end;
        }
    }
    internal WorkerScalarProposal StageMotion(McpChange[] rows,long revision)
    {
        lock(gate){
            var role=McpRole();
            if(rows is not [var row]||revision!=journal.Revision||rigAssets?.Pair(row.Id) is not {ActionPlayback:true,Rig:{} target} pair||
               row.Id!=target.ObjectId||!FullRole(role)||!CanReadRig(role,pair)||!CanReceive(role,target)||
               !MayWrite(new Session("",role),target)||Version(target)!=row.Version||row.Value.ValueKind!=JsonValueKind.Object||
               JsonNode.Parse(row.Value.GetRawText()) is not JsonObject options||options.Count==0||
               options.Any(o=>o.Key is not ("loop" or "frameRate")))throw new InvalidOperationException("Expected current writable action");
            var doc=JsonNode.Parse(journal.Get(target).Value.GetString()!)!;
            var action=doc["actions"]!.AsArray().Single(a=>a!["id"]!.ToString()==row.Field)!;
            ApplyPlayback(action,options);
            return CaptureNativeMcp("motion",target,JsonSerializer.SerializeToElement(doc.ToJsonString()),revision);
        }
    }

    internal static bool McpName(string name)=>name.Length is >=1 and <=32&&char.IsAsciiLetterUpper(name[0])&&
        name.Skip(1).All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c));
    internal WorkerScalarProposal McpAddField(string schema,JsonElement field,long revision)
    {
        lock(gate)
        {
            if(revision!=journal.Revision||!McpSchemaAllowed(McpRole())||
                creation?.McpFieldTarget(schema,field,journal) is not {} marker)
                throw new InvalidOperationException("Inspect current direct schema and explicit scalar initial value");
            return CaptureNativeMcp("schema-add",marker,field,revision);
        }
    }
    internal WorkerScalarProposal McpDeclare(string kind,string name,string description,string? group,string? parent,long revision)
    {
        lock(gate)
        {
            if(semantic is null||kind is not ("category" or "concept")||!McpName(name)||
                description.Length>1024||kind=="category"&&group is null||kind=="concept"&&group is not null)
                throw new InvalidOperationException("Bounded root-owned native declaration required");
            var value=parent is null?JsonSerializer.SerializeToElement(new{description,group}):JsonSerializer.SerializeToElement(new{description,group,parent});
            return CaptureNativeMcp("declaration",new(semantic.Anchor,"semantic:create:"+kind+":"+name),value,revision);
        }
    }
    internal WorkerScalarProposal McpDeclareGroup(string root,string description,string child,string childDescription,long revision)
    {
        lock(gate)
        {
            if(semantic is null||!McpName(root)||!McpName(child)||root.Equals(child,StringComparison.OrdinalIgnoreCase)||
                description.Length>1024||childDescription.Length>1024)throw new InvalidOperationException("Fresh native Category and Concept required");
            return CaptureNativeMcp("declaration-group",new(semantic.Anchor,"semantic:create:category:"+root+":"+child),
                JsonSerializer.SerializeToElement(new{description,group="concept",childDescription}),revision);
        }
    }
    bool ViewDestination(Role role,string id)=>FullRole(role)&&role.Write&&semantic!=null&&
        catalog.ViewSettings.Anchor is {} anchor&&VisibleReference(role,anchor)&&blueprints.TargetGraphs.ActiveScope(anchor)&&
        catalog.ViewSettings.Eligible(id)&&VisibleReference(role,id)&&Describe(role,id).Kind=="object";

    internal WorkerScalarProposal ProposeView(long revision,string name,string title,string destination,
        string? expectedSchema,string? template,string? version,string renderer,string? tool=null)
    {
        lock(gate){
            var role=McpRole();var views=catalog.ViewSettings;
            if(revision!=journal.Revision||!ViewDestination(role,destination)||!McpName(name)||title.Trim()!=title||
               title.Any(char.IsControl)||NativeProjectView.Layout(renderer)==null||
               Describe(role,destination).Schema!=expectedSchema||
               expectedSchema!=null&&!VisibleReference(role,expectedSchema)||
               (template==null?version!=null:!VisibleReference(role,template)||views.Menu(template) is not {} spec||
                   spec.Version!=version||spec.Renderer!=renderer))throw new InvalidOperationException("Check the object, schema and template contract");
            // For a template, store inheritance rather than copying its current
            // renderer. Never import editorMain, code, grants or private controls.
            var value=tool!=null?JsonSerializer.SerializeToElement(new{target=destination,template,name=title,menu=renderer,main=(string?)null,tool}):
                JsonSerializer.SerializeToElement(new{target=destination,template,name=title,
                menu=template==null?renderer:null,main=(string?)null});
            return CaptureNativeMcp("project-view",new(views.Anchor!,"view:create:"+name),value,revision);
        }
    }
    bool McpSchemaAllowed(Role role)=>FullRole(role)&&role.Write&&semantic!=null&&creation is {Pair:true}&&role.Read.Contains(creation.Anchor);

    internal WorkerScalarProposal McpCreateObject(string schema,string name,JsonElement values,long revision,JsonElement? fieldTypes)
    {
        lock(gate)
        {
            var role=McpRole();
            if(fieldTypes is {} types){
                if(!McpSchemaAllowed(role)||!McpName(schema)||!McpName(name)||types.ValueKind!=JsonValueKind.Object||
                    types.EnumerateObject().Count()!=values.EnumerateObject().Count()||
                    !types.EnumerateObject().All(t=>t.Value.ValueKind==JsonValueKind.String&&values.TryGetProperty(t.Name,out _)))
                    throw new InvalidOperationException("Supply local schema and object names and one type per initial value");
                var rows=JsonSerializer.SerializeToElement(types.EnumerateObject().Select(t=>
                    new{name=t.Name,type=t.Value,value=McpInitial(role,t.Value.GetString()!,values.GetProperty(t.Name))}).ToArray());
                var pair=creation!.McpPairTarget(schema,name,rows)??throw new InvalidOperationException("Invalid project schema or initial values");
                return CaptureNativeMcp("object",pair,rows,revision);
            }
            if(!McpName(name)||!role.Read.Contains(schema)||values.ValueKind!=JsonValueKind.Object||
                creation?.McpReuseTarget(schema,name,journal) is not { } target)
                throw new InvalidOperationException("Exact supported existing schema and typed initial values required");
            var contract=creation.McpReusable(schema,journal)!;
            if(schema==WidgetLayouts.SoundType&&Widgets?.CaptionView==true&&
               !values.TryGetProperty("StandardCaptions",out _)&&!values.TryGetProperty("ClosedCaptions",out _)){
                var initial=values.EnumerateObject().ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal);
                initial.Add("StandardCaptions",JsonSerializer.SerializeToElement(""));
                initial.Add("ClosedCaptions",JsonSerializer.SerializeToElement(""));
                values=JsonSerializer.SerializeToElement(initial);
            }
            if(contract.Fields.Values.Any(type=>creation.McpReference(type)||ValueArrayContract.Supports(type)))
                values=JsonSerializer.SerializeToElement(values.EnumerateObject().ToDictionary(row=>row.Name,
                    row=>McpInitial(role,contract.Fields.GetValueOrDefault(row.Name)??"",row.Value),StringComparer.Ordinal));
            return CaptureNativeMcp("object",target,values,revision);
        }
    }
    // Inspect only an explicitly selected pair. No target data, draft
    // values, or transitive graph is required to check these contracts.
    internal object McpRelationships(string source,string destination,bool readOnly)
    {
        lock(gate)
        {
            var role=McpRole();
            bool Visible(string id)=>role.Read.Contains(id)&&CatalogContains(id)&&semantic?.Retired(id)!=true&&
                semantic?.TypedTransfer?.Destination(id)==null;
            if(!FullRole(role)||!Visible(source)||!Visible(destination))
                throw new InvalidOperationException("Confirmed project endpoints required");
            object Edge(string kind)
            {
                var target=new RevisionTarget(source,"$"+kind+":"+destination);
                bool supported=semantic?.CanEditRelation(target)==true;
                bool recorded=supported&&journal.Contains(target);
                bool canPropose=!readOnly&&supported&&!recorded&&source.Length<=256&&
                    NativeMcpPlan("relation",target,JsonSerializer.SerializeToElement(true),role)!=null;
                return new{kind,supported,recorded,connected=recorded&&journal.Get(target).Value.GetBoolean(),canPropose};
            }
            var schema=creation?.SchemaForObject(journal,destination);
            var fields=new List<object>();
            if(schema!=null&&PairReadable(role,schema,destination))
                foreach(var t in journal.Targets(source).Where(t=>McpReferenceField(role,t)).OrderBy(t=>t.FieldId,StringComparer.Ordinal))
                {
                    var type=descriptors[t].Type;
                    if(CreatedValue.NativeType(type)!=schema)continue;
                    var saved=journal.Get(t);
                    bool connected=TypedDataCatalog.NativeText(saved.Value).GetProperty("$ref").GetString()==destination;
                    fields.Add(new{field=t.FieldId,type,version=saved.Version,connected,canPropose=!readOnly&&!connected&&McpLinkWritable(t)});
                }
            return new{source,destination,revision=journal.Revision,
                directSchema=creation?.SchemaForObject(journal,source)==destination,
                directParent=semantic?.ParentOf(source)==destination,
                relations=new[]{Edge("use"),Edge("contain")},referenceFields=fields,referenceLists=ListPairs(role,source,destination,readOnly)};
        }
    }

    internal WorkerScalarProposal McpAddRelation(string source,string destination,string kind,long revision)
    {
        lock(gate)
        {
            if(kind is not ("use" or "contain"))throw new InvalidOperationException("Native use or contain required");
            return CaptureNativeMcp("relation",new(source,"$"+kind+":"+destination),JsonSerializer.SerializeToElement(true),revision);
        }
    }
    internal WorkerScalarProposal McpRemoveGroup(string root,long revision)
    {
        lock(gate)return CaptureNativeMcp("remove-group",new(root,SemanticDeclarationCreation.Presence),JsonSerializer.SerializeToElement(false),revision);
    }

    internal static string? MethodReviewLabel(string? kind)=>kind switch{
        "method-bind"=>"수신자 지정 호출",
        "method-forward"=>"수신자 호출 및 모듈 서명 고정",
        "method-slot"=>"추상 기능과 공통 구현",
        "method-provider"=>"구현 추가",
        "method-module"=>"모듈과 기본 구현",
        "method-target"=>"타깃 구현",
        "method-assign"=>"모듈 및 객체 구현 연결",
        _=>null};

    // A review link is a projection of an admitted document, never a
    // caller-supplied route or an entitlement to read/change that document.
    string? ReviewDocument(string id,bool eligible)
    {
        if(!eligible||!McpAvailable||journal.IsUncertain)return null;
        var role=McpRole();
        return ActiveEntry(role,id)&&functions?.PrivateSlots?.IsPrivate(id)!=true?id:null;
    }

    object DescribeNativeMcp(WorkerScalarProposal proposal,RevisionCommit? receipt,bool current,string? review)
    {
        var plan=proposal.Native!;var role=roles[Tokens["writerA"]];
        string Name(string id)=>CatalogContains(id)&&role.Read.Contains(id)?Describe(role,id).DisplayName??id.Split("::").Last():id.Split("::").Last();
        // Human-friendly rows are derived from the exact native plan, not
        // supplied by the MCP client. A marker and claim are implementation
        // details; the declaration summary exposes the actual meaning.
        bool newSchema=plan.Kind=="object"&&plan.Changes[0].Value.ValueKind==JsonValueKind.Array;
        var units=plan.Kind=="language"?LanguageUnits(plan.Changes):proposal.Media?.Calls!=null?proposal.Media.Units():null;
        bool graphs=FunctionCreation.GraphRows(plan.Adoption);
        bool batch=plan.Kind=="composition-batch";
        bool method=plan.Kind.StartsWith("method-",StringComparison.Ordinal);
        // Preserve pack identity even where two declarations share a caption.
        string QualifiedName(string id)=>id.Contains("::",StringComparison.Ordinal)?
            Name(id)+" ("+id.Split("::")[0]+")":Name(id);
        string MethodValue(JsonElement v,bool inherited)=>v.ValueKind!=JsonValueKind.String?"없음":
            v.GetString() is {Length:>0} id?QualifiedName(id):inherited?"기본 구현 사용":"없음";
        var rows=plan.Changes.Select((change,index)=>
        {
            string label=change.Target.FieldId==SemanticDeclarationCreation.Presence?"선언 전체":
                change.Target.FieldId==SemanticDeclarationCreation.Parent?"상속 부모":
                change.Target.FieldId==SemanticDeclarationCreation.Group?"분류 종류":
                ReviewFieldLabel(change.Target.FieldId,"");
            object? prior=plan.Before[index],after=change.Value;
            bool applied=receipt?.Changes.Any(c=>c.Target==change.Target)==true;
            string? related=null;
            string document=change.Target.ObjectId;
            if(plan.Kind=="project-view")document=plan.Changes[1].Target.ObjectId;
            if(plan.Kind=="view-group")document=plan.Subject;
            if(plan.Kind=="object"&&index==(newSchema?3:2))
                related=creation!.SchemaFor(creation.MarkerName(plan.Changes[0].Target)!);
            if(change.Target.FieldId==SemanticDeclarationCreation.Parent&&change.Value.ValueKind==JsonValueKind.String)
                related=change.Value.GetString();
            if(SemanticDeclarationCreation.IsRelation(change.Target))
                related=change.Target.FieldId[(change.Target.FieldId.IndexOf(':')+1)..];
            if(plan.Kind=="view-target"){
                var parents=Containers(ViewMenu(role),plan.Subject);
                label="객체 연결 · "+plan.Subject+(parents.Length==0?"":" · 함께 변경되는 상위 창 "+string.Join(", ",parents));
                string DescribeObject(string id)=>Name(id)+" ["+id+"] · "+(Describe(role,id).Schema??"직접 속성");
                prior=DescribeObject(plan.Before[index].GetString()!);
                after=DescribeObject(change.Value.GetString()!);
            }else if((plan.Kind is "view-group" or "view-layout")&&index==0){
                label="배치 · 하위 창 순서와 대상";
                prior=plan.Kind=="view-group"?"새 선언":DescribeLayout(role,plan.Before[index]);
                after=DescribeLayout(role,change.Value);
            }else if(plan.Kind=="project-view"&&index==0){
                var v=change.Value;
                string destination=v.GetProperty("target").GetString()!;
                related=destination;
                var template=v.GetProperty("template").GetString() is {} id?catalog.ViewSettings.Menu(id):null;
                label="공동 View · "+QualifiedName(plan.Subject);
                prior="새 선언";
                after=v.GetProperty("name").GetString()+" → "+QualifiedName(destination)+" · "+
                    (template==null?v.GetProperty("menu").GetString():template.Id+" @"+template.Version+" · "+template.Renderer+" 상속");
                var editor=v.TryGetProperty("tool",out var meta)?ProjectToolView.Parse(meta.GetString()!):
                    catalog.ViewSettings.PackTemplate(template?.Id)?.Contract;
                if(editor!=null)after+=" · "+editor.Summary()+" · 실행 권한 별도";
            }else if(method){
                var field=change.Target.FieldId;
                label=field switch{
                    FunctionCreation.Contract=>"공개 함수",
                    "body:common"=>"공통 구현",
                    "body:windows"=>"Windows 구현",
                    "body:linux"=>"Linux 구현",
                    ContractAuthoring.Attachment=>"연결 모듈",
                    ContractAuthoring.Parent=>"상위 모듈",
                    _ when field.StartsWith(ContractAuthoring.ProviderPrefix,StringComparison.Ordinal)=>
                        "기본 구현 · "+QualifiedName(field[ContractAuthoring.ProviderPrefix.Length..]),
                    _ when field.StartsWith(ContractAuthoring.OverridePrefix,StringComparison.Ordinal)=>
                        "객체별 구현 · "+QualifiedName(field[ContractAuthoring.OverridePrefix.Length..]),
                    _=>"진입점 가져오기"};
                if(plan.Kind=="method-bind"&&index==0){
                    var boundCall=change.Value.GetProperty("moduleCall");
                    label="수신자와 호출";
                    related=boundCall.GetProperty("owner").GetString()!;
                    after=QualifiedName(related)+" → "+QualifiedName(boundCall.GetProperty("function").GetString()!)+
                        " · 공급 "+QualifiedName(boundCall.GetProperty("origin").GetString()!)+
                        (boundCall.TryGetProperty("consumer",out var consumer)?" · 경유 "+QualifiedName(consumer.GetString()!)+
                         " · "+QualifiedName(boundCall.GetProperty("module").GetString()!)+" "+boundCall.GetProperty("contract").GetString():"");
                }
                if(plan.Kind=="method-assign"||plan.Kind=="method-module"&&index>=2){
                    bool inherited=field.StartsWith(ContractAuthoring.OverridePrefix,StringComparison.Ordinal);
                    prior=MethodValue(plan.Before[index],inherited);
                    after=MethodValue(change.Value,inherited);
                    related=change.Value.GetString();
                }
            }
            if(plan.Kind=="schema-add"){
                var added=SchemaAddTarget.Read(plan.Changes[0].Value);
                label=added.Name+" · "+added.Type+" · 기존 객체 초기값";
            }
            if(newSchema&&index>=3){
                var entry=plan.Changes[0].Value.EnumerateArray().Single(e=>e.GetProperty("name").GetString()==change.Target.FieldId);
                string type=entry.GetProperty("type").GetString()!;
                label=change.Target.FieldId+" · "+type+(creation!.McpReference(type)?" · 참조 대상 스키마 구조 고정":"");
            }
            if(plan.Kind=="motion"){
                object Summary(JsonElement doc)=>MotionSummary(JsonNode.Parse(doc.GetString()!)!["actions"]!.AsArray()
                    .Single(a=>a!["id"]!.ToString()==plan.Subject)!);
                label=plan.Subject+" · 동작 반복 및 FPS · 키 프레임 번호 유지";
                prior=Summary(plan.Before[index]);after=Summary(change.Value);
            }
            if(plan.Kind is "script-pin" or "script-field" or "script-region")label=plan.Subject;
            if(plan.Kind=="script-batch")label=CurrentPin(role,change.Target) is {} pin?
                pin.Cell+" · "+pin.Function+" · "+pin.Name+" ("+pin.Type+")":change.Target.FieldId;
            if(plan.Kind=="expression-edit")label=plan.Subject+" · 공통 본문 · 공개 입출력 유지";
            if(batch&&index%2==0){
                label=change.Target.ObjectId+" · "+change.Value.GetProperty("signature").GetString()+" · 호출 및 입력";
                prior=plan.Before[index].ValueKind==JsonValueKind.Object?plan.Before[index].GetProperty("calls"):
                    current?functions!.ConfirmedRecipe(change.Target.ObjectId):null;
                after=change.Value.GetProperty("calls");
            }
            if(plan.Kind=="composition-edit")label=index==0?plan.Subject+" · 공개 서명 유지":"실행 순서와 핀 연결";
            if(plan.Kind=="widget-presence")label=change.Value.GetProperty("Active").GetBoolean()?"복원":"게임에서 제거 · 선언 보존";
            if(plan.Kind=="widget-button")label=index==0?"화면 · 버튼 · 키 · 배치 · 함수 연결":change.Target.FieldId;
            if(plan.Kind=="widget-screen")label=index==0?(plan.Changes.Any(c=>c.Target.FieldId=="Action")?"화면과 버튼 선언":"빈 UI 문서"):change.Target.ObjectId+" · "+change.Target.FieldId;
            if(plan.Kind=="widget-state")label=index switch{0=>"소유 문서와 독립 상태 ID",1=>"표시 이름",2=>"값 형식",_=>"초기값"};
            if(plan.Kind=="widget-call"){
                if(Widgets?.IOLink(change.Target)==true){
                    label=change.Target.FieldId=="InputAction"?"행동 연결":"소리 연결";
                    string Display(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0} id?Name(id):"연결 없음";
                    prior=Display(plan.Before[index]);after=Display(change.Value);
                    if(change.Value.GetString() is {Length:>0} linked)related=linked;
                }else label=GameInput(change.Target)?"입력 액션":GameDisplay(change.Target)?"상태 표시":"동작 연결";
                if(change.Value.ValueKind==JsonValueKind.Object&&change.Value.TryGetProperty("$ref",out var called)&&
                    called.ValueKind==JsonValueKind.String)related=called.GetString();
            }
            if(plan.Kind=="reference-function")label=index switch{0=>"제공 객체 · 참조 스키마 · 작업과 초기값",1=>"공개 참조 함수",_=>"공통 구현 · 실행 별도 승인"};
            if(plan.Kind=="widget-function")label=plan.Changes.Length==5?index switch{1=>"공개 함수",2=>"순서와 값 연결",3=>"결과 셀",4=>"진입점 가져오기",_=>"선언"}:index switch{1=>"공개 함수",2=>"공통 구현",3=>"진입점 가져오기",_=>"선언"};
            if(plan.Binding is {} link){
                label=index switch{1=>"공개 함수",2=>"공통 구현",3=>"진입점 가져오기",_=>"새 버튼 · 상태 연결"};
                if(index==4)after=new{link.Root,link.Button.Id,link.Button.Label,link.Button.Key,link.Y,link.Type,link.State,link.Source,link.Initial,function=plan.Subject};
            }
            if(plan.Panel is {Linked:false} screen){
                int start=screen.Buttons.Length*4;
                label=index==start&&screen.Widget?"독립 UI 문서 · 상태 · 공개 함수 연결":index==start?"새 화면 · 상태 변수 · 입력 연결":(index%4) switch{1=>"공개 함수",2=>"공통 구현",3=>"진입점 가져오기",_=>"버튼"};
                if(index==start)after=new{screen.Screen,screen.State,screen.Initial,screen.Type,
                    buttons=screen.Buttons.Select(b=>new{b.Id,b.Label,b.Key,b.Function,b.Input,b.Literals})};
            }
            if(plan.Panel is {HasState:false} blank){
                label="빈 UI 문서";
                after=blank.Screen;
            }else if(plan.Panel is {ExistingSignature:not null} existing){
                label="입력 → 공개 함수 → 화면 상태";
                after=new{existing.Screen,existing.State,existing.Initial,existing.ExistingSignature,existing.Wiring,
                    buttons=existing.Buttons.Select(b=>new{b.Id,b.Label,b.Key,b.Function,b.Input})};
            }
            if(plan.Site is {} call)
            {
                label=index switch{1=>"공개 함수",2=>"공통 구현",3=>"진입점 가져오기",_=>$"{call.Function??"초기값"} · {call.Type} {call.State} · {call.Line}행 / {call.Offset} 위치"};
                if(index==4){prior=call.Call;after=call.Wrap(plan.Subject.Split("::").Last());}
            }
            if(change.Target.FieldId==SemanticDeclarationCreation.Parent)
            {prior=plan.Before[index].ValueKind==JsonValueKind.String?Name(plan.Before[index].GetString()!):null;after=Name(change.Value.GetString()!);}
            if(proposal.Media?.Calls!=null&&DirectMedia(change.Target)){
                var direct=proposal.Media.Fields.Single(e=>e.Slot.Id==change.Target.ObjectId&&e.Slot.Field==change.Target.FieldId);
                label=change.Target.ObjectId+" · "+change.Target.FieldId+" ← "+direct.Source!.Name+" ("+direct.Source.Format+")";
            }
            else if(proposal.Media?.Calls!=null){
                var button=change.Target.ObjectId;
                var input=proposal.Media.Links.First(e=>e.Slot.Id==button&&e.Slot.Function!=null);
                var sources=proposal.Media.Links.Where(e=>e.Slot.Id==button&&e.Slot.Function!=null)
                    .Select(e=>e.Slot.Function!.Parameter+" ← "+(e.Slot.Transfer is {} priorPin?priorPin.Parameter+" · ":"")+e.Source!.Name+" ("+e.Source.Format+")");
                label=journal.Get(new(input.Slot.Panel!,"DocumentTitle")).Value.GetString()+" › "+
                    journal.Get(new(button,"Text")).Value.GetString()+" ["+button+"] · "+
                    (input.Slot.Transfer is {} priorCall?priorCall.Version+" "+input.Slot.Action+" → "+input.Slot.Function!.PackVersion+" ":"")+input.Slot.Function!.Id+
                    " · "+string.Join(", ",sources);
                foreach(var copy in proposal.Media.Calls[index].FromFields){
                    var field=proposal.Media.Fields.Single(e=>e.Link==copy.Link).Slot;
                    label+=" · "+copy.Parameter+" ← "+Name(field.Id)+" ["+field.Id+"] "+field.Field+(input.Slot.Transfer!=null?"와 같은 자료 유지 · 함께 교체":"의 자료를 함께 복사");
                }
            }
            if(plan.Kind=="language"){
                label=Widgets!.Title(change.Target.ObjectId)+" ["+change.Target.ObjectId+"] · "+LocaleField(change.Target.FieldId)+
                    (presentation.LanguageMetadata(change.Target)?" 구성":"");
                prior=plan.Before[index].GetString();after=change.Value.GetString();
                if(Widgets.IOTrack(change.Target)){
                    label=journal.Get(new(change.Target.ObjectId,"Name")).Value.GetString()+" · "+(change.Target.FieldId=="ClosedCaptions"?"폐쇄":"일반")+" 자막";
                    prior=DescribeTrack(plan.Before[index].GetString()!,id=>Widgets.Title(id)??Name(id));
                    after=DescribeTrack(change.Value.GetString()!,id=>Widgets.Title(id)??Name(id));
                }
                else if(presentation.CaptionTarget(change.Target)){
                    label=Name(change.Target.ObjectId)+" · 재생 자막 값";
                    string DescribeCue(string raw){
                        if(raw=="")return "기본 자막";
                        using var doc=JsonDocument.Parse(raw);
                        var p=doc.RootElement;
                        return Name(p.GetProperty("button").GetString()!)+" · "+string.Join(" / ",p.GetProperty("rows").EnumerateArray().Select(r=>
                            (r.GetProperty("track").GetString()=="ClosedCaptions"?"폐쇄":"일반")+" "+r.GetProperty("key").GetString()+
                            " · "+r.GetProperty("locale").GetString()+" · 화자 "+r.GetProperty("speaker").GetString()+" · "+
                            r.GetProperty("sentence").GetString()+" "+r.GetProperty("sources").GetRawText()));
                    }
                    prior=DescribeCue(plan.Before[index].GetString()!);after=DescribeCue(change.Value.GetString()!);
                }
                if(presentation.BoundSurface(change.Target)){
                    string owner=change.Target.ObjectId;
                    label=Name(owner)+" ["+owner+"] · 실행 문장";
                    string Explain(string raw){
                        if(raw=="")return "직접 입력 문구";
                        using var data=JsonDocument.Parse(raw);
                        var id=data.RootElement.GetProperty("sentence").GetString()!;
                        if(!LanguageVisible(role,id))return "열람 제한";
                        var slots=presentation.SlotContract(id,t=>presentation.LanguageMetadata(t)?presentation.Value(t,journal).Value.GetString():null);
                        var options=presentation.DisplaySources(owner).Concat(NativePresentation.CallContext).ToDictionary(o=>o.Id,o=>o.Label);
                        string dispatch="";
                        if(presentation.DisplayCall(owner,data.RootElement) is {} route){
                            var args=data.RootElement.GetProperty("call").GetProperty("inputs");
                            foreach(var port in route.Outputs){var opt=NativePresentation.OutputSource(port);options[opt.Id]=opt.Label;}
                            dispatch=" · Activate 후 1회 "+route.Function+" "+route.Version+" "+route.Signature+" ("+
                                string.Join(", ",route.Inputs.Select(pin=>pin.Name+" ← "+(args.GetProperty(pin.Name).TryGetProperty("constant",out var literal)?
                                    literal.GetRawText():options[args.GetProperty(pin.Name).GetProperty("source").GetString()!])))+")";
                        }
                        return Widgets.Title(id)+" ["+id+"]"+dispatch+(NativePresentation.DisplaySwitch(data.RootElement) is {} code?" · 누르면 화면 문장 언어 "+code:"")+" · "+string.Join(", ",data.RootElement.GetProperty("sources").EnumerateObject()
                            .Select(x=>(slots.FirstOrDefault(v=>v.Id==x.Name)?.Name??x.Name)+" ← "+options.GetValueOrDefault(x.Value.GetString()!)));
                    }
                    prior=Explain(plan.Before[index].GetString()!);after=Explain(change.Value.GetString()!);
                }
            }
            if(graphs&&index>=4){
                if(index%2==0){
                    label=change.Target.ObjectId+" · 본문 전체에서 선택한 호출";
                    prior=plan.Adoption!.Value[(index-4)/2].GetProperty("uses");
                    after=plan.Subject;
                }
            }else if(plan.Adoption!=null&&index>=4){
                label=journal.Get(new(change.Target.ObjectId,"Text")).Value.GetString()+" ["+change.Target.ObjectId+"] · 호출 변경";
            }
            return new{subject=plan.Kind=="schema-add"?Name(change.Target.ObjectId)+" ["+change.Target.ObjectId+"]":Name(change.Target.ObjectId),label,composition=plan.Kind=="language"&&presentation.LanguageMetadata(change.Target)&&!presentation.CaptionTarget(change.Target)&&!presentation.BoundSurface(change.Target),before=prior,after,unit=graphs?(index-4)/2:plan.Adoption!=null?index-4:batch?index/2:units?[index],
                applied,documentId=ReviewDocument(document,current||applied),
                relatedId=related is {Length:>0}?ReviewDocument(related,current||applied):null,
                visible=plan.Kind=="method-module"?index>=2:
                    (plan.Kind is "method-provider" or "method-slot" or "method-forward")?index!=0:
                    plan.Panel?.Linked==true?index==0:(plan.Kind is not ("project-view" or "view-group")||index==0)&&(plan.Adoption==null||index>=4&&(!graphs||index%2==0))&&(!batch||index%2==0)&&!(plan.Kind=="widget-button"&&index!=0)&&!(plan.Kind=="widget-function"&&index==0)&&!(plan.Binding!=null&&(index==0||index>4))&&!(plan.Panel?.Widget==true&&index>4*plan.Panel.Buttons.Length)&&!(plan.Panel!=null&&index<4*plan.Panel.Buttons.Length&&index%4==0)&&!(plan.Site!=null&&index==0)&&!((plan.Kind is "declaration" or "declaration-group" or "object" or "schema-add")&&
                    (index==0||change.Target.FieldId is "$declaration" or "$schema-state"||semantic?.Marker(change.Target) is not null))};
        }).Where(row=>row.visible).ToArray();
        string title=plan.Kind switch{
            "view-group"=>"공동 합성 창 생성 · "+plan.Subject,
            "view-layout"=>"공동 합성 창 배치 · "+plan.Subject,
            "view-target"=>"공동 창 대상 변경 · "+plan.Subject,
            "project-view"=>"프로젝트 객체 편집창 생성 · "+QualifiedName(plan.Subject),
            "script-region"=>"문서 지역 함수 · "+plan.Subject,
            "script-field"=>"실행선에 연산 추가 · "+plan.Subject,
            "script-batch" or "script-pin"=>"시각 함수 연결 변경 · "+plan.Subject,
            "language" when plan.Changes.Any(c=>Widgets?.IOTrack(c.Target)==true)=>"자막 · 언어 정의 선택",
            "language"=>"언어 정의 선택 · 원문과 구성 함께 저장",
            "composition-batch"=>"공개 서명 유지 · 본문 선택 · "+plan.Subject,
            var kind when MethodReviewLabel(kind) is {} label=>label+" · "+QualifiedName(plan.Subject),
            "reference-function"=>"객체 참조 함수 선언 · "+plan.Subject,"motion"=>"동작 재생 설정 · "+plan.Subject,"expression-edit"=>"공개 함수 본문 변경 · "+plan.Subject,"composition-edit"=>"합성 함수 호출·입력 변경","widget-presence"=>"버튼·상태 변경 · "+plan.Subject,"widget-button"=>"기존 함수로 버튼 추가 · "+plan.Subject,"widget-screen"=>"게임 화면 추가 · "+plan.Subject,"widget-state"=>"독립 게임 상태 추가 · "+plan.Subject,"widget-call"=>"화면 동작 및 상태 표시 · "+QualifiedName(plan.Subject),"widget-function"=>"공개 함수 추가 · "+plan.Subject,"widget-binding"=>"화면에 상태와 버튼 연결 · "+plan.Subject,"game-panel"=>(plan.Panel!.Buttons.Length==0?"빈 UI 문서 · ":"새 게임 화면 · 입력 "+plan.Panel.Buttons.Length+"개 · ")+plan.Subject,"game-function"=>"새 공개 함수 및 호출 · "+plan.Subject,"declaration"=>"새 "+(semantic!.Marker(plan.Changes[0].Target)?.Kind=="category"?"분류":"개념")+" · "+plan.Subject,
            "declaration-group"=>"새 분류 및 개념 · "+plan.Subject,
            "schema-add"=>"스키마 필드 추가 · "+plan.Subject+" · 기존 객체 "+(plan.Changes.Length-2)+"개",
            "object"=>(newSchema?"새 스키마와 첫 객체 · ":"새 객체 · ")+plan.Subject+" / "+Name(creation!.SchemaFor(creation.MarkerName(plan.Changes[0].Target)!)),
            "relation"=>"관계 추가 · "+plan.Subject,_=>"의존 선언 그룹 제거 · "+plan.Subject};
        return new{proposal.Task,proposal.Worker,proposal.Helper,mcp=true,native=true,current,review,confirmedRevision=receipt?.Revision,
            group=false,basisRevision=proposal.Delta.Target.Revision,title,rows,nativeKind=plan.Kind,
            declaration=plan.Adoption==null?null:new{graphs,id=plan.Subject,signature=plan.Changes[1].Value,body=plan.Changes[2].Value},
            selectableCalls=plan.Kind=="language"||plan.Adoption!=null||batch||proposal.Media?.Selectable==true,
            targets=plan.Targets,basis=plan.Basis,affected=plan.Affected,
            deltas=plan.Changes.Where(c=>!batch||c.Target.FieldId==FunctionCreation.Rewire).Select((c,index)=>new{target=c.Target.ObjectId,field=c.Target.FieldId,version=index==0?plan.Targets[0].Version:c.BaseVersion,after=index==4&&plan.Site is {} at?JsonSerializer.SerializeToElement(at.Wrap(plan.Subject.Split("::").Last())):c.Value}).ToArray()};
    }
}
