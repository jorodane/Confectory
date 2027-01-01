using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// A template has no object edge. Its symbols are relative to the receiving
// project. A matching name alone can never provide an executable endpoint.
internal sealed record PortableEditorPack(string Id,string Version,string Title,string Layout,ProjectToolView Contract)
{
    internal const string Key="editorContract";
    internal string Template=>Id+"::Editor";
    internal static PortableEditorPack Read(Element view,string version)
    {
        var raw=NativeProjectView.Text(view,Key);
        if(raw is not {Length:>0 and <=4096}||JsonSerializer.Deserialize<PortableEditorPack>(raw) is not {} pack||
            JsonSerializer.Serialize(pack)!=raw||!NativeProjectView.Inert(view)||view.Parent!=null||view.Uses.Count!=0||
            view.Options.Count!=0||view.Values.Count!=3||view.Id!=pack.Template||pack.Version!=version||
            version.Length>40||!System.Text.RegularExpressions.Regex.IsMatch(version,@"\A[0-9]+(\.[0-9]+)*\z")||
            pack.Title is not {Length:>0 and <=48}||pack.Title.Any(char.IsControl)||pack.Title.Trim()!=pack.Title||
            pack.Title!=NativeProjectView.Text(view,"editorName")||NativeProjectView.Layout(pack.Layout)==null||
            pack.Layout!=NativeProjectView.Text(view,"editorWindow")||
            ProjectToolView.Parse(JsonSerializer.Serialize(pack.Contract)) is not {} spec||spec.Function!=spec.Owner||
            new[]{spec.Function,spec.Provider,spec.Schema}.Any(name=>!Symbol(name))||
            pack.Id!=Namespace(pack.Contract,pack.Layout,pack.Title))
            throw new InvalidDataException("Invalid local View pack contract");
        return pack;
    }
    internal static bool Symbol(string s)=>s.Length is >0 and <=128&&char.IsAsciiLetter(s[0])&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_');
    internal static string Namespace(ProjectToolView contract,string layout,string title)=>
        "View.P"+WorkerSourceRecipe.Hash(JsonSerializer.Serialize(new{contract,layout,title}))[..24];
}

