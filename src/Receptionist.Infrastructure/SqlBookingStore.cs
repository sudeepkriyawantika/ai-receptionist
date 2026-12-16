using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.Booking;

namespace Receptionist.Infrastructure;

public sealed class SqlBookingStore : IBookingStore
{
    private readonly DbContextOptions<BookingDbContext> _options;
    private readonly string _tenantId;   // every query filters by this; every insert stamps it

    public SqlBookingStore(DbContextOptions<BookingDbContext> options, string tenantId)
    {
        _options = options;
        _tenantId = tenantId;
    }

    public async Task<IReadOnlyList<Booking>> GetBookingsForDateAsync(string serviceId, DateOnly dateUtc, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);   // fresh unit of work per call

        var dayStart = DateTime.SpecifyKind(dateUtc.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var dayEnd = dayStart.AddDays(1);

        var rows = await db.Bookings
            .Where(b => b.TenantId == _tenantId && b.ServiceId == serviceId && b.StartUtc >= dayStart && b.StartUtc < dayEnd)
            .ToListAsync(ct);
        
        return rows.Select(r => new Booking(r.ConfirmationId, r.ServiceId, new DateTimeOffset(r.StartUtc, TimeSpan.Zero),
            new DateTimeOffset(r.EndUtc, TimeSpan.Zero), r.CallerName, r.CallerPhone, r.ExternalEventId)).ToList();
    }

    public async Task<bool> TryAddBookingAsync(Booking booking, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);

        var row = new BookingRow
        {
            ConfirmationId = booking.ConfirmationId,
            TenantId = _tenantId,
            ServiceId = booking.ServiceId,
            StartUtc = booking.StartUtc.UtcDateTime,
            EndUtc = booking.EndUtc.UtcDateTime,
            CallerName = booking.CallerName,
            CallerPhone = booking.CallerPhone
        };

        db.Bookings.Add(row);

        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task SetExternalEventIdAsync(string confirmationId, string externalEventId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);

        var row = db.Bookings.Where(x => x.TenantId.Equals(_tenantId) && x.ConfirmationId.Equals(confirmationId)).FirstOrDefault();
        if (row is null)
        {
            return;
        }

        row.ExternalEventId = externalEventId;
        await db.SaveChangesAsync(ct);
    }
}