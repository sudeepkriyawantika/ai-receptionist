using Microsoft.SemanticKernel;

namespace Receptionist.Ai;

// Same IFunctionInvocationFilter seam as ToolTraceFilter — but it RECORDS the name of
// every [KernelFunction] the model invokes, so an eval can assert on WHICH tool fired
// (the mechanism) rather than the wording of the answer.
public sealed class RecordingFilter : IFunctionInvocationFilter
{
    private readonly List<string> _invoked = new();
    public IReadOnlyList<string> Invoked => _invoked;
    public void Clear() => _invoked.Clear();

    public async Task OnFunctionInvocationAsync(
        FunctionInvocationContext context, Func<FunctionInvocationContext, Task> next)
    {
        // 1. record context.Function.Name BEFORE awaiting next — so a tool that
        //    throws still counts as "was invoked" (we're testing the model's CHOICE,
        //    not whether the tool succeeded).
        var functionName = context.Function.Name;
        _invoked.Add(functionName);
        // 2. await next(context) to let the invocation actually run.
        await next(context);
    }
}