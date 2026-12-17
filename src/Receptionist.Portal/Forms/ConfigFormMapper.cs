using Receptionist.Ai;

namespace Receptionist.Portal.Forms;

public static class ConfigFormMapper
{
    public static ConfigForm ToForm(TenantEntry e) => new()
    {
        BusinessName = e.BusinessName,
        AgentName = e.AgentName,
        Location = e.Location,
        TimeZoneId = e.TimeZoneId,
        ToneInstructions = e.ToneInstructions,
        ServiceArea = e.ServiceArea,
        OffTopicReply = e.OffTopicReply,
        PromptAdditions = e.PromptAdditions,
        ForbiddenTopics = e.ForbiddenTopics,
        TransferNumber = e.TransferNumber,
        Open = e.BusinessHours.Open,
        Close = e.BusinessHours.Close,
        OpenDays = e.BusinessHours.OpenDays.ToList(),
        PhoneNumbersText = string.Join("\n", e.PhoneNumbers),
    };

    public static void ApplyTo(ConfigForm form, TenantEntry e)
    {
        e.BusinessName = form.BusinessName.Trim();
        e.AgentName = form.AgentName.Trim();
        e.Location = form.Location.Trim();
        e.TimeZoneId = form.TimeZoneId.Trim();
        e.ToneInstructions = form.ToneInstructions;
        e.ServiceArea = form.ServiceArea;
        e.OffTopicReply = form.OffTopicReply;
        e.PromptAdditions = form.PromptAdditions;
        e.ForbiddenTopics = form.ForbiddenTopics;
        e.TransferNumber = string.IsNullOrWhiteSpace(form.TransferNumber) ? null : form.TransferNumber.Trim();

        e.BusinessHours.Open = form.Open;
        e.BusinessHours.Close = form.Close;
        e.BusinessHours.OpenDays = form.OpenDays.ToArray();

        e.PhoneNumbers = form.PhoneNumbersText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        // Services / Faq / Calendar are deliberately NOT touched — preserved by the reload-and-merge.
    }
}