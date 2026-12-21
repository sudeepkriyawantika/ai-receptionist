using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Receptionist.Infrastructure;

public static class ReceptionistDatabase
{
    public const string ConnectionStringKey = "ConnectionStrings:ReceptionistDb";

    public static string GetConnectionString(IConfiguration configuration)
    {
        var connStr = configuration.GetConnectionString("ReceptionistDb");
        if (string.IsNullOrWhiteSpace(connStr))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:ReceptionistDb is not set. Run: " +
                "dotnet user-secrets set \"ConnectionStrings:ReceptionistDb\" \"<your-azure-sql-connection-string>\"");
        }
        return connStr;
    }

    public static DbContextOptions<BookingDbContext> BuildSqlServerOptions(string connectionString) =>
        new DbContextOptionsBuilder<BookingDbContext>()
            .UseSqlServer(connectionString, sql =>
                sql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorNumbersToAdd: null))
            .Options;

    public static DbContextOptions<BookingDbContext> BuildOptions(IConfiguration configuration) =>
        BuildSqlServerOptions(GetConnectionString(configuration));
}
