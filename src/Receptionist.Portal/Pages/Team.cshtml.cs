using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Ai;
using Receptionist.Infrastructure;
using Receptionist.Portal.Auth;

namespace Receptionist.Portal.Pages;

[Authorize(Policy = PortalPolicies.TenantOwnerOrAdmin)]
public sealed class TeamModel : PageModel
{
    private readonly IPortalAccessStore _accessStore;
    private readonly ITenantConfigStore _configStore;
    private readonly UserManager<IdentityUser> _userManager;

    public TeamModel(
        IPortalAccessStore accessStore,
        ITenantConfigStore configStore,
        UserManager<IdentityUser> userManager)
    {
        _accessStore = accessStore;
        _configStore = configStore;
        _userManager = userManager;
    }

    public sealed record MemberView(string Id, string Email, string Role, bool IsActive, DateTime CreatedUtc);

    public string BusinessName { get; private set; } = "";
    public string? Banner { get; private set; }
    public string? ErrorMessage { get; private set; }
    public IReadOnlyList<MemberView> Members { get; private set; } = [];

    [BindProperty] public string InviteEmail { get; set; } = "";
    [BindProperty] public string InviteRole { get; set; } = PortalRoles.TenantStaff;
    [BindProperty] public string TempPassword { get; set; } = "";

    public async Task<IActionResult> OnGetAsync(string tenantId, string? msg, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        BusinessName = entry.BusinessName;
        Banner = msg;
        await LoadMembersAsync(entry.TenantId, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAddMemberAsync(string tenantId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        BusinessName = entry.BusinessName;

        var email = InviteEmail.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            ErrorMessage = "Email is required.";
            await LoadMembersAsync(entry.TenantId, ct);
            return Page();
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(TempPassword) || TempPassword.Length < 8)
            {
                ErrorMessage = "New user requires a temporary password of at least 8 characters.";
                await LoadMembersAsync(entry.TenantId, ct);
                return Page();
            }

            user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            var created = await _userManager.CreateAsync(user, TempPassword);
            if (!created.Succeeded)
            {
                ErrorMessage = string.Join(" ", created.Errors.Select(e => e.Description));
                await LoadMembersAsync(entry.TenantId, ct);
                return Page();
            }
        }

        var role = InviteRole == PortalRoles.TenantOwner ? PortalRoles.TenantOwner : PortalRoles.TenantStaff;
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _accessStore.UpsertMembershipAsync(user.Id, entry.TenantId, role, currentUserId, ct);
        await _accessStore.WriteAuditLogAsync(currentUserId ?? "unknown", entry.TenantId, "MemberAdded", "User", user.Id, ct);

        return RedirectToPage(new { tenantId, msg = $"Added {email} as {role}." });
    }

    public async Task<IActionResult> OnPostToggleAsync(string tenantId, string id, bool activate, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        await _accessStore.SetMembershipActiveAsync(id, entry.TenantId, activate, ct);
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        await _accessStore.WriteAuditLogAsync(currentUserId, entry.TenantId, activate ? "MemberEnabled" : "MemberDisabled", "Membership", id, ct);

        return RedirectToPage(new { tenantId, msg = activate ? "Access enabled." : "Access revoked." });
    }

    private async Task LoadMembersAsync(string tenantId, CancellationToken ct)
    {
        var rows = await _accessStore.ListTenantMembersAsync(tenantId, ct);
        var list = new List<MemberView>();
        foreach (var r in rows)
        {
            var u = await _userManager.FindByIdAsync(r.UserId);
            list.Add(new MemberView(r.Id, u?.Email ?? r.UserId, r.Role, r.IsActive, r.CreatedUtc));
        }
        Members = list;
    }
}
