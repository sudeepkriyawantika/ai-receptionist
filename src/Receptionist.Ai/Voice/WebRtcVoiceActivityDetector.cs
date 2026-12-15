using Receptionist.Abstractions;
using WebRtcVadSharp;                 // WebRtcVad, OperatingMode, SampleRate, FrameLength
// TODO 0: add the using for wherever IVoiceActivityDetector + AudioFormat live
//         (same namespace EnergyVoiceActivityDetector imports them from).

namespace Receptionist.Ai.Voice;

/// <summary>
/// Google's WebRTC VAD (GMM-based). The RIGHT rung above the energy detector for THIS pipeline:
/// 8 kHz-native (telephony-grade), 20 ms frame == our exact 160-sample / 320-byte Telephony frame,
/// one frame in → one bool out. Contrast Silero: 16 kHz-strength neural model with carried hidden
/// state, forced down a flaky 8 kHz path. Match the tool to the LOCKED format.
/// </summary>
public sealed class WebRtcVoiceActivityDetector : IVoiceActivityDetector, IDisposable
{
    private readonly WebRtcVad _vad;

    // HasSpeech() wants a byte[]; our interface hands a ReadOnlySpan<byte>. One reusable 320-byte
    // buffer bridges them without allocating on a 50-frames-per-second hot path.
    private readonly byte[] _scratch = new byte[AudioFormat.Telephony.BytesPerFrame]; // 320

    public WebRtcVoiceActivityDetector(int aggressiveness = 2)
    {
        var operatingMode = OperatingMode.Aggressive;
        switch (aggressiveness)
        {
            case 0:
                operatingMode = OperatingMode.HighQuality;
                break;
            case 1:
                operatingMode = OperatingMode.LowBitrate;
                break;
            case 2:
                operatingMode = OperatingMode.Aggressive;
                break;
            case 3:
                operatingMode = OperatingMode.VeryAggressive;
                break;
            default:
                operatingMode = OperatingMode.Aggressive;
                break;
        }

        _vad = new WebRtcVad();
        _vad.SampleRate = SampleRate.Is8kHz;
        _vad.FrameLength = FrameLength.Is20ms;
        _vad.OperatingMode = operatingMode;

        Console.WriteLine($"[vad] WebRtc mode={_vad.OperatingMode} 8kHz/20ms");
    }

    public bool IsSpeech(ReadOnlySpan<byte> frame)
    {
        // TODO 3: contract guard — this VAD accepts exactly ONE frame size. If
        //         frame.Length != _scratch.Length, throw ArgumentException. Fail loud: the pump
        //         guarantees 320-byte frames (MicAudioInput re-chunks to exact frames), so a
        //         mismatch is a wiring bug, and the native call rejects it anyway. (On the audio
        //         thread a throw faults the pump — which now logs "[stt-pump] FATAL" — and that's
        //         the correct outcome for a contract violation, not something to swallow.)
        if (frame.Length != _scratch.Length) throw new ArgumentException();
        //
        // TODO 4: frame.CopyTo(_scratch);                  // span → the byte[] the native call needs
        frame.CopyTo(_scratch);
        //
        // TODO 5: return _vad.HasSpeech(_scratch);         // uses the SampleRate/FrameLength from ctor
        return _vad.HasSpeech(_scratch);
    }

    // TODO 6: free the native handle — _vad.Dispose(). This is NEW vs EnergyVoiceActivityDetector:
    //         energy had nothing to release, WebRtc wraps an UNMANAGED allocation, so the class is
    //         IDisposable and disposal is load-bearing (leak the handle otherwise).
    public void Dispose() => _vad.Dispose();
}