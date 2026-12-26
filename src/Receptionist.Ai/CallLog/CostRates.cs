namespace Receptionist.Ai.CallLog;

// Your vendor rate card, bound from the "CostRates" config section.
// decimal (not double) everywhere — money must not drift on sub-cent values.
// All-zero defaults mean a missing/partial section yields a visible $0 rather than a
// crash or a fabricated charge. BillingMarkup defaults to 1.0 (bill at cost).
public sealed class CostRates
{
    public decimal LlmInputPer1kTokens  { get; set; }
    public decimal LlmOutputPer1kTokens { get; set; }
    public decimal TtsPer1kChars        { get; set; }
    public decimal SttPerMinute         { get; set; }
    public decimal TelephonyPerMinute   { get; set; }
    public decimal BillingMarkup        { get; set; } = 1.0m;

    // Twilio actual-price backfill (telephony). When on, a background sweeper replaces the
    // duration-based estimate with Twilio's real per-call price once the call is rated.
    public bool UseTwilioActualPricing        { get; set; } = true;
    public int  TwilioBackfillIntervalSeconds { get; set; } = 120;
}
