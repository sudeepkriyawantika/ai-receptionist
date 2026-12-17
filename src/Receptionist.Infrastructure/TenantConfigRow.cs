namespace Receptionist.Infrastructure;

public sealed class TenantConfigRow
{
    public string TenantId { get; set; } = "";   // PK
    public string Json { get; set; } = "";        // the serialized TenantEntry (the whole document)
    public DateTime UpdatedUtc { get; set; }       // for the portal's "last edited"
}