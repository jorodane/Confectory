using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Native document references are explicit semantic dependencies. Resolve
// only directly authored RigDocument and RenderDefinitionDocument values
// from the selected, exact dependency graph. Never infer references from
// arbitrary C# or pair a render with a sibling pack's unrelated rig.
internal static class ReusablePictureClosure
{
    const string Render="Confectory.RenderAuthoring",Rig="Confectory.RigMotion";
    const string RenderDocument=Render+"::RenderDefinitionDocument",RigDocument=Rig+"::RigDocument";
    internal static HashSet<string> Reachable(Registry registry,IEnumerable<string> roots)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        void Visit(string owner)
        {
            if(!seen.Add(owner))return;
            if(!registry.Packs.TryGetValue(owner,out var pack))throw new InvalidDataException("Missing native pack dependency");
            foreach(var (id,dependency) in pack.Dependencies)
            {
                if(!registry.Packs.TryGetValue(id,out var actual)||actual.Version!=dependency.Version)
                    throw new InvalidDataException("Exact native pack dependency required");
                Visit(id);
            }
        }
        foreach(string root in roots)Visit(root);
        return seen;
    }
    internal static RigAssetCatalog.PictureRef[] Collect(Registry registry,IEnumerable<Element> declarations,Func<string,NativePackRequirements.Requirement> requireNative)
    {
        var rigs=new List<(string Owner,string Id,string Document)>();
        var renders=new List<(string Owner,string Document)>();
        var visibility=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        bool CanUse(string owner,string dependency)
        {
            if(!visibility.TryGetValue(owner,out var scope))visibility[owner]=scope=Reachable(registry,[owner]);
            return scope.Contains(dependency);
        }
        var required=new Dictionary<string,NativePackRequirements.Requirement>(StringComparer.Ordinal);
        foreach(var element in declarations)
        {
            string? parent=element.Parent;int depth=0;
            while(parent is not null&&parent!=RenderDocument&&parent!=RigDocument)
            {
                if(++depth>64)throw new InvalidDataException("Reusable declaration ancestry budget");
                parent=registry.Get(parent).Parent;
            }
            if(parent is null)continue;
            string native=parent==RigDocument?Rig:Render;
            string owner=PackPaths.Namespace(element.Id);
            if(element.Kind!="object"||element.Parent!=parent||!CanUse(owner,native)||
                element.Values.Count!=1||!element.Values.TryGetValue(RigAssetCatalog.Field,out var value)||
                !RigAssetCatalog.Valid(parent==RigDocument?RigAssetCatalog.RigType:RigAssetCatalog.RenderType,value.Value))
                throw new InvalidDataException("Exact directly authored native Rig/Render document required");
            if(!required.TryGetValue(native,out var provider))required[native]=provider=requireNative(native);
            string document=value.Value.GetString()!;
            if(parent==RigDocument&&provider.Files.Any(f=>f.Path=="Command.csbody"&&NativePackRequirements.SmallRig(f.Hash))&&
                !RigAssetCatalog.FitsJoints(document,32))throw new InvalidDataException("Rig provider supports up to 32 joints");
            if(parent==RigDocument&&provider.Files.Any(f=>f.Path=="Command.csbody"&&NativePackRequirements.BeforePlayback(f.Hash))&&
                RigAssetCatalog.HasPlayback(document))throw new InvalidDataException("Rig provider cannot read playback settings");
            if(parent==RigDocument&&provider.Files.Any(f=>f.Path=="Command.csbody"&&NativePackRequirements.BeforeTracks(f.Hash))&&
                RigAssetCatalog.HasTracks(document))throw new InvalidDataException("Rig provider cannot read joint tracks");
            if(parent==RigDocument&&provider.Files.Any(f=>f.Path=="Command.csbody"&&NativePackRequirements.LegacyRigCommand(f.Hash))&&
                RigAssetCatalog.HasPlaybackEnd(document))throw new InvalidDataException("Rig provider cannot read explicit playback duration");
            if(parent==RigDocument&&provider.Files.Any(f=>f.Path=="Command.csbody"&&NativePackRequirements.BeforeJointNames(f.Hash))&&
                RigAssetCatalog.HasJointNames(document))throw new InvalidDataException("Rig provider cannot read joint names");
            if(parent==RigDocument)rigs.Add((owner,JsonNode.Parse(document)!["id"]!.ToString(),document));
            else renders.Add((owner,document));
        }
        var pictures=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var render in renders)
        {
            // A resolved rig is a native document-level stable identity.
            // It must be unique AND reachable from the render's owner.
            string? rigId=RigAssetCatalog.ResolvedRig(render.Document);
            if(rigId is null)
            {
                if(!RigAssetCatalog.IndependentPictureDocument(render.Document))
                    throw new InvalidDataException("Unproved standalone render dependency");
            }
            else
            {
                var matches=rigs.Where(rig=>rig.Id==rigId&&CanUse(render.Owner,rig.Owner)).ToArray();
                if(matches is not [var match]||!RigAssetCatalog.PairedPictureDocument(match.Document,render.Document))
                    throw new InvalidDataException("Exact unique native Rig and ordered KeyPose closure required");
            }
            if(RigAssetCatalog.FrameSprites(render.Document).Any())
                throw new InvalidDataException("Project Sprite frames require their owning project and cannot travel as PNG-only pack references");
            foreach(var reference in RigAssetCatalog.References(render.Document))
            {
                if(pictures.TryGetValue(reference.Id,out var prior)&&prior!=reference.Hash)
                    throw new InvalidDataException("Conflicting reusable picture hashes");
                pictures[reference.Id]=reference.Hash;
            }
        }
        return pictures.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new RigAssetCatalog.PictureRef(row.Key,row.Value)).ToArray();
    }
}
