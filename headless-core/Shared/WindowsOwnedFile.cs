using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

// Used only when creating a new private project/store or a disposable
// acceptance fixture. Never repairs or takes ownership of existing files.
[SupportedOSPlatform("windows")]
internal static class WindowsOwnedFile
{
    internal static FileStream CreateNew(string path)
    {
        using var identity=WindowsIdentity.GetCurrent();
        var user=identity.User??throw new IOException("Windows account has no SID");
        var security=new FileSecurity();
        security.SetOwner(user);
        security.SetAccessRuleProtection(isProtected:true,preserveInheritance:false);
        security.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,AccessControlType.Allow));

        // The ACL and owner are supplied to the creation operation itself.
        // CreateNew cannot replace any pre-existing path.
        var stream=new FileInfo(path).Create(FileMode.CreateNew,FileSystemRights.FullControl,FileShare.None,4096,FileOptions.None,security);
        try
        {
            var observed=stream.GetAccessControl();
            var rules=observed.GetAccessRules(true,true,typeof(SecurityIdentifier));
            if(!Equals(observed.GetOwner(typeof(SecurityIdentifier)),user)||
                !observed.AreAccessRulesProtected||rules.Count!=1||
                rules[0] is not FileSystemAccessRule {AccessControlType:AccessControlType.Allow} rule||
                !Equals(rule.IdentityReference,user))
                throw new IOException("New Windows file must have current-user ownership and private ACL");
            return stream;
        }
        catch { stream.Dispose();throw; }
    }
}
