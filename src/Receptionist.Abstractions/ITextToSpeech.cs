namespace Receptionist.Abstractions;

// Turn text into speech and play it on the machine's default speaker.
public interface ITextToSpeech
{
    // Completes when playback of the whole clip has finished.
    Task SpeakAsync(string text, CancellationToken ct = default);
    Task FlushAsync(CancellationToken ct = default);
}