namespace Receptionist.Portal.Forms;

// One editable Services row. Everything is a STRING at the form boundary — including
// DurationMinutes — so a blank "add new" row doesn't fail int model-binding. The handler
// validates + converts only the rows that carry a Name (same discipline as Open/Close).
public sealed class ServiceForm
{
    public string? Id { get; set; } = "";              // hidden; empty => new service, id minted on save
    public string? Name { get; set; } = "";            // blank => row dropped (this is how you delete)
    public string? Description { get; set; } = "";
    public string? DurationMinutes { get; set; } = ""; // string; parsed in OnPostAsync
    public string? PriceInfo { get; set; } = "";       // optional
}