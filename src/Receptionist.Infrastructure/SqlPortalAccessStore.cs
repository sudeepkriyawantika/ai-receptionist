using Microsoft.EntityFrameworkCore;

namespace Receptionist.Infrastructure;

public static class PortalRoles
{
    public const string PlatformAdmin = "PlatformAdmin";
    public const string TenantOwner = "TenantOwner";
    public const string TenantStaff = "TenantStaff";
}

public interface IPortalAccessStore
{
    Task<IReadOnlyList<TenantUserMembershipRow>> GetUserMembershipsAsync(string userId, CancellationToken ct);
    Task<IReadOnlyList<TenantUserMembershipRow>> ListTenantMembersAsync(string tenantId, CancellationToken ct);
    Task<bool> HasTenantAccessAsync(string userId, string tenantId, bool requireOwnerOrAdmin, CancellationToken ct);
    Task UpsertMembershipAsync(string userId, string tenantId, string role, string? invitedByUserId, CancellationToken ct);
    Task<bool> SetMembershipActiveAsync(string id, string tenantId, bool isActive, CancellationToken ct);
    Task WriteAuditLogAsync(string userId, string? tenantId, string action, string targetType, string? targetId, CancellationToken ct);
}

public sealed class SqlPortalAccessStore : IPortalAccessStore
{
    private readonly DbContextOptions<BookingDbContext> _options;

    public SqlPortalAccessStore(DbContextOptions<BookingDbContext> options) => _options = options;

    public async Task<IReadOnlyList<TenantUserMembershipRow>> GetUserMembershipsAsync(string userId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        return await db.TenantUserMemberships
            .Where(x => x.UserId == userId && x.IsActive)
            .OrderBy(x => x.TenantId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<TenantUserMembershipRow>> ListTenantMembersAsync(string tenantId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        return await db.TenantUserMemberships
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.IsActive)
            .ThenBy(x => x.Role)
            .ToListAsync(ct);
    }

    public async Task<bool> HasTenantAccessAsync(string userId, string tenantId, bool requireOwnerOrAdmin, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.TenantUserMemberships
            .FirstOrDefaultAsync(x => x.UserId == userId && x.TenantId == tenantId && x.IsActive, ct);
        if (row is null) return false;
        if (!requireOwnerOrAdmin) return true;
        return string.Equals(row.Role, PortalRoles.TenantOwner, StringComparison.OrdinalIgnoreCase);
    }

    public async Task UpsertMembershipAsync(string userId, string tenantId, string role, string? invitedByUserId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var existing = await db.TenantUserMemberships
            .FirstOrDefaultAsync(x => x.UserId == userId && x.TenantId == tenantId, ct);
        if (existing is null)
        {
            db.TenantUserMemberships.Add(new TenantUserMembershipRow
            {
                Id = Guid.NewGuid().ToString("N")[..16],
                UserId = userId,
                TenantId = tenantId,
                Role = role,
                IsActive = true,
                InvitedByUserId = invitedByUserId,
                CreatedUtc = DateTime.UtcNow
            });
        }
        else
        {
            existing.Role = role;
            existing.IsActive = true;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> SetMembershipActiveAsync(string id, string tenantId, bool isActive, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.TenantUserMemberships.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
        if (row is null) return false;
        row.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task WriteAuditLogAsync(string userId, string? tenantId, string action, string targetType, string? targetId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        db.PortalAuditLogs.Add(new PortalAuditLogRow
        {
            Id = Guid.NewGuid().ToString("N")[..16],
            UserId = userId,
            TenantId = tenantId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            TimestampUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }
}
