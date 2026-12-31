using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Confectory.Headless.Core;

internal sealed partial class TargetCollaborationProbe
{
    // Compile the existing managed dispatch methods once before serving
    // editor traffic. This does not invoke a Save, open a project, create
    // a journal entry, load a project DLL or start a compiler process.
    static readonly Lazy<double> preparedSaveDispatch=new(()=>
    {
        if(!RuntimeFeature.IsDynamicCodeSupported)return 0;
        var watch=Stopwatch.StartNew();
        const BindingFlags local=BindingFlags.Instance|BindingFlags.NonPublic;
        foreach(string name in new[]{nameof(Propose),nameof(Submit),nameof(Match),nameof(Affected),nameof(Valid),nameof(SavedResponse)})
        {
            var method=typeof(TargetCollaborationProbe).GetMethod(name,local)
                ??throw new InvalidOperationException("Save dispatch method changed: "+name);
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        foreach(string name in new[]{nameof(RevisionJournal.Commit),"Valid"})
        {
            var method=typeof(RevisionJournal).GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)
                ??throw new InvalidOperationException("Journal dispatch method changed: "+name);
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        return watch.Elapsed.TotalMilliseconds;
    });
    internal static double PrepareSaveDispatch()=>preparedSaveDispatch.Value;
}
