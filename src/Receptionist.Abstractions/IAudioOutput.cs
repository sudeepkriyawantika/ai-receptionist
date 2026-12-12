namespace Receptionist.Abstractions;

// A continuous sink for PCM frames: a speaker today, a phone call tomorrow.
public interface IAudioOutput : IAsyncDisposable
{
    AudioFormat Format { get; }

    // Enqueue one frame. Returns fast — does NOT wait for it to be heard.
    ValueTask WriteFrameAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default);

    // Barge-in: drop everything queued-but-not-yet-played, immediately.
    // Local => clear the playback buffer. Twilio => send a "clear" message.
    void Clear();

    // Completes when everything written SO FAR has actually finished playing.
    // This replaces today's "SpeakAsync returns when playback finishes."
    Task DrainAsync(CancellationToken ct = default);
}