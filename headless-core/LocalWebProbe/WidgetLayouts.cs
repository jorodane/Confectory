using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// A bounded canvas profile of UIOrder. Native object IDs own all field deltas.
// Only index direct, local declarations once at admission. No layout snapshots.
internal sealed partial class TypedDataCatalog
{
    internal WidgetLayouts? Widgets {get; private set;}
    // A new project has no CanvasLayout at admission. Expose the fixed
    // schema only for the exact picture-capable entry. Its live parent
    // must still be a confirmed canvas before an instance can be created.
    bool pictureView;
    internal void AttachImageLayout(WidgetLayouts layout){
        if(!pictureView||Widgets!=null)throw new InvalidOperationException("Unexpected View layout");
        Widgets=layout;
    }
    internal Dictionary<string,object> ProjectContainer(string id,Func<string,string,JsonElement> read){
        if(!pictureView||Widgets?.NestedOnly!=true||Widgets.CopyType(id)!=WidgetLayouts.Panel||Widgets.DocumentRoots.Contains(id))
            throw new InvalidDataException("Expected a child canvas in this View");
        return registry.Get(WidgetLayouts.Panel).Fields.Where(f=>f.Key is not ("Name" or "DocumentTitle")&&
            (!WidgetLayouts.SizingFields.Contains(f.Key)||Widgets.Responsive.Contains(id))&&
            (!WidgetLayouts.FitFields.Contains(f.Key)||Widgets.Fitted.Contains(id)))
            .ToDictionary(f=>f.Key,f=>(object)new{scalar=WideNumeric.ForBuild(f.Value.Type,read(id,f.Key))});
    }
    internal Dictionary<string,object> ProjectDecoration(string id,Func<string,string,JsonElement> read){
        if(!pictureView||Widgets?.Decoration(id) is not {} kind||kind is not (WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed))
            throw new InvalidDataException("Expected a linked decoration in this View");
        var fields=registry.Get(kind).Fields;
        // Older instances may omit either optional group even if the schema has it.
        return WidgetLayouts.DecorationFields(kind,Widgets.SizeToContent,Widgets.Responsive.Contains(id),Widgets.Fitted.Contains(id))
            .Where(name=>name!="Name").ToDictionary(name=>name,name=>name=="SourceUI"
                ?(object)new{reference=Widgets.SourceDocument(read(id,name))}
                :new{scalar=WideNumeric.ForBuild(fields[name].Type,read(id,name))});
    }
    void IndexWidgets()
    {
        bool layout=registry.Project.Dependencies.TryGetValue("Confectory.UIOrder",out var dep)&&dep.Version=="0.1.0";
        bool renderTrack=registry.Project.Dependencies.ContainsKey("Confectory.RenderAuthoring")&&
            registry.Project.Always.Any(root=>PackPaths.Namespace(root.Id)==registry.Project.Namespace&&
                registry.Get(root.Id).Parent=="Confectory.RenderAuthoring::RenderDefinitionDocument");
        bool definitions=registry.Project.Dependencies.TryGetValue("Confectory.Language",out var linkedLanguage)&&linkedLanguage.Version=="0.2.0";
        if(!layout&&!renderTrack&&!definitions)return;
        var ids=capturedIds.Where(id=>layout&&PackPaths.Namespace(id)==registry.Project.Namespace)
            .Select(id=>registry.Get(id)).Where(e=>e.Kind=="object"&&e.Parent is null&&e.Uses is [{Kind:"schema"}]
                &&e.Uses[0].Id is WidgetLayouts.Panel or WidgetLayouts.Button or WidgetLayouts.Screen or WidgetLayouts.Press or WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed)
            .ToDictionary(e=>e.Id,e=>e.Uses[0].Id,StringComparer.Ordinal);
        pictureView=ids.Count==0&&!renderTrack&&layout&&
            registry.Project.Dependencies.TryGetValue("Confectory.RenderAuthoring",out var renderer)&&renderer.Version=="0.1.0"&&
            registry.Project.Entry is {} start&&registry.Get(start).Provides.TryGetValue(start,out var body)&&
            FunctionCreation.PictureEntry(registry.Get(start),registry.Get(body.Id));
        if(pictureView&&registry.Project.Dependencies.TryGetValue("Confectory.InputOutput",out var ioPack)&&ioPack.Version=="0.1.0"&&
           registry.Project.Dependencies.TryGetValue("Confectory.RunAudio",out var audio)&&audio.Version=="0.1.0"&&
           FunctionCreation.IOImports(registry.Get(registry.Get(registry.Project.Entry!).Provides[registry.Project.Entry!].Id).Imports))
            Widgets=new(new(StringComparer.Ordinal),[],false,false,true,false,new(),false){
                IOEnabled=true,SizeToContent=true,FirstDecorationId=1024,ClipEffects=true
            };
        if(ids.Count==0&&!renderTrack&&!definitions)return;
        if(registry.Project.Dependencies.TryGetValue("Confectory.RenderAuthoring",out var render)&&render.Version=="0.1.0")
            foreach(var root in registry.Project.Always){
                if(PackPaths.Namespace(root.Id)!=registry.Project.Namespace)continue;
                var obj=registry.Get(root.Id);
                if(obj.Kind!="object"||obj.Uses is not [{Kind:"schema",Id:WidgetLayouts.Sprite}])continue;
                if(obj.Parent!=null||!capturedIds.Contains(obj.Id)||!WidgetLayouts.SpriteShape(obj.Data.Keys))
                    throw new InvalidDataException("Linked sprites require complete direct project data");
                ids[obj.Id]=WidgetLayouts.Sprite;
            }
        bool spoken=pictureView&&definitions&&registry.Project.Dependencies.GetValueOrDefault("Confectory.InputOutput")?.Version=="0.2.0"&&
            registry.Project.Dependencies.GetValueOrDefault("Confectory.RunAudio")?.Version=="0.2.0"&&
            FunctionCreation.SpokenImports(registry.Get(registry.Get(registry.Project.Entry!).Provides[registry.Project.Entry!].Id).Imports);
        bool captionView=spoken||pictureView&&definitions&&registry.Project.Dependencies.GetValueOrDefault("Confectory.InputOutput")?.Version=="0.2.0"&&
            registry.Project.Dependencies.GetValueOrDefault("Confectory.RunAudio")?.Version=="0.1.0"&&
            FunctionCreation.CaptionImports(registry.Get(registry.Get(registry.Project.Entry!).Provides[registry.Project.Entry!].Id).Imports);
        var extended=new HashSet<string>(StringComparer.Ordinal);
        bool flow=false,scroll=false,regions=false,captions=false;
        // Even without a previous button, a direct entry import can prove the
        // project's chosen Activate implementation. Do not infer it by name.
        string? firstAction=null;
        if(ids.ContainsValue(WidgetLayouts.Panel)&&!ids.ContainsValue(WidgetLayouts.Button)&&
            capturedIds.Contains(WidgetLayouts.Button)&&registry.Project.Entry is {} entry&&
            registry.Get(entry).Provides.TryGetValue(entry,out var main)&&
            registry.Get(main.Id).Imports.Values.Where(i=>i.Id=="Confectory.UIOrder::Activate").ToArray() is [{Scope:{} scope}]&&
            capturedIds.Contains(scope)&&registry.Get(scope).Provides.TryGetValue("Confectory.UIOrder::Activate",out var supplied)&&
            capturedIds.Contains(supplied.Id)&&PackPaths.Namespace(supplied.Id)==registry.Project.Namespace)
            firstAction=supplied.Id;
        var types=ids.Values.ToHashSet(StringComparer.Ordinal);
        if(firstAction!=null)types.Add(WidgetLayouts.Button);
        // The linked game's root is a compact live canvas. Its children use
        // the same full, checked UIOrder schema as authored UI documents.
        if(captionView&&capturedIds.Contains(WidgetLayouts.Panel))types.Add(WidgetLayouts.Panel);
        foreach(var type in types)
        {
            var schema=registry.Get(type,"schema");
            if(type is WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed){
                if(!DecorationContract(schema))throw new InvalidDataException("Invalid UIOrder decoration layout");
                continue;
            }
            string[] fields=type==WidgetLayouts.Sprite?WidgetLayouts.SpriteKeys(schema.Fields.ContainsKey("PixelsPerUnit")):type==WidgetLayouts.Press?["Button","KeyCode","Sound","Volume"]:type==WidgetLayouts.Screen?["Name","Width","Height"]:
                ["Name","Id","Width","Height","X","Y","AnchorX","AnchorY","PivotX","PivotY","Order",..type==WidgetLayouts.Button?new[]{"Image","Panel","Action"}:Array.Empty<string>()];
            // Older packs have no Text field. Older instances can also omit
            // the optional value. Do not create a revision target for absent data.
            if(type==WidgetLayouts.Panel&&schema.Fields.ContainsKey("DocumentTitle"))fields=[..fields,"DocumentTitle"];
            if(type==WidgetLayouts.Button&&schema.Fields.ContainsKey("Text"))fields=[..fields,"Text"];
            if(type is WidgetLayouts.Button or WidgetLayouts.Panel&&schema.Fields.ContainsKey("AnchorMaxX"))
            {
                extended.Add(type);
                if(schema.Fields.ContainsKey("Sizing"))fields=[..fields,..WidgetLayouts.SizingFields];
                if(schema.Fields.ContainsKey("CanvasFitWidth"))fields=[..fields,..WidgetLayouts.FitFields];
                fields=[..fields,"AnchorMaxX","AnchorMaxY","MarginLeft","MarginRight","MarginTop","MarginBottom",
                    ..type==WidgetLayouts.Panel?new[]{"ParentId"}:Array.Empty<string>()];
            }
            if(type==WidgetLayouts.Panel&&extended.Contains(type)&&schema.Fields.ContainsKey("Layout"))
            {
                flow=true;
                fields=[..fields,"Layout","Gap","GridColumns","PaddingLeft","PaddingRight","PaddingTop","PaddingBottom"];
                if(schema.Fields.ContainsKey("ScrollContentWidth")){
                    scroll=true;
                    fields=[..fields,"ScrollContentWidth","ScrollContentHeight"];
                }
            }
            if(type==WidgetLayouts.Press&&schema.Fields.ContainsKey("TrimStartSample"))
            {
                regions=true;
                fields=[..fields,"TrimStartSample","TrimEndSample","Loop"];
                if(schema.Fields.ContainsKey("StandardCaptions")){
                    captions=true;
                    fields=[..fields,"StandardCaptions","ClosedCaptions"];
                }
            }
            if(schema.Parent!=null||schema.Values.Count!=0||!schema.Fields.Keys.ToHashSet().SetEquals(fields)||
                !schema.Fields.All(row=>row.Value.Cardinality=="single"&&row.Value.Origin==type&&
                    (row.Value.Kind,row.Value.Type)==(row.Key switch{
                        _ when FractionalField(schema,row.Key)=>("general","double"),
                        "PixelsPerUnit" when type==WidgetLayouts.Sprite=>("general","double"),
                        "Sizing"=>("general","string"),"FillWidth" or "FillHeight"=>("general","double"),
                        "Loop"=>("general","bool"),"Button"=>("reference",WidgetLayouts.Button),
                        "Name" or "DocumentTitle" or "Layout" or "SourceImage" or "Image" or "Text" or "KeyCode" or "Sound" or "StandardCaptions" or "ClosedCaptions"=>("general","string"),"Panel"=>("reference",WidgetLayouts.Panel),
                        "Action"=>("function","Confectory.UIOrder::Activate"),_=>("general","int")})))
                throw new InvalidDataException("UIOrder layout schema differs from its supported contract");
        }
        // Only explicitly linked, local and fully captured definitions can
        // become caption targets. The optional pack owns their contracts.
        var content=new Dictionary<string,string>(StringComparer.Ordinal);
        bool named=false;
        if((captions||definitions)&&registry.Project.Dependencies.TryGetValue("Confectory.Language",out var language)&&language.Version is "0.1.0" or "0.2.0"){
            named=language.Version=="0.2.0";
            foreach(var root in registry.Project.Always){
                if(PackPaths.Namespace(root.Id)!=registry.Project.Namespace)continue;
                var obj=registry.Get(root.Id);
                if(obj.Kind!="object"||obj.Parent!=null||obj.Uses is not [{Kind:"schema"}]||
                    obj.Uses[0].Id is not ("Confectory.Language::Settings" or "Confectory.Language::Sentence" or "Confectory.Language::Noun"))continue;
                var schema=registry.Get(obj.Uses[0].Id,"schema");
                string kind=schema.Id["Confectory.Language::".Length..];
                var keys=WidgetLayouts.LanguageFields(kind,named);
                if(schema.Parent!=null||schema.Values.Count!=0||!schema.Fields.Keys.ToHashSet().SetEquals(keys)||
                    !obj.Data.Keys.ToHashSet().SetEquals(keys)||schema.Fields.Values.Any(f=>f.Cardinality!="single"||
                    f.Origin!=schema.Id||f.Kind!="general"||f.Type!="string"))
                    throw new InvalidDataException("Language definition schema differs from its declared profile");
                content[obj.Id]=kind;
            }
            if(content.Count>0&&content.Values.Count(kind=>kind=="Settings")!=1)
                throw new InvalidDataException("One linked content language setting is required for caption references");
        }
        if(captionView){
            if(content.Values.Count(v=>v=="Settings")!=1)throw new InvalidDataException("A caption View requires content settings");
            regions=captions=true;
        }
        if(ids.Count==0&&!renderTrack&&content.Count==0)return;
        Widgets=new(ids,extended,flow,scroll,regions,captions,content,named&&content.Count>0){
            // Only the validated, linked canvas profile can supply UI documents.
            Spoken=spoken,IOEnabled=captionView,FirstDecorationId=captionView?1024:1,
            LiveLanguage=named&&registry.Project.Entry is {} run&&registry.Get(run).Provides.TryGetValue(run,out var runImpl)&&
                registry.Get(runImpl.Id).Imports.Values.Any(i=>i.Id=="Confectory.Language::Format"&&i.Scope==null&&
                   i.Signature.Return=="string"&&i.Signature.Args.Count==3&&i.Signature.Args.All(p=>p.Type=="string"&&p.Mode==null))&&
                registry.Get(runImpl.Id).Imports.Values.Any(i=>i.Id=="Confectory.UIOrder::Activate"&&i.Scope!=null),
            DocumentAuthoring=extended.Contains(WidgetLayouts.Panel)&&flow&&scroll&&
                registry.Get(WidgetLayouts.Panel).Fields.ContainsKey("DocumentTitle"),
            SizeToContent=registry.Elements.TryGetValue(WidgetLayouts.Image,out var imageLayout)&&
                imageLayout.Fields.ContainsKey("SizeToContent")&&DecorationContract(imageLayout),
            ClipEffects=regions&&registry.Project.Dependencies.ContainsKey("Confectory.RunAudio")&&
                registry.Elements.Values.Any(e=>e.Kind=="implementation"&&PackPaths.Namespace(e.Id)==registry.Project.Namespace&&
                    e.Imports.Values.Any(i=>i.Id=="Confectory.RunAudio::DecodeRegion")&&
                    e.Imports.Values.Any(i=>i.Id=="Confectory.RunAudio::TransformClip"&&i.Scope is null&&
                        i.Signature.Format(false)=="(string, string, string) -> string"))
        };
        Widgets.IndexValueCalls(registry);
        foreach(var (id,type) in ids)
            if(WidgetLayouts.Sizable(type)){
                int fit=WidgetLayouts.FitFields.Count(registry.Get(id).Data.ContainsKey);
                if(fit==2)Widgets.Fitted.Add(id);
                else if(fit!=0)throw new InvalidDataException("Incomplete UIOrder canvas fit profile");
                int count=WidgetLayouts.SizingFields.Count(registry.Get(id).Data.ContainsKey);
                if(count==3)Widgets.Responsive.Add(id);
                else if(count!=0)throw new InvalidDataException("Incomplete UIOrder sizing profile");
            }
        if(firstAction!=null&&extended.Contains(WidgetLayouts.Button)){
            var buttonSchema=registry.Get(WidgetLayouts.Button);
            var action=new SchemaDatum("reference",null,firstAction,null,null,registry.Project.Namespace+"::__LayoutOwner",buttonSchema.Loc);
            if(buttonSchema.Fields.ContainsKey("Text")&&FunctionChoices(buttonSchema.Fields["Action"],action,0))
                Widgets.ButtonActions.Add(firstAction);
        }
        foreach(var (id,type) in ids)
            if(type==WidgetLayouts.Button){
                var data=registry.Get(id).Data;
                if(data.ContainsKey("Text"))Widgets.CaptionedButtons.Add(id);
                // Offer only implementations already linked to the admitted layout.
                var schema=registry.Get(type);
                if(extended.Contains(type)&&schema.Fields.ContainsKey("Text")&&
                    data.TryGetValue("Action",out var action)&&action.Reference is {} provider&&
                    FunctionChoices(schema.Fields["Action"],action,0))Widgets.ButtonActions.Add(provider);
            }
        foreach(var (id,type) in ids)
            if(type==WidgetLayouts.Panel&&registry.Get(id).Data.ContainsKey("DocumentTitle")){
                var title=registry.Get(id).Data["DocumentTitle"].Scalar?.GetString();
                if(!extended.Contains(type)||!WidgetLayouts.ValidDocumentTitle(title)||registry.Get(id).Data["ParentId"].Scalar?.GetInt32()!=0)
                    throw new InvalidDataException("UI documents require a named root canvas");
                Widgets.DocumentRoots.Add(id);
            }
        foreach(string id in Widgets.Sprites){
            var data=registry.Get(id).Data;
            Widgets.SetSpriteName(id,data["Name"].Scalar?.GetString()??"");
            if(data["SourceImage"].Scalar?.GetString() is { Length:>0 })Widgets.FixedSources.Add(id);
            if(data.ContainsKey("PixelsPerUnit"))Widgets.Measured.Add(id);
        }
        if(Widgets.Named)
            foreach(var (id,kind) in content)
                if(kind!="Settings")Widgets.AdmitName(id,registry.Get(id).Data["Name"].Scalar?.GetString());
    }

