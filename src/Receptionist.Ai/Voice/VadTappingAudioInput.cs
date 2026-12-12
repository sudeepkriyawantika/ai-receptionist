using Receptionist.Abstractions;
using System.Runtime.CompilerServices;

namespace Receptionist.Ai.Voice;

// A DECORATOR over any IAudioInput: it runs VAD + turn-taking on every frame as the frame
// passes through on its way to STT, then yields the frame onward UNCHANGED. STT never learns
// the tap exists. Works on a mic today and a Twilio stream tomorrow — it wraps either one.
public sealed class VadTappingAudioInput : IAudioInput
{
    private readonly IAudioInput _inner;              // the real source we wrap (mic / phone)
    private readonly IVoiceActivityDetector _vad;
    private readonly TurnTaker _turnTaker;

    // Fires the instant sustained speech begins (startFrames reached). The barge-in onset.
    // (SpeechEnded is ignored in 4b — Azure still endpoints; we reclaim that in 4c.)
    public event Action? SpeechStarted;

    public VadTappingAudioInput(IAudioInput inner, IVoiceActivityDetector vad, TurnTaker turnTaker)
    {
        _inner = inner;
        _vad = vad;
        _turnTaker = turnTaker;
    }

    public AudioFormat Format => _inner.Format;   // pass the format straight through

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadFramesAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (ReadOnlyMemory<byte> frame in _inner.ReadFramesAsync(ct))
        {
            TurnEvent evt = _turnTaker.Observe(_vad.IsSpeech(frame.Span));
            if (evt == TurnEvent.SpeechStarted) SpeechStarted?.Invoke();
            
            yield return frame;
        }
    }

    // Decorator owns the inner's lifetime — dispose what we wrapped.
    public ValueTask DisposeAsync() => _inner.DisposeAsync();
}