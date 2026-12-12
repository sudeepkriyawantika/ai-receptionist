using NAudio.Wave;
using Receptionist.Abstractions;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Receptionist.Ai.Voice.Local;

// Captures the default microphone directly in the phone format (8 kHz / 16-bit / mono)
// and re-chunks the driver's ragged buffers into EXACT 20 ms / 320-byte frames.
public sealed class MicAudioInput : IAudioInput
{
    public AudioFormat Format => AudioFormat.Telephony;

    private readonly WaveIn _waveIn;

    private readonly byte[] _frameBuf;   // exactly BytesPerFrame (320)
    private int _frameFill;

    private readonly Channel<ReadOnlyMemory<byte>> _frames =
        Channel.CreateBounded<ReadOnlyMemory<byte>>(
            new BoundedChannelOptions(50) { FullMode = BoundedChannelFullMode.DropOldest });
    //  Bounded + DropOldest: if the consumer stalls, drop STALE audio rather than grow latency.

    private int _disposed;

    public MicAudioInput()
    {
        _frameBuf = new byte[Format.BytesPerFrame];

        // Capture DIRECTLY in the phone format — no resampler in our code. winmm resamples
        // at the OS edge if the device's native rate differs; 8 kHz / 16-bit / mono is a
        // standard WAVE format, so drivers accept it almost universally.
        _waveIn = new WaveIn
        {
            WaveFormat = new WaveFormat(Format.SampleRate, Format.BitsPerSample, Format.Channels),
            BufferMilliseconds = 50,
        };
        _waveIn.DataAvailable += OnDataAvailable;
        _waveIn.StartRecording();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
        => Accumulate(e.Buffer.AsSpan(0, e.BytesRecorded));

    // Ragged bytes in, exact 320-byte frames out.
    private void Accumulate(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            int need = _frameBuf.Length - _frameFill;
            int take = Math.Min(need, data.Length);
            data[..take].CopyTo(_frameBuf.AsSpan(_frameFill));
            _frameFill += take;
            data = data[take..];

            if (_frameFill == _frameBuf.Length)
            {
                _frames.Writer.TryWrite(_frameBuf.AsSpan().ToArray()); // consumer gets its own copy
                _frameFill = 0;
            }
        }
    }

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadFramesAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var frame in _frames.Reader.ReadAllAsync(ct))
            yield return frame;
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return ValueTask.CompletedTask;

        _waveIn.DataAvailable -= OnDataAvailable;
        _waveIn.StopRecording();
        _waveIn.Dispose();
        _frames.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}