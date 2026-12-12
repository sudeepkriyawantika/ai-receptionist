using Receptionist.Abstractions;

namespace Receptionist.Ai.Voice;

// The floor of the VAD ladder: speech/silence by raw loudness (RMS). Cheap, no model.
// Its weakness IS the lesson — it can't tell speech from our own TTS echo or a door slam.
// WebRTC/Silero replace only the IsSpeech body later; nothing above it changes.
public sealed class EnergyVoiceActivityDetector : IVoiceActivityDetector
{
    private readonly double _thresholdRms;

    // ~500 is a reasonable start on the 16-bit scale (-32768..32767). Tune against your mic:
    // print rms per frame while silent vs talking and put the threshold in the gap.
    public EnergyVoiceActivityDetector(double thresholdRms = 500.0)
        => _thresholdRms = thresholdRms;

    public bool IsSpeech(ReadOnlySpan<byte> frame)
    {
        var sampleCount = frame.Length / 2;
        double sumOfSquares = 0;
        for (int i = 0; i < frame.Length - 1; i += 2)
        {
            short sample = (short)(frame[i] | (frame[i + 1] << 8));
            sumOfSquares += sample * sample;
        }
        if (sampleCount == 0) return false;
        double rms = Math.Sqrt(sumOfSquares / sampleCount);
        return rms >= _thresholdRms;
    }
}