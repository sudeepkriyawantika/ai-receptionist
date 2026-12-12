namespace Receptionist.Abstractions;

// Listen on the machine's default microphone and turn one spoken utterance into text.
public interface ISpeechToText
{
    // Returns the recognized text, or null on silence / no match / timeout.
    Task<string?> RecognizeOnceAsync(CancellationToken ct = default);
    Task StartContinuousAsync(Action<string> onPartialHypothesis, Action<string> onUtterance, Action onSpeechStarted, CancellationToken ct = default);
    Task StopContinuousAsync();
   
}