using System.Text.Json;
using Confectory.Core;

// A native View is a presentation declaration, not an execution grant.
// This host implements only the existing card/table layout vocabulary.
// A direct dependency can supply an inert inherited template; the owning
// project explicitly supplies the object binding in its child declaration.
internal sealed record NativeProjectView(string Id,string Title,string Target,string? Renderer,string? Opening,string? Template)
{
    public static NativeProjectView[] Discover(Manifest project,IReadOnlyDictionary<string,Element> declarations)
    {
        bool Local(string id)=>PackPaths.Namespace(id)==project.Namespace;
        bool Visible(string id)=>Local(id)||project.Dependencies.ContainsKey(PackPaths.Namespace(id));
        static bool Inert(Element e)=>e.Kind=="view"&&e.Modules.Count==0&&e.Includes.Count==0&&e.Contains.Count==0&&
            e.Provides.Count==0&&e.Imports.Count==0&&e.Requires.Count==0&&e.Defaults.Count==0&&e.Bodies.Count==0&&
            e.Fields.Count==0&&e.Data.Count==0&&e.Tool is null&&e.Signature is null;
        static string? Text(Element e,string key)=>e.Values.TryGetValue(key,out var value)&&value.Value.ValueKind==JsonValueKind.String?value.Value.GetString():null;
        static string? Layout(string? value)=>value is "element-view-card" or "element-view-table"?value:null;
        var views=new List<NativeProjectView>();
        foreach(var view in declarations.Values.Where(e=>Visible(e.Id)&&Inert(e)).OrderBy(e=>e.Id,StringComparer.Ordinal))
        {
            Element? template=null;
            if(view.Parent is { } parent)
            {
                // Exactly one direct declared dependency's data-only template.
                // No inherited object edge or arbitrary layout provider.
                if(!Local(view.Id)||Local(parent)||!Visible(parent)||!declarations.TryGetValue(parent,out template)||
                    !Inert(template)||template.Parent is not null||template.Uses.Count!=0)continue;
            }
            if(view.Uses is not [var use]||use.Kind!="object"||!Visible(use.Id)||PackPaths.Namespace(use.Id)!=PackPaths.Namespace(view.Id)||
                !declarations.TryGetValue(use.Id,out var target)||target.Kind!="object")continue;
            string? Metadata(string key)=>view.Values.ContainsKey(key)?Text(view,key):template is null?null:Text(template,key);
            // Explicit unknown metadata never falls back to an inherited renderer.
            string? title=Metadata("editorName");
            if(string.IsNullOrWhiteSpace(title)||title.Length>160)continue;
            string? renderer=Layout(Metadata("editorWindow"));
            string? opening=Local(view.Id)?Layout(Text(view,"editorMain")):null;
            if(renderer is null&&opening is null)continue;
            views.Add(new(view.Id,title,use.Id,renderer,opening,template?.Id));
            if(views.Count>32)return []; // bounded native menu, fail closed on ambiguity/overflow
        }
        // Ambiguous startup is Universal, not a selected winner.
        if(views.Count(view=>view.Opening is not null)!=1)views=views.Select(view=>view with{Opening=null}).ToList();
        return views.ToArray();
    }
}