    // The project may instantiate the exact linked contracts. Neither
    // the settings singleton nor the supplying pack becomes writable.
    // Select one consistent numeric profile per declaration. A legacy int
    // pack retains its original transport, revision targets and constraints.
    static bool FractionalField(Element schema,string key)=>
        schema.Id is WidgetLayouts.Panel or WidgetLayouts.Button or WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed&&
        (key switch {
            "AnchorX" or "AnchorY" or "AnchorMaxX" or "AnchorMaxY" or "PivotX" or "PivotY"=>"AnchorX",
            "X" or "Y" or "MarginLeft" or "MarginRight" or "MarginTop" or "MarginBottom"=>"X",
            _=>null
        }) is {} profile&&schema.Fields.TryGetValue(profile,out var x)&&x.Type=="double";
    static bool DecorationContract(Element schema)=>schema.Id is WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed&&schema.Parent is null&&schema.Values.Count==0&&
        schema.Fields.Keys.ToHashSet().SetEquals(WidgetLayouts.DecorationFields(schema.Id,schema.Fields.ContainsKey("SizeToContent"),schema.Fields.ContainsKey("Sizing"),schema.Fields.ContainsKey("CanvasFitWidth")))&&
        schema.Fields.All(row=>row.Value.Cardinality=="single"&&row.Value.Origin==schema.Id&&(row.Key=="SourceUI"
                ?row.Value.Kind=="reference"&&row.Value.Type==WidgetLayouts.Panel
                :row.Value.Kind=="general"&&row.Value.Type==(FractionalField(schema,row.Key)?"double":WidgetLayouts.DecorationType(row.Key))));
    internal bool DocumentSchema(Element schema)=>schema.Id==WidgetLayouts.Panel&&Widgets?.DocumentAuthoring==true&&(pictureView||Widgets.Screens.Any());
    internal bool DecorationSchema(Element schema)=>
        (pictureView?schema.Id==WidgetLayouts.Image||schema.Id is WidgetLayouts.Embed or WidgetLayouts.Text&&Widgets?.NestedOnly==true:Widgets?.Screens.Any()==true)&&DecorationContract(schema);

