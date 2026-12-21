using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Receptionist.Infrastructure;

namespace Receptionist.Portal.Auth;

public static class PortalPolicies
{
    public const string PlatformAdminOnly = "PlatformAdminOnly";
    public const string TenantViewer = "TenantViewer";
    public const string TenantOwnerOrAdmin = "TenantOwnerOrAdmin";
}

public sealed class TenantAccessRequirement : IAuthorizationRequirement
{
    public bool RequireOwnerOrAdmin { get; }
    public TenantAccessRequirement(bool requireOwnerOrAdmin) => RequireOwnerOrAdmin = requireOwnerOrAdmin;
}

public sealed class TenantAccessHandler : AuthorizationHandler<TenantAccessRequirement>
{
    private readonly IPortalAccessStore _accessStore;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TenantAccessHandler(IPortalAccessStore accessStore, IHttpContextAccessor httpContextAccessor)
    {
        _accessStore = accessStore;
        _httpContextAccessor = httpContextAccessor;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TenantAccessRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return;

        if (context.User.IsInRole(PortalRoles.PlatformAdmin))
        {
            context.Succeed(requirement);
            return;
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return;

        var tenantId = _httpContextAccessor.HttpContext?.Request.RouteValues["tenantId"]?.ToString();
        if (string.IsNullOrWhiteSpace(tenantId))
            return;

        var allowed = await _accessStore.HasTenantAccessAsync(
            userId, tenantId, requirement.RequireOwnerOrAdmin, CancellationToken.None);

        if (allowed)
            context.Succeed(requirement);
    }
}
