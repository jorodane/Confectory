using System.Text;

// A separate private host lease, not a project overlay or an AI pack
// dependency of any user project. The native Helper/FileStream contracts
// own the actual recruitment, common memory and per-Helper history files.
internal sealed class GlobalHelperStore : IDisposable
{
    static readonly byte[] Marker=Encoding.UTF8.GetBytes("{\"schema\":1,\"purpose\":\"private-global-helper\"}");
    readonly TargetJournalDirectory directory;
    readonly FileStream lease;
    readonly Action verify;
    internal string Root{get;}
    internal GlobalHelperStore(string root)
    {
        Root=root;bool create=!Directory.Exists(root)&&!File.Exists(root)&&new DirectoryInfo(root).LinkTarget is null;
        directory=TargetJournalDirectory.Open(root,create);
        try
        {
            var (bytes,check)=directory.OpenBaseline(create?Marker:null);
            if(!bytes.AsSpan().SequenceEqual(Marker))throw new InvalidDataException("Global Helper store marker differs");
            verify=check;lease=directory.OpenJournal(create);
            try
            {
                if(lease.Length!=0)throw new InvalidDataException("Unexpected global Helper lease contents");
                foreach(string path in Directory.EnumerateFileSystemEntries(root))
                    if(Path.GetFileName(path) is not ("baseline.json" or "confirmed.journal" or "helpers" or "history")&&
                       !(OperatingSystem.IsLinux()&&Path.GetFileName(path)==".writer"))throw new IOException("Unexpected global Helper store entry");
                LocalSupervisionSidecar.PrepareGlobalData(root);
                if(create)directory.CompleteInitialization();
            }
            catch{lease.Dispose();throw;}
        }
        catch{directory.Dispose();throw;}
    }
    internal void Verify()
    {
        directory.VerifyJournal(lease);verify();
        if(lease.Length!=0)throw new IOException("Global Helper lease changed");
    }
    public void Dispose(){lease.Dispose();directory.Dispose();}
}