    internal bool SpriteSchema(Element schema)=>Widgets is {IOEnabled:false}&&schema.Id==WidgetLayouts.Sprite&&
        registry.Project.Dependencies.TryGetValue("Confectory.RenderAuthoring",out var render)&&render.Version=="0.1.0"&&
        schema.Parent is null&&schema.Values.Count==0&&WidgetLayouts.SpriteShape(schema.Fields.Keys)&&
        schema.Fields.All(row=>row.Value.Cardinality=="single"&&row.Value.Origin==schema.Id&&row.Value.Kind=="general"&&
            row.Value.Type==(row.Key switch{"Name" or "SourceImage"=>"string","PixelsPerUnit"=>"double",_=>"int"}));

    internal bool LanguageSchema(Element schema)
    {
        return Widgets?.Named==true&&WidgetLayouts.DefinitionSchema(schema.Id)&&schema.Parent is null&&schema.Values.Count==0&&
            schema.Fields.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(WidgetLayouts.NamedFields)&&
            schema.Fields.Values.All(f=>f.Cardinality=="single"&&f.Origin==schema.Id&&f.Kind=="general"&&f.Type=="string");
    }
}

internal sealed partial class WidgetLayouts(Dictionary<string,string> ids,HashSet<string> extended,bool flow,bool scroll,bool regions,bool captions,Dictionary<string,string> content,bool named)
{
    internal const string Panel="Confectory.UIOrder::CanvasLayout",Button="Confectory.UIOrder::ButtonLayout",Screen="Confectory.UIOrder::ScreenLayout";
    internal const string Text="Confectory.UIOrder::TextLayout";
    internal static readonly string[] TextFields=["Name","Text","Id","ParentId","Order","X","Y","Width","Height","AnchorX","AnchorY","PivotX","PivotY","AnchorMaxX","AnchorMaxY","MarginLeft","MarginRight","MarginTop","MarginBottom"];
    internal const string Embed="Confectory.UIOrder::EmbeddedLayout";
    static readonly string[] EmbedFields=[..TextFields.Where(x=>x!="Text"),"SourceUI","SizeToContent"];
    internal const string Image="Confectory.UIOrder::ImageLayout";
    internal static readonly string[] ImageFields=[..TextFields.Where(x=>x!="Text"),"Image","ImageFit","ImageScale","ImageDisplayWidth","ImageDisplayHeight"];
    static readonly string[] SizedImageFields=[..ImageFields,"SizeToContent"];
    // Generated controls reserve their stable one-based indices (including
    // archived controls). Decorations must not take a future input's ID.
    internal int FirstDecorationId {get;init;}=1;
    internal bool FitsNewDocument(int controls)=>ids.Count+1+controls<=64&&ids.Values.Count(kind=>kind==Panel)<32;
    internal bool DocumentAuthoring {get;init;}
    internal bool NestedOnly=>IOEnabled&&DocumentAuthoring;
    internal FunctionCreation? Game {get;set;}
    // Resolve from the final candidate graph. A panel move cannot silently
    // migrate the function, key route or sound of a descendant to another page.
    internal string? ScreenRoot(string panel,Func<RevisionTarget,JsonElement> read){
        if(ids.GetValueOrDefault(panel)!=Panel)return null;
        if(DocumentRoots.Contains(panel))return panel;
        var panels=ButtonParents.ToDictionary(id=>read(new(id,"Id")).GetInt32());
        for(int depth=0;depth<panels.Count;depth++){
            if(!panels.TryGetValue(read(new(panel,"ParentId")).GetInt32(),out var owner))return null;
            panel=owner;
            if(DocumentRoots.Contains(panel))return panel;
        }
        return null;
    }
    internal bool SizeToContent {get;init;}
    // Older native declarations omit the whole profile. Never synthesize
    // revision targets or change the meaning of an existing anchor range.
    internal static readonly string[] SizingFields=["Sizing","FillWidth","FillHeight"];
    internal static readonly string[] FitFields=["CanvasFitWidth","CanvasFitHeight"];
    internal static bool OptionalLayoutField(string key)=>SizingFields.Contains(key)||FitFields.Contains(key);
    internal HashSet<string> Fitted {get;}=new(StringComparer.Ordinal);
    internal static bool Sizable(string schema)=>schema is Panel or Button or Text or Image or Embed;
    internal HashSet<string> Responsive {get;}=new(StringComparer.Ordinal);
    internal static string[] DecorationFields(string type,bool sized,bool responsive,bool fitted){
        var fields=type==Embed?EmbedFields:type==Image?(sized?SizedImageFields:ImageFields):TextFields;
        if(fitted)fields=[..fields,..FitFields];
        return responsive?[..fields,..SizingFields]:fields;
    }
    internal static string DecorationType(string field)=>field switch{
        "Name" or "Text" or "Image" or "ImageFit" or "Sizing"=>"string","ImageScale" or "FillWidth" or "FillHeight"=>"double","SizeToContent"=>"bool",_=>"int"};
    internal string? Decoration(string id)=>ids.GetValueOrDefault(id) is Text or Image or Embed?ids[id]:null;
    internal HashSet<string> DocumentRoots {get;}=new(StringComparer.Ordinal);
    internal static bool ValidDocumentTitle(string? title)=>NameValid(title);
    internal bool OwnerOnlyReference(RevisionTarget t)=>Decoration(t.ObjectId)==Embed||
        t.FieldId=="DocumentTitle"&&DocumentRoots.Contains(t.ObjectId)||
        t.FieldId is "Action" or "Panel"&&authoredButtons.Contains(t.ObjectId);
    readonly HashSet<string> authoredButtons=new(StringComparer.Ordinal);
    internal HashSet<string> ButtonActions {get;}=new(StringComparer.Ordinal);
    internal IEnumerable<string> ButtonParents=>ids.Where(row=>row.Value==Panel).Select(row=>row.Key);
    internal bool GameDocument(string owner,string id)=>NestedOnly&&DocumentRoots.Contains(id)&&
        Game?.IsGameRoot(id)==true&&ids.GetValueOrDefault(id)==Panel&&PackPaths.Namespace(owner)==PackPaths.Namespace(id);
    internal string SourceDocument(JsonElement raw){
        var source=ReferenceValue(raw).GetProperty("$ref").GetString();
        return source!=null&&DocumentRoots.Contains(source)&&Game?.IsGameRoot(source)==true?source:
            throw new InvalidDataException("Unlinked source View");
    }
    internal bool CreatedParent(string owner,string id)=>authoredPanels.Contains(id)&&
        ids.GetValueOrDefault(id)==Panel&&PackPaths.Namespace(owner)==PackPaths.Namespace(id);
    internal HashSet<string> CaptionedButtons {get;}=new(StringComparer.Ordinal);
    internal const string Sprite="Confectory.RenderAuthoring::Sprite";
    static readonly string[] SpriteFields=["Name","SourceImage","X","Y","Width","Height","PivotX","PivotY"];
    static readonly string[] MeasuredFields=[..SpriteFields,"PixelsPerUnit"];
    // Created and imported pre-bound Sprites own an immutable source.
    // Older empty declarations are slots, assignable once in the editor.
    internal readonly HashSet<string> FixedSources=new(StringComparer.Ordinal);
    internal readonly HashSet<string> Measured=new(StringComparer.Ordinal);
    internal static string[] SpriteKeys(bool measured)=>measured?MeasuredFields:SpriteFields;
    internal static bool SpriteShape(IEnumerable<string> fields){
        var keys=fields.ToHashSet(StringComparer.Ordinal);
        return keys.SetEquals(SpriteKeys(keys.Contains("PixelsPerUnit")));
    }
    internal string[] SpriteKeys(string id)=>SpriteKeys(Measured.Contains(id));
    internal static double Density(JsonElement value)=>
        WideNumeric.TryDecode("double",value,out var number)&&number.GetDouble() is >=0.001 and <=100000
            ?number.GetDouble():throw new ArgumentException("Invalid Sprite pixels per unit");
    internal IEnumerable<string> Sprites=>ids.Where(p=>p.Value==Sprite).Select(p=>p.Key);
    internal bool IsSprite(string id)=>ids.GetValueOrDefault(id)==Sprite;
    internal bool SpriteLink(JsonElement value)=>value.GetString() is {} link&&link.StartsWith("sprite:",StringComparison.Ordinal)&&IsSprite(link[7..]);
    internal const string Press="Confectory.UIOrder::PressedBinding";
    internal IEnumerable<string> Bindings=>ids.Where(p=>p.Value==Press).Select(p=>p.Key);
    internal string[] InputActions(RevisionJournal journal)=>Bindings.Select(id=>journal.Get(new(id,"KeyCode")).Value.GetString()!).Order(StringComparer.Ordinal).ToArray();
    internal bool IsSound(RevisionTarget t)=>t.FieldId=="Sound"&&(ids.GetValueOrDefault(t.ObjectId)==Press||IOType(t.ObjectId)==SoundType);
    internal bool IsRegion(RevisionTarget t)=>regions&&(ids.GetValueOrDefault(t.ObjectId)==Press||IOType(t.ObjectId)==SoundType)&&
        (t.FieldId is "TrimStartSample" or "TrimEndSample" or "Loop"||
         captions&&t.FieldId is "StandardCaptions" or "ClosedCaptions");
    internal bool IsResource(RevisionTarget t)=>IsSprite(t.ObjectId)||IsImage(t)||IsSound(t)||IsRegion(t);
    static readonly string[] Locales=["ko","en","es","fr","de","it","pt","ru","ja","zh"];
    internal static readonly string[] Translations=["DefaultLocale",..Locales.Select(id=>char.ToUpperInvariant(id[0])+id[1..])];
    internal static readonly string[] NamedFields=["Name",..Translations];
    internal bool Named=>named;
    internal static string[] LanguageFields(string kind,bool withName)=>kind=="Settings"?["DefaultContentLanguage"]:withName?NamedFields:Translations;
    internal static bool DefinitionSchema(string id)=>id is "Confectory.Language::Sentence" or "Confectory.Language::Noun";
    readonly Dictionary<string,string> titles=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> nameOwners=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> spriteNames=new(StringComparer.Ordinal);
    internal void SetSpriteName(string id,string name)=>spriteNames[id]=name;
    internal string? Title(string id)=>spriteNames.GetValueOrDefault(id)??titles.GetValueOrDefault(id);
    static string NameKey(string value)=>value.Normalize(NormalizationForm.FormKC).ToLowerInvariant();

