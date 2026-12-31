using Confectory.Core;
using Confectory.Headless.Core;

// Explicit complete native body set. Coverage is proven against the
// admitted project targets and each source declaration/graph separately.
internal sealed record NativeProviderCopySet(string Feature,FunctionSignature Signature,string Id,NativeProviderCopySet.Part[] Parts)
{
    internal sealed record Part(string Target,string Origin,FunctionCreation.CapturedDonor? Code,NativeProviderGraphCopy.Donor? Graph)
    {
        public RevisionTarget[] Basis=>Graph?.Basis??[Code!.Target];
    }
    public long Version(Func<RevisionTarget,RevisionValue?> get)
    {
        long version=0;
        foreach(var key in Parts.SelectMany(part=>part.Basis).Distinct())
        {
            if(get(key) is not { } found)return 0;
            version=checked(version+found.Version);
        }
        return version;
    }
}
