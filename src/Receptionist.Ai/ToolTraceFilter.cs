using Microsoft.SemanticKernel;

namespace Receptionist.Ai;

public sealed class ToolTraceFilter : IFunctionInvocationFilter
{
    private readonly Action<string> _trace;
    public ToolTraceFilter(Action<string> trace) => _trace = trace;

    public async Task OnFunctionInvocationAsync(
        FunctionInvocationContext context,
        Func<FunctionInvocationContext, Task> next)
    {
        var args = string.Join(", ", context.Arguments.Select(kv => $"{kv.Key}={kv.Value}"));
        _trace($"   [tool -> {context.Function.Name}({args})]");
        await next(context);
        _trace($"   [tool <- {context.Result}]");
    }
}