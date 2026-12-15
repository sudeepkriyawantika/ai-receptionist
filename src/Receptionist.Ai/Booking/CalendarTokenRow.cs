public sealed class CalendarTokenRow
{
    public string TenantId { get; set; } = "";
    public string Provider { get; set; } = "";    // CalendarProviderKind name
    public string DataKey { get; set; } = "";      // the SDK's own cache key
    public string Ciphertext { get; set; } = "";   // IDataProtector-protected token blob (NEVER plaintext)
    public DateTime UpdatedUtc { get; set; }
}