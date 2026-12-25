using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Infrastructure;
using Receptionist.Portal.Auth;

namespace Receptionist.Portal.Pages;

[Authorize(Policy = PortalPolicies.PlatformAdminOnly)]
public sealed class AdminsModel : PageModel
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IPortalAccessStore _accessStore;

    public AdminsModel(UserManager<IdentityUser> userManager, IPortalAccessStore accessStore)
    {
        _userManager = userManager;
        _accessStore = accessStore;
    }

    public sealed record AdminView(string UserId, string Email, bool IsCurrentUser);

    public IReadOnlyList<AdminView> Admins { get; private set; } = [];
    public string? Banner { get; private set; }
    public string? ErrorMessage { get; private set; }

    [BindProperty] public string NewEmail { get; set; } = "";
    [BindProperty] public string? TempPassword { get; set; }

    public async Task OnGetAsync(string? msg)
    {
        Banner = msg;
        await LoadAdminsAsync();
    }

    public async Task<IActionResult> OnPostAddAdminAsync(CancellationToken ct)
    {
        var email = NewEmail.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            ErrorMessage = "Email is required.";
            await LoadAdminsAsync();
            return Page();
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(TempPassword) || TempPassword.Length < 8)
            {
                ErrorMessage = "New admin account requires a temporary password of at least 8 characters.";
                await LoadAdminsAsync();
                return Page();
            }

            user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            var created = await _userManager.CreateAsync(user, TempPassword);
            if (!created.Succeeded)
            {
                ErrorMessage = string.Join(" ", created.Errors.Select(e => e.Description));
                await LoadAdminsAsync();
                return Page();
            }
        }

        if (!await _userManager.IsInRoleAsync(user, PortalRoles.PlatformAdmin))
        {
            var added = await _userManager.AddToRoleAsync(user, PortalRoles.PlatformAdmin);
            if (!added.Succeeded)
            {
                ErrorMessage = string.Join(" ", added.Errors.Select(e => e.Description));
                await LoadAdminsAsync();
                return Page();
            }
        }

        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        await _accessStore.WriteAuditLogAsync(actor, "_platform", "PlatformAdminGranted", "User", user.Id, ct);

        return RedirectToPage(new { msg = $"{email} now has PlatformAdmin access." });
    }

    public async Task<IActionResult> OnPostRemoveAdminAsync(string userId, CancellationToken ct)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.Equals(userId, currentUserId, StringComparison.Ordinal))
        {
            ErrorMessage = "You cannot remove your own PlatformAdmin access.";
            await LoadAdminsAsync();
            return Page();
        }

        var admins = await _userManager.GetUsersInRoleAsync(PortalRoles.PlatformAdmin);
        if (admins.Count <= 1)
        {
            ErrorMessage = "At least one PlatformAdmin account must remain active.";
            await LoadAdminsAsync();
            return Page();
        }

        var target = await _userManager.FindByIdAsync(userId);
        if (target is null)
        {
            ErrorMessage = "User not found.";
            await LoadAdminsAsync();
            return Page();
        }

        await _userManager.RemoveFromRoleAsync(target, PortalRoles.PlatformAdmin);
        await _accessStore.WriteAuditLogAsync(currentUserId ?? "unknown", "_platform", "PlatformAdminRevoked", "User", target.Id, ct);

        return RedirectToPage(new { msg = $"Removed PlatformAdmin access from {target.Email}." });
    }

    private async Task LoadAdminsAsync()
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var users = await _userManager.GetUsersInRoleAsync(PortalRoles.PlatformAdmin);
        Admins = users
            .OrderBy(u => u.Email)
            .Select(u => new AdminView(u.Id, u.Email ?? u.UserName ?? u.Id, string.Equals(u.Id, currentUserId, StringComparison.Ordinal)))
            .ToList();
    }
}