    // Validate the entire new object before acquiring an ID or registering
    // its source edge. Replay uses the immutable descriptor; the live commit
    // also checks dimensions against the owner's current resource ledger.
    internal bool ValidSpriteCreation(JsonElement values,Func<RigAssetCatalog.PictureRef,ManagedResourceLedger.PictureChoice?>? source=null)
    {
        if(ids.Count>=64||values.ValueKind!=JsonValueKind.Object)return false;
        try{
            var name=values.GetProperty("Name").GetString();
            if(!NameValid(name)||spriteNames.Values.Any(old=>NameKey(old)==NameKey(name!)))return false;
            if(values.TryGetProperty("PixelsPerUnit",out var density))_=Density(density);
            return ValidSprite(values.GetProperty,source,true);
        }
        catch(Exception e)when(e is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException){return false;}
    }
    static bool ValidSprite(Func<string,JsonElement> get,Func<RigAssetCatalog.PictureRef,ManagedResourceLedger.PictureChoice?>? source,bool creating)
    {
        int N(string key)=>get(key).GetInt32();
        int x=N("X"),y=N("Y"),width=N("Width"),height=N("Height");
        if(width<1||height<1||x<0||y<0||x>2048-width||y>2048-height||N("PivotX") is <0 or >1000||N("PivotY") is <0 or >1000)return false;
        var refImage=Picture(get("SourceImage"));
        if(refImage==null)return !creating;
        if(source==null)return true;
        var image=source(refImage);
        return image!=null&&x<=image.Width-width&&y<=image.Height-height;
    }
    static bool NameValid(string? name)=>name is {Length:>0 and <=60}&&name.Trim()==name&&!name.Contains('/')&&!name.Any(char.IsControl);
    internal void AdmitName(string id,string? name)
    {
        if(!NameValid(name)||!nameOwners.TryAdd(name!,id))throw new InvalidDataException("Invalid or duplicate language definition name");
        titles[id]=name!;
    }
    internal bool ValidCreation(JsonElement values)=>values.EnumerateObject().All(p=>ValidLanguageField(p.Name,p.Value))&&
        !nameOwners.ContainsKey(values.GetProperty("Name").GetString()!);
    internal string? SettingsId {get;}=content.FirstOrDefault(row=>row.Value=="Settings").Key;
    internal void UnregisterDefinition(string id)
    {
        content.Remove(id);
        if(titles.Remove(id,out string? title))nameOwners.Remove(title);
    }
    // Only the workshop's confirmed project-local CanvasLayout declarations
    // can supplement the immutable imported choices of ButtonLayout.Panel.
    readonly HashSet<string> authoredPanels=new(StringComparer.Ordinal);
    internal bool AuthoredParent(RevisionTarget target,string id)=>target.FieldId=="Panel"&&
        ids.GetValueOrDefault(target.ObjectId)==Button&&CreatedParent(target.ObjectId,id);
    internal IEnumerable<string> ParentChoices(RevisionTarget target)=>authoredPanels.Where(id=>AuthoredParent(target,id));

