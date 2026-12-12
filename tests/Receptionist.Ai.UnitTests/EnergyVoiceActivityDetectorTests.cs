using Receptionist.Abstractions;
using Receptionist.Ai.Voice;

namespace Receptionist.Ai.UnitTests;

public class EnergyVoiceActivityDetectorTests
{
    // Build one 320-byte frame (160 samples) where EVERY sample == value, written little-endian.
    // Why this helper matters: for a CONSTANT signal, rms == |value| exactly.
    //   mean of squares = value^2  ->  sqrt = |value|.
    // So a frame of value V tests the threshold at exactly V — no arithmetic guesswork.
    private static byte[] Frame(short value)
    {
        var buf = new byte[AudioFormat.Telephony.BytesPerFrame];   // 320
        for (int i = 0; i < buf.Length; i += 2)
        {
            buf[i] = (byte)(value & 0xFF);          // low byte first (little-endian)
            buf[i + 1] = (byte)((value >> 8) & 0xFF); // high byte
        }
        return buf;
    }

    [Fact]  // T5: pure silence is never speech.
    public void Silence_IsNotSpeech()
    {
        var vad = new EnergyVoiceActivityDetector(thresholdRms: 500);
        Assert.False(vad.IsSpeech(Frame(0)));
    }

    [Fact]  // T6: a loud, steady tone well above threshold is speech.
    public void LoudTone_IsSpeech()
    {
        var vad = new EnergyVoiceActivityDetector(thresholdRms: 500);
        Assert.True(vad.IsSpeech(Frame(8000)));
    }

    [Theory]  // The threshold boundary — rms == value for a constant frame, so these are exact.
    [InlineData(499, false)]  // just under -> silence
    [InlineData(500, true)]   // exactly at -> speech (IsSpeech uses >=)
    [InlineData(501, true)]   // just over  -> speech
    public void ThresholdBoundary_IsExact(short value, bool expected)
    {
        var vad = new EnergyVoiceActivityDetector(thresholdRms: 500);
        Assert.Equal(expected, vad.IsSpeech(Frame(value)));
    }

    [Fact]  // Negative samples must count the same as positive — proves the (short) cast and
            // the squaring both handle sign. A -600 swing is just as loud as +600.
    public void NegativeAmplitude_CountsAsEnergy()
    {
        var vad = new EnergyVoiceActivityDetector(thresholdRms: 500);
        Assert.True(vad.IsSpeech(Frame(-600)));
    }

    [Fact]  // A short/empty frame must not divide by zero — returns false, not NaN/throw.
    public void EmptyFrame_IsNotSpeech()
    {
        var vad = new EnergyVoiceActivityDetector(thresholdRms: 500);
        Assert.False(vad.IsSpeech(ReadOnlySpan<byte>.Empty));
    }
}