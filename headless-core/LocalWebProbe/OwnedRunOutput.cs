using System.Buffers.Binary;
using System.Globalization;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

// Port of the native ProjectExecution Surface/Audio wire validators.
// State is private to one OwnedFrameControl and never persisted. Output
// reads deliberately do not renew the frame lease or acknowledge commands.
internal sealed partial class OwnedFrameControl
{
    sealed class AudioObservation
    {
        public string Publisher = "";
        public long Sequence, Samples, Oldest, OldestSample;
        public readonly HashSet<string> Retired = new(StringComparer.Ordinal);
        public Dictionary<long, long> Endpoints = new();
    }
    sealed class SurfaceObservation
    {
        public string Publisher = "", Hash = "", Layout = "";
        // Retain only verified pixel digests, never RGBA frames. A change to
        // the hit tree, publisher or viewport invalidates all previous clicks.
        public readonly Queue<string> RecentPaint = new();
        public long Revision;
        public int Width, Height;
        public readonly HashSet<string> Retired = new(StringComparer.Ordinal);
        public JsonObject? Resize, Rate, Bounds;
        public SurfaceTransfer? Transfer;
        public bool ResizeUnobserved;
    }
    sealed record SurfaceTransfer(string Token, JsonObject Metadata, byte[] Pixels, long Started);
    const int PartBytes = 786432;
    readonly AudioObservation audio = new();
    readonly SurfaceObservation surface = new();
    static JsonObject Unavailable(string reason) => new() { ["available"] = false, ["reason"] = reason };
    public JsonObject Output(string operation, string epoch, string cursor, CancellationToken cancel)
    {
        bool slice = operation == "surface" && cursor.StartsWith("slice:", StringComparison.Ordinal);
        if (operation is not ("surface" or "audio") || cursor.Length > 64 ||
            cursor.Length > 0 && !(slice ? Regex.IsMatch(cursor, @"\Aslice:[a-f0-9]{32}:(?:[1-9]|[1-3][0-9]|4[0-4])\z") :
                Regex.IsMatch(cursor, operation == "surface" ? @"\A[a-f0-9]{32}:[1-9][0-9]{0,18}\z" : @"\A[a-f0-9]{32}:(0|[1-9][0-9]{0,18})\z"))) return Unavailable("invalid-cursor");
        if (!Monitor.TryEnter(gate)) return Unavailable("busy");
        try
        {
            if (disposed || !attached || cancel.IsCancellationRequested || runtime == "" || epoch != runtime || reason != "")
            { surface.Transfer = null; return Unavailable("frame-owner-unavailable"); }
            if (watching && operation == "surface") return Unavailable("stream-active");
            if (slice) return SurfaceSlice(cursor);
            if (operation == "surface") surface.Transfer = null;
            long ioSpent = 0, firstStarted = Stopwatch.GetTimestamp();
            var packet = ReadOutput(operation, cursor, cancel, ref ioSpent);
            cancel.ThrowIfCancellationRequested();
            return operation == "audio" ? ValidateAudio(packet, cursor, cancel) : ValidateSurface(packet, cursor, cancel, ref ioSpent, firstStarted);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or JsonException or InvalidOperationException or ArgumentException or FormatException or OverflowException)
        { if (operation == "surface") surface.Transfer = null; return Unavailable(operation + (error is OperationCanceledException ? "-io-unavailable" : "-unavailable")); }
        finally { Monitor.Exit(gate); }
    }
    // Native parts use a cumulative pipe-I/O deadline, not a fresh grant for
    // every slice. CPU validation is bounded by the declared profile.
    JsonObject ReadOutput(string operation, string cursor, CancellationToken cancel, ref long ioSpent, JsonObject? action = null)
    {
        long budgetTicks = Stopwatch.Frequency * 300L / 1000;
        long remaining = budgetTicks - ioSpent;
        if (remaining <= 0) throw new OperationCanceledException("Output pipe I/O budget exhausted");
        string nonce = Guid.NewGuid().ToString("N");
        var request = new JsonObject { ["version"] = 1, ["handle"] = handle, ["secret"] = secret, ["runtime"] = runtime, ["request"] = nonce, ["sequence"] = 0, ["operation"] = operation };
        if (action is null) request["cursor"] = cursor; else request["command"] = action;
        byte[] header = new byte[4], bytes = Encoding.UTF8.GetBytes(request.ToJsonString()); BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        var watch = Stopwatch.StartNew();
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            deadline.CancelAfter(TimeSpan.FromSeconds((double)remaining / Stopwatch.Frequency));
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token); connect.CancelAfter(25);
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            client.ConnectAsync(connect.Token).GetAwaiter().GetResult();
            client.WriteAsync(header, deadline.Token).AsTask().GetAwaiter().GetResult(); client.WriteAsync(bytes, deadline.Token).AsTask().GetAwaiter().GetResult(); client.FlushAsync(deadline.Token).GetAwaiter().GetResult();
            client.ReadExactlyAsync(header, deadline.Token).AsTask().GetAwaiter().GetResult(); int length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length < 1 || length > (operation == "audio" ? 196608 : operation == "surface-command" ? 4096 : 1400000)) throw new InvalidDataException("Output packet budget");
            bytes = new byte[length]; client.ReadExactlyAsync(bytes, deadline.Token).AsTask().GetAwaiter().GetResult();
        }
        finally { ioSpent = checked(ioSpent + watch.ElapsedTicks); }
        if (ioSpent > budgetTicks) throw new OperationCanceledException("Output pipe I/O budget exhausted");
        var packet = JsonNode.Parse(new UTF8Encoding(false, true).GetString(bytes)) as JsonObject ?? throw new InvalidDataException("Output object required");
        if (packet["version"]?.GetValue<int>() != 1 || packet["handle"]?.ToString() != handle || packet["request"]?.ToString() != nonce || packet["frameRuntime"]?.ToString() != runtime)
            throw new InvalidDataException("Output owner envelope differs");
        return packet;
    }
    static (int Axis, int Pixels) SurfaceProfile(JsonObject packet)
    {
        if (packet["resize"] is null) return (640, 262144);
        var resize = packet["resize"]!.AsObject();
        int axis = resize["max"]?.GetValue<int>() ?? 0, pixels = resize["maxPixels"]?.GetValue<int>() ?? 262144;
        return (axis, pixels) switch
        {
            (512, 262144) => (512, 262144),
            (640, 262144) => (640, 262144),
            (1280, 921600) => (1280, 921600),
            (1920, 2073600) => (1920, 2073600),
            (2560, 3686400) => (2560, 3686400),
            (4096, 8847360) => (4096, 8847360),
            (8192, 8847360) => (8192, 8847360),
            _ => throw new InvalidDataException("Unknown native surface profile")
        };
    }
    // Exact canonical alphabet, length and zero tail bits, decoding directly
    // into one bounded allocation rather than joining a 45-part UTF16 string.
    static void DecodePixels(string encoded, Span<byte> target, char[]? scratch = null)
    {
        if (encoded.Length != (target.Length * 8 + 5) / 6) throw new InvalidDataException("Surface part length");
        int padded = (encoded.Length + 3) & ~3;
        char[] chars = scratch ?? new char[padded];
        int tail = 0;
        for (int i = 0; i < encoded.Length; i++)
        {
            char c = encoded[i]; int value = c is >= 'A' and <= 'Z' ? c - 'A' : c is >= 'a' and <= 'z' ? c - 'a' + 26 : c is >= '0' and <= '9' ? c - '0' + 52 : c == '-' ? 62 : c == '_' ? 63 : -1;
            if (value < 0) throw new InvalidDataException("Surface part alphabet");
            chars[i] = value == 62 ? '+' : value == 63 ? '/' : c; tail = value;
        }
        if (target.Length % 3 == 1 && (tail & 15) != 0 || target.Length % 3 == 2 && (tail & 3) != 0) throw new InvalidDataException("Surface part tail");
        chars.AsSpan(encoded.Length, padded - encoded.Length).Fill('=');
        if (!Convert.TryFromBase64Chars(chars.AsSpan(0, padded), target, out int written) || written != target.Length) throw new InvalidDataException("Surface part decode");
    }
    static JsonObject PartMetadata(JsonObject packet)
    {
        var result = new JsonObject();
        foreach (var item in packet) if (item.Key is not ("request" or "pixels" or "part")) result[item.Key] = item.Value?.DeepClone();
        return result;
    }
    JsonObject SurfaceSlice(string cursor)
    {
        var saved = surface.Transfer;
        if (saved is null || Stopwatch.GetElapsedTime(saved.Started) > TimeSpan.FromSeconds(5))
        { surface.Transfer = null; return Unavailable("surface-transfer-expired"); }
        int part = int.Parse(cursor[(cursor.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture);
        if (cursor != "slice:" + saved.Token + ":" + part.ToString(CultureInfo.InvariantCulture) || part * PartBytes >= saved.Pixels.Length)
            return Unavailable("surface-transfer-changed");
        return TransferPart(saved, part);
    }
    JsonObject TransferPart(SurfaceTransfer saved, int part)
    {
        int offset = part * PartBytes, size = Math.Min(PartBytes, saved.Pixels.Length - offset);
        var packet = saved.Metadata.DeepClone().AsObject();
        packet["transfer"] = saved.Token; packet["encoding"] = "base64url-parts-v1";
        packet["part"] = part; packet["parts"] = (saved.Pixels.Length + PartBytes - 1) / PartBytes;
        packet["pixels"] = Convert.ToBase64String(saved.Pixels, offset, size).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        if (offset + size == saved.Pixels.Length) surface.Transfer = null;
        return packet;
    }
    internal JsonObject ResizeOutput(string epoch, string publisher, string command, int sequence, int width, int height, CancellationToken cancel)
    {
        lock (gate)
        {
            if (disposed || !attached || cancel.IsCancellationRequested || runtime == "" || epoch != runtime || reason != "")
                throw new InvalidOperationException("Current frame owner required");
            if (!Regex.IsMatch(publisher, @"\A[a-f0-9]{32}\z") || !Regex.IsMatch(command, @"\A[a-f0-9]{32}\z") || sequence is < 0 or >= 64 || width < 240 || height < 240)
                throw new ArgumentException("Explicit bounded size request required");
            var observed = surface.Resize;
            if (publisher != surface.Publisher || observed is null || surface.ResizeUnobserved || observed["sequence"]!.GetValue<int>() != sequence || observed["ack"]!.GetValue<int>() != sequence)
                throw new InvalidOperationException("Observe the exact acknowledged size before changing it");
            if (width > observed["max"]!.GetValue<int>() || height > observed["max"]!.GetValue<int>() || (long)width * height > (observed["maxPixels"]?.GetValue<int>() ?? 262144))
                throw new ArgumentException("Observed size capability exceeded");
            surface.ResizeUnobserved = true;
            surface.Transfer = null;
            try
            {
                long io = 0;
                var reply = ReadOutput("surface-command", "", cancel, ref io, new JsonObject { ["runtime"] = publisher, ["command"] = command, ["sequence"] = sequence, ["width"] = width, ["height"] = height });
                var size = reply["resize"]?.AsObject() ?? throw new InvalidDataException("No accepted size receipt");
                if (reply["runtime"]?.ToString() != publisher || reply["available"]?.GetValue<bool>() != true || size["command"]?.ToString() != command ||
                    size["sequence"]?.GetValue<int>() != sequence + 1 || size["ack"]?.GetValue<int>() is not int ack || ack < sequence || ack > sequence + 1 ||
                    size["width"]?.GetValue<int>() != width || size["height"]?.GetValue<int>() != height || size["min"]?.GetValue<int>() != 240 ||
                    size["max"]?.GetValue<int>() != observed["max"]!.GetValue<int>() || size["maxPixels"]?.ToString() != observed["maxPixels"]?.ToString())
                    throw new InvalidDataException("Size receipt differs from request");
                cancel.ThrowIfCancellationRequested();
                if (watching) minimumVideoResize = sequence + 1;
                return new JsonObject { ["accepted"] = true, ["publisher"] = publisher, ["command"] = command, ["sequence"] = sequence + 1, ["width"] = width, ["height"] = height };
            }
            catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or JsonException or InvalidOperationException or ArgumentException or FormatException or OverflowException)
            { throw new InvalidOperationException("Size outcome unconfirmed; observe actual output without replay"); }
        }
    }
    JsonObject ValidateAudio(JsonObject packet, string cursor, CancellationToken cancel)
    {
        string requestedRuntime = cursor.Length == 0 ? "" : cursor[..32]; long requestedSequence = cursor.Length == 0 ? 0 : long.Parse(cursor[33..], CultureInfo.InvariantCulture);
        if (packet["available"]?.GetValue<bool>() != true) return Unavailable("no-audio");
        long Number(JsonNode? value) { string text = value?.GetValue<string>() ?? throw new InvalidDataException("Audio counter required"); if (!Regex.IsMatch(text, @"\A(0|[1-9][0-9]{0,18})\z") || !long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long n)) throw new InvalidDataException("Audio counter range"); return n; }
        string publisher = packet["runtime"]?.GetValue<string>() ?? "", prior = audio.Publisher; long sequence = Number(packet["sequence"]), samples = Number(packet["samples"]), oldest = Number(packet["oldest"]), oldestSample = Number(packet["oldestSample"]), from = Number(packet["fromSample"]); var retired = audio.Retired; var known = audio.Endpoints; bool same = publisher == prior;
        if (!Regex.IsMatch(publisher, @"\A[a-f0-9]{32}\z") || retired.Contains(publisher) || sequence < 1 || samples < sequence || sequence <= long.MaxValue / 1600 && samples > sequence * 1600 || oldest < 1 || oldest > sequence || sequence - oldest >= 64 || oldestSample < 0 || oldestSample >= samples || samples - oldestSample > 32000 || samples - oldestSample < sequence - oldest + 1 || packet["cursor"]?.ToString() != publisher + ":" + sequence.ToString(CultureInfo.InvariantCulture) || packet["format"]?.ToString() != "pcm16le" || packet["rate"]?.GetValue<int>() != 16000 || packet["channels"]?.GetValue<int>() != 1) throw new InvalidDataException("Audio identity/format/retention differs");
        if (same) { long previous = audio.Sequence, previousSamples = audio.Samples; if (sequence < previous || samples < previousSamples || oldest < audio.Oldest || oldestSample < audio.OldestSample || sequence == previous && (samples != previousSamples || oldest != audio.Oldest || oldestSample != audio.OldestSample) || sequence > previous && (samples - previousSamples < sequence - previous || (sequence - previous <= long.MaxValue / 1600 && samples - previousSamples > (sequence - previous) * 1600))) throw new InvalidDataException("Audio counters regressed or jumped"); }
        bool reset = packet["reset"]?.GetValue<bool>() ?? throw new InvalidDataException("Audio reset marker required"); string reason = packet["reason"]?.GetValue<string>() ?? throw new InvalidDataException("Audio reset reason required"); if (requestedRuntime == publisher && requestedSequence > sequence) throw new InvalidDataException("Future audio cursor"); bool expectedReset = cursor.Length == 0 || requestedRuntime != publisher || requestedSequence < oldest - 1; string expectedReason = cursor.Length == 0 ? "baseline" : requestedRuntime != publisher ? "publisher" : requestedSequence < oldest - 1 ? "gap" : ""; var chunks = packet["chunks"] as JsonArray ?? throw new InvalidDataException("Audio chunk list required"); if (reset != expectedReset || reason != expectedReason || chunks.Count > 64 || reset && (chunks.Count != 0 || from != samples) || !reset && (sequence - requestedSequence != chunks.Count || !same || !known.TryGetValue(requestedSequence, out long expectedFrom) || expectedFrom != from)) throw new InvalidDataException("Audio baseline/cursor differs");
        var safeChunks = new JsonArray(); var endpoints = same ? new Dictionary<long, long>(known) : new Dictionary<long, long>(); long nextSequence = requestedSequence, end = from; int transferred = 0;
        foreach (var entry in chunks) { var chunk = entry as JsonObject ?? throw new InvalidDataException("Audio chunk object"); long number = Number(chunk["sequence"]), start = Number(chunk["start"]); int count = chunk["samples"]?.GetValue<int>() ?? 0; string sha = chunk["sha256"]?.GetValue<string>() ?? "", encoded = chunk["pcm"]?.GetValue<string>() ?? ""; if (nextSequence == long.MaxValue || number != ++nextSequence || start != end || count is < 1 or > 1600 || encoded.Length > 4267 || !Regex.IsMatch(encoded, @"\A[A-Za-z0-9_-]+\z") || !Regex.IsMatch(sha, @"\A[a-f0-9]{64}\z")) throw new InvalidDataException("Audio chunk identity/shape"); string padded = encoded.Replace('-', '+').Replace('_', '/'); padded += new string('=', (4 - padded.Length % 4) % 4); byte[] pcm = Convert.FromBase64String(padded); if (pcm.Length != count * 2 || Convert.ToBase64String(pcm).TrimEnd('=').Replace('+', '-').Replace('/', '_') != encoded || Convert.ToHexString(SHA256.HashData(pcm)).ToLowerInvariant() != sha) throw new InvalidDataException("Audio PCM/hash differs"); end = checked(end + count); transferred += count; if (transferred > 32000) throw new InvalidDataException("Audio transfer sample budget"); var safe = new JsonObject(); foreach (string field in new[] { "sequence", "start", "samples", "sha256", "pcm" }) safe[field] = chunk[field]!.DeepClone(); if (chunk["replace"]?.GetValue<bool>() == true) safe["replace"] = true;
            safeChunks.Add(safe); endpoints[number] = end; }
        if (!reset && (end != samples || nextSequence != sequence)) throw new InvalidDataException("Audio sample range differs"); cancel.ThrowIfCancellationRequested();
        // Never relay arbitrary metadata or let a retired clip annotate a new one.
        JsonObject? captions=null;
        if(packet["captions"] is {} meta){
            long origin=Number(meta["origin"]);
            int frames=meta["frames"]?.GetValue<int>()??0;
            if(frames is <1 or >262122||meta["lines"] is not JsonArray lines||lines.Count<1||lines.ToJsonString().Length>32768||
                safeChunks.Count==0||origin>=samples)throw new InvalidDataException("Caption timeline");
            var replacement=safeChunks.LastOrDefault(c=>c!["replace"]!=null);
            if(replacement==null?origin>=from:origin!=Number(replacement["start"]))throw new InvalidDataException("Caption origin");
            var safeLines=new JsonArray();
            foreach(var line in lines){
                int first=line?["start"]?.GetValue<int>()??-1,last=line?["end"]?.GetValue<int>()??0;
                string? track=line?["track"]?.GetValue<string>(),text=line?["text"]?.GetValue<string>();
                if(track is not ("standard" or "closed")||first<0||last<=first||last>frames||text is not {Length:>0 and <=1024})
                    throw new InvalidDataException("Caption line");
                safeLines.Add(new JsonObject{["track"]=track,["text"]=text,["start"]=first,["end"]=last});
            }
            captions=new JsonObject{["frames"]=frames,["lines"]=safeLines,["origin"]=meta["origin"]!.DeepClone()};
        }
        if (prior.Length > 0 && !same) { if (retired.Count >= 16) throw new InvalidDataException("Audio publisher replacement budget"); retired.Add(prior); }
        endpoints[sequence] = samples; long cutoff = sequence > 128 ? sequence - 128 : 0; foreach (long n in System.Linq.Enumerable.ToArray(endpoints.Keys)) if (n < cutoff) endpoints.Remove(n); audio.Publisher = publisher; audio.Sequence = sequence; audio.Samples = samples; audio.Oldest = oldest; audio.OldestSample = oldestSample; audio.Endpoints = endpoints;
        var result = new JsonObject { ["chunks"] = safeChunks }; if(captions!=null)result["captions"]=captions; foreach (string field in new[] { "available", "runtime", "sequence", "samples", "oldest", "oldestSample", "cursor", "format", "rate", "channels", "reset", "reason", "fromSample" }) result[field] = packet[field]!.DeepClone(); return result;

    }
    JsonObject ValidateSurface(JsonObject frame, string cursor, CancellationToken cancel, ref long ioSpent, long firstStarted, byte[]? binary = null)
    {
        var state = surface;
        if (frame["available"]?.GetValue<bool>() != true) return Unavailable("no-frame");
        var (maxAxis, maxPixels) = SurfaceProfile(frame);
        bool multipart = frame["encoding"]?.ToString() == "base64url-parts-v1";
        string publisher = frame["runtime"]?.GetValue<string>() ?? "", revision = frame["revision"]?.GetValue<string>() ?? "", identity = frame["cursor"]?.GetValue<string>() ?? "", sha = frame["sha256"]?.GetValue<string>() ?? ""; int width = frame["width"]?.GetValue<int>() ?? 0, height = frame["height"]?.GetValue<int>() ?? 0; long number = long.Parse(revision, CultureInfo.InvariantCulture); bool same = frame["unchanged"]?.GetValue<bool>() ?? throw new InvalidDataException("Surface change marker required"); string prior = state.Publisher; var retired = state.Retired;

        if (!Regex.IsMatch(publisher, @"\A[a-f0-9]{32}\z") || number <= 0 || number.ToString(CultureInfo.InvariantCulture) != revision || identity != publisher + ":" + revision || frame["format"]?.ToString() != "rgba8" || !multipart && frame["encoding"]?.ToString() != (binary is null ? "base64url" : "rgba8-binary-v1") || width < 1 || width > maxAxis || height < 1 || height > maxAxis || (long)width * height > maxPixels || !Regex.IsMatch(sha, "^[a-f0-9]{64}$") || retired.Contains(publisher) || publisher == prior && number < state.Revision) throw new InvalidDataException("Surface identity/order/shape differs");
        byte[]? pixels = null;
        if (same)
        {
            if (multipart || cursor != identity || publisher != prior || number != state.Revision || sha != state.Hash || width != state.Width || height != state.Height || frame["pixels"] is not null)
                throw new InvalidDataException("Unobserved unchanged surface");
        }
        else
        {
            int total = checked(width * height * 4);
            if (multipart)
            {
                int parts = frame["parts"]?.GetValue<int>() ?? 0;
                if (maxAxis <= 640 || total <= 1048576 || parts != (total + PartBytes - 1) / PartBytes || parts > 45 || frame["part"]?.GetValue<int>() != 0)
                    throw new InvalidDataException("Native multipart manifest differs");
                // Existing native profile0–3 use a shared wall deadline.
                // For 4K/custom only, the complete first observation is
                // charged, then the remaining native pipe I/O is accumulated.
                ioSpent = Stopwatch.GetTimestamp() - firstStarted;
                var expected = PartMetadata(frame); pixels = new byte[total]; var scratch = new char[1048576];
                for (int part = 0; part < parts; part++)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (part > 0 && maxAxis < 4096) ioSpent = Stopwatch.GetTimestamp() - firstStarted;
                    var piece = part == 0 ? frame : ReadOutput("surface", "part:" + identity + ":" + part.ToString(CultureInfo.InvariantCulture), cancel, ref ioSpent);
                    if (piece["part"]?.GetValue<int>() != part || !JsonNode.DeepEquals(PartMetadata(piece), expected))
                        throw new InvalidDataException("Mixed native surface parts");
                    int offset = part * PartBytes;
                    DecodePixels(piece["pixels"]?.GetValue<string>() ?? "", pixels.AsSpan(offset, Math.Min(PartBytes, total - offset)), scratch);
                }
            }
            else
            {
                if (binary == null && total > 1048576) throw new InvalidDataException("Multipart surface required");
                if (binary != null)
                {
                    if (binary.Length != total) throw new InvalidDataException("Raw surface byte count");
                    pixels = binary;
                }
                else
                {
                    pixels = new byte[total];
                    DecodePixels(frame["pixels"]?.GetValue<string>() ?? "", pixels);
                }
            }
            if (Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant() != sha ||
                publisher == prior && number == state.Revision && (sha != state.Hash || width != state.Width || height != state.Height))
                throw new InvalidDataException("Surface pixels/hash differs");
        }
        JsonObject? resize = null;
        if (frame["resize"] is not null) { resize = frame["resize"]!.AsObject(); int sequence = resize["sequence"]?.GetValue<int>() ?? -1, ack = resize["ack"]?.GetValue<int>() ?? -1, rw = resize["width"]?.GetValue<int>() ?? -1, rh = resize["height"]?.GetValue<int>() ?? -1; string command = resize["command"]?.GetValue<string>() ?? throw new InvalidDataException("Size command identity required"); if (sequence is < 0 or > 64 || ack < 0 || ack > sequence || sequence - ack > 1 || rw < 1 || rw > maxAxis || rh < 1 || rh > maxAxis || (long)rw * rh > maxPixels || resize["min"]?.GetValue<int>() != 240 || resize["max"]?.GetValue<int>() != maxAxis || maxAxis != 512 && resize["maxPixels"]?.GetValue<int>() != maxPixels || resize["maxPixels"] is not null && resize["maxPixels"]!.GetValue<int>() != maxPixels || rw > resize["max"]!.GetValue<int>() || rh > resize["max"]!.GetValue<int>() || width > resize["max"]!.GetValue<int>() || height > resize["max"]!.GetValue<int>() || (sequence == 0 ? command != "" : !Regex.IsMatch(command, @"\A[a-f0-9]{32}\z")) || sequence > 0 && (rw < 240 || rh < 240) || ack == sequence && (width != rw || height != rh)) throw new InvalidDataException("Size receipt shape/actual pixels differ"); if (publisher == prior && state.Resize is JsonObject previous) { int ps = previous["sequence"]!.GetValue<int>(), pa = previous["ack"]!.GetValue<int>(); if (resize["max"]!.GetValue<int>() != previous["max"]!.GetValue<int>() || resize["maxPixels"]?.ToString() != previous["maxPixels"]?.ToString() || sequence < ps || ack < pa || sequence == ps && (command != previous["command"]!.ToString() || rw != previous["width"]!.GetValue<int>() || rh != previous["height"]!.GetValue<int>())) throw new InvalidDataException("Stale size receipt"); } var safe = new JsonObject(); foreach (string field in new[] { "sequence", "ack", "command", "width", "height", "min", "max" }) safe[field] = resize[field]!.DeepClone(); if (resize["maxPixels"] is not null) safe["maxPixels"] = resize["maxPixels"]!.DeepClone(); resize = safe; }
        else if (publisher == prior && state.Resize is not null) throw new InvalidDataException("Size capability disappeared");
        JsonObject? rate = null; var previousRate = publisher == prior ? state.Rate : null;
        if (frame["renderRate"] is not null)
        {
            var value = frame["renderRate"]!.AsObject(); string observation = value["observation"]?.GetValue<string>() ?? throw new InvalidDataException("Rate observation required"), count = value["frames"]?.GetValue<string>() ?? throw new InvalidDataException("Rate count required"); long ordinal = long.Parse(observation, CultureInfo.InvariantCulture), frames = long.Parse(count, CultureInfo.InvariantCulture); bool ready = value["ready"]?.GetValue<bool>() ?? throw new InvalidDataException("Rate readiness required"); int window = value["windowMs"]?.GetValue<int>() ?? throw new InvalidDataException("Rate window required");
            if (value["basis"]?.GetValue<string>() != "software-present-v1" || ordinal <= 0 || ordinal.ToString(CultureInfo.InvariantCulture) != observation || frames < 0 || frames > number || frames.ToString(CultureInfo.InvariantCulture) != count || (ready ? window is < 900 or > 999 : window != 0 || frames != 0)) throw new InvalidDataException("Software rate shape/count/window differs");
            rate = new() { ["basis"] = "software-present-v1", ["observation"] = observation, ["ready"] = ready, ["frames"] = count, ["windowMs"] = window };
            if (previousRate is not null && (ordinal < long.Parse(previousRate["observation"]!.GetValue<string>(), CultureInfo.InvariantCulture) || previousRate["ready"]!.GetValue<bool>() && !ready || observation == previousRate["observation"]!.GetValue<string>() && rate.ToJsonString() != previousRate.ToJsonString())) throw new InvalidDataException("Stale software rate observation");
        }
        else if (previousRate is not null) throw new InvalidDataException("Software rate capability disappeared");
        JsonObject? bounds = null;
        if (frame["bounds"] is not null)
        {
            var value = frame["bounds"]!.AsObject(); if (value["space"]?.GetValue<string>() != "rgba8-pixels-v1") throw new InvalidDataException("Pixel bounds space required"); var rectangles = value["rectangles"]?.AsArray() ?? throw new InvalidDataException("Pixel rectangles required"); if (rectangles.Count > (frame["inputLayout"] is null ? 64 : 1024) || rectangles.Count % 4 != 0) throw new InvalidDataException("Bounds count budget"); var safe = new JsonArray();
            for (int i = 0; i < rectangles.Count; i += 4) { int x = rectangles[i]?.GetValue<int>() ?? -1, y = rectangles[i + 1]?.GetValue<int>() ?? -1, w = rectangles[i + 2]?.GetValue<int>() ?? 0, h = rectangles[i + 3]?.GetValue<int>() ?? 0; if (x < 0 || y < 0 || w < 1 || h < 1 || (long)x + w > width || (long)y + h > height) throw new InvalidDataException("Bounds exceed actual pixels"); safe.Add(x); safe.Add(y); safe.Add(w); safe.Add(h); }
            bounds = new() { ["space"] = "rgba8-pixels-v1", ["rectangles"] = safe };
        }
        if (publisher == prior && number == state.Revision && bounds?.ToJsonString() != state.Bounds?.ToJsonString()) throw new InvalidDataException("Bounds changed without a new frame");

        cancel.ThrowIfCancellationRequested();
        if (prior.Length > 0 && prior != publisher) { if (retired.Count >= 16) throw new InvalidDataException("Surface owner replacement budget"); retired.Add(prior); }
        string layout = frame["inputLayout"]?.GetValue<string>() ?? "";
        if (layout != "" && !Regex.IsMatch(layout, @"\A[a-f0-9]{64}\z") ||
            publisher == prior && number == state.Revision && layout != state.Layout)
            throw new InvalidDataException("Invalid input layout identity");
        if (layout == "" || layout != state.Layout || publisher != prior || width != state.Width || height != state.Height ||
            resize?["sequence"]?.ToString() != state.Resize?["sequence"]?.ToString())
            state.RecentPaint.Clear();
        else if (state.Hash != sha)
        {
            if (state.RecentPaint.Count == 16) state.RecentPaint.Dequeue();
            state.RecentPaint.Enqueue(state.Hash);
        }
        state.Layout = layout;
        state.ResizeUnobserved = false; state.Publisher = publisher; state.Revision = number; state.Hash = sha; state.Width = width; state.Height = height; state.Resize = resize?.DeepClone().AsObject(); state.Rate = rate?.DeepClone().AsObject(); state.Bounds = bounds?.DeepClone().AsObject();
        var result = new JsonObject();
        if (layout != "") result["inputLayout"] = layout;
        if (bounds is not null) result["bounds"] = bounds.DeepClone(); if (rate is not null) result["renderRate"] = rate.DeepClone(); if (resize is not null) result["resize"] = resize.DeepClone();
        foreach (string field in new[] { "available", "runtime", "revision", "cursor", "format", "encoding", "width", "height", "sha256", "unchanged", "pixels" }) if (frame[field] is not null && (!multipart || field != "pixels")) result[field] = frame[field]!.DeepClone();
        if (multipart && pixels is not null)
        {
            var transfer = new SurfaceTransfer(Guid.NewGuid().ToString("N"), result, pixels, Stopwatch.GetTimestamp());
            surface.Transfer = transfer;
            return TransferPart(transfer, 0);
        }
        return result;
    }
}
