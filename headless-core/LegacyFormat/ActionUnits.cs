using Confectory.Core;
using System.Text.Json;

namespace Confectory.Headless.Legacy;

// Only the Home parent retains the last successful set. The runner never imports
// a workspace, path, authorization decision, invocation state or return value.
internal sealed class ActionUnits
{
    internal sealed record Unit(string Key,string Hash,byte[] Image);
    internal sealed record Report(Unit[] Units,int Compiled,int Reused,string Code,long PrepareMs,Entry? Prepared);
    // A dispatch descriptor is valid only on the exact approved snapshot.
    // Keep handles, values, output and all caller grants out of the cache.
    internal const string EmptyPacket="""{"Units":[],"Prepared":null}""";
    internal sealed record Packet(Unit[] Units,Entry? Prepared,bool Rebound=false);
    internal sealed record Entry(string Basis,string Compiler,TypedLegacyArtifact? Typed=null,
        LegacyWorkspace.ReferenceEntry? References=null,SharedLegacyClosure? Shared=null,string? Tool=null);
    internal Func<string,string,string,IReadOnlyDictionary<string,byte[]>,(string Diagnostics,byte[]? Assembly)?>? Local {get;init;}
    // Supplied only by the trusted reconstruction, not part of Packet.
    internal Func<string,byte[]>? ReadApproved {get;init;}
    internal string? Basis {get;init;}
    internal Entry? Prepared {get;set;}
    internal static Type CompilerType=>typeof(global::Confectory.Headless.Core.RoslynCompiler);
    // A single attestation in one isolated process. The target and compiler
    // resolve their SDKs independently but hash any identical path only once.
    internal static string HashFile(string path)=>global::Confectory.Headless.Core.RoslynCompiler.HashFile(path);
    internal sealed class Attestation
    {
        readonly Dictionary<string,string> reads=new(StringComparer.Ordinal);
        internal int Hits {get;private set;}
        internal int Files=>reads.Count;
        internal string Hash(string path)
        {
            if(reads.TryGetValue(path,out var prior)){Hits++;return prior;}
            var hash=global::Confectory.Headless.Core.RoslynCompiler.HashFile(path);
            reads.Add(path,hash);
            return hash;
        }
        internal string CompilerStamp()=>new global::Confectory.Headless.Core.RoslynCompiler().Fingerprint(Hash);
    }
    const int Limit=1024*1024;
    internal const int WireLimit=2*Limit;
    readonly Dictionary<string,Unit> available;
    readonly List<Unit> next=[];
    readonly List<string> hashes=[];
    int remaining=Limit,hits;
    readonly TextWriter output;
    readonly long start=Environment.TickCount64;
    bool sealedSet;
    internal ActionUnits(TextWriter output,Unit[] units)
    {
        this.output=output;
        Check(units);
        available=units.ToDictionary(u=>u.Key,StringComparer.Ordinal);
    }
    internal static void Check(Unit[] units)
    {
        if(units.Length>128||units.Sum(u=>(long)u.Image.Length)>Limit||
            units.Any(u=>u.Key.Length!=64||u.Image.Length==0||u.Hash!=JsonData.HashBytes(u.Image)))
            throw new InvalidDataException("Private compiler unit integrity failure");
    }
    internal byte[]? Lookup(string key)
    {
        if(!available.TryGetValue(key,out var u))return null;
        hits++;
        return u.Image;
    }
    internal void Record(string key,byte[] assembly)
    {
        if(sealedSet)throw new InvalidOperationException("Action compilation already closed");
        string hash=JsonData.HashBytes(assembly);
        hashes.Add(hash);
        if(next.Count<128&&remaining>=assembly.Length){
            next.Add(new(key,hash,assembly));
            remaining-=assembly.Length;
        }
    }
    // Emit the only admissible record BEFORE the first LoadFromStream.
    // Never accept an image returned by a provider, MCP input or a disk cache.
    internal void Seal()
    {
        if(sealedSet||hashes.Count==0)throw new InvalidOperationException("Missing action compilation");
        sealedSet=true;
        var descriptor=Prepared;
        if(next.Count!=hashes.Count||descriptor!=null&&JsonSerializer.SerializeToUtf8Bytes(descriptor).Length>131072)
            descriptor=null;
        var record=new Report(next.ToArray(),hashes.Count-hits,hits,JsonData.Digest(hashes),
            Environment.TickCount64-start,descriptor);
        var line=JsonSerializer.Serialize(record);
        if(line.Length>WireLimit)line=JsonSerializer.Serialize(record with{Prepared=null});
        output.WriteLine(line);
        output.Flush();
    }
}

public sealed partial class LegacyWorkspace
{
    internal ActionUnits? PrivateUnits {get;init;}
    // A transient absolute snapshot directory must not become a compiler input.
    // Keep the original pack namespace and source location for diagnostics.
    string ActionLocation(string origin,string relative,string physical) =>
        PrivateUnits==null?physical:PackPaths.Namespace(origin)+"/"+relative.Replace('\\','/');

    internal static TypedLegacyResult InvokePrepared(ActionUnits.Entry entry,ActionUnits.Unit[] units,
        JsonElement args,CancellationToken lifetime)
    {
        lifetime.ThrowIfCancellationRequested();
        if(entry.Typed is {} typed && units is [var unit] && unit.Key==typed.Id &&
           unit.Hash==typed.AssemblyHash && args.GetArrayLength()==typed.Parameters.Length)
            return InvokeTyped(typed,unit.Image,args);
        if(entry.References is {} refs && units.Length==1 && refs.Key==units[0].Key && refs.Hash==units[0].Hash)
            return RunReferences(refs,units[0].Image,args);
        if(entry.Shared is {} shared && shared.Module==null && shared.Binaries.Length==units.Length &&
           args.GetArrayLength()==shared.Parameters.Length)
        {
            var images=units.ToDictionary(u=>u.Key,StringComparer.Ordinal);
            var exact=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            foreach(var item in shared.Binaries){
                if(item.Name!="HC_"+item.Id||!images.TryGetValue(item.Id,out var u)||u.Hash!=item.Hash)
                    throw new InvalidDataException("Prepared assembly mismatch");
                exact.Add(item.Name,u.Image);
            }
            return InvokeShared(shared,exact,args,null,shared.Parameters,shared.ReturnType,lifetime);
        }
        throw new InvalidDataException("Incomplete private dispatch");
    }
}
