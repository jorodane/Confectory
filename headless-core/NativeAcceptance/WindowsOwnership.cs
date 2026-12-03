using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using static Check;

sealed partial class Scenarios
{
    [SupportedOSPlatform("windows")]
    async Task WindowsOwnership(string source)
    {
        using var token=WindowsIdentity.GetCurrent();
        var user=token.User??throw new IOException("Windows account has no SID");
        Console.WriteLine("WINDOWS_OWNERSHIP default_owner_is_current_user="+Equals(token.Owner,user)+
            " default_owner_is_administrators_group="+(token.Owner?.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)??false));
        foreach(var file in Directory.EnumerateFiles(source,"*",SearchOption.AllDirectories))
        {
            var acl=new FileInfo(file).GetAccessControl();
            var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
            That(Equals(acl.GetOwner(typeof(SecurityIdentifier)),user)&&acl.AreAccessRulesProtected&&rules.Count==1&&
                rules[0] is FileSystemAccessRule {AccessControlType:AccessControlType.Allow} rule&&Equals(rule.IdentityReference,user),
                "Newly initialized project file lacks explicit current-user private ACL");
        }
        var original=Snapshot(source);
        var project=Path.Combine(source,"project.cproj");
        bool rejected=false;
        try{using var unexpected=WindowsOwnedFile.CreateNew(project);}
        catch(IOException){rejected=true;}
        That(rejected,"Fresh file helper accepted an existing path");Same(source,original);

        // Observe, never change, ownership assigned by an ordinary file
        // creation in this disposable directory. If Windows gives it a
        // non-user owner, prove the original import guard still rejects it.
        var candidate=Path.Combine(tools.Root,"default-owner-source");
        Directory.CreateDirectory(candidate);
        var manifest=Path.Combine(candidate,"project.cproj");
        File.WriteAllBytes(manifest,File.ReadAllBytes(project));
        var observed=new FileInfo(manifest).GetAccessControl().GetOwner(typeof(SecurityIdentifier));
        bool matches=Equals(observed,user);
        Console.WriteLine("WINDOWS_OWNERSHIP ordinary_file_owner_is_current_user="+matches+
            " ordinary_file_owner_matches_token_default="+Equals(observed,token.Owner));
        if(!matches)
        {
            string refusedStore=candidate+"-store";
            var before=Snapshot(candidate);
            var result=await tools.Command(tools.Dotnet,[tools.Dll,"--inspect-overlay-reconstruction",candidate,manifest,refusedStore,"--integrated"],timeout:30,useTemp:true);
            That(result.Code!=0&&result.Err.Contains("Import requires locally owned files (owner_not_current_user",StringComparison.Ordinal)&&
                !Directory.Exists(refusedStore),"Non-current-user-owned source was not refused");
            Same(candidate,before);
            Console.WriteLine("WINDOWS_OWNERSHIP foreign_default_owner_refused=true");
        }
        else Console.WriteLine("WINDOWS_OWNERSHIP foreign_default_owner_case=not_applicable");
    }
}
