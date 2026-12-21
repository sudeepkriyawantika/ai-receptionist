using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Receptionist.Infrastructure;

// Used ONLY by `dotnet ef` at design time to generate SQL Server migrations.
// Set RECEPTIONIST_DB_CONNECTION for live `dotnet ef database update`, or leave unset
// to generate migrations against a well-formed placeholder string.
public sealed class DesignTimeBookingDbContextFactory : IDesignTimeDbContextFactory<BookingDbContext>
{
    public BookingDbContext CreateDbContext(string[] args)
    {
        var connStr = Environment.GetEnvironmentVariable("RECEPTIONIST_DB_CONNECTION")
            ?? "Server=localhost;Database=AiReceptionist;Trusted_Connection=True;TrustServerCertificate=True;";
        return new BookingDbContext(ReceptionistDatabase.BuildSqlServerOptions(connStr));
    }
}
