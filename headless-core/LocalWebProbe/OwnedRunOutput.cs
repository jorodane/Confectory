using System.Buffers.Binary;
using System.Globalization;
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
        public string Publisher = "", Hash = "";
        public long Revision;
        public int Width, Height;
        public readonly HashSet<string> Retired = new(StringComparer.Ordinal);
        public JsonObject? Resize, Rate, Bounds;
    }
    readonly AudioObservation audio = new();
    readonly SurfaceObservation surface = new();
    static JsonObject Unavailable(string reason) => new() { ["available"] = false, ["reason"] = reason };
    public JsonObject Output(string operation, string epoch, string cursor, CancellationToken cancel)
    {
        if (operation is not ("surface" or "audio") || cursor.Length > 52 ||
            cursor.Length > 0 && !Regex.IsMatch(cursor, @"\A[a-f0-9]{32}:(0|[1-9][0-9]{0,18})\z")) return Unavailable("invalid-cursor");
        if (!Monitor.TryEnter(gate)) return Unavailable("busy");
        try
        {
            if (disposed || !attached || cancel.IsCancellationRequested || runtime == "" || epoch != runtime || reason != "") return Unavailable("frame-owner-unavailable");
            var packet = ReadOutput(operation, cursor, cancel);
            cancel.ThrowIfCancellationRequested();
            return operation == "audio" ? ValidateAudio(packet, cursor, cancel) : ValidateSurface(packet, cursor, cancel);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or JsonException or InvalidOperationException or ArgumentException or FormatException or OverflowException)
        { return Unavailable(operation + "-unavailable"); }
        finally { Monitor.Exit(gate); }
    }
    JsonObject ReadOutput(string operation, string cursor, CancellationToken cancel)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel); deadline.CancelAfter(300);
        using var connect = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token); connect.CancelAfter(25);
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        client.ConnectAsync(connect.Token).GetAwaiter().GetResult();
        string nonce = Guid.NewGuid().ToString("N");
        var request = new JsonObject { ["version"] = 1, ["handle"] = handle, ["secret"] = secret, ["runtime"] = runtime, ["request"] = nonce, ["sequence"] = 0, ["operation"] = operation, ["cursor"] = cursor };
        byte[] header = new byte[4], bytes = Encoding.UTF8.GetBytes(request.ToJsonString()); BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        client.WriteAsync(header, deadline.Token).AsTask().GetAwaiter().GetResult(); client.WriteAsync(bytes, deadline.Token).AsTask().GetAwaiter().GetResult(); client.FlushAsync(deadline.Token).GetAwaiter().GetResult();
        client.ReadExactlyAsync(header, deadline.Token).AsTask().GetAwaiter().GetResult(); int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length < 1 || length > (operation == "audio" ? 196608 : 1400000)) throw new InvalidDataException("Output packet budget");
        bytes = new byte[length]; client.ReadExactlyAsync(bytes, deadline.Token).AsTask().GetAwaiter().GetResult();
        var packet = JsonNode.Parse(new UTF8Encoding(false, true).GetString(bytes)) as JsonObject ?? throw new InvalidDataException("Output object required");
        if (packet["version"]?.GetValue<int>() != 1 || packet["handle"]?.ToString() != handle || packet["request"]?.ToString() != nonce || packet["frameRuntime"]?.ToString() != runtime)
            throw new InvalidDataException("Output owner envelope differs");
        return packet;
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
        foreach (var entry in chunks) { var chunk = entry as JsonObject ?? throw new InvalidDataException("Audio chunk object"); long number = Number(chunk["sequence"]), start = Number(chunk["start"]); int count = chunk["samples"]?.GetValue<int>() ?? 0; string sha = chunk["sha256"]?.GetValue<string>() ?? "", encoded = chunk["pcm"]?.GetValue<string>() ?? ""; if (nextSequence == long.MaxValue || number != ++nextSequence || start != end || count is < 1 or > 1600 || encoded.Length > 4267 || !Regex.IsMatch(encoded, @"\A[A-Za-z0-9_-]+\z") || !Regex.IsMatch(sha, @"\A[a-f0-9]{64}\z")) throw new InvalidDataException("Audio chunk identity/shape"); string padded = encoded.Replace('-', '+').Replace('_', '/'); padded += new string('=', (4 - padded.Length % 4) % 4); byte[] pcm = Convert.FromBase64String(padded); if (pcm.Length != count * 2 || Convert.ToBase64String(pcm).TrimEnd('=').Replace('+', '-').Replace('/', '_') != encoded || Convert.ToHexString(SHA256.HashData(pcm)).ToLowerInvariant() != sha) throw new InvalidDataException("Audio PCM/hash differs"); end = checked(end + count); transferred += count; if (transferred > 32000) throw new InvalidDataException("Audio transfer sample budget"); var safe = new JsonObject(); foreach (string field in new[] { "sequence", "start", "samples", "sha256", "pcm" }) safe[field] = chunk[field]!.DeepClone(); safeChunks.Add(safe); endpoints[number] = end; }
        if (!reset && (end != samples || nextSequence != sequence)) throw new InvalidDataException("Audio sample range differs"); cancel.ThrowIfCancellationRequested();
        if (prior.Length > 0 && !same) { if (retired.Count >= 16) throw new InvalidDataException("Audio publisher replacement budget"); retired.Add(prior); }
        endpoints[sequence] = samples; long cutoff = sequence > 128 ? sequence - 128 : 0; foreach (long n in System.Linq.Enumerable.ToArray(endpoints.Keys)) if (n < cutoff) endpoints.Remove(n); audio.Publisher = publisher; audio.Sequence = sequence; audio.Samples = samples; audio.Oldest = oldest; audio.OldestSample = oldestSample; audio.Endpoints = endpoints;
        var result = new JsonObject { ["chunks"] = safeChunks }; foreach (string field in new[] { "available", "runtime", "sequence", "samples", "oldest", "oldestSample", "cursor", "format", "rate", "channels", "reset", "reason", "fromSample" }) result[field] = packet[field]!.DeepClone(); return result;

    }
    JsonObject ValidateSurface(JsonObject frame, string cursor, CancellationToken cancel)
    {
        var state = surface;
        const int maxAxis = 640, maxPixels = 262144;
        if (frame["encoding"]?.ToString() == "base64url-parts-v1" || frame["resize"]?["max"]?.GetValue<int>() > 640)
            return Unavailable("large-surface-profile-not-supported");
        if (frame["available"]?.GetValue<bool>() != true) return Unavailable("no-frame");
        string publisher = frame["runtime"]?.GetValue<string>() ?? "", revision = frame["revision"]?.GetValue<string>() ?? "", identity = frame["cursor"]?.GetValue<string>() ?? "", sha = frame["sha256"]?.GetValue<string>() ?? ""; int width = frame["width"]?.GetValue<int>() ?? 0, height = frame["height"]?.GetValue<int>() ?? 0; long number = long.Parse(revision, CultureInfo.InvariantCulture); bool same = frame["unchanged"]?.GetValue<bool>() ?? throw new InvalidDataException("Surface change marker required"); string prior = state.Publisher; var retired = state.Retired;

        if (!Regex.IsMatch(publisher, @"\A[a-f0-9]{32}\z") || number <= 0 || number.ToString(CultureInfo.InvariantCulture) != revision || identity != publisher + ":" + revision || frame["format"]?.ToString() != "rgba8" || frame["encoding"]?.ToString() != "base64url" || width < 1 || width > maxAxis || height < 1 || height > maxAxis || (long)width * height > maxPixels || !Regex.IsMatch(sha, "^[a-f0-9]{64}$") || retired.Contains(publisher) || publisher == prior && number < state.Revision) throw new InvalidDataException("Surface identity/order/shape differs");
        if (same) { if (cursor != identity || publisher != prior || number != state.Revision || sha != state.Hash || width != state.Width || height != state.Height || frame["pixels"] is not null) throw new InvalidDataException("Unobserved unchanged surface"); }
        else
        {
            string encoded = frame["pixels"]?.GetValue<string>() ?? ""; if (encoded.Length > 1398102) throw new InvalidDataException("Surface pixels budget"); string padded = encoded.Replace('-', '+').Replace('_', '/'); padded += new string('=', (4 - padded.Length % 4) % 4); byte[] pixels = Convert.FromBase64String(padded); if (pixels.Length != width * height * 4 || Convert.ToBase64String(pixels).TrimEnd('=').Replace('+', '-').Replace('/', '_') != encoded || Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant() != sha || publisher == prior && number == state.Revision && (sha != state.Hash || width != state.Width || height != state.Height)) throw new InvalidDataException("Surface pixels/hash differs");
        }
        JsonObject? resize = null;
        if (frame["resize"] is not null) { resize = frame["resize"]!.AsObject(); int sequence = resize["sequence"]?.GetValue<int>() ?? -1, ack = resize["ack"]?.GetValue<int>() ?? -1, rw = resize["width"]?.GetValue<int>() ?? -1, rh = resize["height"]?.GetValue<int>() ?? -1; string command = resize["command"]?.GetValue<string>() ?? throw new InvalidDataException("Size command identity required"); if (sequence is < 0 or > 64 || ack < 0 || ack > sequence || sequence - ack > 1 || rw < 1 || rw > maxAxis || rh < 1 || rh > maxAxis || (long)rw * rh > maxPixels || resize["min"]?.GetValue<int>() != 240 || resize["max"]?.GetValue<int>() is not (512 or 640) || resize["max"]!.GetValue<int>() == 640 && resize["maxPixels"]?.GetValue<int>() != 262144 || resize["maxPixels"] is not null && resize["maxPixels"]!.GetValue<int>() != maxPixels || rw > resize["max"]!.GetValue<int>() || rh > resize["max"]!.GetValue<int>() || width > resize["max"]!.GetValue<int>() || height > resize["max"]!.GetValue<int>() || (sequence == 0 ? command != "" : !Regex.IsMatch(command, @"\A[a-f0-9]{32}\z")) || sequence > 0 && (rw < 240 || rh < 240) || ack == sequence && (width != rw || height != rh)) throw new InvalidDataException("Size receipt shape/actual pixels differ"); if (publisher == prior && state.Resize is JsonObject previous) { int ps = previous["sequence"]!.GetValue<int>(), pa = previous["ack"]!.GetValue<int>(); if (resize["max"]!.GetValue<int>() != previous["max"]!.GetValue<int>() || resize["maxPixels"]?.ToString() != previous["maxPixels"]?.ToString() || sequence < ps || ack < pa || sequence == ps && (command != previous["command"]!.ToString() || rw != previous["width"]!.GetValue<int>() || rh != previous["height"]!.GetValue<int>())) throw new InvalidDataException("Stale size receipt"); } var safe = new JsonObject(); foreach (string field in new[] { "sequence", "ack", "command", "width", "height", "min", "max" }) safe[field] = resize[field]!.DeepClone(); if (resize["maxPixels"] is not null) safe["maxPixels"] = resize["maxPixels"]!.DeepClone(); resize = safe; }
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
            var value = frame["bounds"]!.AsObject(); if (value["space"]?.GetValue<string>() != "rgba8-pixels-v1") throw new InvalidDataException("Pixel bounds space required"); var rectangles = value["rectangles"]?.AsArray() ?? throw new InvalidDataException("Pixel rectangles required"); if (rectangles.Count > 64 || rectangles.Count % 4 != 0) throw new InvalidDataException("Bounds count budget"); var safe = new JsonArray();
            for (int i = 0; i < rectangles.Count; i += 4) { int x = rectangles[i]?.GetValue<int>() ?? -1, y = rectangles[i + 1]?.GetValue<int>() ?? -1, w = rectangles[i + 2]?.GetValue<int>() ?? 0, h = rectangles[i + 3]?.GetValue<int>() ?? 0; if (x < 0 || y < 0 || w < 1 || h < 1 || (long)x + w > width || (long)y + h > height) throw new InvalidDataException("Bounds exceed actual pixels"); safe.Add(x); safe.Add(y); safe.Add(w); safe.Add(h); }
            bounds = new() { ["space"] = "rgba8-pixels-v1", ["rectangles"] = safe };
        }
        if (publisher == prior && number == state.Revision && bounds?.ToJsonString() != state.Bounds?.ToJsonString()) throw new InvalidDataException("Bounds changed without a new frame");

        cancel.ThrowIfCancellationRequested();
        if (prior.Length > 0 && prior != publisher) { if (retired.Count >= 16) throw new InvalidDataException("Surface owner replacement budget"); retired.Add(prior); }
        state.Publisher = publisher; state.Revision = number; state.Hash = sha; state.Width = width; state.Height = height; state.Resize = resize?.DeepClone().AsObject(); state.Rate = rate?.DeepClone().AsObject(); state.Bounds = bounds?.DeepClone().AsObject();
        var result = new JsonObject();
        if (bounds is not null) result["bounds"] = bounds.DeepClone(); if (rate is not null) result["renderRate"] = rate.DeepClone(); if (resize is not null) result["resize"] = resize.DeepClone();
        foreach (string field in new[] { "available", "runtime", "revision", "cursor", "format", "encoding", "width", "height", "sha256", "unchanged", "pixels" }) if (frame[field] is not null) result[field] = frame[field]!.DeepClone();
        return result;
    }
}
