namespace Receptionist.Ai.CallLog;

// Meter readings + rate card -> the three cost components. Pure (no I/O), so it unit-tests
// trivially AND the dashboard can RE-rate historical calls from their stored raw readings
// if a rate was ever wrong.
public readonly record struct CallCost(decimal LlmUsd, decimal TelephonyUsd, decimal SpeechUsd)
{
    public decimal TotalUsd => LlmUsd + TelephonyUsd + SpeechUsd;
}

public static class CallCostCalculator
{
    public static CallCost Compute(
        int inputTokens, int outputTokens, int ttsCharacters, double durationSeconds, CostRates rates)
    {
        // LLM: priced per 1,000 tokens, split input/output. decimal throughout.
        var llm = (decimal)inputTokens  / 1000m * rates.LlmInputPer1kTokens
                + (decimal)outputTokens / 1000m * rates.LlmOutputPer1kTokens;

        // Telephony: per minute, estimated from the call's wall-clock duration.
        var minutes = (decimal)(durationSeconds / 60.0);
        var telephony = minutes * rates.TelephonyPerMinute;

        // Speech: STT estimated from duration (we don't meter recognized audio-seconds exactly);
        //         TTS metered exactly from characters we actually synthesized.
        var speech = minutes * rates.SttPerMinute
                   + (decimal)ttsCharacters / 1000m * rates.TtsPer1kChars;

        return new CallCost(llm, telephony, speech);
    }
}
