using Microsoft.SemanticKernel;

namespace Receptionist.Ai.CallLog;

// The call-log twin of AmbientCallTransfer: ONE filter on the shared per-tenant kernel,
// per-call state via AsyncLocal so concurrent calls never interleave their tool invocations.
public sealed class AmbientToolRecorder : IFunctionInvocationFilter
{
    // Set by the host (/media) for the life of each call; null elsewhere (console, eval).
    public static readonly AsyncLocal<CallRecord?> Current = new();

    public async Task OnFunctionInvocationAsync(
        FunctionInvocationContext context, Func<FunctionInvocationContext, Task> next)
    {
        var record = Current.Value;          // capture BEFORE next — AsyncLocal is stable within this flow
        await next(context);                 // let the tool actually run
        if (record != null)
        {
            record.Observe(context.Function.Name, context.Result?.GetValue<string>());
        }
    }
}