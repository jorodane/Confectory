using Confectory.Core;
using System.Text;

// One before/after candidate observation. The after projection may use the
// exact bytes already observed in the same authoring request. Full before
// validation indexes the affected roots; the after projection has a fresh
// effective cache and must recheck every original and candidate source.
internal sealed class ExactMetadataReadPass(string? dataField=null,Func<Element,string>? format=null,ExactDocumentReadMemo? parsed=null,Func<Element,Element,bool>? schemaDelta=null)
{
    // Only one before/after call owns this index. It cannot escape the
    // request or survive a manifest, overlay or source version change.
    internal sealed record ValidationSnapshot(string Project,string Manifest,string Owner,Element Original,Registry Registration,
        Dictionary<string,Element> Elements,Dictionary<string,string> Observed,HashSet<string> Dependents,int Validated);
    private ValidationSnapshot? validation;
    private Dictionary<string,string>? deferred;
    internal int Deferred {get;private set;}
    internal int Rechecked {get;private set;}
    // A before projection is private to this read-only transaction. Its
    // physical recheck can be deferred to the final projection, but every
    // original byte and path must be checked before the proposal returns.
    internal void Defer(Dictionary<string,string> observed)
    {
        deferred??=new(observed.Comparer);
        foreach(var pair in observed){
            if(deferred.TryGetValue(pair.Key,out var prior)&&prior!=pair.Value)throw new InvalidOperationException("Slot context changed while indexing");
            deferred[pair.Key]=pair.Value;
        }
        Deferred=deferred.Count;
    }
    internal void Checked(string path,string value)
    {
        if(deferred is null||!deferred.TryGetValue(path,out var prior))return;
        if(prior!=value)throw new InvalidOperationException("Original metadata source changed during candidate validation");
        deferred.Remove(path);Rechecked++;
    }
    internal void VerifyDeferred(Func<string,string> read)
    {
        if(deferred is null||deferred.Count==0)return;
        var checkedPaths=new HashSet<string>(deferred.Comparer);
        foreach(var pair in deferred.ToArray()){
            for(FileSystemInfo? entry=new FileInfo(pair.Key);entry is not null;entry=entry is FileInfo file?file.Directory:((DirectoryInfo)entry).Parent){
                if(!checkedPaths.Add(entry.FullName))break;
                if(entry.LinkTarget is not null)throw new InvalidOperationException("Original metadata ownership changed");
            }
            Checked(pair.Key,read(pair.Key));
        }
    }

    internal bool IndexValidation=>SchemaValidation||dataField is not null&&format is not null;
    internal bool SchemaValidation=>schemaDelta is not null;
    internal int Indexed {get;private set;}
    internal int Revalidated {get;set;}
    internal bool RegistrationReused {get;set;}
    internal void Remember(string project,string manifest,string owner,Element selected,Registry registry,
        Dictionary<string,string> observed,HashSet<string> dependents,int validated)
    {
        if(!IndexValidation||validated==0||registry.Elements.Count>2048||!SchemaValidation&&!selected.Data.ContainsKey(dataField!)||
           !dependents.Contains(owner)||registry.Elements.Any(pair=>pair.Key!=owner&&!observed.ContainsKey(Path.GetFullPath(pair.Value.Loc.File))))return;
        validation=new(project,manifest,owner,selected,registry,new(registry.Elements,StringComparer.Ordinal),new(observed,observed.Comparer),new(dependents,StringComparer.Ordinal),validated);
        Indexed=validated;
    }
    internal ValidationSnapshot? Candidate(string project,string manifest,string owner,Element selected)
    {
        var proof=validation;
        if(proof is null||proof.Project!=project||proof.Manifest!=manifest||proof.Owner!=owner||
           selected.Id!=owner)return null;
        if(schemaDelta is not null)return schemaDelta(proof.Original,selected)?proof:null;
        if(selected.Kind!="object"||selected.Data.Count!=proof.Original.Data.Count||
           !selected.Data.TryGetValue(dataField!,out var next)||!proof.Original.Data.TryGetValue(dataField!,out var prior)||prior.Kind!=next.Kind||
           prior.Kind is not ("general" or "reference")||
           prior.Kind=="reference"&&(!owner.Contains("::",StringComparison.Ordinal)||next.Reference?.StartsWith(owner[..(owner.IndexOf("::",StringComparison.Ordinal)+2)],StringComparison.Ordinal)!=true))return null;
        // Exact normalized one-field delta, not merely a client claim that
        // this was data-only. Restore the parsed candidate even on failure.
        selected.Data[dataField!]=prior;
        try{if(format!(selected)!=format(proof.Original))return null;}
        finally{selected.Data[dataField!]=next;}
        return proof;
    }

    private readonly Dictionary<string,string> captured=new(StringComparer.Ordinal);
    private long bytes;
    internal ExactDocumentReadMemo Parsed {get;}=parsed??new();
    private readonly int initiallyParsed=parsed?.Parsed??0;
    private readonly int initiallyReused=parsed?.Reused??0;
    internal int ParsedCount=>Parsed.Parsed-initiallyParsed;
    internal int ReusedParseCount=>Parsed.Reused-initiallyReused;
    internal int Captured=>captured.Count;
    internal int Reused {get;private set;}
    internal string Read(string path,Func<string,string> physical,bool after)
    {
        if(after&&captured.TryGetValue(path,out var prior)){Reused++;return prior;}
        var text=physical(path);
        if(!after){
            if(captured.TryGetValue(path,out var known)){
                if(known!=text)throw new InvalidOperationException("Slot context changed during reading");
            }else{
                int size=Encoding.UTF8.GetByteCount(text);
                if(size<=1048576&&captured.Count<2048&&bytes+size<=16777216){captured.Add(path,text);bytes+=size;}
            }
        }
        return text;
    }
}
