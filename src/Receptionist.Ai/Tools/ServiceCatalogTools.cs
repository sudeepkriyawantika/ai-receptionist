using System.Text.Json;
using Receptionist.Abstractions;
using static Receptionist.Abstractions.Utils;

namespace Receptionist.Ai.Tools;

public static class ServiceCatalogTools
{
    public static AgentTool CreateListServices(TenantPromptContext tenant)
    {
        // Describe the tool to the model.
        //   - Name:        "list_services"
        //   - Description: when to call it (caller asks what services / help are available).
        //                  Remember: this text is how the model decides to pick this tool.
        //   - ParametersJsonSchema: an empty-object schema (no arguments):
        //       { "type": "object", "properties": {}, "additionalProperties": false }

        LlmToolDefinition definition = new LlmToolDefinition(
            Name: "list_services",
            Description: "Returns a list of services available to the caller. Call this when the caller asks what services or help are available.",
            ParametersJsonSchema: JsonSerializer.Serialize(new
            {
                type = "object",
                properties = new { },
                additionalProperties = false
            }));

        // The implementation. It CLOSES OVER `tenant`, so it's tenant-scoped without the
        // model ever seeing a tenant id.
        Task<string> Invoke(string argumentsJson, CancellationToken ct)
        {
            // Project tenant.Services into a small JSON-friendly shape
            //          (name, durationMinutes, price (= PriceInfo, may be null), description),
            //          serialize it with JsonSerializer.Serialize(...),
            //          and return it wrapped in Task.FromResult(...).
            var services = tenant.Services.Select(s => new
            {
                name = s.Name,
                durationMinutes = s.DurationMinutes,
                price = s.PriceInfo, // PriceInfo may be null
                description = s.Description
            });
            return Task.FromResult(JsonSerializer.Serialize(services));
        }

        return new AgentTool(definition, Invoke);
    }
}