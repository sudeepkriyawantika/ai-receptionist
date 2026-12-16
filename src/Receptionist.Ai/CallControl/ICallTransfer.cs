namespace Receptionist.Ai.CallControl;

// Did we hand the caller off? Reason explains the "couldn't" case (not configured / failed).
public readonly record struct TransferResult(bool Initiated, string? Reason);

// Hand the LIVE call to a human. A TRANSPORT capability (like IAudioInput / ITextToSpeech),
// NOT a brain capability — the model decides WHEN; the transport performs the redirect.
// Pre-scoped to one target: composition bakes in the tenant's human line, so the MODEL NEVER
// supplies a number (same discipline as a pre-scoped calendar provider).
public interface ICallTransfer
{
    Task<TransferResult> TransferAsync(CancellationToken ct);
}

// Transfer-to-nowhere default — the ICallTransfer analogue of FakeCalendarProvider. Used when a
// tenant has no human line, or in any context without a real call.
public sealed class NoOpCallTransfer : ICallTransfer
{
    public Task<TransferResult> TransferAsync(CancellationToken ct) =>
        Task.FromResult(new TransferResult(false, "not_configured"));
}