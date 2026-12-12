using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Receptionist.Abstractions;
using System.Runtime.InteropServices;

namespace Receptionist.Ai.Voice;

// The neural rung of the VAD ladder: a small Silero RNN scoring P(speech) per window.
// Rejects loud NON-speech (typing, door, music) that fooled the RMS detector, and gives
// cleaner turn boundaries. (It does NOT reject the agent's own TTS — that's speech too.)
public sealed class SileroVoiceActivityDetector : IVoiceActivityDetector, IDisposable
{
    private readonly InferenceSession _session;
    private readonly int _sampleRate;      // 8000 for us
    private readonly int _windowSamples;   // 256 @ 8k, 512 @ 16k (Silero v5 is STRICT)
    private readonly float _threshold;     // ~0.5
    private const float InputGain = 10f;
    private readonly List<float> _buffer = new();      // samples awaiting a full window
    private float[] _state = new float[2 * 1 * 128];   // the LSTM state, threaded across calls
    private bool _lastDecision;                        // held between inferences

    public SileroVoiceActivityDetector(string modelPath, AudioFormat format, float threshold = 0.5f)
    {
        // TODO 0: _session = new InferenceSession(modelPath). Then ONCE, log _session.InputMetadata
        //         and OutputMetadata (names + shapes) and CONFIRM they match what RunModel assumes
        //         ("input","state","sr" -> "output","stateN"). Trust the model you downloaded,
        //         not my recalled names — Silero's IO has changed across versions.
        _session = new InferenceSession(modelPath);

        // TODO 1: _sampleRate = format.SampleRate;
        //         _windowSamples = _sampleRate == 8000 ? 256 : _sampleRate == 16000 ? 512
        //                          : throw new ArgumentException("Silero supports 8k/16k only");
        //         _threshold = threshold;
        _sampleRate = format.SampleRate;
        _windowSamples = _sampleRate == 8000 ? 256 : _sampleRate == 16000 ? 512 : throw new ArgumentException("Silero supports 8k/16k only");
        _threshold = threshold;
    }

    public bool IsSpeech(ReadOnlySpan<byte> frame)
    {
        // TODO 2: decode 16-bit LE PCM -> float in [-1,1] and append to _buffer:
        //         for (int i=0;i<frame.Length-1;i+=2){ short s=(short)(frame[i]|frame[i+1]<<8);
        //                                               _buffer.Add(s / 32768f); }
        //         (160-sample frame != 256-sample window — that's why we buffer and slide.)
        //for (int i = 0; i < frame.Length - 1; i += 2)
        //{
        //    short s = (short)(frame[i] | frame[i + 1] << 8);
        //    _buffer.Add(s / 32768f);
        //}

        for (int i = 0; i < frame.Length - 1; i += 2)
        {
            short s = (short)(frame[i] | frame[i + 1] << 8);
            _buffer.Add(Math.Clamp(s / 32768f * InputGain, -1f, 1f));
        }

        while (_buffer.Count >= _windowSamples)
        {
            var window = CollectionsMarshal.AsSpan(_buffer)[.._windowSamples];
            float p = RunModel(window);
            //Console.WriteLine($"[vad] p={p:F3}");          // TEMP: remove after diagnosing

            float peak = 0f;
            for (int k = 0; k < window.Length; k++) peak = Math.Max(peak, Math.Abs(window[k]));
            Console.WriteLine($"[vad] p={p:F3} peak={peak:F3}");
            _lastDecision = p >= _threshold;
            _buffer.RemoveRange(0, _windowSamples);
        }

        // TODO 3: while (_buffer.Count >= _windowSamples):
        //            var window = CollectionsMarshal.AsSpan(_buffer)[.._windowSamples]; // or _buffer.GetRange
        //            _lastDecision = RunModel(window) >= _threshold;
        //            _buffer.RemoveRange(0, _windowSamples);
        //         (No full window this frame -> _lastDecision simply holds. The 32 ms VAD cadence
        //          decouples from the 20 ms frame cadence; TurnTaker's hysteresis runs on top.)


        //while (_buffer.Count >= _windowSamples)
        //{
        //    var window = CollectionsMarshal.AsSpan(_buffer)[.._windowSamples];
        //    _lastDecision = RunModel(window) >= _threshold;
        //    _buffer.RemoveRange(0, _windowSamples);
        //}

        return _lastDecision;   // TODO 4: (this line is the return)
    }

    private float RunModel(ReadOnlySpan<float> window)
    {
        // TODO 5: build the three inputs (names per TODO 0):
        //   input: DenseTensor<float>(window.ToArray(),          new[]{1, _windowSamples})
        //   state: DenseTensor<float>(_state,                    new[]{2, 1, 128})
        //   sr   : DenseTensor<long> (new long[]{_sampleRate},   new[]{1})
        //   -> var inputs = new List<NamedOnnxValue>{ NamedOnnxValue.CreateFromTensor("input", ...), ... };
        var input = new DenseTensor<float>(window.ToArray(), new[] { 1, _windowSamples });
        var state = new DenseTensor<float>(_state, new[] { 2, 1, 128 });
        var sr = new DenseTensor<long>(new long[] { _sampleRate }, Array.Empty<int>());
        var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor("input", input), 
            NamedOnnxValue.CreateFromTensor("state", state), NamedOnnxValue.CreateFromTensor("sr", sr) };

        // TODO 6: using var results = _session.Run(inputs);
        //   prob   = results.First(r => r.Name == "output").AsTensor<float>()[0];
        //   copy results.First(r => r.Name == "stateN").AsTensor<float>() back into _state
        //     (CRUCIAL — this is how the RNN carries context to the next window).
        using var results = _session.Run(inputs);
        var prob = results.First(r => r.Name == "output").AsTensor<float>()[0];
        _state = results.First(r => r.Name == "stateN").AsTensor<float>().ToArray();
        return prob;
        //return 0f;
    }

    public void Reset()
    {
        // TODO 8: Array.Clear(_state); _buffer.Clear(); _lastDecision = false;
        //         Clears the RNN memory at a stream boundary. For one continuous call you can
        //         leave it running; call this from STT when a new call/stream starts.
        Array.Clear(_state);
        _buffer.Clear();
        _lastDecision = false;
    }

    public void Dispose() => _session.Dispose();
}