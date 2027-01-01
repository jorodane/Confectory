using System.Text.Json;
using Confectory.Headless.Core;

// Use confirmed View identities. Reordering a child never changes its binding.
// Retargeting the declaration applies to every containing View, not a private window.
internal sealed partial class TargetCollaborationProbe
{
    Dictionary<string,NativeProjectView> ViewMenu(Role role)=>catalog.ProjectViews(id=>VisibleReference(role,id))
        .Where(v=>v.Renderer!=null).ToDictionary(v=>v.Id,StringComparer.Ordinal);

    bool Shareable(Role role,Dictionary<string,NativeProjectView> menu,string id)
    {
        if(!menu.TryGetValue(id,out var view)||view.Module!=null)return false;
        if(view.Children is {} children)return children.All(child=>Shareable(role,menu,child));
        return ViewDestination(role,view.Target)&&(Describe(role,view.Target).Schema is not {} schema||VisibleReference(role,schema))&&
            (view.Template==null||catalog.ViewSettings.Menu(view.Template)!=null);
    }

    static string[] Containers(Dictionary<string,NativeProjectView> menu,string id)
    {
        var found=new HashSet<string>(StringComparer.Ordinal);
        void Walk(string child){
            foreach(var parent in menu.Values)
                if(parent.Children?.Contains(child)==true&&found.Add(parent.Id))Walk(parent.Id);
        }
        Walk(id);return found.Order(StringComparer.Ordinal).ToArray();
    }
    object? InspectMenuView(Role role,string id,bool readOnly)
    {
        var menu=ViewMenu(role);
        if(!menu.TryGetValue(id,out var view)||view.Module!=null)return null;
        var field=new RevisionTarget(id,view.Children==null?NativeViewSettings.TargetField:NativeViewComposition.Field);
        bool reusable=!readOnly&&FullRole(role)&&Shareable(role,menu,id);
        bool edit=reusable&&MayWrite(new Session("",role),field);
        return new{view.Id,view.Title,view.Target,view.Renderer,view.Template,view.Children,parents=Containers(menu,id),
            binding=reusable&&ResolveEditor(EditorBindingFor(view,view.Target),view.Target,view.Title,view.Renderer!) is {} binding?
                new{binding.Spec.Owner,binding.Spec.Function,binding.Spec.Provider,binding.Spec.Signature,binding.Spec.Target,
                    binding.Spec.Schema,binding.Spec.Inputs,binding.Spec.Output,binding.Spec.ResultSource,binding.Spec.Readouts,
                    requires="registerContext + requestWorkshop(actionId, projectView=id) + owner review"}:null,
            compose=reusable?"workspace_stage_view_layout":null,
            edit=edit?view.Children==null?"workspace_stage_view_target":"workspace_stage_view_layout":null};
    }

    internal WorkerScalarProposal StageMenuLayout(long revision,string? name,string? id,string title,string layout,string[] children)
    {
        lock(gate){
            var settings=catalog.ViewSettings;
            if((id==null)==(name==null)||name!=null&&(!McpName(name)||settings.Anchor==null)||
                title.Trim()!=title||string.IsNullOrWhiteSpace(title)||title.Any(char.IsControl))
                throw new InvalidOperationException("Choose a new name or one confirmed composition");
            if(id==null)
                return CaptureNativeMcp("view-group",new(settings.Anchor!,"view:create:"+name),
                    JsonSerializer.SerializeToElement(new{name=title,layout,children,module=(string?)null}),revision);
            var menu=ViewMenu(McpRole());
            if(!menu.TryGetValue(id,out var view)||view.Children==null)throw new InvalidOperationException();
            var target=new RevisionTarget(id,NativeViewComposition.Field);
            var current=JsonSerializer.Deserialize<NativeViewComposition.Definition>(settings.Value(target,journal).Value.GetString()!,JsonSerializerOptions.Web)!;
            var next=current with{Name=title,Layout=layout,Children=children};
            return CaptureNativeMcp("view-layout",target,JsonSerializer.SerializeToElement(JsonSerializer.Serialize(next,JsonSerializerOptions.Web)),revision);
        }
    }

    internal WorkerScalarProposal StageViewTarget(long revision,string id,string from,string destination,string? schema)
    {
        lock(gate){
            var role=McpRole();
            if(!ViewDestination(role,destination)||Describe(role,destination).Schema!=schema||
               schema!=null&&!VisibleReference(role,schema)||catalog.ViewSettings.BoundTarget(id)!=from)
                throw new InvalidOperationException("Check confirmed View, object and schema");
            return CaptureNativeMcp("view-target",new(id,NativeViewSettings.TargetField),JsonSerializer.SerializeToElement(destination),revision);
        }
    }

    RevisionChange[]? PlanViewEdit(string kind,Role role,RevisionTarget target,JsonElement value)
    {
        var settings=catalog.ViewSettings;
        var menu=ViewMenu(role);
        if(!MayWrite(new Session("",role),target))return null;
        if(kind=="view-group"){
            if(settings.Marker(target)==null||!reservations.Available(target,journal.Contains)||
                settings.Plan(target,value,journal.Contains) is not {Length:2} proposed||
                !value.TryGetProperty("children",out var children)||value.GetProperty("module").ValueKind!=JsonValueKind.Null||
                value.TryGetProperty("main",out _)||children.EnumerateArray().Any(e=>!Shareable(role,menu,e.GetString()!)))return null;
            return proposed;
        }
        if(!Shareable(role,menu,target.ObjectId)||!settings.Valid(target,value))return null;
        var old=menu[target.ObjectId];
        if(kind=="view-target"){
            if(target.FieldId!=NativeViewSettings.TargetField||old.Children!=null||
                value.GetString() is not {} destination||!ViewDestination(role,destination)||
                Describe(role,destination).Schema is {} schema&&!VisibleReference(role,schema)||
                !CompatiblePlacement(role,target,value)||settings.EditorTool(old.Id) is {} text&&ResolveEditor(text,destination,old.Title,old.Renderer!)==null)return null;
        }else{
            if(target.FieldId!=NativeViewComposition.Field||old.Children==null)return null;
            var current=JsonSerializer.Deserialize<NativeViewComposition.Definition>(settings.Value(target,journal).Value.GetString()!,JsonSerializerOptions.Web)!;
            var next=JsonSerializer.Deserialize<NativeViewComposition.Definition>(value.GetString()!,JsonSerializerOptions.Web)!;
            if(next.Main!=current.Main||next.Children.Any(child=>!Shareable(role,menu,child))||
                next.Name==current.Name&&next.Layout==current.Layout&&next.Children.SequenceEqual(current.Children))return null;
        }
        return [new(target,Version(target),value)];
    }
    string DescribeLayout(Role role,JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.String)value=JsonSerializer.Deserialize<JsonElement>(value.GetString()!);
        var menu=ViewMenu(role);
        string Row(string id){
            if(!menu.TryGetValue(id,out var child))return id+" (사용 불가)";
            return child.Title+" ["+id+"]"+(child.Children is {} children?" ("+string.Join(", ",children.Select(Row))+")":
                " → "+child.Target+(child.Template is {} template&&catalog.ViewSettings.Menu(template) is {} spec?" · "+template+" @"+spec.Version:""));
        }
        return value.GetProperty("name").GetString()+" · "+(value.GetProperty("layout").GetString()=="base-ui-grid"?"격자":"세로")+" · "+
            string.Join(" / ",value.GetProperty("children").EnumerateArray().Select((item,i)=>(i+1)+". "+Row(item.GetString()!)));
    }
}
