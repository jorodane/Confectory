using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text.Json.Serialization;
using Confectory.Headless.Legacy;

internal sealed class LocalLanTransport : IDisposable
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Settings([property:JsonRequired]string Address,[property:JsonRequired]int Port,
        [property:JsonRequired]string CertificateFile,string? PasswordEnvironment=null);
    static readonly object PeerKey=new();
    readonly byte[] mask;
    internal IPAddress Address{get;}
    internal int Port{get;}
    internal X509Certificate2 Certificate{get;}
    internal static bool IsPeer(HttpContext context)=>context.Items.ContainsKey(PeerKey);
    static bool Private(IPAddress ip)
    {
        if(ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        byte[] b=ip.GetAddressBytes();
        return b[0]==10||b[0]==172&&b[1] is >=16 and <=31||b[0]==192&&b[1]==168;
    }
    internal LocalLanTransport(Settings settings,int ownerPort)
    {
        if(settings.Address is null||!IPAddress.TryParse(settings.Address,out var address)||address.ToString()!=settings.Address||
            !(Private(address)||address.Equals(IPAddress.Loopback))||settings.Port is <1024 or >65535||settings.Port==ownerPort)
            throw new InvalidDataException("Explicit private IPv4 TLS endpoint and distinct port required");
        Address=address;Port=settings.Port;
        if(address.Equals(IPAddress.Loopback))mask=[255,0,0,0];
        else
        {
            var assigned=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .SelectMany(n=>n.GetIPProperties().UnicastAddresses).SingleOrDefault(u=>u.Address.Equals(address));
            if(assigned?.IPv4Mask is not { } subnet)throw new InvalidDataException("Selected private address is not assigned to an active local interface");
            mask=subnet.GetAddressBytes();
            if(mask.All(b=>b==0))throw new InvalidDataException("Concrete local subnet required");
        }
        if(settings.CertificateFile is null||!Path.IsPathFullyQualified(settings.CertificateFile)||
            settings.PasswordEnvironment is { } variable&&(variable.Length is <1 or >128||variable.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='_')))
            throw new InvalidDataException("Host-selected local TLS certificate required");
        string path=Path.GetFullPath(settings.CertificateFile);
        byte[] bytes=OperatingSystem.IsLinux()?ReadLinux(path):OperatingSystem.IsWindows()?ReadWindows(path):throw new PlatformNotSupportedException();
        string? password=settings.PasswordEnvironment is { } name?Environment.GetEnvironmentVariable(name)??throw new InvalidDataException("TLS password environment missing"):null;
        if(settings.PasswordEnvironment is { } secretName)Environment.SetEnvironmentVariable(secretName,null);
        try{Certificate=X509CertificateLoader.LoadPkcs12(bytes,password,X509KeyStorageFlags.EphemeralKeySet);}
        finally{System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);}
        try
        {
            var san=Certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().SingleOrDefault();
            if(!Certificate.HasPrivateKey||san is null||!san.EnumerateIPAddresses().Contains(Address)||
                DateTime.UtcNow<Certificate.NotBefore.ToUniversalTime()||DateTime.UtcNow>Certificate.NotAfter.ToUniversalTime())
                throw new InvalidDataException("Current certificate for the selected IP with its private key required");
            var usage=Certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().SingleOrDefault();
            if(usage is not null&&!usage.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>().Any(oid=>oid.Value=="1.3.6.1.5.5.7.3.1"))
                throw new InvalidDataException("TLS server certificate required");
        }
        catch{Certificate.Dispose();throw;}
    }
    [SupportedOSPlatform("linux")]
    static byte[] ReadLinux(string path)
    {
        var fact=LinuxSourceFiles.CaptureImportSource(path);
        if((fact.Stat.Mode&0x3f)!=0||fact.Bytes.Length>1024*1024)throw new IOException("Private locally owned certificate file required");
        return fact.Bytes;
    }
    [SupportedOSPlatform("windows")]
    static byte[] ReadWindows(string path)
    {
        var parents=new List<Microsoft.Win32.SafeHandles.SafeFileHandle>();
        try
        {
            WindowsFixtureFiles.PinNtfsParent(path,parents,pinDirectory:true);
            using var stream=WindowsFixtureFiles.ReadHandle(path);
            using var user=WindowsIdentity.GetCurrent();
            var acl=stream.GetAccessControl();var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
            if(!Equals(acl.GetOwner(typeof(SecurityIdentifier)),user.User)||!acl.AreAccessRulesProtected||rules.Count!=1||
                rules[0] is not FileSystemAccessRule {AccessControlType:AccessControlType.Allow} rule||!Equals(rule.IdentityReference,user.User))
                throw new IOException("Private locally owned certificate ACL required");
            return WindowsFixtureFiles.Capture(stream,maxBytes:1024*1024).Bytes;
        }
        finally{foreach(var parent in parents)parent.Dispose();}
    }
    internal bool Accept(HttpContext context)
    {
        if(!context.Request.IsHttps||context.Connection.LocalPort!=Port||!Address.Equals(context.Connection.LocalIpAddress)||
            context.Request.Host.Host!=Address.ToString()||context.Request.Host.Port!=Port||context.Connection.RemoteIpAddress is not { } peer)return false;
        if(Address.Equals(IPAddress.Loopback))
        {if(!IPAddress.IsLoopback(peer))return false;}
        else
        {
            if(!Private(peer))return false;
            byte[] a=Address.GetAddressBytes(),b=peer.GetAddressBytes();
            for(int i=0;i<4;i++)if((a[i]&mask[i])!=(b[i]&mask[i]))return false;
        }
        context.Items[PeerKey]=true;return true;
    }
    internal void Configure(Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions options)
        =>options.Listen(Address,Port,listen=>listen.UseHttps(https=>{https.ServerCertificate=Certificate;https.SslProtocols=SslProtocols.Tls12|SslProtocols.Tls13;}));
    public void Dispose()=>Certificate.Dispose();
}