    internal void RegisterDefinition(string id,string schema,JsonElement initial)
    {
        if(IOEnabled&&IsIO(schema))io.Add(id,schema);
        if(schema is Sprite or Text or Image or Embed or Panel or Button)ids.Add(id,schema);
        if(schema==Sprite)FixedSources.Add(id);
        if(schema==Sprite&&initial.TryGetProperty("PixelsPerUnit",out _))Measured.Add(id);
        if(Sizable(schema)&&initial.TryGetProperty("CanvasFitWidth",out _))Fitted.Add(id);
        if(Sizable(schema)&&initial.TryGetProperty("Sizing",out _))Responsive.Add(id);
        if(schema==Button){
            authoredButtons.Add(id);
            if(initial.TryGetProperty("Text",out _))CaptionedButtons.Add(id);
        }
        if(schema==Panel){
            authoredPanels.Add(id);
            if(initial.TryGetProperty("DocumentTitle",out _))DocumentRoots.Add(id);
        }
        if(named&&DefinitionSchema(schema))content.Add(id,schema.Split("::")[1]);
    }
    internal void ObserveNames(RevisionCommit commit)
    {
        foreach(var c in commit.Changes)
            if(c.Target.FieldId=="Name"&&IsSprite(c.Target.ObjectId))SetSpriteName(c.Target.ObjectId,c.Value.GetString()!);
        if(!named)return;
        var renamed=commit.Changes.Where(c=>c.Target.FieldId=="Name"&&content.GetValueOrDefault(c.Target.ObjectId) is "Noun" or "Sentence").ToArray();
        foreach(var c in renamed)if(titles.Remove(c.Target.ObjectId,out var old))nameOwners.Remove(old);
        foreach(var c in renamed)AdmitName(c.Target.ObjectId,c.Value.GetString());
    }
    internal bool Referenced(string id,RevisionJournal journal)=>CaptionSites(id,journal,_=>true).Any();
    internal IEnumerable<RevisionTarget> CaptionSites(string id,RevisionJournal journal,Func<RevisionTarget,bool> allowed)
    {
        // Include both button bindings and independent sounds, even dormant cues.
        if(!captions)yield break;
        foreach(var binding in SoundSlots)
        foreach(var key in new[]{"StandardCaptions","ClosedCaptions"}){
            var target=new RevisionTarget(binding,key);
            if(!allowed(target))continue;
            var text=journal.Get(target).Value.GetString();
            if(string.IsNullOrEmpty(text))continue;
            using var doc=JsonDocument.Parse(text);
            var track=doc.RootElement;
            bool Uses(JsonElement cue)=>cue.TryGetProperty("sentenceId",out var sentence)&&sentence.GetString()==id||
                cue.GetProperty("speaker").TryGetProperty("wordId",out var noun)&&noun.GetString()==id;
            if(Uses(track.GetProperty("single"))||track.GetProperty("cues").EnumerateArray().Any(Uses))yield return target;
        }
    }
    internal IEnumerable<(string Id,string Kind)> LanguageEntries=>content.Select(p=>(p.Key,p.Value));
    internal string? LanguageKind(string id)=>content.GetValueOrDefault(id);
    internal bool ContainsLanguage(string id)=>content.ContainsKey(id);
    internal bool ScopedTrack(RevisionTarget t)=>content.Count>0&&IsRegion(t)&&t.FieldId is "StandardCaptions" or "ClosedCaptions";
    static bool ValidLanguageField(string name,JsonElement value)=>value.ValueKind==JsonValueKind.String&&
        (name=="Name"?NameValid(value.GetString()):name is "DefaultLocale" or "DefaultContentLanguage"?Locales.Contains(value.GetString()):value.GetString()!.Length<=128);