internal static partial class ReusablePackExport
{
    // Emit exactly one inert native template and the ordinary native pack receipt.
    // Never collect the originating project's sources, ledger, objects or journals.
    internal static Registration TemplateRegistration(PortableEditorPack pack)
    {
        string root="packs/"+pack.Id+"/",manifest=root+"pack.cpack";
        var files=new Dictionary<string,byte[]>{
            [manifest]=Encoding.UTF8.GetBytes($"pack {pack.Id} version {JsonSerializer.Serialize(pack.Version)} {{ element Editor view \"editor.celem\"; }}\n"),
            [root+"editor.celem"]=Encoding.UTF8.GetBytes($"view {pack.Template} {{ value editorName = {JsonSerializer.Serialize(pack.Title)}; "+
                $"value editorWindow = {JsonSerializer.Serialize(pack.Layout)}; value {PortableEditorPack.Key} = {JsonSerializer.Serialize(JsonSerializer.Serialize(pack))}; }}\n")
        };
        var entries=files.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>new FileEntry(x.Key,x.Value.Length,Hash(x.Value))).ToArray();
        var receipt=JsonSerializer.SerializeToUtf8Bytes(new Receipt(Format,pack.Id,0,Hash(files[root+"editor.celem"]),null,
            [new(pack.Id,pack.Version,manifest,entries,[])]),Web);
        return new(Hash(receipt),receipt,files);
    }
    internal static byte[] Archive(Registration snapshot)
    {
        using var stream=new MemoryStream();
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)){
            foreach(var (path,bytes) in snapshot.Files.Append(new("reusable-pack.json",snapshot.Receipt))){
                var entry=zip.CreateEntry(path,CompressionLevel.NoCompression);
                using var output=entry.Open();output.Write(bytes);
            }
        }
        return stream.ToArray();
    }
    internal static (PortableEditorPack Pack,Registration Registration) ReadTemplate(byte[] bytes)
    {
        if(bytes is not {Length:>0 and <=32768})throw new InvalidDataException("Bounded native template required");
        using var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
        if(zip.Entries.Count!=3)throw new InvalidDataException("Expected a single View pack");
        // No extraction, disk paths, arbitrary source imports or unbounded inflation.
        byte[] Read(string path){
            var item=zip.GetEntry(path)??throw new InvalidDataException("Missing template member");
            if(item.Length is <=0 or >24576)throw new InvalidDataException("Invalid template member");
            using var input=item.Open();byte[] data=new byte[item.Length];input.ReadExactly(data);
            if(input.ReadByte()!=-1)throw new InvalidDataException("Incorrect member size");
            return data;
        }
        var receipt=Read("reusable-pack.json");
        var parsed=ExactReceipt(receipt,Hash(receipt));
        if(parsed.Packs is not [{Version:not null} part])throw new InvalidDataException("Single pack required");
        var text=Encoding.UTF8.GetString(Read("packs/"+parsed.Selected+"/editor.celem"));
        // Only parse the JSON string in the final value. Never parse supplied
        // source syntax. Reconstruct the entire approved shape before admission.
        string marker="; value "+PortableEditorPack.Key+" = ";
        int at=text.IndexOf(marker,StringComparison.Ordinal);
        if(at<0||!text.EndsWith("; }\n",StringComparison.Ordinal))throw new InvalidDataException("Not an editor template");
        var raw=JsonSerializer.Deserialize<string>(text[(at+marker.Length)..^4]);
        if(raw==null||JsonSerializer.Deserialize<PortableEditorPack>(raw) is not {} pack||
            pack.Id!=parsed.Selected||pack.Contract==null||pack.Id!=PortableEditorPack.Namespace(pack.Contract,pack.Layout,pack.Title))
            throw new InvalidDataException("Unrecognized View identity");
        var expected=TemplateRegistration(pack);
        if(!receipt.AsSpan().SequenceEqual(expected.Receipt)||expected.Files.Any(row=>!Read(row.Key).AsSpan().SequenceEqual(row.Value)))
            throw new InvalidDataException("Native template differs from receipt");
        var view=new Parser(text,"editor.celem").ParseElement();
        return (PortableEditorPack.Read(view,part.Version),expected);
    }
}

internal sealed partial class ProjectConfiguration
{
    // Provider names and "common" are selectors, not implementation hashes.
    // Use pack-relative bytes from the admitted baseline, including transitive
    // dependencies. No caller-supplied path or project file participates.
    readonly Dictionary<string,string> templateSources=new(StringComparer.Ordinal);
    internal string TemplateSource(string owner)
    {
        if(templateSources.TryGetValue(owner,out var known))return known;
        var catalog=baseline.CatalogManifests().Skip(1).ToDictionary(m=>m.Manifest.Namespace,StringComparer.Ordinal);
        var pending=new Stack<string>();pending.Push(owner);
        var parts=new SortedDictionary<string,string>(StringComparer.Ordinal);
        while(pending.TryPop(out string? id)){
            if(parts.ContainsKey(id))continue;
            if(!catalog.TryGetValue(id,out var row))throw new InvalidOperationException("Missing target dependency");
            var dir=DeclarationInventory.DirectoryPart(row.Path).Replace('\\','/')+"/";
            if(dir=="/"||baseline.Selection!.Project.StartsWith(dir,StringComparison.Ordinal))
                throw new InvalidOperationException("Separate pack root required");
            var files=baseline.Files.Where(e=>e.Key.StartsWith(dir,StringComparison.Ordinal))
                .ToDictionary(e=>e.Key[dir.Length..],e=>e.Value,StringComparer.Ordinal);
            if(!files.ContainsKey(Path.GetFileName(row.Path)))throw new InvalidOperationException("Missing pack manifest");
            parts.Add(id,LocalPackSnapshot.PartDigest(Path.GetFileName(row.Path),files));
            foreach(var dependency in row.Manifest.Dependencies.Keys)pending.Push(dependency);
        }
        return templateSources[owner]=JsonData.Digest(parts);
    }
}

