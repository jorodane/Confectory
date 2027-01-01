using Confectory.Core;
using Confectory.Headless.Legacy;
using System.Text;

// Roots of the interactive View contract. Only editor-shipped declarations
// participate in creation. Paths, provider bodies and aliases are never
// supplied by a Home client.
internal static class ProjectViewPacks
{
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
    internal static string[] Contracts=>Packages.Value.Take(Folders.Length).Where(p=>p.Folder is not ("input-output" or "run-audio")).Append(Packages.Value.Single(p=>p.Folder=="run-audio-v2")).Append(Packages.Value.Single(p=>p.Folder=="input-output-v2")).Append(Packages.Value.Single(p=>p.Folder=="language")).Select(p=>p.Pack.Namespace+"@"+p.Pack.Version).ToArray();
    internal static string[] Optional=>Packages.Value.Skip(Folders.Length).Take(Functions.Length).Where(p=>p.Folder!="language").Select(p=>p.Pack.Namespace+"@"+p.Pack.Version).ToArray();
    internal static void Register(Dictionary<string,byte[]> files,bool functions=false,bool legacyValues=false,bool layout=true,bool pictures=true,bool io=true,bool captions=true,bool liveCaptions=true)
    {
        var registry=new StringBuilder();
        pictures&=layout&&!legacyValues;io&=pictures;captions&=io;liveCaptions&=captions;
        var selected=Packages.Value.Take(Folders.Length+(legacyValues?ValuePacks.Length:functions?Functions.Length:0));
        if(captions){
            selected=selected.Where(p=>p.Folder!="input-output").Append(Packages.Value.Single(p=>p.Folder=="input-output-v2"));
            if(liveCaptions)selected=selected.Where(p=>p.Folder!="run-audio").Append(Packages.Value.Single(p=>p.Folder=="run-audio-v2"));
            if(!functions)selected=selected.Append(Packages.Value.Single(p=>p.Folder=="language"));
        }
        foreach(var (pack,folder,entries) in selected){
            if(!io&&folder is "input-output" or "run-audio")continue;
            if(!pictures&&folder=="render-authoring")continue;
            string dir="packs/"+folder+"/";
            foreach(var (name,bytes) in entries)files.Add(dir+name,bytes);
            registry.Append($"  registry {pack.Namespace} \"{dir}pack.cpack\"; dependency {pack.Namespace} version \"{pack.Version}\";\n");
        }
        string project=Encoding.UTF8.GetString(files[ReconstructionInputs.ProjectFile]);
        if(captions){
            var ns=new Parser(project,ReconstructionInputs.ProjectFile).ParseManifest().Namespace;
            registry.Append($"  element ContentLanguage object \"ContentLanguage.celem\"; always {ns}::ContentLanguage;\n");
            files.Add("ContentLanguage.celem",Encoding.UTF8.GetBytes($"object {ns}::ContentLanguage {{ use schema Confectory.Language::Settings; data DefaultContentLanguage = \"ko\"; }}\n"));
        }
        files[ReconstructionInputs.ProjectFile]=Encoding.UTF8.GetBytes(project.Insert(project.LastIndexOf('}'),registry.ToString()));
        if(pictures){
            string main=Encoding.UTF8.GetString(files["main.celem"]);
            files["main.celem"]=Encoding.UTF8.GetBytes(main.Insert(main.LastIndexOf('}'),
                "provide Confectory.RenderAuthoring::Command with Confectory.RenderAuthoring::CommandBody; "));
        }
        string entry=Encoding.UTF8.GetString(files["main_body.celem"]);
        files["main_body.celem"]=Encoding.UTF8.GetBytes(entry.Insert(entry.IndexOf('{')+1,FunctionCreation.ViewImports(layout&&!legacyValues,pictures,io,captions,liveCaptions)));
    }
    internal static string Approval(string name,bool functions=false,bool legacyValues=false,bool layout=true,bool pictures=true,bool io=true,bool captions=true,bool liveCaptions=true){
        var files=ReconstructionInputs.InitialProjectFiles("Project."+name);
        Register(files,functions,legacyValues,layout,pictures,io,captions,liveCaptions);
        return ReconstructionInputs.AdmitApproved(ReconstructionInputs.ProjectFile,null,null,
            path=>files[path.Replace(Path.DirectorySeparatorChar,'/')],null,authored:true,objectSchema:ObjectCreationSpec.MultiScope).Inputs.Approval!;
    }
}
