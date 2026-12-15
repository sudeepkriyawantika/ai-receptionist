using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Receptionist.Ai.Booking;

namespace Receptionist.Infrastructure;

public sealed class SqlCalendarTokenStore : ICalendarTokenStore
{
    private readonly DbContextOptions<BookingDbContext> _options;
    private readonly IDataProtector _protector;

    public SqlCalendarTokenStore(DbContextOptions<BookingDbContext> options, IDataProtector protector)
    {
        _options = options;
        _protector = protector;
    }

    public async Task<string?> GetAsync(string tenantId, CalendarProviderKind provider, string key, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var p = provider.ToString();
        // TODO 1: find the row by (TenantId==tenantId, Provider==p, DataKey==key).
        //   none -> return null; else -> return _protector.Unprotect(row.Ciphertext)  (DECRYPT).
        var row = db.CalendarTokens.Where(x => x.TenantId.Equals(tenantId) && x.Provider.Equals(p) && x.DataKey.Equals(key)).FirstOrDefault();
        if (row == null)
            return null;
        return _protector.Unprotect(row.Ciphertext);
    }

    public async Task SetAsync(string tenantId, CalendarProviderKind provider, string key, string value, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var p = provider.ToString();
        var cipher = _protector.Protect(value);

        var row = db.CalendarTokens.Where(x => x.TenantId.Equals(tenantId) && x.Provider.Equals(p) && x.DataKey.Equals(key)).FirstOrDefault();
        if (row == null)
        {
            db.CalendarTokens.Add(new CalendarTokenRow
            {
                TenantId = tenantId,
                Provider = p,
                DataKey = key,
                Ciphertext = cipher,
                UpdatedUtc = DateTime.UtcNow
            });
        }
        else
        {
            row.Ciphertext = cipher;
            row.UpdatedUtc = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return;
    }

    public async Task DeleteAsync(string tenantId, CalendarProviderKind provider, string key, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var p = provider.ToString();
        var row = db.CalendarTokens.Where(x => x.TenantId.Equals(tenantId) && x.Provider.Equals(p) && x.DataKey.Equals(key)).FirstOrDefault();
        if (row != null)
        {
            db.CalendarTokens.Remove(row);
            await db.SaveChangesAsync(ct);
        }
        return;
    }

    public async Task ClearAsync(string tenantId, CalendarProviderKind provider, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var p = provider.ToString();
        var rows = db.CalendarTokens.Where(x => x.TenantId.Equals(tenantId) && x.Provider.Equals(p)).ToList();
        if (rows != null && rows.Count > 0)
        {
            db.CalendarTokens.RemoveRange(rows);
            await db.SaveChangesAsync();
        }
        return;
    }
}