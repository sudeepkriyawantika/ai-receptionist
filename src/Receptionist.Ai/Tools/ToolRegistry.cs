using static Receptionist.Abstractions.Utils;

namespace Receptionist.Ai.Tools;

// One tool = what the model sees (Definition) + what actually runs (InvokeAsync).
// InvokeAsync takes the model's raw JSON arguments and returns a JSON result string.
public sealed record AgentTool(
    LlmToolDefinition Definition,
    Func<string, CancellationToken, Task<string>> InvokeAsync);

// The set of tools available for a call.
public sealed class ToolRegistry
{
    private readonly Dictionary<string, AgentTool> _tools;

    public ToolRegistry(IEnumerable<AgentTool> tools)
    {
        // Build _tools from `tools`, keyed by Definition.Name.
        // Use StringComparer.OrdinalIgnoreCase so the model's casing can't break lookup.
        _tools = tools.ToDictionary(t => t.Definition.Name, StringComparer.OrdinalIgnoreCase);
    }

    // Return the "menu" — each tool's Definition as an IReadOnlyList<LlmToolDefinition>.
    public IReadOnlyList<LlmToolDefinition> Definitions => _tools.Values.Select(t => t.Definition).ToList();

    public async Task<string> InvokeAsync(string name, string argumentsJson, CancellationToken ct)
    {
        // Look up the tool by `name`.
        //   - If NOT found: return a STRUCTURED JSON error the model can recover from, e.g.
        //       {"error":"unknown_tool","message":"No tool named '<name>'."}
        //     (the model sometimes invents a tool name — don't throw, let it recover)
        //   - If found: await its InvokeAsync(argumentsJson, ct) and return the result.
        var tool = _tools.GetValueOrDefault(name);
        if (tool is null)
        {
            return $"{{\"error\":\"unknown_tool\",\"message\":\"No tool named '{name}'.\"}}";
        }

        return await tool.InvokeAsync(argumentsJson, ct);
    }
}