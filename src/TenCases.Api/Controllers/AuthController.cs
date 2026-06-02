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
    // ── Helper: resolve UserManager in a fresh scope scoped to a specific tenant DB.
    // AppDbContext options are baked in at construction time, so we MUST create a
    // new DI scope and set TenantResolver BEFORE anything else is resolved there.
    private UserManager<User> GetUserManagerFor(IServiceScope scope, int agreementNumber)
    {
        var resolver = scope.ServiceProvider.GetRequiredService<TenantResolver>();
        resolver.AgreementNumber = agreementNumber;
        return scope.ServiceProvider.GetRequiredService<UserManager<User>>();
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

        await tenantFactory.EnsureMigratedAsync(agreementNumber);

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

        masterDb.UserEmailLookups.Add(new UserEmailLookup
        {
            NormalizedEmail = request.Email.ToUpperInvariant(),
            AgreementNumber = agreementNumber,
        });
        await masterDb.SaveChangesAsync();

        return Ok(new { tenantId = tenant.Id, slug = tenant.Slug, agreementNumber });
    }

    // ── POST api/auth/login ───────────────────────────────────────────────────

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        // Step 1: look up which tenant DB the user belongs to
        var lookup = await masterDb.UserEmailLookups
            .FirstOrDefaultAsync(l => l.NormalizedEmail == request.Email.ToUpperInvariant());

        if (lookup is null)
            return Unauthorized(new { error = "Invalid credentials." });

        // Step 2: open a fresh scope pointing at that tenant's DB
        using var scope = scopeFactory.CreateScope();
        var userManager = GetUserManagerFor(scope, lookup.AgreementNumber);

        // Step 3: authenticate
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || !user.IsActive)
            return Unauthorized(new { error = "Invalid credentials." });

        if (!await userManager.CheckPasswordAsync(user, request.Password))
            return Unauthorized(new { error = "Invalid credentials." });

        // Step 4: issue tokens
        var tenant       = await masterDb.Tenants.FindAsync(user.TenantId);
        var accessToken  = tokenService.CreateAccessToken(
            user, tenant?.Name ?? "", tenant?.AgreementNumber ?? 0);
        var refreshToken = TokenService.CreateRefreshToken();

        masterDb.RefreshTokens.Add(new RefreshToken
        {
            Id              = Guid.NewGuid(),
            UserId          = user.Id,
            AgreementNumber = lookup.AgreementNumber,
            Token           = refreshToken,
            ExpiresAt       = DateTime.UtcNow.AddDays(7),
            CreatedAt       = DateTime.UtcNow,
        });
        await masterDb.SaveChangesAsync();

        return Ok(new TokenResponse(accessToken, refreshToken));
    }

    // ── POST api/auth/refresh ─────────────────────────────────────────────────

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshRequest request)
    {
        var stored = await masterDb.RefreshTokens
            .FirstOrDefaultAsync(r => r.Token == request.RefreshToken && !r.IsRevoked);

        if (stored is null || stored.ExpiresAt < DateTime.UtcNow)
            return Unauthorized(new { error = "Invalid or expired refresh token." });

        using var scope = scopeFactory.CreateScope();
        var userManager = GetUserManagerFor(scope, stored.AgreementNumber);

        var user = await userManager.FindByIdAsync(stored.UserId.ToString());
        if (user is null || !user.IsActive)
            return Unauthorized(new { error = "Account is inactive." });

        // Rotate
        stored.IsRevoked = true;
        var newRefresh = TokenService.CreateRefreshToken();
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

    // ── POST api/auth/switch-tenant/{tenantId} ────────────────────────────────

    [Authorize]
    [HttpPost("switch-tenant/{tenantId:guid}")]
    public async Task<IActionResult> SwitchTenant(Guid tenantId)
    {
        if (User.AppRole() != UserRole.SuperAdmin) return Forbid();

        var tenant = await masterDb.Tenants.FindAsync(tenantId);
        if (tenant is null || !tenant.IsActive)
            return NotFound(new { error = "Tenant not found or inactive." });

        // SuperAdmin lives in their own tenant DB — the middleware already set the resolver
        using var scope = scopeFactory.CreateScope();
        var callerAgreementNumber = int.Parse(
            User.FindFirst(AppClaims.AgreementNumber)!.Value);
        var userManager = GetUserManagerFor(scope, callerAgreementNumber);

        var user = await userManager.FindByIdAsync(User.UserId().ToString());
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
}

public record RegisterTenantRequest(string CompanyName, string AdminName, string Email, string Password);
public record LoginRequest(string Email, string Password);
public record RefreshRequest(string RefreshToken);
public record TokenResponse(string AccessToken, string RefreshToken);
