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
        var stream=new FileInfo(WindowsLocalPath.Native(path)).Create(FileMode.CreateNew,FileSystemRights.FullControl,FileShare.None,4096,FileOptions.None,security);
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

// The editor and the journal keep their ordinary absolute paths. Only the
// final Windows file-system call receives an extended-length *local* path.
// Device paths skip normalization, so never prepend a prefix to user input
// with aliases, alternate streams, traversal or relative components.
internal static class WindowsLocalPath
{
    internal static string Native(string path)
    {
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path[2] != '\\' || path.AsSpan(2).IndexOfAny('/', ':', '\0') >= 0)
            throw new IOException("A canonical local Windows drive path is required");
        if (path.Length > 32766 - 4)
            throw new PathTooLongException("Extended Windows path exceeds the UTF-16 limit");
        if (path.Length > 3)
        {
            foreach (string part in path[3..].Split('\\'))
            {
                if (part.Length > 255) throw new PathTooLongException("NTFS component exceeds 255 UTF-16 code units");
                if (part.Length == 0 || part[^1] is ' ' or '.' || part.Any(char.IsControl) ||
                    part.IndexOfAny(['<','>','"','|','?','*']) >= 0)
                    throw new IOException("Ambiguous Windows path component");
                var stem = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
                if (stem is "CON" or "AUX" or "NUL" or "PRN" or "CONIN$" or "CONOUT$" ||
                    stem.Length == 4 && stem[..3] is ("COM" or "LPT") && "0123456789¹²³".Contains(stem[3]))
                    throw new IOException("Windows device name in path");
            }
        }
        return @"\\?\" + path;
    }
}
