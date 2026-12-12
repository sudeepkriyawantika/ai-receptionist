using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using Microsoft.Extensions.Options;
using Receptionist.Abstractions;

namespace Receptionist.Ai.Voice;

// TTS synthesizes to raw PCM and feeds OUR sink (IAudioOutput). Azure never touches the speaker.
// Mirror of step 2: step 2 pushed audio INTO Azure; here Azure's audio comes OUT to us.
public sealed class AzureSpeechTextToSpeech : ITextToSpeech, IDisposable
{
    private readonly SpeechSynthesizer _synthesizer;
    private readonly IAudioOutput _output;     // the sink from the speaker side
    private readonly string _voiceName;

    public AzureSpeechTextToSpeech(IOptions<AzureSpeechOptions> options, IAudioOutput output)
    {
        AzureSpeechOptions cfg = options.Value;
        var speechConfig = SpeechConfig.FromSubscription(cfg.Key, cfg.Region);
        speechConfig.SpeechSynthesisVoiceName = cfg.VoiceName;
        _voiceName = cfg.VoiceName;

        // TODO 1: THE format gotcha — match Azure's output to the sink (8 kHz), or it plays ~3x fast:
        //         speechConfig.SetSpeechSynthesisOutputFormat(SpeechSynthesisOutputFormat.Raw8Khz16BitMonoPcm);
        speechConfig.SetSpeechSynthesisOutputFormat(SpeechSynthesisOutputFormat.Raw8Khz16BitMonoPcm);

        // TODO 2: null AudioConfig = "don't play anywhere" — hand us the bytes in the result instead:
        _synthesizer = new SpeechSynthesizer(speechConfig, null as AudioConfig);
        _output = output;
    }

    public async Task SpeakAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        using var reg = ct.Register(() => _output.Clear());

        // TODO A: remove the 120ms <break>. It was absorbing the DEFAULT-SPEAKER start-clip —
        //         a path you no longer use. Now we own the buffer and sentences concatenate
        //         sample-accurately, so a per-sentence lead-in just re-inserts the gap you're killing.

        string safe = System.Security.SecurityElement.Escape(text);
        string ssml =
            "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"en-US\">" +
            $"<voice name=\"{_voiceName}\">{safe}</voice></speak>";

        using var result = await _synthesizer.SpeakSsmlAsync(ssml);
        byte[] pcm = result.AudioData;

        int frame = _output.Format.BytesPerFrame;
        for (int i = 0; i < pcm.Length; i += frame)
            await _output.WriteFrameAsync(pcm.AsMemory(i, Math.Min(frame, pcm.Length - i)), ct);

        // TODO B: DELETE the old `await _output.DrainAsync(ct);` line. Enqueue and RETURN — that's
        //         the whole point; draining here is exactly what serialized synth against playback.
        ct.ThrowIfCancellationRequested();
    }

    // TODO C: completes when the sink has played everything queued so far. Register Clear() too, so a
    //         barge-in during this tail (when we're NOT inside SpeakAsync) still cuts the audio.
    public async Task FlushAsync(CancellationToken ct = default)
    {
        using var reg = ct.Register(() => _output.Clear());
        await _output.DrainAsync(ct);
    }

    public void Dispose() => _synthesizer?.Dispose();
}