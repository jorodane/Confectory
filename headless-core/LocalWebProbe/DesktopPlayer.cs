using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// The approved execution child owns this Play endpoint and the runtime pipe.
// Home only starts/stops the child, hands off one launch ticket and reads logs.
internal static class DesktopPlayer
{
    internal sealed record Launch(string[] Actions,string? Preferences);
    sealed record PrivateTransfer(string Epoch,string Verb,string Data);
    internal const string KeysVariable="CONFECTORY_FRAME_PLAYER_KEYS";
    internal const string LengthVariable="CONFECTORY_FRAME_PLAYER_CHARS";
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static string Secret()=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    internal static async Task<bool> Run(Process runtime,IReadOnlyDictionary<string,string> launch,string json,Action started,Action<string> closing)
    {
        if(JsonSerializer.Deserialize<Launch>(json) is not {Actions:{Length:<=32} actions} config)
            throw new InvalidDataException("Approved logical input list required");
        var inputs=WidgetLayouts.InputRoutes(actions);
        var routes=inputs.Routes;
        var keys=routes.Keys.Order(StringComparer.Ordinal).ToArray();
        using var frame=new OwnedFrameControl(launch);
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server=>{
            server.Listen(IPAddress.Loopback,0);
            server.Limits.MaxRequestBodySize=4096;
            server.AddServerHeader=false;
        });
        await using var app=builder.Build();
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(app.Lifetime.ApplicationStopping);
        var stop=lifetime.Token;
        var closed=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var claimed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string ticket=Secret(),token=Secret(),origin="";
        int attached=0,video=0;
        var pages=new Dictionary<string,(byte[] Content,string Type)>();
        foreach(string file in new[]{"player.html","player.js","press-input.js","run-output.js"})
            pages[file=="player.html"?"/":"/"+file]=(File.ReadAllBytes(Path.Join(AppContext.BaseDirectory,"wwwroot",file)),
                file.EndsWith(".js",StringComparison.Ordinal)?"text/javascript":"text/html");

