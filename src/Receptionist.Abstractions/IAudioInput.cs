namespace Receptionist.Abstractions;

// A continuous source of fixed-size PCM frames: a mic today, a phone call tomorrow.
// The consumer never learns which — that's the point.
public interface IAudioInput : IAsyncDisposable
{
    AudioFormat Format { get; }

    // Yields one Format.BytesPerFrame frame at a time until stopped or the far end hangs up.
    IAsyncEnumerable<ReadOnlyMemory<byte>> ReadFramesAsync(CancellationToken ct = default);
}