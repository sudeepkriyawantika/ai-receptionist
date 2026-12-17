using System.Text.Json;

namespace Receptionist.Ai.CallLog;

// Per-call accumulator. Lives in AsyncLocal (see AmbientToolRecorder), so each concurrent
// call owns one — which is exactly why agent.Recorder (a shared List) can't be reused here.
public sealed class CallRecord
{
    public bool Booked { get; private set; }
    public string? ConfirmationId { get; private set; }
    public bool Transferred { get; private set; }
    public bool AnyToolFired { get; private set; }

    // Called by the filter AFTER the tool ran, with the tool name + its JSON result string.
    public bool MessageTaken { get; private set; }   // add alongside the other flags

    public void Observe(string toolName, string? resultJson)
    {
        AnyToolFired = true;

        // Only these three tools carry an outcome — gate on NAME before parsing, so we never
        // JsonDocument.Parse an unrelated (possibly non-JSON) tool result.
        if (toolName is not ("book_appointment" or "transfer_to_human" or "take_message")) return;
        if (string.IsNullOrEmpty(resultJson)) return;

        JsonElement root;
        try { using var doc = JsonDocument.Parse(resultJson); root = doc.RootElement.Clone(); }
        catch (JsonException) { return; }   // malformed result never breaks the call

        switch (toolName)
        {
            case "book_appointment" when root.TryGetProperty("confirmationId", out var cid):
                Booked = true; ConfirmationId = cid.GetString();   // GetString, not GetRawText
                break;
            case "transfer_to_human" when root.TryGetProperty("transferred", out var t) && t.GetBoolean():
                Transferred = true;
                break;
            case "take_message" when root.TryGetProperty("success", out var s) && s.GetBoolean():
                MessageTaken = true;
                break;
        }
    }

    // Tool-only outcome. Floor is Handled; the /media bracket (step 3) downgrades to
    // Abandoned when the call saw zero caller turns (turn count lives in the loop, not here).
    public CallOutcome DeriveOutcome()
    {
        if (Booked) return CallOutcome.Booked;
        if (Transferred) return CallOutcome.Transferred;
        if (MessageTaken) return CallOutcome.MessageTaken;
        return CallOutcome.Handled;
    }
}