    // Validate inactive cues too, including the exact role of each reference.
    internal bool Spoken {get;init;}
    internal bool CaptionBudget(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString()!.Length<=(Spoken?8192:1024);
    internal bool ReadableTrack(JsonElement value,Func<string,bool> visible)
    {
        try{return ValidTrack(value,visible);}
        catch(Exception e)when(e is ArgumentException or FormatException or KeyNotFoundException or InvalidOperationException or JsonException){return false;}
    }
    bool ValidTrack(JsonElement value,Func<string,bool>? visible=null)
    {
        string? raw=value.GetString();
        if(raw=="")return true;
        if(raw==null||!CaptionBudget(value))return false;
        using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=5});
        var track=doc.RootElement;
        static bool Keys(JsonElement e,params string[] names)=>
            e.EnumerateObject().Count()==names.Length&&names.All(name=>e.TryGetProperty(name,out _));
        bool Caption(JsonElement row,bool segment=false)
        {
            bool linked=row.GetProperty("source").GetString() switch{
                "text"=>false,"sentence"=>true,_=>throw new JsonException()};
            if(!Keys(row,["source","text","speaker",..segment?new[]{"id","start","end"}:Array.Empty<string>(),
                ..linked?new[]{"sentenceId"}:Array.Empty<string>(),
                ..linked&&Spoken&&row.TryGetProperty("sources",out _)?new[]{"sources"}:Array.Empty<string>()])||row.GetProperty("text").ValueKind!=JsonValueKind.String)return false;
            if(linked&&(row.GetProperty("sentenceId").GetString() is not {} sentence||content.GetValueOrDefault(sentence)!="Sentence"||visible?.Invoke(sentence)==false))return false;
            if(row.TryGetProperty("sources",out var sources)&&
                (sources.ValueKind!=JsonValueKind.Object||sources.EnumerateObject().Any(p=>!Guid.TryParseExact(p.Name,"N",out _)||
                    NativePresentation.SpokenSource(p.Value.GetString())==null)))return false;
            var speaker=row.GetProperty("speaker");
            if(speaker.GetProperty("text").ValueKind!=JsonValueKind.String)return false;
            return speaker.GetProperty("mode").GetString() switch{
                "none" or "text"=>Keys(speaker,"mode","text"),
                "variable"=>Spoken&&Keys(speaker,"mode","text","variableName","typeId")&&
                    speaker.GetProperty("typeId").GetString() is {} actor&&
                    (actor is Button or Panel||CaptionPins?.SpeakerKnown(actor,speaker.GetProperty("variableName").GetString())==true)&&
                    speaker.GetProperty("variableName").GetString() is {Length:>0 and <=60} variable&&variable.Trim()==variable&&!variable.Any(char.IsControl),
                "word"=>Keys(speaker,"mode","text","wordId")&&speaker.GetProperty("wordId").GetString() is {} noun&&content.GetValueOrDefault(noun)=="Noun"&&visible?.Invoke(noun)!=false,
                _=>false};
        }
        if(!Keys(track,"mode","single","cues")||track.GetProperty("mode").GetString() is not ("single" or "segments" or "none")||
            !Caption(track.GetProperty("single")))return false;
        var cueIds=new HashSet<string>(StringComparer.Ordinal){"single"};
        foreach(var cue in track.GetProperty("cues").EnumerateArray()){
            if(!Caption(cue,true)||cue.GetProperty("id").GetString() is not {Length:>0 and <=64} key||
                !cueIds.Add(key)||!Spoken&&cueIds.Count>5)return false;
            double start=cue.GetProperty("start").GetDouble(),end=cue.GetProperty("end").GetDouble();
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end>864000||end-start<.01-1e-10)return false;
        }
        return true;
    }
    internal sealed record WaveRef(string Id,string Hash);
    internal bool ClipEffects {get;init;}
    internal static WaveRef? Sound(JsonElement value)=>Sound(value,out _);
    internal static WaveRef? Sound(JsonElement value,out double? rate)
    {
        rate=null;
        string raw=value.GetString()!;
        if(raw=="")return null;
        using var doc=JsonDocument.Parse(raw);
        var root=doc.RootElement;
        string id=root.GetProperty("id").GetString()!,hash=root.GetProperty("hash").GetString()!;
        if(!root.TryGetProperty("playbackRate",out var speed))
        {
            if(raw!=JsonSerializer.Serialize(new{id,hash}))throw new ArgumentException("Invalid wave reference");
        }
        else
        {
            double pitch=root.GetProperty("pitchSemitones").GetDouble(),r=speed.GetDouble();
            if(root.EnumerateObject().Count()!=4||!double.IsFinite(r)||r is <.25 or >4||
                !double.IsFinite(pitch)||pitch is <-24 or >24)throw new ArgumentException("Invalid sound settings");
            rate=r;
        }
        if(id is not {Length:32}||hash is not {Length:64}||!(id+hash).All(char.IsAsciiHexDigitLower))
            throw new ArgumentException("Invalid wave identity");
        return new(id,hash);
    }
    internal static bool FitsClip(int frames,int start,int end,double rate)=>
        start<frames&&Math.Ceiling((Math.Min(frames,end==0?frames:end)-start)/rate-1e-8)<=262122;
    internal IEnumerable<WaveRef> Sounds(RevisionJournal journal)=>SoundSlots.Select(id=>Sound(journal.Get(new(id,"Sound")).Value)).OfType<WaveRef>().Distinct();
    // The FrameControl key remains one exact string. Consume each allowed
    // modifier once in capture order so neither aliases nor partial matches
    // can bypass the project-wide binding uniqueness check.
    // The phase travels with the same approved logical key in the snapshot,
    // FrameControl and the authored route. A chord still owns one binding.
    static string Chord(string key)=>key.StartsWith("released:",StringComparison.Ordinal)?key["released:".Length..]:key.StartsWith("held:",StringComparison.Ordinal)?key[5..]:key;
    // One KeyCode target per action, including its edge. Legacy chords retain
    // their exact encoding and the action-local "primary" binding identity.
    internal static bool TryRoutes(string? value,out string[] routes,Dictionary<string,string>? layouts=null)
    {
        routes=[];
        if(AllowedKey(value)){routes=[value!];return true;}
        if(value is null||value.Length>1024||!value.StartsWith('{'))return false;
        try
        {
            using var doc=JsonDocument.Parse(value);
            var root=doc.RootElement;
            if(root.EnumerateObject().Count()!=3||root.GetProperty("v").GetInt32()!=1||
               root.GetProperty("trigger").GetString() is not ("pressed" or "released" or "held"))return false;
            string prefix=root.GetProperty("trigger").GetString() switch{"released"=>"released:","held"=>"held:",_=>""};
            var ids=new HashSet<string>(StringComparer.Ordinal);
            var keys=new List<string>();
            foreach(var item in root.GetProperty("bindings").EnumerateArray())
            {
                bool labelled=item.TryGetProperty("layout",out var layout);
                if(item.EnumerateObject().Count()!=(labelled?3:2)||item.GetProperty("id").GetString() is not {} id||
                   id!="primary"&&(id.Length!=32||!id.All(char.IsAsciiHexDigitLower))||!ids.Add(id)||
                   item.GetProperty("code").GetString() is not {} code||!AllowedKey(code)||Chord(code)!=code||
                   keys.Contains(prefix+code)||keys.Count>=32)return false;
                // Keycaps are display metadata. Never translate a physical code
                // or use the keyboard layout to disambiguate duplicate routes.
                if(labelled)
                {
                    if(code.Contains("Mouse",StringComparison.Ordinal)||code.StartsWith("Gamepad",StringComparison.Ordinal)||layout.GetString() is not ("us" or "ko" or "de" or "fr" or "jp"))return false;
                    if(layouts!=null)layouts[prefix+code]=layout.GetString()!;
                }
                keys.Add(prefix+code);
            }
            routes=keys.ToArray();
            return true;
        }
        catch(Exception e) when(e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException){return false;}
    }

    // The frame ABI registers one logical key per button. Map approved
    // physical aliases to it *before* the ordered frame queue. A button
    // without bindings has a private tap route, never an approved input.
    internal JsonElement? RuntimeInput(RevisionTarget t,JsonElement value)
    {
        if(t.FieldId!="KeyCode"||ids.GetValueOrDefault(t.ObjectId)!=Press)return null;
        if(!TryRoutes(value.GetString(),out var keys))throw new InvalidDataException("Invalid button inputs");
        return JsonSerializer.SerializeToElement(keys.FirstOrDefault()??"tap:"+JsonData.Digest(t.ObjectId)[..32]);
    }
    internal sealed record InputMap(IReadOnlyDictionary<string,string> Routes,IReadOnlyDictionary<string,string> Layouts);
    internal static InputMap InputRoutes(string[] actions)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        var layouts=new Dictionary<string,string>(StringComparer.Ordinal);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        if(actions.Length>32)throw new InvalidDataException("Too many actions");
        foreach(string action in actions)
        {
            if(!TryRoutes(action,out var keys,layouts))throw new InvalidDataException("Invalid approved inputs");
            foreach(string key in keys)
            {
                if(!seen.Add(Chord(key))||seen.Count>32)throw new InvalidDataException("Invalid approved input set");
                result.Add(key,keys[0]);
            }
        }
        return new(result,layouts);
    }
    static bool AllowedKey(string? key)
    {
        if(key is null||key.Length>64)return false;
        ReadOnlySpan<char> code=Chord(key);
        // Standard Gamepad buttons 0..16 are physical aliases. No keyboard
        // modifiers or device identity. A stick direction is a digital edge.
        if(code.StartsWith("GamepadAxis",StringComparison.Ordinal))
            return code.Length==20&&code[11] is >= '0' and <= '3'&&code[12..] is "Positive" or "Negative";
        const string pad="GamepadButton";
        if(code.StartsWith(pad,StringComparison.Ordinal))
        {
            var digits=code[pad.Length..];
            return digits.Length==1&&char.IsAsciiDigit(digits[0])||
                digits.Length==2&&digits[0]=='1'&&digits[1] is >= '0' and <= '6';
        }
        if(code.StartsWith("Ctrl+",StringComparison.Ordinal))code=code[5..];
        if(code.StartsWith("Alt+",StringComparison.Ordinal))code=code[4..];
        if(code.StartsWith("Shift+",StringComparison.Ordinal))code=code[6..];
        if(code.StartsWith("Meta+",StringComparison.Ordinal))code=code[5..];
        return code is "Enter" or "Space" or "Escape" or "ArrowUp" or "ArrowDown" or "ArrowLeft" or "ArrowRight"||
            code is "F1" or "F2" or "F3" or "F4" or "F5" or "F6" or "F7" or "F8" or "F9" or "F10" or "F11" or "F12"||
            code is "Backquote" or "Minus" or "Equal" or "Backspace" or "Tab" or "BracketLeft" or "BracketRight" or "Backslash" or
                "CapsLock" or "Semicolon" or "Quote" or "Comma" or "Period" or "Slash" or "IntlBackslash" or "ContextMenu" or
                "PrintScreen" or "ScrollLock" or "Pause" or "Insert" or "Home" or "PageUp" or "Delete" or "End" or "PageDown" or
                "Lang1" or "Lang2" or "IntlYen" or "IntlRo" or "NonConvert" or "Convert" or "KanaMode" or
                "NumLock" or "NumpadDivide" or "NumpadMultiply" or "NumpadSubtract" or "NumpadAdd" or "NumpadDecimal" or "NumpadEnter"||
            code.Length==7&&code.StartsWith("Numpad",StringComparison.Ordinal)&&char.IsAsciiDigit(code[6])||
            code is "Mouse0" or "Mouse1" or "Mouse2" or "Mouse3" or "Mouse4"||
            code.Length==4&&code.StartsWith("Key",StringComparison.Ordinal)&&char.IsAsciiLetterUpper(code[3])||
            code.Length==6&&code.StartsWith("Digit",StringComparison.Ordinal)&&char.IsAsciiDigit(code[5]);
    }
    internal IEnumerable<string> Screens=>ids.Where(p=>p.Value==Screen).Select(p=>p.Key);
    internal bool Includes(string id)=>ids.ContainsKey(id);
    internal bool CanEdit(RevisionTarget t,bool full)=>!Includes(t.ObjectId)||
        t.FieldId!="Id"&&(t.FieldId!="ParentId"||full);
    internal IEnumerable<RevisionTarget> ImageSlots=>ids.Where(p=>p.Value is Button or Sprite or Image)
        .Select(p=>new RevisionTarget(p.Key,p.Value==Sprite?"SourceImage":"Image"));
    internal bool IsImage(RevisionTarget t)=>t.FieldId=="Image"&&ids.GetValueOrDefault(t.ObjectId) is Button or Image;
    internal static RigAssetCatalog.PictureRef? Picture(JsonElement value)=>Reference(value) is {} r?new(r.Id,r.Hash):null;
    static (string Id,string Hash)? Reference(JsonElement value)
    {
        string raw=value.GetString()!;
        if(raw=="")return null;
        using var doc=JsonDocument.Parse(raw);
        string id=doc.RootElement.GetProperty("id").GetString()!,hash=doc.RootElement.GetProperty("hash").GetString()!;
        if(id is not {Length:32}||hash is not {Length:64}||!(id+hash).All(char.IsAsciiHexDigitLower)||
            raw!=JsonSerializer.Serialize(new{id,hash}))throw new ArgumentException("Canonical widget resource reference required");
        return (id,hash);
    }
    internal IEnumerable<RigAssetCatalog.PictureRef> Pictures(RevisionJournal journal)
    {
        foreach(var (id,kind) in ids){
            if(kind is not (Button or Sprite or Image))continue;
            var value=journal.Get(new(id,kind==Sprite?"SourceImage":"Image")).Value;
            if(kind==Button&&SpriteLink(value))continue;
            if(Picture(value) is {} image)yield return image;
        }
    }

    // Materialize the two logical dimensions in the same delta as the source
    // or presentation edit. Only the live host consults approved PNG metadata.
    internal static bool MatchesImageSize(Func<string,JsonElement> get,RigAssetCatalog.PictureRef? picture,
        Func<RigAssetCatalog.PictureRef,ManagedResourceLedger.PictureChoice?>? source)
    {
        int N(string name)=>get(name).GetInt32();
        int w,h;
        if(get("ImageFit").GetString()=="fixed"){
            w=N("ImageDisplayWidth");h=N("ImageDisplayHeight");
        }else{
            if(picture==null||source==null)return true; // empty slot keeps its size, replay needs no asset
            if(source(picture) is not {} png)return false;
            w=png.Width;h=png.Height;
        }
        if(!WideNumeric.TryDecode("double",get("ImageScale"),out var scale))return false;
        int Length(int n)=>Math.Clamp((int)Math.Floor(n*scale.GetDouble()+0.5),1,8192);
        return N("Width")==Length(w)&&N("Height")==Length(h);
    }

    internal bool Valid(IEnumerable<RevisionChange> changes,Func<RevisionTarget,JsonElement> current,bool initial=false,Func<WaveRef,int>? sampleCount=null,
        Func<RigAssetCatalog.PictureRef,ManagedResourceLedger.PictureChoice?>? source=null,
        string? newLeaf=null,string? leafType=null,JsonElement newValues=default)
    {
        if(initial)
            foreach(var (id,kind) in content)
                foreach(string name in LanguageFields(kind,named))
                    if(!ValidLanguageField(name,current(new(id,name))))return false;
        foreach(var c in changes)
            if(content.TryGetValue(c.Target.ObjectId,out var kind)&&LanguageFields(kind,named).Contains(c.Target.FieldId)&&
                !ValidLanguageField(c.Target.FieldId,c.Value))return false;
        if(named){
            var renamed=changes.Where(c=>c.Target.FieldId=="Name"&&titles.ContainsKey(c.Target.ObjectId)).ToArray();
            var newNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var c in renamed){
                string name=c.Value.GetString()!;
                if(!newNames.Add(name)||nameOwners.TryGetValue(name,out var other)&&!renamed.Any(r=>r.Target.ObjectId==other))return false;
            }
        }
        if(io.Count>0&&!ValidIO(changes.ToArray(),current,initial,sampleCount))return false;
        var delta=changes.Where(c=>Includes(c.Target.ObjectId)).ToDictionary(c=>c.Target,c=>c.Value);
        if(!initial&&delta.Count==0&&newLeaf==null)return true;
        // Validate the complete proposed layout before registering a new widget.
        IEnumerable<KeyValuePair<string,string>> layouts=ids;
        if(newLeaf!=null){
            if(leafType is not (Text or Image or Embed or Panel or Button)||ids.Count>=64||ids.ContainsKey(newLeaf))return false;
            if(leafType==Panel&&(!DocumentAuthoring||ids.Values.Count(kind=>kind==Panel)>=32))return false;
            layouts=layouts.Append(new(newLeaf,leafType));
        }
        if(ids.Count>64||ids.Values.Any(kind=>kind!=Sprite)&&(!Screens.Any()||ids.Count(p=>p.Value==Panel) is <1 or >32))return false;
        if(delta.Keys.Any(t=>t.FieldId=="Id"))return false;
        var parents=new Dictionary<int,int>();
        var embeds=new List<(int Parent,string Source)>();
        var names=new HashSet<string>(StringComparer.Ordinal);
        var keys=new HashSet<(string,int)>();
        var sizes=new HashSet<(int,int)>();
        int actionCount=0;
        var pressed=new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach(var (id,schema) in layouts)
            {
                JsonElement Get(string field){
                    if(id==newLeaf)return newValues.GetProperty(field);
                    var target=new RevisionTarget(id,field);
                    return delta.TryGetValue(target,out var val)?val:current(target);
                }
                int N(string field)=>Get(field).GetInt32();
                if(schema==Press)
                {
                    string? code=Get("KeyCode").GetString();
                    if(++actionCount>32||!TryRoutes(code,out var routes)||routes.Any(route=>!pressed.Add(Chord(route)))||
                        pressed.Count>32||N("Volume") is <0 or >100||
                        ids.GetValueOrDefault(Get("Button").GetProperty("$ref").GetString()!)!=Button)return false;
                    var sound=Sound(Get("Sound"),out var rate);
                    if(rate.HasValue&&!ClipEffects)return false;
                    if(captions&&(!ValidTrack(Get("StandardCaptions"))||!ValidTrack(Get("ClosedCaptions"))))return false;
                    if(regions)
                    {
                        int start=N("TrimStartSample"),end=N("TrimEndSample");
                        _=Get("Loop").GetBoolean();
                        // Source sample indices. Explicit endpoints must span at least 10 ms.
                        if(start is <0 or >=262122 || end is <0 or >262122 || end!=0&&end-start<160)return false;
                        if(sampleCount!=null&&sound!=null&&delta.Keys.Any(t=>t.ObjectId==id&&(IsSound(t)||IsRegion(t)))&&
                            !FitsClip(sampleCount(sound),start,end,rate??1))return false;
                    }
                    continue;
                }
                int width=N("Width"),height=N("Height");
                string? name=Get("Name").GetString()?.Trim();
                if(width is <1 or >8192||height is <1 or >8192||name is not {Length:>0 and <=60})return false;
                if(schema==Sprite){
                    if(delta.TryGetValue(new(id,"Name"),out var edit)&&(!NameValid(edit.GetString())||
                        Sprites.Any(other=>other!=id&&NameKey(delta.TryGetValue(new(other,"Name"),out var changed)?changed.GetString()!:spriteNames[other])==NameKey(name))))return false;
                    if(Measured.Contains(id))_=Density(Get("PixelsPerUnit"));
                    if(!ValidSprite(Get,delta.Keys.Any(t=>t.ObjectId==id)?source:null,false))return false;
                    continue;
                }
                if(schema==Screen){if(!sizes.Add((width,height)))return false;continue;}
                if(!names.Add(name.Normalize(NormalizationForm.FormKC).ToLowerInvariant())||N("Id")<1)return false;
                _=N("Order");
                double Percent(string field){
                    var token=Get(field);
                    if(token.ValueKind==JsonValueKind.Number)return token.GetInt32();
                    return WideNumeric.TryDecode("double",token,out var number)?number.GetDouble():double.PositiveInfinity;
                }
                double Offset(string field){
                    double n=Percent(field);
                    if(!double.IsFinite(n)||Math.Round(n*100)/100!=n)
                        return double.PositiveInfinity;
                    return n;
                }
                if(id==newLeaf&&newValues.TryGetProperty("CanvasFitWidth",out _)!=newValues.TryGetProperty("CanvasFitHeight",out _))return false;
                if(id==newLeaf?newValues.TryGetProperty("CanvasFitWidth",out _):Fitted.Contains(id))
                    foreach(var field in FitFields)if(N(field) is < -1 or >8192)return false;
                string? sizing="anchor";
                if(id==newLeaf?newValues.TryGetProperty("Sizing",out _):Responsive.Contains(id)){
                    sizing=Get("Sizing").GetString();
                    if(sizing is not ("anchor" or "fixed" or "fill" or "content")||
                        sizing=="content"&&schema is not (Panel or Button or Text)||
                        Percent("FillWidth") is <0 or >100||Percent("FillHeight") is <0 or >100)return false;
                }
                foreach(string axis in new[]{"X","Y"})
                    if(Percent("Anchor"+axis) is <0 or >100||Percent("Pivot"+axis) is <0 or >100||Math.Abs(Offset(axis))>1040384)return false;
                bool compact=NestedOnly&&DocumentRoots.Contains(id);
                if(schema is Text or Image or Embed||extended.Contains(schema)&&!compact)
                {
                    bool ValidAxis(string axis,string first,string last)
                    {
                        double end=Percent("AnchorMax"+axis);
                        double a=Offset(first),b=Offset(last);
                        return (end==-1||end>=Percent("Anchor"+axis)&&end<=100)&&
                            a is >= -8192 and <=8192&&b is >= -8192 and <=8192&&(sizing!="anchor"||a+b>=0||Get(first).ValueKind==JsonValueKind.String);
                    }
                    if(!ValidAxis("X","MarginLeft","MarginRight")||!ValidAxis("Y","MarginTop","MarginBottom"))return false;
                }
                if(flow&&schema==Panel&&!compact)
                {
                    string? layout=Get("Layout").GetString();
                    if(scroll&&(N("ScrollContentWidth") is <0 or >8192||N("ScrollContentHeight") is <0 or >8192))return false;
                    if(layout is not ("canvas" or "row" or "column" or "overlay" or "grid")&&
                        (!scroll||layout is not ("scroll-x" or "scroll-y" or "scroll-free"))||
                        N("GridColumns") is <1 or >64||N("Gap") is <0 or >8192||
                        N("PaddingLeft") is <0 or >8192||N("PaddingRight") is <0 or >8192||
                        N("PaddingTop") is <0 or >8192||N("PaddingBottom") is <0 or >8192)return false;
                }
                // A reusable document owns a title and must be a root. Child
                // containers use the same pack contract without that optional field.
                if(schema==Panel&&id==newLeaf&&!newValues.TryGetProperty("DocumentTitle",out _)){
                    // Use the same mode and scroll-capability checks as edits above.
                    if(!flow||N("ParentId")<=0||N("Id")<FirstDecorationId)return false;
                }
                else if(NestedOnly&&schema==Panel&&id==newLeaf)return false;
                else if((DocumentRoots.Contains(id)||schema==Panel&&id==newLeaf)&&
                    (N("ParentId")!=0||!ValidDocumentTitle(Get("DocumentTitle").GetString())))return false;
                if(NestedOnly&&schema==Panel&&!compact&&N("ParentId")<=0)return false;
                if(schema==Panel&&!parents.TryAdd(N("Id"),extended.Contains(schema)?N("ParentId"):0))return false;
                string parent="";
                if(schema==Text||CaptionedButtons.Contains(id)||schema==Button&&id==newLeaf)
                {
                    if(Get("Text").GetString() is not {Length:<=160} text||text.Any(char.IsControl)||
                        text.IndexOfAny(['\u2028','\u2029'])>=0)return false;
                }
                if(schema==Image)
                {
                    if(Get("ImageFit").GetString() is not ("contain" or "stretch" or "fixed")||
                        !WideNumeric.TryDecode("double",Get("ImageScale"),out var scale)||scale.GetDouble() is <0.01 or >16||
                        N("ImageDisplayWidth") is <1 or >8192||N("ImageDisplayHeight") is <1 or >8192)return false;
                    var picture=Picture(Get("Image"));
                    if(SizeToContent&&Get("SizeToContent").GetBoolean()&&(id==newLeaf||delta.Keys.Any(t=>
                        t.ObjectId==id&&t.FieldId is "Image" or "ImageScale" or "ImageFit" or "SizeToContent"
                            or "ImageDisplayWidth" or "ImageDisplayHeight" or "Width" or "Height"))&&
                        !MatchesImageSize(Get,picture,source))return false;
                }
                if(schema is Text or Image or Embed)
                {
                    if(N("Id")<FirstDecorationId)return false;
                    // As for nested canvases, ParentId is the immutable runtime panel ID.
                    if(!NameValid(Get("Name").GetString()))return false;
                    int panel=N("ParentId");
                    parent=ids.FirstOrDefault(pair=>pair.Value==Panel&&current(new(pair.Key,"Id")).GetInt32()==panel).Key;
                    if(parent==null)return false;
                    if(schema==Embed){
                        _=Get("SizeToContent").GetBoolean();
                        var raw=Get("SourceUI");
                        var reference=raw.ValueKind==JsonValueKind.String?TypedDataCatalog.NativeText(raw):raw;
                        if(reference.GetProperty("$ref").GetString() is not {} sourceId||ids.GetValueOrDefault(sourceId)!=Panel)return false;
                        if(NestedOnly&&!GameDocument(id,sourceId))return false;
                        embeds.Add((panel,sourceId));
                    }
                }
                if(schema==Button)
                {
                    if((id==newLeaf||authoredButtons.Contains(id))&&
                        !ButtonActions.Contains(ReferenceValue(Get("Action")).GetProperty("$ref").GetString()!))return false;
                    parent=ReferenceValue(Get("Panel")).GetProperty("$ref").GetString()!;
                    if(ids.GetValueOrDefault(parent)!=Panel)return false;
                    if(NestedOnly&&(Game?.ButtonPage(id) is not {} screen||
                        ScreenRoot(parent,t=>delta.TryGetValue(t,out var v)?v:current(t))!=screen))return false;
                    var image=Get("Image");
                    if(!SpriteLink(image))_=Picture(image);
                    else if(source!=null&&delta.ContainsKey(new(id,"Image"))){
                        // Resolve against the same candidate: assigning a blank slot
                        // and linking its first button can be one layout Save.
                        var slot=new RevisionTarget(image.GetString()![7..],"SourceImage");
                        if(Picture(delta.TryGetValue(slot,out var replacement)?replacement:current(slot))==null)return false;
                    }
                }
                if(!keys.Add((parent,N("Id"))))return false;
            }
            // Check the final combined proposal. Either participant may have
            // committed a different edge since this client's preview.
            foreach(int id in parents.Keys)
            {
                int cursor=id;
                for(int depth=0;cursor!=0;depth++)
                    if(depth>=parents.Count||!parents.TryGetValue(cursor,out cursor))return false;
            }
            // An instance is a paint reference to a complete root. Validate
            // against the final graph, including simultaneous reparenting.
            if(embeds.Count>0){
                var edges=parents.Keys.ToDictionary(id=>id,_=>new List<int>());
                foreach(var (id,parent) in parents)if(parent!=0)edges[parent].Add(id);
                var sources=new HashSet<string>();
                long pixels=0;
                foreach(var (parent,refId) in embeds){
                    int target=current(new(refId,"Id")).GetInt32();
                    if(parents[target]!=0)return false;
                    edges[parent].Add(target);
                    if(!sources.Add(refId))continue;
                    int Size(string field){
                        var t=new RevisionTarget(refId,field);
                        return (delta.TryGetValue(t,out var v)?v:current(t)).GetInt32();
                    }
                    pixels+=(long)Size("Width")*Size("Height");
                    if(pixels>8847360)return false;
                }
                var trail=new HashSet<int>();
                int budget=256;
                bool Visit(int node){
                    if(--budget<0||!trail.Add(node)||!edges[node].All(Visit))return false;
                    return trail.Remove(node);
                }
                if(!parents.Keys.Where(id=>parents[id]==0).All(Visit))return false;
            }
            return true;
        }
        catch(Exception e)when(e is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException){return false;}
    }
}
