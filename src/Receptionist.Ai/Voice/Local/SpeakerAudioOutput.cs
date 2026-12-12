using NAudio.Wave;
using Receptionist.Abstractions;

namespace Receptionist.Ai.Voice.Local;

// Plays PCM frames on the default speaker, directly in the phone format (8 kHz / 16-bit / mono).
public sealed class SpeakerAudioOutput : IAudioOutput
{
    public AudioFormat Format => AudioFormat.Telephony;

    private readonly WaveOut _waveOut;
    private readonly BufferedWaveProvider _buffered;
    private int _disposed;

    public SpeakerAudioOutput()
    {
        // NAudio 3.x: buffer duration is a CONSTRUCTOR arg — the BufferDuration property is read-only.
        _buffered = new BufferedWaveProvider(
            new WaveFormat(Format.SampleRate, Format.BitsPerSample, Format.Channels),
            TimeSpan.FromSeconds(5))
        {
            // ReadFully defaults true — correct for OUTPUT: a dry buffer reads as silence, so
            // WaveOut never treats an underrun as end-of-stream. (Input wanted ReadFully = false.)
            DiscardOnBufferOverflow = true,   // safety net; the backpressure below should prevent it
        };

        // NAudio 3.x: WaveOut is the modern thread-driven output (WaveOutEvent is the deprecated
        // alias). No DesiredLatency anymore — latency ≈ BufferMilliseconds * NumberOfBuffers.
        // Keep it small: Clear() can't un-play what the card already holds, so this is the floor
        // on how fast barge-in goes quiet. 50 * 2 ≈ 100 ms.
        _waveOut = new WaveOut
        {
            BufferMilliseconds = 50,
            NumberOfBuffers = 2,
        };
        _waveOut.Init(_buffered);
        _waveOut.Play();   // starts now, plays silence until the first frame arrives
    }

    public async ValueTask WriteFrameAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default)
    {
        while (_buffered.BufferedDuration > TimeSpan.FromSeconds(1))
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(20, ct);
        }
        ct.ThrowIfCancellationRequested();
        _buffered.AddSamples(frame.Span);   // 3.x has a Span overload — no ToArray() copy
    }

    public void Clear() => _buffered.ClearBuffer();   // barge-in: drop everything not yet played

    public async Task DrainAsync(CancellationToken ct = default)
    {
        while (_buffered.BufferedBytes > 0)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(20, ct);
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return ValueTask.CompletedTask;

        _waveOut.Stop();
        _waveOut.Dispose();
        return ValueTask.CompletedTask;
    }
}