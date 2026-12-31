using System.Text.Json.Nodes;

internal sealed partial class LocalMcpBridge
{
    // One approved placement and at most one proposed replacement per chat.
    // The ticket binds the exact immutable editor, never a name or a schema lookup.
    sealed record MenuPlacement(string Ticket,string Label,HelperEditor View)
    {
        public object Describe()=>new{Ticket,Label,View.ViewId,View.Title,View.Schema,View.Controls,
            View.ResultSource,View.Output,View.Readouts,View.Caption,View.Button,View.Layout};
    }

    static JsonObject MenuSchema()
    {
        var schema=ChatSchema(false);
        schema["menuVersion"]=new JsonObject{["type"]="integer",["minimum"]=0};
        schema["viewId"]=String(32);
        schema["label"]=String(48);
        return schema;
    }

    static object RequestMenu(Scope s,string client,JsonObject args,bool preview=false)
    {
        Shape(args,["operation",..MenuSchema().Select(pair=>pair.Key)]);
        var r=Require(s,client,Text(args,"actionId",32));
        var binding=Text(args,"binding",32);
        var b=s.Chats.Values.SingleOrDefault(x=>x.Id==binding&&x.Action==r);
        if(b?.Panel==null||!b.Current(s)||s.ReadOnly||s.Channel!=null||
           args["version"]?.GetValue<int>()!=b.Version||args["menuVersion"]?.GetValue<int>()!=b.MenuVersion||
           !s.Editors.TryGetValue(Text(args,"viewId",32),out var view)||view.ActionId!=r.Id)
            throw new McpRefusal("operation_refused");
        s.State.ViewFields(view,view.Example,r.Tool,checkOnly:true);
        var label=ControlLabel(args,"label",48);
        if(preview)return new{effect="request_private_object_menu",label,view.ViewId,view.Schema,
            previous=b.Menu?.Describe(),supersedes=b.ProposedMenu?.Describe(),requires=new[]{"owner_menu_review"},
            projectChanged=false,willInvoke=false};
        b.ProposedMenu=new(Guid.NewGuid().ToString("N"),label,view);
        b.MenuVersion++;
        return new{b.MenuVersion,proposed=b.ProposedMenu.Describe()};
    }

    static IResult DecideMenu(Scope s,ChatBinding b,ChatRequest req)
    {
        bool revoke=req.Operation=="revoke-menu";
        var item=revoke?b.Menu:b.ProposedMenu;
        if(item==null||item.Ticket!=req.Digest||b.MenuVersion!=req.MenuVersion||
           !s.Editors.TryGetValue(item.View.ViewId,out var view)||view!=item.View)return Results.Conflict();
        if(req.Operation=="approve-menu"){
            if(s.ReadOnly||s.Channel!=null)return Results.Conflict();
            s.State.ViewFields(view,view.Example,b.Action.Tool,checkOnly:true);
            b.SetMenu(s,item);
        }
        if(revoke)b.SetMenu(s,null);
        b.ProposedMenu=null;
        b.MenuVersion++;
        return Results.Json(new{b.MenuVersion,installed=b.Menu!=null});
    }

    static ChatBinding? MenuOwner(Scope s,Registration r,HelperEditor view)=>
        s.Chats.Values.SingleOrDefault(b=>b.Action==r&&b.Menu?.View==view&&b.Panel!=null&&b.Current(s));
}
