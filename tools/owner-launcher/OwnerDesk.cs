using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

// Separate loopback origin. Only this process owns the Home operator pipe.
// No browser field can supply an operator command or an execution target.
sealed class OwnerDesk(int homePort,Action<string> send,bool graphical,bool deployment) : IAsyncDisposable
{
    readonly object gate=new();
    WebApplication? app;
    string origin="",entry="",resume="",session="";
    DateTimeOffset entryUntil,sessionUntil;
    string Home=>"http://127.0.0.1:"+homePort;
    TaskCompletionSource<bool>? pairing;
    TaskCompletionSource<bool> changed=Signal();
    static TaskCompletionSource<bool> Signal()=>new(TaskCreationOptions.RunContinuationsAsynchronously);
    static string Fresh()=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
    static bool Valid(string? given,string expected)=>given?.Length==48&&expected.Length==48&&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given),Encoding.UTF8.GetBytes(expected));
    sealed record Review(string Job,string Digest,string Command,JsonObject Details,string Challenge,DateTimeOffset Deadline);
    Review? pending;
    long version;
    DateTimeOffset lastSeen;
    readonly CancellationTokenSource closing=new();
    async Task WatchDesk(){
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        try{
            while(await timer.WaitForNextTickAsync(closing.Token)){
                lock(gate){
                    if(DateTimeOffset.UtcNow-lastSeen<TimeSpan.FromMinutes(2))continue;
                    End();return;
                }
            }
        }catch(OperationCanceledException){}
    }
    void End(){entry=resume=session="";Clear(true);Wake();send("quit");}
    IResult Desktop(string key,JsonObject? proof){
        lock(gate){
            var now=DateTimeOffset.UtcNow;
            if(!Valid(key,session)||now>=sessionUntil)return Results.StatusCode(403);
            if(proof==null){End();return Results.Json(true);}
            // Browser supplies a one-use receipt, never a command or a digest.
            // Bind it to the specific click and the pipe's current snapshot.
            if(pending is not {} item||now>=item.Deadline||proof["job"]?.ToString()!=item.Job||
               !Valid(proof["challenge"]?.ToString(),item.Challenge)||proof["expected"] is not JsonObject expected||
               proof["receipt"]?.ToString() is not {Length:48} receipt||
               item.Details["helperAction"]?.GetValue<bool>()!=false||item.Details["context"]!=null||
               item.Details["receiptHash"]?.ToString()!=Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(receipt)))||
               new[]{"project","revision","target","execute","playerWindow","plan"}.Any(k=>!expected.ContainsKey(k)||
                   !JsonNode.DeepEquals(expected[k],item.Details[k])))return Results.StatusCode(403);
            Clear(false);send("approve-direct "+item.Job+" "+item.Digest);
            return Results.Json(true);
        }
    }
    void Wake(){version++;changed.TrySetResult(true);changed=Signal();}
    void Clear(bool cancel)
    {
        if(pending is not {} item)return;
        pending=null;Wake();
        if(cancel)send("stop "+item.Job);
    }
    internal void Withdraw(string job){lock(gate)if(pending?.Job==job)Clear(false);}
    internal void Paired(bool valid){lock(gate)pairing?.TrySetResult(valid);}
    internal string NewEntry()
    {
        lock(gate)
        {
            Clear(true);resume=session="";Wake();send("owner-lock shared");
            entry=Fresh();entryUntil=DateTimeOffset.UtcNow.AddMinutes(2);
            return origin+"/#owner="+entry;
        }
    }
    internal void Present(string job,string digest,string command,JsonObject review)
    {
        lock(gate)
        {
            if(pending!=null||session.Length==0||DateTimeOffset.UtcNow>=sessionUntil||pairing!=null){send("stop "+job);return;}
            var item=new Review(job,digest,command,review,Fresh(),DateTimeOffset.UtcNow.AddMinutes(2));
            pending=item;Wake();
            _=Expire(item);
        }
    }
    async Task Expire(Review item)
    {
        await Task.Delay(TimeSpan.FromMinutes(2));
        lock(gate)if(ReferenceEquals(item,pending))Clear(true);
    }
    internal async Task Start()
    {
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions {Args=[],ContentRootPath=AppContext.BaseDirectory});
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k=>{k.Listen(IPAddress.Loopback,0);k.Limits.MaxRequestBodySize=2048;});
        var server=app=builder.Build();
        using var reader=new StreamReader(typeof(OwnerDesk).Assembly.GetManifestResourceStream("Edit.owner.html")!);
        var page=reader.ReadToEnd();
        server.Run(async c=>{
            var r=c.Request;
            var h=c.Response.Headers;
            h.CacheControl="no-store";h["Referrer-Policy"]="same-origin";h["X-Frame-Options"]="DENY";
            h["Cross-Origin-Opener-Policy"]="same-origin-allow-popups";h["X-Content-Type-Options"]="nosniff";
            if(c.Connection.RemoteIpAddress is not {} ip||!IPAddress.IsLoopback(ip)||"http://"+r.Host!=origin||r.QueryString.HasValue)
            {c.Response.StatusCode=403;return;}
            if(r.Method=="GET"&&r.Path=="/")
            {
                string nonce=Fresh();
                h["Content-Security-Policy"]="default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'; script-src 'nonce-"+nonce+"'; style-src 'nonce-"+nonce+"'; connect-src 'self'; frame-src "+Home;
                c.Response.ContentType="text/html; charset=utf-8";
                await c.Response.WriteAsync(page.Replace("$NONCE",nonce));return;
            }
            if(r.Method!="POST"||r.Headers.Origin.ToString()!=origin||r.Headers["Sec-Fetch-Site"].ToString()!="same-origin")
            {c.Response.StatusCode=403;return;}
            IResult result=Results.StatusCode(403);
            if(r.Path=="/decision" && r.ContentType=="application/x-www-form-urlencoded" &&
               r.Headers["Sec-Fetch-Mode"].ToString()=="navigate"&&r.Headers["Sec-Fetch-Dest"].ToString()=="document"&&
               r.Headers["Sec-Fetch-User"].ToString()=="?1")
                result=Decide(await r.ReadFormAsync());
            else if(r.Headers["Sec-Fetch-Mode"].ToString()=="same-origin"&&r.Headers["X-Owner-Key"].ToString() is {Length:48} key)
            {
                if(r.Path=="/join")result=await Join(key);
                else if(graphical&&r.Path=="/exit")result=Desktop(key,null);
                else if(graphical&&r.Path=="/direct"&&r.ContentType=="application/json"){
                    try{
                        if(await JsonNode.ParseAsync(r.Body) is JsonObject proof)result=Desktop(key,proof);
                    }catch(System.Text.Json.JsonException){}
                }
                else if(r.Path=="/review"&&long.TryParse(r.Headers["X-Version"].ToString(),out long known))
                    result=await Wait(key,known,c.RequestAborted);
            }
            await result.ExecuteAsync(c);
        });
        await server.StartAsync();
        origin=server.Urls.Single();
        if(graphical){lastSeen=DateTimeOffset.UtcNow;_=WatchDesk();}
    }
    async Task<IResult> Join(string key)
    {
        string ticket=Fresh();
        TaskCompletionSource<bool> ack=Signal();
        lock(gate)
        {
            if(pairing!=null||!(Valid(key,entry)&&DateTimeOffset.UtcNow<entryUntil||Valid(key,resume)&&DateTimeOffset.UtcNow<sessionUntil))
                return Results.StatusCode(403);
            entry=resume=session="";Clear(true);Wake();
            pairing=ack;send("owner-pair shared "+ticket+(deployment?" deploy":""));
        }
        // An unanswered pipe never grants a new session.
        if(!await ack.Task.WaitAsync(TimeSpan.FromSeconds(15))){lock(gate)pairing=null;return Results.StatusCode(403);}
        lock(gate)
        {
            pairing=null;
            if(entry.Length!=0)return Results.StatusCode(403);
            session=Fresh();resume=Fresh();sessionUntil=DateTimeOffset.UtcNow.AddHours(8);
            return Results.Json(new{session,resume,direct=graphical,url=Home+"/#launch="+ticket});
        }
    }
    async Task<IResult> Wait(string key,long known,CancellationToken cancellation)
    {
        Task signal;
        lock(gate)
        {
            if(!Valid(key,session))return Results.StatusCode(403);
            lastSeen=DateTimeOffset.UtcNow;
            signal=version==known?changed.Task:Task.CompletedTask;
        }
        try{await signal.WaitAsync(TimeSpan.FromSeconds(50),cancellation);}
        catch(TimeoutException){}
        lock(gate)
        {
            if(!Valid(key,session)||DateTimeOffset.UtcNow>=sessionUntil)return Results.StatusCode(403);
            return Results.Json(new{version,review=pending?.Details,challenge=pending?.Challenge,until=pending?.Deadline});
        }
    }
    IResult Decide(IFormCollection form)
    {
        lock(gate)
        {
            if(!Valid(form["session"],session)||DateTimeOffset.UtcNow>=sessionUntil||
               pending is not {} item||DateTimeOffset.UtcNow>=item.Deadline||
               !Valid(form["challenge"],item.Challenge)||form["job"]!=item.Job||form["digest"]!=item.Digest||
               form["choice"].ToString() is not ("yes" or "no"))return Results.StatusCode(403);
            bool accept=form["choice"]=="yes";
            Clear(false);
            send(accept?item.Command:"stop "+item.Job);
            return Results.NoContent();
        }
    }
    public async ValueTask DisposeAsync()
    {
        lock(gate){entry=resume=session="";pending=null;Wake();}
        closing.Cancel();
        if(app!=null){await app.StopAsync();await app.DisposeAsync();}
    }
}
