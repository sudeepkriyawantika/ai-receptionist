namespace Receptionist.Ai.CallControl;

// A singleton-safe ICallTransfer that the SHARED per-tenant agent bakes in ONCE, but which
// resolves to THIS call's real transport at call time. The per-call transfer lives in an
// AsyncLocal, so each /media request's async flow sees its own value — two concurrent calls
// never collide. (Same pattern as ASP.NET's IHttpContextAccessor: a singleton exposing
// per-request state via AsyncLocal under the hood.) A plain field would be shared mutable
// state and would race between concurrent calls.
public sealed class AmbientCallTransfer : ICallTransfer
{
    // The current call's real transfer, set by the host (/media) for the life of the call.
    // AsyncLocal flows DOWNWARD into awaited calls, so the transfer tool deep inside RunAsync
    // reads whatever /media assigned just before it awaited the loop.
    public static readonly AsyncLocal<ICallTransfer?> Current = new();

    // Nothing set (non-call context, or tenant has no human line) -> behave as NoOp, so the
    // plugin tells the model "offer to take a message instead."
    public Task<TransferResult> TransferAsync(CancellationToken ct) =>
        (Current.Value ?? new NoOpCallTransfer()).TransferAsync(ct);
}