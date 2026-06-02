using System.Security.Claims;
using TenCases.Api.Auth;
using TenCases.Api.Models;

namespace TenCases.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue("sub")
            ?? throw new InvalidOperationException("No user id claim."));

    public static Guid TenantId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(AppClaims.TenantId)
            ?? throw new InvalidOperationException("No tenantId claim."));

    public static Guid? DepartmentId(this ClaimsPrincipal user)
    {
        var val = user.FindFirstValue(AppClaims.DepartmentId);
        return val is null ? null : Guid.Parse(val);
    }

    public static UserRole AppRole(this ClaimsPrincipal user) =>
        Enum.Parse<UserRole>(user.FindFirstValue(AppClaims.Role)
            ?? throw new InvalidOperationException("No appRole claim."));

    public static bool IsManagerOrAbove(this ClaimsPrincipal user) =>
        user.AppRole() is UserRole.Manager or UserRole.TenantAdmin or UserRole.SuperAdmin;
}
