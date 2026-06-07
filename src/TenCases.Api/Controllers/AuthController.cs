using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Auth;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    MasterDbContext masterDb,
    TenantDbContextFactory tenantFactory,
    TokenService tokenService,
    IServiceScopeFactory scopeFactory) : ControllerBase
{
    // ── Helpers ───────────────────────────────────────────────────────────────

    private UserManager<User> GetUserManagerFor(IServiceScope scope, int agreementNumber)
    {
        var resolver = scope.ServiceProvider.GetRequiredService<TenantResolver>();
        resolver.AgreementNumber = agreementNumber;
        return scope.ServiceProvider.GetRequiredService<UserManager<User>>();
    }

    private static async Task<User?> FindUserWithDepartments(IServiceScope scope, string email)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users
            .Include(u => u.Departments)
            .FirstOrDefaultAsync(u => u.NormalizedEmail == email.ToUpperInvariant());
    }

    private static async Task<User?> FindUserByIdWithDepartments(IServiceScope scope, Guid userId)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users
            .Include(u => u.Departments)
            .FirstOrDefaultAsync(u => u.Id == userId);
    }

    // ── POST api/auth/register-tenant ─────────────────────────────────────────

    [HttpPost("register-tenant")]
    public async Task<IActionResult> RegisterTenant(RegisterTenantRequest request)
    {
        var slug = request.CompanyName.ToLowerInvariant().Replace(" ", "-").Replace("'", "");

        if (await masterDb.Tenants.AnyAsync(t => t.Slug == slug))
            return Conflict(new { error = "A tenant with that name already exists." });

        int agreementNumber;
        do { agreementNumber = Random.Shared.Next(100001, 1_000_000); }
        while (await masterDb.Tenants.AnyAsync(t => t.AgreementNumber == agreementNumber));

        var tenant = new Tenant
        {
            Id              = Guid.NewGuid(),
            Name            = request.CompanyName,
            Slug            = slug,
            AgreementNumber = agreementNumber,
            CreatedAt       = DateTime.UtcNow,
        };
        masterDb.Tenants.Add(tenant);
        await masterDb.SaveChangesAsync();

        await tenantFactory.EnsureReadyAsync(agreementNumber);

        using var scope = scopeFactory.CreateScope();
        var userManager = GetUserManagerFor(scope, agreementNumber);

        var user = new User
        {
            Id        = Guid.NewGuid(),
            TenantId  = tenant.Id,
            FullName  = request.AdminName,
            Email     = request.Email,
            UserName  = request.Email,
            Role      = UserRole.TenantAdmin,
            CreatedAt = DateTime.UtcNow,
        };

        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            masterDb.Tenants.Remove(tenant);
            await masterDb.SaveChangesAsync();
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        AddEmailLookup(request.Email, agreementNumber);
        await masterDb.SaveChangesAsync();

        return Ok(new { tenantId = tenant.Id, slug = tenant.Slug, agreementNumber });
    }

    // ── POST api/auth/login ───────────────────────────────────────────────────
    //
    // Single tenant  → authenticates immediately, returns TokenResponse.
    // Multiple tenants → returns { requiresTenantSelection, tenants } so the
    //                    client can show a picker, then call /select-tenant.

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var lookups = await masterDb.UserEmailLookups
            .Where(l => l.NormalizedEmail == request.Email.ToUpperInvariant())
            .ToListAsync();

        if (lookups.Count == 0)
            return Unauthorized(new { error = "Invalid credentials." });

        if (lookups.Count == 1)
            return await AuthenticateForTenant(request.Email, request.Password, lookups[0].AgreementNumber);

        // Multiple tenants — validate the password in each and return matching ones
        var validTenants = new List<TenantOption>();
        foreach (var lookup in lookups)
        {
            using var scope  = scopeFactory.CreateScope();
            var userManager  = GetUserManagerFor(scope, lookup.AgreementNumber);
            var user         = await FindUserWithDepartments(scope, request.Email);
            if (user is null || !user.IsActive) continue;
            if (!await userManager.CheckPasswordAsync(user, request.Password)) continue;

            var tenant = await masterDb.Tenants
                .FirstOrDefaultAsync(t => t.AgreementNumber == lookup.AgreementNumber);
            if (tenant is null || !tenant.IsActive) continue;

            validTenants.Add(new TenantOption(
                tenant.AgreementNumber, tenant.Name, user.Role.ToString()));
        }

        if (validTenants.Count == 0)
            return Unauthorized(new { error = "Invalid credentials." });

        if (validTenants.Count == 1)
            return await AuthenticateForTenant(request.Email, request.Password, validTenants[0].AgreementNumber);

        // Multiple valid tenants — let the client pick
        return Ok(new { requiresTenantSelection = true, tenants = validTenants });
    }

    // ── POST api/auth/select-tenant ───────────────────────────────────────────
    // Called after login returns requiresTenantSelection = true.

    [HttpPost("select-tenant")]
    public Task<IActionResult> SelectTenant(SelectTenantRequest request) =>
        AuthenticateForTenant(request.Email, request.Password, request.AgreementNumber);

    // ── POST api/auth/refresh ─────────────────────────────────────────────────

    // ── GET api/auth/my-tenants ───────────────────────────────────────────────
    // Returns all tenants the current user has access to, so the UI can
    // show a tenant switcher.

    [Authorize]
    [HttpGet("my-tenants")]
    public async Task<IActionResult> MyTenants()
    {
        var normalizedEmail = (User.UserEmail() ?? string.Empty).ToUpperInvariant();

        var agreementNumbers = await masterDb.UserEmailLookups
            .Where(l => l.NormalizedEmail == normalizedEmail)
            .Select(l => l.AgreementNumber)
            .ToListAsync();

        var tenants = await masterDb.Tenants
            .Where(t => agreementNumbers.Contains(t.AgreementNumber) && t.IsActive)
            .Select(t => new TenantOption(t.AgreementNumber, t.Name, ""))
            .ToListAsync();

        return Ok(tenants);
    }

    // ── POST api/auth/switch-my-tenant/{agreementNumber} ──────────────────────
    // Authenticated users switch to one of their own tenants without re-entering
    // their password. The JWT proves identity; we verify they actually have a
    // user record in the target tenant before issuing a new token.

    [Authorize]
    [HttpPost("switch-my-tenant/{agreementNumber:int}")]
    public async Task<IActionResult> SwitchMyTenant(int agreementNumber)
    {
        var email = User.UserEmail() ?? string.Empty;

        // Verify they have access to the requested tenant
        var lookup = await masterDb.UserEmailLookups
            .FirstOrDefaultAsync(l =>
                l.NormalizedEmail == email.ToUpperInvariant() &&
                l.AgreementNumber == agreementNumber);

        if (lookup is null)
            return Forbid();

        var tenant = await masterDb.Tenants
            .FirstOrDefaultAsync(t => t.AgreementNumber == agreementNumber);

        if (tenant is null || !tenant.IsActive)
            return NotFound(new { error = "Tenant not found or inactive." });

        using var scope = scopeFactory.CreateScope();
        var userManager = GetUserManagerFor(scope, agreementNumber);
        var user        = await FindUserWithDepartments(scope, email);

        if (user is null || !user.IsActive)
            return Unauthorized(new { error = "Account not found in target tenant." });

        var accessToken  = tokenService.CreateAccessToken(user, tenant.Name, tenant.AgreementNumber);
        var refreshToken = TokenService.CreateRefreshToken();

        masterDb.RefreshTokens.Add(new RefreshToken
        {
            Id              = Guid.NewGuid(),
            UserId          = user.Id,
            AgreementNumber = agreementNumber,
            Token           = refreshToken,
            ExpiresAt       = DateTime.UtcNow.AddDays(7),
            CreatedAt       = DateTime.UtcNow,
        });
        await masterDb.SaveChangesAsync();

        return Ok(new TokenResponse(accessToken, refreshToken));
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshRequest request)
    {
        var stored = await masterDb.RefreshTokens
            .FirstOrDefaultAsync(r => r.Token == request.RefreshToken && !r.IsRevoked);

        if (stored is null || stored.ExpiresAt < DateTime.UtcNow)
            return Unauthorized(new { error = "Invalid or expired refresh token." });

        using var scope  = scopeFactory.CreateScope();
        var userManager  = GetUserManagerFor(scope, stored.AgreementNumber);
        var user         = await FindUserByIdWithDepartments(scope, stored.UserId);

        if (user is null || !user.IsActive)
            return Unauthorized(new { error = "Account is inactive." });

        stored.IsRevoked = true;
        var newRefresh   = TokenService.CreateRefreshToken();
        masterDb.RefreshTokens.Add(new RefreshToken
        {
            Id              = Guid.NewGuid(),
            UserId          = stored.UserId,
            AgreementNumber = stored.AgreementNumber,
            Token           = newRefresh,
            ExpiresAt       = DateTime.UtcNow.AddDays(7),
            CreatedAt       = DateTime.UtcNow,
        });
        await masterDb.SaveChangesAsync();

        var tenant      = await masterDb.Tenants.FindAsync(user.TenantId);
        var accessToken = tokenService.CreateAccessToken(
            user, tenant?.Name ?? "", tenant?.AgreementNumber ?? 0);
        return Ok(new TokenResponse(accessToken, newRefresh));
    }

    // ── POST api/auth/switch-tenant/{tenantId} (SuperAdmin impersonation) ─────

    [Authorize]
    [HttpPost("switch-tenant/{tenantId:guid}")]
    public async Task<IActionResult> SwitchTenant(Guid tenantId)
    {
        if (User.AppRole() != UserRole.SuperAdmin) return Forbid();

        var tenant = await masterDb.Tenants.FindAsync(tenantId);
        if (tenant is null || !tenant.IsActive)
            return NotFound(new { error = "Tenant not found or inactive." });

        var callerAgreementNumber = int.Parse(
            User.FindFirst(AppClaims.AgreementNumber)!.Value);

        using var scope = scopeFactory.CreateScope();
        var userManager = GetUserManagerFor(scope, callerAgreementNumber);
        var user = await FindUserByIdWithDepartments(scope, User.UserId());

        if (user is null) return Unauthorized();

        var token = tokenService.CreateImpersonationToken(
            user, tenantId, tenant.Name, tenant.AgreementNumber);
        return Ok(new { accessToken = token, tenantName = tenant.Name });
    }

    // ── POST api/auth/logout ──────────────────────────────────────────────────

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request)
    {
        var stored = await masterDb.RefreshTokens
            .FirstOrDefaultAsync(r => r.Token == request.RefreshToken);
        if (stored is not null)
        {
            stored.IsRevoked = true;
            await masterDb.SaveChangesAsync();
        }
        return NoContent();
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private async Task<IActionResult> AuthenticateForTenant(
        string email, string password, int agreementNumber)
    {
        var lookup = await masterDb.UserEmailLookups.FindAsync(
            [email.ToUpperInvariant(), agreementNumber]);

        if (lookup is null)
            return Unauthorized(new { error = "Invalid credentials." });

        using var scope  = scopeFactory.CreateScope();
        var userManager  = GetUserManagerFor(scope, agreementNumber);
        var user         = await FindUserWithDepartments(scope, email);

        if (user is null || !user.IsActive)
            return Unauthorized(new { error = "Invalid credentials." });

        if (!await userManager.CheckPasswordAsync(user, password))
            return Unauthorized(new { error = "Invalid credentials." });

        var tenant      = await masterDb.Tenants.FindAsync(user.TenantId);
        var accessToken = tokenService.CreateAccessToken(
            user, tenant?.Name ?? "", tenant?.AgreementNumber ?? 0);
        var refreshToken = TokenService.CreateRefreshToken();

        masterDb.RefreshTokens.Add(new RefreshToken
        {
            Id              = Guid.NewGuid(),
            UserId          = user.Id,
            AgreementNumber = agreementNumber,
            Token           = refreshToken,
            ExpiresAt       = DateTime.UtcNow.AddDays(7),
            CreatedAt       = DateTime.UtcNow,
        });
        await masterDb.SaveChangesAsync();

        return Ok(new TokenResponse(accessToken, refreshToken));
    }

    private void AddEmailLookup(string email, int agreementNumber)
    {
        var key = new { e = email.ToUpperInvariant(), a = agreementNumber };
        if (!masterDb.UserEmailLookups.Any(l =>
                l.NormalizedEmail == key.e && l.AgreementNumber == key.a))
        {
            masterDb.UserEmailLookups.Add(new UserEmailLookup
            {
                NormalizedEmail = key.e,
                AgreementNumber = agreementNumber,
            });
        }
    }

}

public record RegisterTenantRequest(string CompanyName, string AdminName, string Email, string Password);
public record LoginRequest(string Email, string Password);
public record SelectTenantRequest(string Email, string Password, int AgreementNumber);
public record RefreshRequest(string RefreshToken);
public record TokenResponse(string AccessToken, string RefreshToken);
public record TenantOption(int AgreementNumber, string Name, string Role);
