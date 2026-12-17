using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Receptionist.Infrastructure;

// Used ONLY by `dotnet ef` at design time to construct the context so it can read the model
// and generate migrations. The runtime never uses this — Program builds the context from its
// own dbOptions. The connection string only has to be well-formed; no data is read here.
public sealed class DesignTimeBookingDbContextFactory : IDesignTimeDbContextFactory<BookingDbContext>
{
    public BookingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseSqlite(ReceptionistPaths.ConnectionString)
            .Options;
        return new BookingDbContext(options);
    }
}