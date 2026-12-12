namespace Receptionist.Ai.Voice;

// Console diagnostics for the voice pipeline (VAD / turn-taking / barge-in / tool calls).
// OFF by default so the console shows only the conversation. Flip Enabled to bring the whole
// trace back the next time something misbehaves — instrumentation you can switch off beats
// instrumentation you deleted and have to rebuild from scratch.
public static class VoiceTrace
{
    public static bool Enabled = false;

    public static void Line(string message)
    {
        if (Enabled) Console.WriteLine(message);
    }
}