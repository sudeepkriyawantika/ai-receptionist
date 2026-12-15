using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using Microsoft.Extensions.Options;
using Receptionist.Abstractions;

namespace Receptionist.Ai.Voice;

// VAD-GATED recognition: OUR TurnTaker decides utterance boundaries; Azure only transcribes
// the clip we delimit. One recognizer per utterance; push.Close() forces the final.
//
// CRITICAL INVARIANT: the pump loop (PumpAsync) must NEVER block on recognizer lifecycle or
// network work, or the mic's bounded channel overflows and drops the caller's audio. So
// StartSegment/EndSegment are synchronous HANDOFFS; the slow Azure work runs off-thread in
// FinalizeAsync. _push/_recognizer/_finalText/_inSegment are written ONLY by the pump thread;
// background tasks and SDK callbacks touch only locals -> no locks needed.
public sealed class AzureSpeechToText : ISpeechToText, IAsyncDisposable
{
    // TODO A:
    private int _vadWin;        // frames in the current ~1s window
    private int _vadWinSpeech;  // of those, how many WebRTC called speech
    private long _vadSeq;        // monotonic frame index, for lining up events
    private const int PrerollFrames = 5;   // ~100 ms kept back so we don't clip the first phoneme

    private readonly SpeechConfig _speechConfig;
    private readonly IAudioInput _audio;
    private readonly IVoiceActivityDetector _vad;
    private readonly TurnTaker _turnTaker;

    // Per-segment, owned by the pump thread while a segment is open:
    private PushAudioInputStream? _push;
    private SpeechRecognizer? _recognizer;
    private TaskCompletionSource<string>? _finalText;
    private bool _inSegment;

    private Task? _pumpTask;
    private CancellationTokenSource? _pumpCts;
    private volatile Task _lastFinalize = Task.CompletedTask;   // awaited on shutdown

    private Action<string> _onPartial = _ => { };
    private Action<string> _onUtterance = _ => { };
    private Action _onSpeechStarted = () => { };

    public AzureSpeechToText(IOptions<AzureSpeechOptions> options, IAudioInput audio,
                             IVoiceActivityDetector vad, TurnTaker turnTaker)
    {
        AzureSpeechOptions cfg = options.Value;
        _speechConfig = SpeechConfig.FromSubscription(cfg.Key, cfg.Region);
        _speechConfig.SpeechRecognitionLanguage = "en-US";
        _audio = audio;
        _vad = vad;
        _turnTaker = turnTaker;
    }

    public Task StartContinuousAsync(Action<string> onPartialHypothesis, Action<string> onUtterance,
                                     Action onSpeechStarted, CancellationToken ct = default)
    {
        _onPartial = onPartialHypothesis;
        _onUtterance = onUtterance;
        _onSpeechStarted = onSpeechStarted;
        _pumpCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _pumpTask = PumpAsync(_pumpCts.Token);
        return Task.CompletedTask;
    }

