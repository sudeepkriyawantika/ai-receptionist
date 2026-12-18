using Receptionist.Abstractions;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Receptionist.Telephony;

// ONE duplex object for ONE call: Twilio's single WebSocket carries the caller's audio IN and our
// audio OUT, both as JSON media messages keyed by a streamSid. A phone line is one bidirectional
// channel (unlike a separate mic + speaker), so this implements BOTH IAudioInput and IAudioOutput.
public sealed class TwilioMediaStream : IAudioInput, IAudioOutput
{
    public AudioFormat Format => AudioFormat.Telephony;   // we present/consume PCM16 8k; wire is µ-law 8k

    private readonly WebSocket _ws;

    // Decoded inbound PCM frames for ReadFramesAsync — same bounded/drop-oldest idea as MicAudioInput.
    private readonly Channel<ReadOnlyMemory<byte>> _inbound =
        Channel.CreateBounded<ReadOnlyMemory<byte>>(
            new BoundedChannelOptions(50) { FullMode = BoundedChannelFullMode.DropOldest });

    private string? _streamSid;                 // from the "start" event; REQUIRED on every outbound msg
    private string? _callSid;
    private string? _from;
    private string? _dialed;
    public string? From => _from;
    public string? Dialed => _dialed;
    private readonly byte[] _frameBuf = new byte[AudioFormat.Telephony.BytesPerFrame];  // 320
    private int _frameFill;

    private readonly SemaphoreSlim _sendLock = new(1, 1);   // one writer on the socket at a time
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _receiveLoop;
    private int _disposed;

    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task StartedAsync => _started.Task;
    public string? CallSid => _callSid;

    public TwilioMediaStream(WebSocket ws)
    {
        _ws = ws;
        _receiveLoop = ReceiveLoopAsync(_cts.Token);   // TODO 1: drain the socket in the background
    }

    // ---- INPUT side ----
    public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadFramesAsync(
        [EnumeratorCancellation] CancellationToken ct = default)                // TODO 2
    {
        await foreach (var frame in _inbound.Reader.ReadAllAsync(ct))
            yield return frame;
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[8 * 1024];
        var sb = new StringBuilder();
        try
        {
            while (_ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                // TODO 3: read ONE whole WS message — it can arrive across several ReceiveAsync calls,
                //         so accumulate until EndOfMessage, then UTF8-decode.
                sb.Clear();
                WebSocketReceiveResult result;
                do
                {
                    result = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                    if (result.MessageType == WebSocketMessageType.Close) return;   // caller hung up
                    sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                }
                while (!result.EndOfMessage);

                HandleMessage(sb.ToString());                                       // TODO 4
            }
        }
        catch (OperationCanceledException) { /* disposed */ }
        catch (WebSocketException) { /* socket torn down */ }
        catch (Exception ex) { Console.Error.WriteLine($"[ws] receive FATAL: {ex}"); }
        finally { _inbound.Writer.TryComplete(); }                                  // ALWAYS, or readers hang
    }

    private void HandleMessage(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        switch (root.GetProperty("event").GetString())
        {
            case "start":
                var start = root.GetProperty("start");
                _streamSid = start.GetProperty("streamSid").GetString();
                _callSid = start.GetProperty("callSid").GetString();
                if (start.TryGetProperty("customParameters", out var cp))
                {
                    if (cp.TryGetProperty("from", out var fromEl)) _from = fromEl.GetString();
                    if (cp.TryGetProperty("dialed", out var dialedEl)) _dialed = dialedEl.GetString();
                }
                _started.TrySetResult();
                Console.WriteLine($"[ws] start sid={_streamSid} dialed={_dialed}");
                break;
            case "media":
                string payload = root.GetProperty("media").GetProperty("payload").GetString()!;
                Accumulate(MuLawCodec.Decode(Convert.FromBase64String(payload)));
                break;
            case "stop":
                Console.WriteLine("[ws] stop");
                _inbound.Writer.TryComplete();
                break;
            default:
                Console.WriteLine($"[ws] {root.GetProperty("event").GetString()}");  // connected, mark, dtmf
                break;
        }
    }

    // ragged decoded PCM in -> exact 320-byte frames out (same pattern as MicAudioInput.Accumulate)
    private void Accumulate(ReadOnlySpan<byte> pcm)                                  // TODO 5
    {
        while (!pcm.IsEmpty)
        {
            int take = Math.Min(_frameBuf.Length - _frameFill, pcm.Length);
            pcm[..take].CopyTo(_frameBuf.AsSpan(_frameFill));
            _frameFill += take;
            pcm = pcm[take..];
            if (_frameFill == _frameBuf.Length)
            {
                _inbound.Writer.TryWrite(_frameBuf.AsSpan().ToArray());  // reader gets its own copy
                _frameFill = 0;
            }
        }
    }

    // ---- OUTPUT side ----
    public async ValueTask WriteFrameAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default)
    {
        string? sid = _streamSid;
        if (sid is null) return;                                   // "start" not seen yet -> can't address
        string b64 = Convert.ToBase64String(MuLawCodec.Encode(frame.Span));
        string json = JsonSerializer.Serialize(
            new { @event = "media", streamSid = sid, media = new { payload = b64 } });
        await SendTextAsync(json, ct);
    }

    public void Clear()
    {
        string? sid = _streamSid;
        if (sid is null) return;
        string json = JsonSerializer.Serialize(new { @event = "clear", streamSid = sid });
        _ = SendTextAsync(json, _cts.Token);                       // fire-and-forget barge-in
    }

    public Task DrainAsync(CancellationToken ct = default) => Task.CompletedTask;    // TODO 8 (see note)

    private async Task SendTextAsync(string json, CancellationToken ct)             // TODO 9
    {
        if (_ws.State != WebSocketState.Open) return;
        try
        {
            await _sendLock.WaitAsync(ct);
            try
            {
                if (_ws.State != WebSocketState.Open) return;
                await _ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct);
            }
            finally { _sendLock.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
    }

    public async ValueTask DisposeAsync()                                           // TODO 10
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _cts.Cancel();
        try { await _receiveLoop; } catch { }                       // unwinds on the cancel above
        try
        {
            if (_ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        }
        catch { /* best effort */ }
        _cts.Dispose();
        _sendLock.Dispose();
    }
}