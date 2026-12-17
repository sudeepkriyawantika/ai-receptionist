using Microsoft.EntityFrameworkCore;

namespace Receptionist.Infrastructure;

public sealed class BookingDbContext : DbContext
{
    public BookingDbContext(DbContextOptions<BookingDbContext> options) : base(options) { }
    public DbSet<CalendarTokenRow> CalendarTokens => Set<CalendarTokenRow>();

    public DbSet<BookingRow> Bookings => Set<BookingRow>();

    public DbSet<EmbeddingRow> Embeddings => Set<EmbeddingRow>();

    public DbSet<CallLogRow> CallLogs => Set<CallLogRow>();

    public DbSet<TenantConfigRow> TenantConfigs => Set<TenantConfigRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var b = modelBuilder.Entity<BookingRow>();
        
        b.HasKey(x => x.ConfirmationId);
        b.HasIndex(x => new { x.TenantId, x.ServiceId, x.StartUtc }).IsUnique();
        modelBuilder.Entity<EmbeddingRow>().HasKey(x => x.Key);
        // in OnModelCreating:
        modelBuilder.Entity<CalendarTokenRow>().HasKey(x => new { x.TenantId, x.Provider, x.DataKey });

        var c = modelBuilder.Entity<CallLogRow>();
        c.HasKey(x => x.CallId);
        c.HasIndex(x => new { x.TenantId, x.StartedUtc });

        modelBuilder.Entity<TenantConfigRow>().HasKey(x => x.TenantId);
    }
}