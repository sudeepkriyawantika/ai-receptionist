namespace Receptionist.Ai.CallLog;

// Backfill port: find calls still carrying an ESTIMATED telephony cost and replace it with the
// ACTUAL price once Twilio has rated the call (rating is asynchronous, seconds-to-minutes later).
public interface ITelephonyCostBackfillStore
{
    // Call ids whose telephony cost is still "Estimated" and whose EndedUtc is in [notBefore, notAfter].
    // The window's lower bound stops us retrying ancient rows forever; the upper bound gives Twilio
    // time to rate the call before the first attempt.
    Task<IReadOnlyList<string>> ListEstimatedAsync(
        DateTimeOffset notBefore, DateTimeOffset notAfter, int limit, CancellationToken ct);

    // Overwrite the telephony cost with the actual price and mark the row "Actual".
    Task MarkActualAsync(string callId, decimal telephonyCostUsd, CancellationToken ct);
}
