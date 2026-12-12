namespace Receptionist.Abstractions;

// One decision per audio frame: does this 20 ms of PCM contain speech?
// Energy today, WebRTC/Silero tomorrow — the TurnTaker above it never changes.
// Assumes the pipeline's locked format: 16-bit little-endian mono PCM.
public interface IVoiceActivityDetector
{
    bool IsSpeech(ReadOnlySpan<byte> frame);
    void Reset() { }
}