using Receptionist.Abstractions;
using Scriban;
using System.Reflection;

namespace Receptionist.Ai;

public sealed class PromptBuilder : IPromptBuilder
{
    private readonly TimeProvider _timeProvider;
    private readonly Template _template;
    private string RESOURCE_NAME = "Receptionist.Ai.Prompts.receptionist.v1.md";

    public PromptBuilder(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;

        // TODO #1: Load the embedded resource "Receptionist.Ai.Prompts.receptionist.v1.md"
        // from Assembly.GetExecutingAssembly().GetManifestResourceStream(...)
        // and parse it ONCE here using Template.Parse(markdownText).
        // (Throw InvalidOperationException if missing or if _template.HasErrors!)

        var assembly = Assembly.GetExecutingAssembly();

        using var stream = assembly.GetManifestResourceStream(RESOURCE_NAME) ?? throw new InvalidOperationException($"Embedded resource '{RESOURCE_NAME}' not found.");
        using var reader = new StreamReader(stream);
        var parsedResource = Template.Parse(reader.ReadToEnd());

        if (parsedResource is null || parsedResource.HasErrors)
        {
            throw new InvalidOperationException(
                $"Failed to parse template: {string.Join(", ", parsedResource?.Messages ?? [])}");
        }
        _template = parsedResource;
    }

    public string BuildSystemPrompt(TenantPromptContext tenant)
    {
        // TODO #2: Convert _timeProvider.GetUtcNow() to the tenant's local timezone
        // using TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId) and
        // TimeZoneInfo.ConvertTime(..., tz). Format it cleanly, e.g. "dddd, MMMM d, yyyy h:mm tt".
        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var currentLocalTime = TimeZoneInfo.ConvertTime(_timeProvider.GetUtcNow(), tz);
        var formattedLocalTime = currentLocalTime.ToString("dddd, MMMM d, yyyy h:mm tt");

        // TODO #3: Call _template.Render(new { ... }) passing an anonymous object
        // whose properties match the template (BusinessName, AgentName, Location,
        // TimeZoneId, CurrentLocalTime, ToneInstructions, ServiceArea, Services,
        // ForbiddenTopics, PromptAdditions).
        var renderedPrompt = _template.Render(new
        {
            BusinessName = tenant.BusinessName,
            AgentName = tenant.AgentName,
            Location = tenant.Location,
            TimeZoneId = tenant.TimeZoneId,
            CurrentLocalTime = formattedLocalTime,
            ToneInstructions = tenant.ToneInstructions,
            ServiceArea = tenant.ServiceArea,
            BusinessHours = FormatBusinessHours(tenant.BusinessHours),
            Services = tenant.Services,
            ForbiddenTopics = tenant.ForbiddenTopics,
            PromptAdditions = tenant.PromptAdditions,
            EmergencyNumber = tenant.EmergencyNumber,
            Run24x7 = tenant.Run24x7,
            RecordingConsentText = tenant.RecordingConsentText
        });
        return renderedPrompt;
    }

    private static string FormatBusinessHours(BusinessHours h)
    {
        // order the open days MONDAY-first, then join their names, then append the hours.
        //   GOTCHA: DayOfWeek has Sunday = 0, Monday = 1 ... Saturday = 6, so a naive sort puts
        //   Sunday first. Remap to a Monday-first key:
        static int Order(DayOfWeek d) => ((int)d + 6) % 7;   // Mon=0 ... Sun=6
        var days = h.OpenDays.OrderBy(Order).Select(d => d.ToString());
        var open = h.Open.ToString("h:mm tt");    // 09:00 -> "9:00 AM"
        var close = h.Close.ToString("h:mm tt");   // 17:00 -> "5:00 PM"
        return $"{string.Join(", ", days)}, {open} to {close}";
    }
}