        app.UseWebSockets();
        app.Use(async (ctx,next)=>{
            var req=ctx.Request;
            // Navigation from the local editor crosses ports. Only the
            // credential-free landing page permits this top-level request.
            bool landing=req.Method=="GET"&&req.Path=="/"&&req.Headers["Sec-Fetch-Mode"]=="navigate"&&
                req.Headers["Sec-Fetch-Site"]=="same-site";
            if(origin.Length==0||!IPAddress.Loopback.Equals(ctx.Connection.RemoteIpAddress)||"http://"+req.Host!=origin||
                req.Headers.Origin.Count>0&&req.Headers.Origin!=origin||
                !landing&&req.Headers["Sec-Fetch-Site"].ToString() is not ("" or "none" or "same-origin"))
            {ctx.Response.StatusCode=403;return;}
            var headers=ctx.Response.Headers;
            headers.CacheControl="no-store";
            headers["Content-Security-Policy"]="default-src 'none'; script-src 'self'; style-src 'unsafe-inline'; connect-src 'self' ws://"+req.Host+"; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            headers["Referrer-Policy"]="no-referrer";
            headers["X-Content-Type-Options"]="nosniff";
            headers["Cross-Origin-Opener-Policy"]="same-origin";
            if(req.Method=="GET"&&pages.TryGetValue(req.Path.Value??"",out var page))
            {
                ctx.Response.ContentType=page.Type+"; charset=utf-8";
                await ctx.Response.Body.WriteAsync(page.Content);return;
            }
            if(req.Path=="/session"&&ctx.WebSockets.IsWebSocketRequest&&req.Headers.Origin==origin)
            {
                using var socket=await ctx.WebSockets.AcceptWebSocketAsync();
                bool owner=false;
                try
                {
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
                    timeout.CancelAfter(TimeSpan.FromSeconds(5));
                    var data=new byte[65];
                    var hello=await socket.ReceiveAsync(data.AsMemory(),timeout.Token);
                    if(hello.MessageType!=WebSocketMessageType.Text||!hello.EndOfMessage||hello.Count!=64||
                        !CryptographicOperations.FixedTimeEquals(data.AsSpan(0,64),Encoding.ASCII.GetBytes(ticket))||
                        Interlocked.CompareExchange(ref attached,1,0)!=0)return;
                    owner=true;
                    claimed.TrySetResult();
                    // One lifetime socket. Its close tears down only this launch.
                    var end=socket.ReceiveAsync(data.AsMemory(),stop).AsTask();
                    while(!end.IsCompleted&&!stop.IsCancellationRequested)
                    {
                        frame.Observe(stop);
                        var message=JsonSerializer.SerializeToUtf8Bytes(new{token,keys,layouts=inputs.Layouts,frame=frame.Status()},Web);
                        await socket.SendAsync(message.AsMemory(),WebSocketMessageType.Text,true,stop);
                        await Task.WhenAny(end,Task.Delay(500,stop));
                    }
                    await end;
                }
                catch(Exception ex) when(ex is WebSocketException or OperationCanceledException or IOException){}
                finally{if(owner)closed.TrySetResult("window");}
                return;
            }
            if(claimed.Task.IsCompleted&&req.Path=="/video"&&ctx.WebSockets.IsWebSocketRequest&&req.Headers.Origin==origin)
            {
                // Negotiate lossless per-message deflate only for public-to-player
                // pixels + verified display metadata. Never compress /session,
                // echo the inbound credential, or mix frames in one dictionary.
                using var socket=await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext
                {
                    DangerousEnableCompression=true,
                    DisableServerContextTakeover=true
                });
                bool owner=false;
                try
                {
                    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
                    deadline.CancelAfter(TimeSpan.FromSeconds(5));
                    var data=new byte[65];
                    var hello=await socket.ReceiveAsync(data.AsMemory(),deadline.Token);
                    if(hello.MessageType!=WebSocketMessageType.Text||!hello.EndOfMessage||hello.Count!=64||
                        !CryptographicOperations.FixedTimeEquals(data.AsSpan(0,64),Encoding.ASCII.GetBytes(token))||
                        Interlocked.CompareExchange(ref video,1,0)!=0)return;
                    owner=true;
                    await frame.Watch(socket,stop,static ()=>{
                        Console.WriteLine("HOME_PLAYER_FIRST_VIDEO_ACK");
                        Console.Out.Flush();
                    });
                }
                catch(Exception ex) when(ex is IOException or WebSocketException or OperationCanceledException
                    or InvalidDataException or JsonException or ArgumentException or InvalidOperationException or FormatException or OverflowException){}
                finally{if(owner)closed.TrySetResult("window");}
                return;
            }
            if(!claimed.Task.IsCompleted||req.Headers.Authorization!="Bearer "+token)
            {ctx.Response.StatusCode=403;return;}
            try{await next(ctx);}
            catch(ArgumentException){ctx.Response.StatusCode=400;}
            catch(InvalidOperationException){ctx.Response.StatusCode=409;}
        });
        app.MapGet("/play/{kind}",(string kind,string job,string epoch,string cursor)=>
            job=="play"&&kind is "surface" or "audio"?Results.Json(frame.Output(kind,epoch,cursor,stop)):Results.BadRequest());
        app.MapPost("/play/private-transfer",(PrivateTransfer req)=>
            req.Epoch is null||req.Data is null||req.Data.Length>2400||req.Data.Any(ch=>ch<33||ch>126)||
            req.Verb is not ("status" or "join" or "resume" or "leave" or "copy" or "withdraw")||
            (req.Verb=="join")!=(req.Data.Length>0)
                ?Results.BadRequest():Results.Json(frame.Transfer(req.Epoch,req.Verb,req.Data,stop)));
        // Same single-launch credential and cooperative owner as the surface.
        // The player never gets a Home token, job selector or lease controls.
        app.MapPost("/play/run-presets",(RunPresets.Request request)=>RunPresets.Access(config.Preferences,request));
        app.MapPost("/play/frame",async Task<IResult> (HttpContext ctx,LocalProjectHome.FrameRequest req)=>{
            if(req.Job!="play"||string.IsNullOrEmpty(req.Epoch)||req.Operation is not ("pause" or "resume" or "step"))
                return Results.BadRequest();
            using var pending=CancellationTokenSource.CreateLinkedTokenSource(stop,ctx.RequestAborted);
            return Results.Json(await frame.PlayControl(req,pending.Token));
        });
        app.MapPost("/play/scene-input",async Task<IResult> (HttpContext ctx,LocalProjectHome.SceneInputRequest press)=>{
            if(press.Job!="play"||string.IsNullOrEmpty(press.Epoch)||
               (press.Tap is not null?press.Key is not null:press.Key is null||!routes.ContainsKey(press.Key)))return Results.BadRequest();
            frame.Input(press.Epoch,press.Sequence,press.Ack,press.Key is null?null:routes[press.Key],stop,press.Tap);
            return Results.Json(await frame.InputReceipt(press.Epoch,press.Sequence+1,stop,ctx.RequestAborted));
        });
        app.MapPost("/play/surface/resize",(LocalProjectHome.ResizeRequest size)=>
            size.Job!="play"||size.Epoch is null||size.Publisher is null||size.Command is null?Results.BadRequest():
            Results.Json(frame.ResizeOutput(size.Epoch,size.Publisher,size.Command,size.Sequence,size.Width,size.Height,stop)));
        await app.StartAsync();
        try
        {
            origin=app.Urls.Single();
            var uri=new Uri(origin);
            if(uri.Host!="127.0.0.1"||uri.Scheme!="http")throw new IOException("Player loopback required");
            Console.WriteLine($"HOME_PLAYER_READY {uri.Port} {ticket}");
            started();
            // Home owns the write end. EOF is Stop (also covers editor host
            // exit). Keep this blocking read off the HTTP/IPC workers.
            _=Task.Factory.StartNew(()=>{
                try{Console.In.Read();}catch(IOException){}
                finally{closed.TrySetResult("stop");}
            },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            var exit=runtime.WaitForExitAsync(stop);
            var timeout=Task.Delay(TimeSpan.FromSeconds(45),stop);
            if(await Task.WhenAny(claimed.Task,closed.Task,exit,timeout)==timeout)throw new TimeoutException("Game window did not connect");
            bool requested=await Task.WhenAny(exit,closed.Task)==closed.Task&&!runtime.HasExited;
            closing(requested?await closed.Task:"runtime");
            return requested;
        }
        finally
        {
            lifetime.Cancel();
            await app.StopAsync(TimeSpan.FromSeconds(3));
        }
    }
}
