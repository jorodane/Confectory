using Confectory.Core;
using Confectory.Headless.Legacy;
using System.Text;

// Roots of the interactive View contract. Only editor-shipped declarations
// participate in creation. Paths, provider bodies and aliases are never
// supplied by a Home client.
internal static class ProjectViewPacks
{
    internal sealed record Template(string Name,bool AllowPacks);
    static readonly string[] Folders=["runtime-base","base-ui","window-placement","ui-order","frame-control","run-surface","render-authoring","input-output","run-audio"];
    static readonly string[] ValuePacks=["integer-range","integer-offset","integer-scale","language"];
    static readonly string[] Functions=[..ValuePacks,"timing","object-model"];
    static readonly Lazy<(Manifest Pack,string Folder,Dictionary<string,byte[]> Files)[]> Packages=new(()=>Folders.Concat(Functions).Append("input-output-v2").Append("run-audio-v2").Select(folder=>{
        var assembly=typeof(ProjectViewPacks).Assembly;
        string prefix=folder=="render-authoring"?"NativeRig.render-authoring.":folder=="object-model"?"PropertyFixture.":(folder is "runtime-base" or "base-ui"?"NativeElementView.packs/":"ProjectPacks.")+folder+"/";
        var files=assembly.GetManifestResourceNames().Where(name=>name.StartsWith(prefix,StringComparison.Ordinal))
            .ToDictionary(name=>name[prefix.Length..],name=>{
                using var stream=assembly.GetManifestResourceStream(name)!;
                using var memory=new MemoryStream();stream.CopyTo(memory);return memory.ToArray();
            },StringComparer.Ordinal);
        if(folder=="run-audio-v2"){
            const string shared="ProjectPacks.run-audio/";
            foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith(shared,StringComparison.Ordinal))){
                string key=name[shared.Length..];
                if(files.ContainsKey(key))continue;
                using var stream=assembly.GetManifestResourceStream(name)!;
                using var memory=new MemoryStream();stream.CopyTo(memory);files.Add(key,memory.ToArray());
            }
        }
        var pack=new Parser(LegacyRead.Decode(files["pack.cpack"]),folder+"/pack.cpack").ParseManifest();
        if(pack.Kind!="pack"||pack.Registry.Count!=0||pack.Targets.Count!=0)throw new InvalidDataException("Invalid local dependency");
        return (pack,folder,files);
    }).ToArray());
    // Only the current embedded editions are candidates. Older bytes below
    // exist exclusively to recognise an exact, previously approved baseline.
    static readonly Lazy<Dictionary<string,HomeProjectSettings.Pack>> Available=new(()=>
        Packages.Value.Where(p=>p.Folder is not ("input-output" or "run-audio"))
            .Select(p=>HomeProjectSettings.CapturePack(p.Pack,true)).ToDictionary(p=>p.Namespace+"@"+p.Version,StringComparer.Ordinal));
    static readonly string[] Surface=["Confectory.UIOrder","Confectory.RunSurface"];
    static readonly string[] Media=["Confectory.RenderAuthoring","Confectory.InputOutput","Confectory.RunAudio","Confectory.Language"];
    internal static object Catalog(string name)
    {
        var files=ReconstructionInputs.InitialProjectFiles("Project."+name);
        HomeProjectSettings.Pack Read(string path)=>HomeProjectSettings.CapturePack(
            new Parser(LegacyRead.Decode(files[path]),path).ParseManifest(),true);
        var project=Read(ReconstructionInputs.ProjectFile);
        var targets=new Parser(LegacyRead.Decode(files[ReconstructionInputs.ProjectFile]),ReconstructionInputs.ProjectFile).ParseManifest().Targets.Keys;
        return new {project,targets,build=Read("build/pack.cpack"),
            packs=Available.Value.Values,surface=Surface,media=Media};
    }
    static HashSet<string> Validate(string[] ids)
    {
        var allowed=Available.Value;
        if(ids.Length==0||ids.Length>allowed.Count||ids.Any(id=>id==null||!allowed.ContainsKey(id))||
            ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length)
            throw new InvalidOperationException("Select distinct approved local pack versions");
        foreach(var id in ids)
            foreach(var dep in allowed[id].Dependencies)
                if(!ids.Contains(dep.Namespace+"@"+dep.Version,StringComparer.Ordinal))
                    throw new InvalidOperationException($"{id} requires {dep.Namespace} {dep.Version}");
        return ids.Select(id=>allowed[id].Namespace).ToHashSet(StringComparer.Ordinal);
    }
    internal static void Register(Dictionary<string,byte[]> files,string[] ids)
    {
        var names=Validate(ids);
        bool surface=Surface.All(names.Contains),pictures=surface&&names.Contains(Media[0]);
        bool media=surface&&Media.All(names.Contains);
        Write(files,Packages.Value.Where(p=>p.Folder is not ("input-output" or "run-audio")&&names.Contains(p.Pack.Namespace)),
            surface,surface,pictures,media,media,media,names.Contains("Confectory.Language"));
    }
    internal static string Approval(string name,string[] ids)
    {
        var files=ReconstructionInputs.InitialProjectFiles("Project."+name);
        Register(files,ids);
        return Admit(files).Approval!;
    }
    // The immutable manifest is only a candidate list. Reconstruct *all*
    // sources, providers and targets from trusted resources before comparison.
    internal static (bool Surface,ReconstructionInputs Inputs) Verify(Template template,ReconstructionInputs inputs)
    {
        string name=template.Name;
        var root=inputs.CatalogManifests().First().Manifest;
        if(root.Namespace!="Project."+name||inputs.ToolHashes.Values.Any(hash=>hash.Any(c=>!char.IsAsciiHexDigitLower(c))))
            throw new InvalidDataException("Invalid project template identity");
        var ids=root.Dependencies.Where(p=>p.Key!="Confectory.Build.DotNet")
            .Select(p=>p.Key+"@"+p.Value.Version).ToArray();
        IEnumerable<(Dictionary<string,byte[]> Files,bool Frame)> Candidates()
        {
            var files=ReconstructionInputs.InitialProjectFiles(root.Namespace);
            if(ids.Length==0){yield return (files,false);yield break;}
            if(!template.AllowPacks)yield break;
            if(ids.All(Available.Value.ContainsKey)){
                Register(files,ids);
                yield return (files,Surface.All(root.Dependencies.ContainsKey));
            }
            foreach(bool functions in new[]{false,true}){
                yield return (Legacy(name,functions),true);
                yield return (Legacy(name,functions,liveCaptions:false),true);
                yield return (Legacy(name,functions,captions:false),true);
                yield return (Legacy(name,functions,io:false),true);
                yield return (Legacy(name,functions,pictures:false),true);
                yield return (Legacy(name,functions,layout:false),true);
            }
            yield return (Legacy(name,legacyValues:true),true);
        }
        // Open already verified the archived digest, selection and projection.
        // Re-admit the trusted template under this host's embedded compiler.
        // Only tool identity may differ. No project DLL or external source.
        foreach(var (files,frame) in Candidates()){
            if(!Same(inputs.Files,files,ReconstructionInputs.ProjectFile))continue;
            MatchFrameEdition(files,inputs.Files);
            MatchSurfaceEdition(files,inputs.Files);
            var current=Admit(files);
            if(current.Selection==inputs.Selection&&current.Files.Count==inputs.Files.Count&&
                current.Files.Keys.All(key=>Same(inputs.Files,current.Files,key)))
                return (frame,current);
        }
        throw new InvalidDataException("Unrecognised project pack baseline");
    }
    static bool Same(Dictionary<string,byte[]> stored,Dictionary<string,byte[]> trusted,string key)=>
        stored.TryGetValue(key,out var bytes)&&trusted[key].AsSpan().SequenceEqual(bytes);

    // The pre-SetInputActive FrameControl 0.1.0 shipped under the same
    // version. Pin BOTH changed files and compare the entire closure above.
    // Never silently substitute a newer pack for a saved one.
    static void MatchFrameEdition(Dictionary<string,byte[]> files,Dictionary<string,byte[]> stored)
    {
        const string dir="packs/frame-control/",pack=dir+"pack.cpack",open=dir+"Open.csbody";
        if(!files.ContainsKey(pack)||!stored.TryGetValue(pack,out var manifest)||
            JsonData.HashBytes(manifest)!="d71fe4195ab3182be9eef7dcb5b3c32a9b5e5c31546a2d52deeb83309649e1d8"||
            !stored.TryGetValue(open,out var body)||
            JsonData.HashBytes(body)!="633b5b32b20ad898b511697d5aac79e0a6ec72d0b6b2644212dfb0068ba54fd0")return;
        files[pack]=manifest;files[open]=body;
        files.Remove(dir+"SetInputActive.celem");
        files.Remove(dir+"SetInputActiveBody.celem");
        files.Remove(dir+"SetInputActive.csbody");
    }
    // Pre-layout RunSurface has the same semantic version. Admit its exact
    // original closure without adding new executable providers to old stores.
    static void MatchSurfaceEdition(Dictionary<string,byte[]> files,Dictionary<string,byte[]> stored)
    {
        const string dir="packs/run-surface/",pack=dir+"pack.cpack",open=dir+"OpenProfile.csbody";
        if(!files.ContainsKey(pack)||!stored.TryGetValue(pack,out var manifest)||
            JsonData.HashBytes(manifest)!="a9f85e58df723653d9358cf049a86329b0faa96a8991adcd4d511f3f1d191761"||
            !stored.TryGetValue(open,out var body)||
            JsonData.HashBytes(body)!="7bad81f0804a32f964f85678d50f8145e9ad4455a7ed0bec644d1f4e0d7fd519")return;
        files[pack]=manifest;files[open]=body;
        files.Remove(dir+"PresentLayout.celem");
        files.Remove(dir+"PresentLayoutBody.celem");
        files.Remove(dir+"PresentLayout.csbody");
    }
    static Dictionary<string,byte[]> Legacy(string name,bool functions=false,bool legacyValues=false,bool layout=true,bool pictures=true,bool io=true,bool captions=true,bool liveCaptions=true)
    {
        var files=ReconstructionInputs.InitialProjectFiles("Project."+name);
        pictures&=layout&&!legacyValues;io&=pictures;captions&=io;liveCaptions&=captions;
        var selected=Packages.Value.Take(Folders.Length+(legacyValues?ValuePacks.Length:functions?Functions.Length:0));
        if(captions){
            selected=selected.Where(p=>p.Folder!="input-output").Append(Packages.Value.Single(p=>p.Folder=="input-output-v2"));
            if(liveCaptions)selected=selected.Where(p=>p.Folder!="run-audio").Append(Packages.Value.Single(p=>p.Folder=="run-audio-v2"));
            if(!functions)selected=selected.Append(Packages.Value.Single(p=>p.Folder=="language"));
        }
        Write(files,selected.Where(p=>(io||p.Folder is not ("input-output" or "run-audio"))&&
            (pictures||p.Folder!="render-authoring")),true,layout&&!legacyValues,pictures,io,captions,liveCaptions,captions);
        return files;
    }
    static void Write(Dictionary<string,byte[]> files,IEnumerable<(Manifest Pack,string Folder,Dictionary<string,byte[]> Files)> selected,
        bool surface,bool layout,bool pictures,bool io,bool captions,bool liveCaptions,bool language)
    {
        var registry=new StringBuilder();
        foreach(var (pack,folder,entries) in selected){
            string dir="packs/"+folder+"/";
            foreach(var (name,bytes) in entries)files.Add(dir+name,bytes);
            registry.Append($"  registry {pack.Namespace} \"{dir}pack.cpack\"; dependency {pack.Namespace} version \"{pack.Version}\";\n");
        }
        string project=Encoding.UTF8.GetString(files[ReconstructionInputs.ProjectFile]);
        if(language){
            var ns=new Parser(project,ReconstructionInputs.ProjectFile).ParseManifest().Namespace;
            registry.Append($"  element ContentLanguage object \"ContentLanguage.celem\"; always {ns}::ContentLanguage;\n");
            files.Add("ContentLanguage.celem",Encoding.UTF8.GetBytes($"object {ns}::ContentLanguage {{ use schema Confectory.Language::Settings; data DefaultContentLanguage = \"ko\"; }}\n"));
        }
        files[ReconstructionInputs.ProjectFile]=Encoding.UTF8.GetBytes(project.Insert(project.LastIndexOf('}'),registry.ToString()));
        if(!surface)return;
        if(pictures){
            string main=Encoding.UTF8.GetString(files["main.celem"]);
            files["main.celem"]=Encoding.UTF8.GetBytes(main.Insert(main.LastIndexOf('}'),
                "provide Confectory.RenderAuthoring::Command with Confectory.RenderAuthoring::CommandBody; "));
        }
        string entry=Encoding.UTF8.GetString(files["main_body.celem"]);
        files["main_body.celem"]=Encoding.UTF8.GetBytes(entry.Insert(entry.IndexOf('{')+1,FunctionCreation.ViewImports(layout,pictures,io,captions,liveCaptions)));
    }
    static ReconstructionInputs Admit(Dictionary<string,byte[]> files){
        return ReconstructionInputs.AdmitApproved(ReconstructionInputs.ProjectFile,null,null,
            path=>files[path.Replace(Path.DirectorySeparatorChar,'/')],null,authored:true,objectSchema:ObjectCreationSpec.MultiScope).Inputs;
    }
}
