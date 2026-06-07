using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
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

    /// Returns all department IDs the user belongs to (empty list = no department).
    public static IReadOnlyList<Guid> DepartmentIds(this ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(AppClaims.DepartmentId);
        if (string.IsNullOrEmpty(raw)) return [];
        try
        {
            var ids = JsonSerializer.Deserialize<List<string>>(raw) ?? [];
            return ids.Select(Guid.Parse).ToList();
        }
        catch
        {
            // Backward compat: old tokens had a single Guid string
            if (Guid.TryParse(raw, out var single))
                return [single];
            return [];
        }
    }

    /// Returns the first department ID, or null. Convenience for single-dept users.
    public static Guid? DepartmentId(this ClaimsPrincipal user)
    {
        var ids = user.DepartmentIds();
        return ids.Count > 0 ? ids[0] : null;
    }

    /// Returns the user's email address regardless of how the claim is stored
    /// (the JWT middleware may map "email" → ClaimTypes.Email).
    public static string? UserEmail(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Email)           // mapped by JWT middleware
     ?? user.FindFirstValue("email")                    // raw claim name
     ?? user.FindFirstValue(JwtRegisteredClaimNames.Email);

    public static UserRole AppRole(this ClaimsPrincipal user) =>
        Enum.Parse<UserRole>(user.FindFirstValue(AppClaims.Role)
            ?? throw new InvalidOperationException("No appRole claim."));

    public static bool IsManagerOrAbove(this ClaimsPrincipal user) =>
        user.AppRole() is UserRole.Manager or UserRole.TenantAdmin or UserRole.SuperAdmin;
}