internal sealed partial class TargetCollaborationProbe
{
    // The receiving project must independently supply the reviewed function.
    // Hash only its contract and implementation, never a grant or a revision ID.
    ProjectToolView RelativeContract(ProjectToolView v,ToolProof proof,HelperAction tool)
    {
        string prefix=homeSettings!.Namespace+"::";
        string Relative(string name)=>name.StartsWith(prefix,StringComparison.Ordinal)&&PortableEditorPack.Symbol(name[prefix.Length..])
            ?name[prefix.Length..]:throw new InvalidOperationException("Expected local declaration");
        if(v.Owner!=v.Function||tool.Declaration.HasReferences)throw new InvalidOperationException("Expected a direct local function");
        string? graph=null;
        if(ContextGraph(tool.Declaration)){
            if(journal.FindWorker(proof.Worker) is not {} receipt||
                functions?.GraphContract(journal,v.Function,receipt.Revision,v.Target,projectConfig!.TemplateSource) is not {} dependency)
                throw new InvalidOperationException("Unconfirmed call graph");
            graph=dependency;
        }
        var digest=WorkerSourceRecipe.Hash(JsonSerializer.Serialize(new{homeSettings.Version,proof.TargetId,proof.ReturnType,
            targetSource=projectConfig!.TemplateSource(PackPaths.Namespace(proof.TargetId)),proof.Signature,body=graph??proof.BodyHash,composed=graph!=null}));
        return v with{Owner=Relative(v.Owner),Function=Relative(v.Function),Provider=Relative(v.Provider),Schema=Relative(v.Schema),Proof=digest};
    }

    string? BindTemplate(PortableEditorPack pack,string destination,string title,string layout)
    {
        if(homeSettings==null||layout!=pack.Layout||!ViewDestination(McpRole(),destination))return null;
        var relative=pack.Contract;
        var ns=homeSettings.Namespace+"::";
        var choice=new ContextChoice(ns+relative.Owner,ns+relative.Function,ns+relative.Provider,relative.Signature,journal.Revision);
        try{
            if(LoanedContext(choice,relative.Target)==null)return null;
            var (proof,tool)=WiringProof(choice,relative.Target);
            var v=relative with{Owner=choice.Owner,Function=choice.Function,Provider=choice.Provider,Schema=ns+relative.Schema,
                Proof=EditorStamp(proof,tool)};
            if(RelativeContract(v,proof,tool).Proof!=relative.Proof)return null;
            var text=JsonSerializer.Serialize(v);
            return ResolveEditor(text,destination,title,layout)!=null?text:null;
        }catch(Exception e)when(e is InvalidOperationException or ArgumentException or InvalidDataException or KeyNotFoundException or BuildError){return null;}
    }

    string? EditorBindingFor(NativeProjectView view,string destination)
    {
        var settings=catalog.ViewSettings;
        return settings.PackTemplate(view.Template) is {} pack?
            BindTemplate(pack,destination,view.Title,view.Renderer!):settings.EditorTool(view.Id);
    }