    // The segmenting loop: read every frame, run VAD, open/feed/close segments on turn events.
    // Nothing in here awaits recognizer lifecycle — the mic MUST keep draining.
    private async Task PumpAsync(CancellationToken ct)
    {
        var preroll = new Queue<byte[]>();
        try
        {
            await foreach (ReadOnlyMemory<byte> frame in _audio.ReadFramesAsync(ct))
            {
                byte[] bytes = frame.ToArray();
                bool speech = _vad.IsSpeech(frame.Span);        // once per frame (was computed twice)
                TurnEvent evt = _turnTaker.Observe(speech);

                // Diagnostics — gated. Set VoiceTrace.Enabled = true to bring [vad]/[turn] back.
                _vadSeq++; _vadWin++; if (speech) _vadWinSpeech++;
                if (_vadWin >= 50)                              // 50 frames x 20ms = 1 second
                {
                    if (_inSegment || _vadWinSpeech > 0)        // skip the idle-silence 0/50 windows
                        VoiceTrace.Line($"[vad] {_vadWinSpeech}/50 speech  inSegment={_inSegment}");
                    _vadWin = 0; _vadWinSpeech = 0;
                }
                if (evt != TurnEvent.None)
                    VoiceTrace.Line($"[turn] {evt} @frame {_vadSeq}  inSegment={_inSegment}");

                if (evt == TurnEvent.SpeechStarted)
                {
                    StartSegment();                             // sync, non-blocking
                    foreach (var f in preroll) _push!.Write(f); // recover the clipped onset
                    preroll.Clear();
                    _onSpeechStarted();                         // barge-in notify to VoiceLoop
                }

                if (_inSegment)
                {
                    _push!.Write(bytes);                        // feed this utterance's audio
                }
                else
                {
                    preroll.Enqueue(bytes);                     // keep recent idle frames as onset padding
                    while (preroll.Count > PrerollFrames) preroll.Dequeue();
                }

                if (evt == TurnEvent.SpeechEnded)
                    EndSegment();                               // sync handoff, non-blocking
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            // The pump must never die in silence — an unobserved fault here made the whole call
            // go deaf with no error. Surface it instead of swallowing.
            Console.Error.WriteLine($"[stt-pump] FATAL: {ex}");
            throw;
        }
        finally { if (_inSegment) EndSegment(); }               // flush a turn cut short by hang-up
    }

    // Open a fresh recognizer+push for one utterance. SYNCHRONOUS: starting recognition is a
    // network round-trip, so we fire-and-forget it; writes to the push stream buffer until the
    // session attaches, so no onset is lost.
    private void StartSegment()
    {
        var fmt = AudioStreamFormat.GetWaveFormatPCM(
            (uint)_audio.Format.SampleRate, (byte)_audio.Format.BitsPerSample, (byte)_audio.Format.Channels);
        _push = AudioInputStream.CreatePushStream(fmt);
        _recognizer = new SpeechRecognizer(_speechConfig, AudioConfig.FromStreamInput(_push));

        // Disable Azure's own endpointer so OUR TurnTaker owns the turn boundary.
        _recognizer.Properties.SetProperty(PropertyId.Speech_SegmentationSilenceTimeoutMs, "5000");

        // Capture THIS segment's TCS in a local so a late event can't touch a reassigned field.
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _finalText = tcs;

        _recognizer.Recognizing += (s, e) => _onPartial(e.Result.Text);
        _recognizer.Recognized += (s, e) =>
            tcs.TrySetResult(e.Result.Reason == ResultReason.RecognizedSpeech ? e.Result.Text : "");

        _ = StartRecognizerAsync(_recognizer);   // fire-and-forget: do NOT block the pump
        _inSegment = true;
    }

    private static async Task StartRecognizerAsync(SpeechRecognizer recognizer)
    {
        try { await recognizer.StartContinuousRecognitionAsync(); }
        catch
        { /* start failed (auth/network): degrades to an empty final + the FinalizeAsync
                   timeout = "no utterance this turn". A real build logs it. */
        }
    }

    // Close the segment WITHOUT blocking the pump: snapshot the resources into locals, clear the
    // fields so the next SpeechStarted opens a clean segment, and finalize off-thread.
    private void EndSegment()
    {
        _inSegment = false;

        var push = _push!;
        var recognizer = _recognizer!;
        var tcs = _finalText!;
        _push = null;
        _recognizer = null;
        _finalText = null;

        _lastFinalize = FinalizeAsync(push, recognizer, tcs);   // fire-and-forget
    }

    // The slow part, off the pump thread: force the final, surface the utterance, tear down.
    private async Task FinalizeAsync(PushAudioInputStream push, SpeechRecognizer recognizer,
                                     TaskCompletionSource<string> tcs)
    {
        try
        {
            push.Close();                                        // end-of-clip -> Azure finalizes
            var done = await Task.WhenAny(tcs.Task, Task.Delay(3000));
            string text = done == tcs.Task ? tcs.Task.Result : "";
            await recognizer.StopContinuousRecognitionAsync();
            if (!string.IsNullOrWhiteSpace(text)) _onUtterance(text);
        }
        catch { /* a finalize failure must not take down the call; swallow (log in a real build). */ }
        finally
        {
            recognizer.Dispose();
            push.Dispose();
        }
    }

    public async Task StopContinuousAsync()
    {
        if (_pumpCts is null) return;   // idempotent
        _pumpCts.Cancel();
        if (_pumpTask is not null)
            try { await _pumpTask; } catch (OperationCanceledException) { }

        // The pump's finally handed any open segment to a finalizer; let it drain.
        try { await _lastFinalize; } catch { /* already swallowed inside FinalizeAsync */ }

        _pumpCts.Dispose();
        _pumpCts = null;

        // Fields are already null if a segment was open (EndSegment cleared them); null-safe anyway.
        _recognizer?.Dispose(); _recognizer = null;
        _push?.Dispose(); _push = null;
    }

    public Task<string?> RecognizeOnceAsync(CancellationToken ct = default)
        => throw new NotImplementedException("Streaming STT uses StartContinuousAsync.");

    public async ValueTask DisposeAsync()
    {
        await StopContinuousAsync();
    }
}