using Receptionist.Ai;

namespace Receptionist.Portal.Forms;

public static class ConfigFormMapper
{
    private const int BlankRows = 3;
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
        FaqText = string.Join("\n", e.Faq),
        Services = ToServiceForms(e.Services)
    };

    public static void ApplyTo(ConfigForm form, TenantEntry e)
    {
        e.BusinessName = form.BusinessName.Trim();
        e.AgentName = form.AgentName.Trim();
        e.Location = form.Location.Trim();
        e.TimeZoneId = form.TimeZoneId.Trim();
        e.ToneInstructions = form.ToneInstructions;
        e.ServiceArea = form.ServiceArea.Trim();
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

        ApplyListsTo(form, e);
    }

    private static List<ServiceForm> ToServiceForms(IEnumerable<ServiceEntry> services) =>
    services.Select(s => new ServiceForm
    {
        Id = s.Id,
        Name = s.Name,
        Description = s.Description,
        DurationMinutes = s.DurationMinutes.ToString(),
        PriceInfo = s.PriceInfo ?? "",
    }).ToList();

    // called at the end of ApplyTo, after the scalar/hours/phones writes:
    private static void ApplyListsTo(ConfigForm form, TenantEntry e)
    {
        // --- FAQ: one entry per non-empty line (mirrors the PhoneNumbers split) ---
        e.Faq = form.FaqText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        // --- Services: rebuild from rows that carry a Name (blank Name => dropped = delete) ---
        // Pass 1: seed 'taken' with every SURVIVING existing id up front, so a slug minted for a
        // new row can't collide with an existing id that happens to appear later in the list.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in form.Services)
        {
            if (string.IsNullOrWhiteSpace(row.Name)) continue;   // this row will be dropped — don't reserve its id
            var existingId = row.Id.Trim();
            if (existingId.Length > 0) taken.Add(existingId);
        }

        // Pass 2: build the kept list; mint an id only for new rows (empty Id).
        var kept = new List<ServiceEntry>();
        foreach (var row in form.Services)
        {
            var name = row.Name.Trim();
            if (name.Length == 0) continue;                      // the delete / ignore rule

            var id = row.Id.Trim();
            if (id.Length == 0)
            {
                id = TenantIdFactory.Create(name, taken.Contains); // pure slug maker — operator never types an id
                taken.Add(id);                                     // so two new rows can't mint the same slug
            }

            kept.Add(new ServiceEntry
            {
                Id = id,
                Name = name,
                Description = row.Description.Trim(),
                DurationMinutes = int.Parse(row.DurationMinutes),
                PriceInfo = string.IsNullOrWhiteSpace(row.PriceInfo) ? null : row.PriceInfo.Trim(),
            });
        }
        e.Services = kept;

        // Calendar is still deliberately NOT touched — it's owned by the OAuth connect flow.
    }
}