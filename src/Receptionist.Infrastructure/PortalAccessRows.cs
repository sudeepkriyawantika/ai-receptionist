namespace Receptionist.Infrastructure;

public sealed class TenantUserMembershipRow
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string Role { get; set; } = "TenantOwner";   // TenantOwner | TenantStaff
    public bool IsActive { get; set; } = true;
    public string? InvitedByUserId { get; set; }
    public DateTime CreatedUtc { get; set; }
}

public sealed class PortalAuditLogRow
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string? TenantId { get; set; }
    public string Action { get; set; } = "";
    public string TargetType { get; set; } = "";
    public string? TargetId { get; set; }
    public DateTime TimestampUtc { get; set; }
}
