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
    public bool MessageTaken { get; private set; }
    public bool ReferralTaken { get; private set; }
    public bool ApplicationReceived { get; private set; }
    public bool CaregiverCalloutLogged { get; private set; }
    public bool ClientInquiryLogged { get; private set; }
    public bool ComplaintLogged { get; private set; }
    public bool TrainingBooked { get; private set; }
    public bool TrainingWaitlisted { get; private set; }
    public bool TrainingCancelled { get; private set; }
    public string? ReferenceId { get; private set; }
    public string? FlowType { get; private set; }

    // --- cost meters (per-call, accumulated across turns) ---
    public int InputTokens   { get; private set; }
    public int OutputTokens  { get; private set; }
    public int TtsCharacters { get; private set; }

    // Called once per model round-trip (SkConversationEngine.StreamSk). Turns are sequential
    // within a call and this record is AsyncLocal-scoped to the call, so no lock is needed.
    public void AddLlmUsage(int inputTokens, int outputTokens)
    {
        if (inputTokens > 0) InputTokens += inputTokens;
        if (outputTokens > 0) OutputTokens += outputTokens;
    }

    // Called as each sentence is actually sent to TTS (VoiceLoop), so barge-in-cancelled
    // sentences that never synthesize aren't billed.
    public void AddTtsCharacters(int chars)
    {
        if (chars > 0) TtsCharacters += chars;
    }

    public void Observe(string toolName, string? resultJson)
    {
        AnyToolFired = true;

        if (toolName is not (
            "book_appointment" or "transfer_to_human" or "take_message" or
            "submit_provider_referral" or "leave_patient_message" or "submit_job_application" or
            "log_caregiver_callout" or "submit_client_inquiry" or "log_complaint" or
            "book_training_seat" or "join_training_waitlist" or "cancel_training_booking" or
            "reschedule_training_booking"))
            return;

        if (string.IsNullOrEmpty(resultJson)) return;

        JsonElement root;
        try { using var doc = JsonDocument.Parse(resultJson); root = doc.RootElement.Clone(); }
        catch (JsonException) { return; }   // malformed result never breaks the call

        bool IsSuccess() => root.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
        string? RefId() => root.TryGetProperty("referenceId", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;

        switch (toolName)
        {
            case "book_appointment" when root.TryGetProperty("confirmationId", out var cid):
                Booked = true; ConfirmationId = cid.GetString(); FlowType = "Booking";
                break;
            case "transfer_to_human" when root.TryGetProperty("transferred", out var t) && t.GetBoolean():
                Transferred = true;
                break;
            case "take_message" when IsSuccess():
                MessageTaken = true; ReferenceId ??= RefId(); FlowType ??= "Message";
                break;
            case "leave_patient_message" when IsSuccess():
                MessageTaken = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "Message";
                break;
            case "submit_provider_referral" when IsSuccess():
                ReferralTaken = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "Referral";
                break;
            case "submit_job_application" when IsSuccess():
                ApplicationReceived = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "JobApplication";
                break;
            case "log_caregiver_callout" when IsSuccess():
                CaregiverCalloutLogged = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "Callout";
                break;
            case "submit_client_inquiry" when IsSuccess():
                ClientInquiryLogged = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "ClientInquiry";
                break;
            case "log_complaint" when IsSuccess():
                ComplaintLogged = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "Complaint";
                break;
            case "book_training_seat" or "reschedule_training_booking" when IsSuccess():
                var status = root.TryGetProperty("status", out var st) ? st.GetString() : null;
                if (string.Equals(status, "Waitlisted", StringComparison.OrdinalIgnoreCase))
                    TrainingWaitlisted = true;
                else
                    TrainingBooked = true;
                ReferenceId = RefId() ?? ReferenceId;
                FlowType = "Training";
                break;
            case "join_training_waitlist" when IsSuccess():
                TrainingWaitlisted = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "Training";
                break;
            case "cancel_training_booking" when IsSuccess():
                TrainingCancelled = true; ReferenceId = RefId() ?? ReferenceId; FlowType = "Training";
                break;
        }
    }

    // Tool-only outcome. Floor is Handled; the /media bracket downgrades to
    // Abandoned when the call saw zero caller turns.
    public CallOutcome DeriveOutcome()
    {
        if (Booked) return CallOutcome.Booked;
        if (TrainingBooked) return CallOutcome.TrainingBooked;
        if (ReferralTaken) return CallOutcome.ReferralTaken;
        if (ApplicationReceived) return CallOutcome.ApplicationReceived;
        if (CaregiverCalloutLogged) return CallOutcome.CaregiverCalloutLogged;
        if (ClientInquiryLogged) return CallOutcome.ClientInquiryLogged;
        if (ComplaintLogged) return CallOutcome.ComplaintLogged;
        if (TrainingWaitlisted) return CallOutcome.TrainingWaitlisted;
        if (TrainingCancelled) return CallOutcome.TrainingCancelled;
        if (Transferred) return CallOutcome.Transferred;
        if (MessageTaken) return CallOutcome.MessageTaken;
        return CallOutcome.Handled;
    }
}