    bool CompatiblePlacement(Role role,RevisionTarget target,JsonElement value)
    {
        var views=catalog.ViewSettings;
        if(views.Marker(target)!=null&&value.ValueKind==JsonValueKind.Object&&
            value.TryGetProperty("template",out var template)&&template.ValueKind==JsonValueKind.String&&
            views.PackTemplate(template.GetString()) is {} pack){
            return FullRole(role)&&VisibleReference(role,pack.Template)&&
                value.TryGetProperty("target",out var obj)&&obj.ValueKind==JsonValueKind.String&&
                value.TryGetProperty("name",out var name)&&name.ValueKind is JsonValueKind.Null or JsonValueKind.String&&
                value.TryGetProperty("menu",out var menu)&&menu.ValueKind is JsonValueKind.Null or JsonValueKind.String&&
                BindTemplate(pack,obj.GetString()!,name.GetString()??pack.Title,menu.GetString()??pack.Layout)!=null;
        }
        if(target.FieldId==NativeViewSettings.TargetField&&views.PackTemplate(views.TemplateId(target.ObjectId)) is {} existing)
            return FullRole(role)&&VisibleReference(role,existing.Template)&&value.ValueKind==JsonValueKind.String&&
                BindTemplate(existing,value.GetString()!,views.Title(target.ObjectId)??existing.Title,existing.Layout)!=null;
        return true;
    }

    internal sealed record ExportableView(string View,string Title,string Layout,string Function,string Target,string Version,long Revision);
    IEnumerable<(ExportableView Entry,PortableEditorPack Pack)> ExportableViews()
    {
        if(!McpAvailable||journal.IsUncertain||projectConfig==null)yield break;
        var role=McpRole();var menu=ViewMenu(role);
        foreach(var (id,view) in menu){
            if(view.Template!=null||view.Children!=null||!Shareable(role,menu,id)||
               ResolveEditor(catalog.ViewSettings.EditorTool(id),view.Target,view.Title,view.Renderer!) is not {} resolved)continue;
            var v=resolved.Spec;
            ProjectToolView contract;
            try{
                var (proof,tool)=WiringProof(new(v.Owner,v.Function,v.Provider,v.Signature,journal.Revision),v.Target);
                contract=RelativeContract(v,proof,tool);
            }catch(Exception e)when(e is InvalidOperationException or InvalidDataException or BuildError or ArgumentException){continue;}
            string version="1."+journal.LastWriteRevision(new(id,"$declaration"));
            var pack=new PortableEditorPack(PortableEditorPack.Namespace(contract,view.Renderer!,view.Title),version,view.Title,view.Renderer!,contract);
            yield return(new(id,view.Title,pack.Layout,v.Function,v.Target,version,journal.Revision),pack);
        }
    }
    internal ExportableView[] EditorExports(){lock(gate)return ExportableViews().Select(row=>row.Entry).ToArray();}
    internal object ExportEditorPack(long expected,string view)
    {
        lock(gate){
            if(journal.Revision!=expected)throw new InvalidOperationException("Stale revision");
            var pack=ExportableViews().Single(row=>row.Entry.View==view).Pack;
            var snapshot=ReusablePackExport.TemplateRegistration(pack);
            return new{name=pack.Id+"-"+pack.Version+".zip",bytes=ReusablePackExport.Archive(snapshot)};
        }
    }

    internal object InstallEditorPack(long expected,byte[] archive,string? digest)
    {
        var (pack,snapshot)=ReusablePackExport.ReadTemplate(archive);
        lock(gate){
            if(!McpAvailable||journal.IsUncertain||journal.Revision!=expected||projectConfig==null||RoomOpen||
               !catalog.ViewSettings.Choices(id=>VisibleReference(McpRole(),id)).Any(id=>BindTemplate(pack,id,pack.Title,pack.Layout)!=null))
                throw new InvalidOperationException("Current compatible local function and schema required");
            var admission=projectConfig.InspectReusable(snapshot);
            RequireReusableAssets(admission);
            if(digest==null)return new{pack.Id,pack.Title,pack.Version,pack.Layout,snapshot.Digest,contract=pack.Contract.Summary(),pack.Contract.Schema};
            if(digest!=snapshot.Digest)throw new InvalidOperationException("Different package");
            return CommitReusable(snapshot,admission);
        }
    }
}
