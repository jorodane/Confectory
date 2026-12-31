using System.Text.Json;
using Confectory.Core;

// A native View is presentation metadata, not an execution grant.
internal sealed record NativeProjectView(string Id,string Title,string Target,string? Renderer,string? Opening,string? Template,string[]? Children=null,string? Module=null,string? ModuleBundle=null)
{
    internal sealed record Binding(Element View,Element? Template,string Target,bool Local);
    internal sealed record Settings(string? Name,string? Menu,string? Main)
    {
        public static Settings Read(Element e)=>new(Text(e,"editorName"),Text(e,"editorWindow"),Text(e,"editorMain"));
    }
    internal static string? Text(Element e,string key)=>e.Values.TryGetValue(key,out var value)&&value.Value.ValueKind==JsonValueKind.String?value.Value.GetString():null;
    internal static IReadOnlyList<string> Layouts { get; } = Array.AsReadOnly(new[]{
        "element-view-card","element-view-table","base-ui-grid","base-ui-stack"});
    internal static string? Layout(string? value)=>value!=null&&Layouts.Contains(value,StringComparer.Ordinal)?value:null;

    // A session Action binds to the actual inspected object, not its example.
    // Only placement metadata crosses this boundary. No catalog registration,
    // startup slot, private arguments, access token or executable module.
    internal static NativeProjectView ForSession(string id,string title,string target,string layout)=>
        new(id,title,target,Layout(layout)??throw new InvalidDataException("Unknown View layout"),null,null);
    internal static bool Inert(Element e)=>e.Kind=="view"&&e.Modules.Count==0&&e.Includes.Count==0&&e.Contains.Count==0&&
        e.Provides.Count==0&&e.Imports.Count==0&&e.Requires.Count==0&&e.Defaults.Count==0&&e.Bodies.Count==0&&
        e.Fields.Count==0&&e.Data.Count==0&&e.Tool is null&&e.Signature is null;
    // Known presentation-only metadata is not an opaque project dependency.
    internal static bool ClosedPresentation(Element e)=>Inert(e)&&e.Parent is null&&e.Options.Count==0&&
        e.Uses is [var use]&&use.Kind=="object"&&PackPaths.Namespace(use.Id)==PackPaths.Namespace(e.Id)&&
        e.Values.All(row=>row.Value.Value.ValueKind==JsonValueKind.String&&row.Key switch
        {
            "editorName"=>row.Value.Value.GetString() is {Length:>0 and <=160} name&&!string.IsNullOrWhiteSpace(name),
            "editorWindow" or "editorMain"=>row.Value.Value.GetString() is ""||Layout(row.Value.Value.GetString()) is not null,
            _=>false
        });
    public static Binding[] Bindings(Manifest project,IReadOnlyDictionary<string,Element> declarations)
    {
        bool Local(string id)=>PackPaths.Namespace(id)==project.Namespace;
        bool Visible(string id)=>Local(id)||project.Dependencies.ContainsKey(PackPaths.Namespace(id));
        var bindings=new List<Binding>();
        foreach(var view in declarations.Values.Where(e=>Visible(e.Id)&&Inert(e)).OrderBy(e=>e.Id,StringComparer.Ordinal))
        {
            Element? template=null;
            if(view.Parent is { } parent)
            {
                if(!Local(view.Id)||Local(parent)||!Visible(parent)||!declarations.TryGetValue(parent,out template)||
                    !Inert(template)||template.Parent is not null||template.Uses.Count!=0)continue;
            }
            if(view.Uses is not [var use]||use.Kind!="object"||!Visible(use.Id)||PackPaths.Namespace(use.Id)!=PackPaths.Namespace(view.Id)||
                !declarations.TryGetValue(use.Id,out var target)||target.Kind!="object")continue;
            bindings.Add(new(view,template,use.Id,Local(view.Id)));
            if(bindings.Count>32)return [];
        }
        return bindings.ToArray();
    }
    public static NativeProjectView? Describe(Binding binding,Settings? settings=null)
    {
        var view=binding.View;var template=binding.Template;
        string? Metadata(string key,string? edited)=>settings is not null?edited??(template is null?null:Text(template,key)):
            view.Values.ContainsKey(key)?Text(view,key):template is null?null:Text(template,key);
        string? title=Metadata("editorName",settings?.Name);
        if(string.IsNullOrWhiteSpace(title)||title.Length>160)return null;
        string? renderer=Layout(Metadata("editorWindow",settings?.Menu));
        string? opening=binding.Local?Layout(settings is null?Text(view,"editorMain"):settings.Main):null;
        return renderer is null&&opening is null?null:new(view.Id,title,binding.Target,renderer,opening,template?.Id);
    }
}
