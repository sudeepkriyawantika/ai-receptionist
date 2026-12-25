using Microsoft.AspNetCore.Identity;
using Receptionist.Infrastructure;

namespace Receptionist.Portal.Auth;

public static class PortalIdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        using var scope = services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

        foreach (var role in new[] { PortalRoles.PlatformAdmin, PortalRoles.TenantOwner, PortalRoles.TenantStaff })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        // Bootstrap the FIRST PlatformAdmin from configuration/user-secrets ONLY when
        // no PlatformAdmin exists in the database yet. After that, manage admins in SQL via /admins.
        var existingAdmins = await userManager.GetUsersInRoleAsync(PortalRoles.PlatformAdmin);
        if (existingAdmins.Count > 0)
            return;

        var adminEmail = configuration["Portal:AdminEmail"];
        var adminPassword = configuration["Portal:AdminPassword"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
            return;

        var existing = await userManager.FindByEmailAsync(adminEmail);
        if (existing is null)
        {
            var admin = new IdentityUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true
            };
            var created = await userManager.CreateAsync(admin, adminPassword);
            if (created.Succeeded)
                await userManager.AddToRoleAsync(admin, PortalRoles.PlatformAdmin);
        }
        else if (!await userManager.IsInRoleAsync(existing, PortalRoles.PlatformAdmin))
        {
            await userManager.AddToRoleAsync(existing, PortalRoles.PlatformAdmin);
        }
    }
}
