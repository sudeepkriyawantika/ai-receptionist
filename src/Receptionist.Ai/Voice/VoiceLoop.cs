using Microsoft.SemanticKernel.ChatCompletion;
using Receptionist.Abstractions;
using Receptionist.Ai.CallLog;
using System.Threading.Channels;

namespace Receptionist.Ai.Voice;

// The spoken equivalent of the Console read/write loop in Program.cs.
public sealed class VoiceLoop
{
    private readonly ISpeechToText _stt;
    private readonly ITextToSpeech _tts;
    private readonly BargeInPolicy _bargeIn;

    public int CallerTurns { get; private set; }

    public VoiceLoop(ISpeechToText stt, ITextToSpeech tts, BargeInPolicy? bargeIn = null)
    {
        _stt = stt;
        _tts = tts;
        _bargeIn = bargeIn ?? new BargeInPolicy();
    }

    public async Task RunAsync(ReceptionistAgent agent, string greeting, CancellationToken ct = default)
    {
        var history = agent.NewConversation();

        // Final utterances from the always-on recognizer land here; the loop drains them.
        var utterances = Channel.CreateUnbounded<string>();

        // Cancels the CURRENT reply (TTS + LLM generation) when the caller barges in.
        CancellationTokenSource? replyCts = null;

        // Speak the greeting so the caller hears the agent "pick up":
        await _tts.SpeakAsync(greeting, ct);

        // VAD onset: the caller made a sound and the recognizer has opened a segment to
        // transcribe it. We deliberately do NOT interrupt here — at this instant there are no
        // words yet, so we cannot tell "stop, wait" from "mm-hmm". The interrupt decision is
        // made in OnPartial, once actual text exists. This is the whole fix: barge-in must be
        // judged on CONTENT, and content only exists at the partial, not at VAD onset.
        void OnSpeechStarted()
        {
            if (replyCts is not null)
                VoiceTrace.Line("[speech-start] listening (not interrupting yet)");
        }

        // First WORDS of an utterance — the only place the backchannel gate can work.
        void OnPartial(string partial)
        {
            // An interruption only matters WHILE a reply is playing. Idle speech is a normal
            // answer — let it flow through OnUtterance untouched (protects a short "yes").
            if (replyCts is null) return;

            // Gate on INTENT: cough / backchannel ("mm-hmm", "okay", "thank you") -> keep talking.
            if (!_bargeIn.ShouldInterrupt(partial)) return;

            // Real content while the agent is speaking -> cut the current reply.
            VoiceTrace.Line($"[barge-in] \"{partial}\"");
            replyCts.Cancel();
        }

        void OnUtterance(string text) => utterances.Writer.TryWrite(text);

        await _stt.StartContinuousAsync(OnPartial, OnUtterance, OnSpeechStarted, ct);

        try
        {
            await foreach (string caller in utterances.Reader.ReadAllAsync(ct))
            {
                if (string.IsNullOrWhiteSpace(caller)) continue;
                if (caller.Contains("goodbye", StringComparison.OrdinalIgnoreCase)
                 || caller.Contains("bye", StringComparison.OrdinalIgnoreCase)) break;

                //Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} Caller: {caller}");
                //history.AddUserMessage(caller);

                Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} Caller: {caller}");
                history.AddUserMessage(caller);
                CallerTurns++;

                replyCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                try
                {
                    await SpeakReplyAsync(agent, history, replyCts.Token);
                }
                catch (OperationCanceledException) when (replyCts.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    // Barge-in: OnPartial already logged the trigger and cancelled; the reply
                    // generation + playback unwind here. Nothing more to say.
                }
                finally { replyCts.Dispose(); replyCts = null; }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* hung up */ }
        finally
        {
            await _stt.StopContinuousAsync();
        }
    }

    // Generate and speak CONCURRENTLY: the brain keeps producing while audio plays.
    private async Task SpeakReplyAsync(ReceptionistAgent agent, ChatHistory history, CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<string>();   // buffers text (tiny)

        // PRODUCER: drain the brain as fast as sentences finish generating.
        async Task ProduceAsync()
        {
            try
            {
                await foreach (string sentence in agent.Engine.RunTurnStreamingAsync(history, ct))
                    await channel.Writer.WriteAsync(sentence, ct);
            }
            finally { channel.Writer.Complete(); }   // ALWAYS — or the consumer hangs
        }

        // CONSUMER: speak buffered sentences in order, at playback pace.
        async Task ConsumeAsync()
        {
            await foreach (string sentence in channel.Reader.ReadAllAsync(ct))
            {
                Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} Agent:  {sentence}");  // logs at SYNTH time, ahead of playback
                AmbientToolRecorder.Current.Value?.AddTtsCharacters(sentence.Length);  // meter only what we actually synthesize
                await _tts.SpeakAsync(sentence, ct);   // enqueue-only -> synthesizes the next one ahead
            }
            // The loop enqueues fast; wait for the tail to finish playing before the turn ends,
            // so the turn boundary (and the barge-in window) stays correct.
            await _tts.FlushAsync(ct);
        }

        await Task.WhenAll(ProduceAsync(), ConsumeAsync());
    }
}