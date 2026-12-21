using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Receptionist.Portal.Auth;

public sealed class PortalIdentityDbContext : IdentityDbContext<IdentityUser>
{
    public PortalIdentityDbContext(DbContextOptions<PortalIdentityDbContext> options) : base(options) { }
}

public static class PortalIdentityDbInitializer
{
    /// <summary>
    /// Creates ASP.NET Core Identity tables in a shared SQL Server database where
    /// BookingDbContext migrations have already run (EnsureCreatedAsync is a no-op once any table exists).
    /// </summary>
    public static async Task EnsureSchemaAsync(PortalIdentityDbContext db, CancellationToken ct = default)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
            await conn.OpenAsync(ct);

        try
        {
            await using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = "SELECT CASE WHEN OBJECT_ID(N'[dbo].[AspNetRoles]', N'U') IS NULL THEN 0 ELSE 1 END;";
            var exists = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(ct)) == 1;
            if (exists)
                return;
        }
        finally
        {
            if (shouldClose)
                await conn.CloseAsync();
        }

        var script = db.Database.GenerateCreateScript();
        foreach (var batch in script.Split(new[] { "\r\nGO\r\n", "\nGO\n", "\r\nGO", "\nGO" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var sql = batch.Trim();
            if (!string.IsNullOrEmpty(sql))
                await db.Database.ExecuteSqlRawAsync(sql, ct);
        }
    }
}
