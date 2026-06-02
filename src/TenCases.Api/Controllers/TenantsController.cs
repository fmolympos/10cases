using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/tenants")]
[Authorize]
public class TenantsController(
    MasterDbContext db,
    IServiceScopeFactory scopeFactory,
    TenantDbContextFactory tenantFactory) : ControllerBase
{
    // GET api/tenants
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (User.AppRole() != UserRole.SuperAdmin) return Forbid();

        var tenants = await db.Tenants
            .OrderBy(t => t.Name)
            .Select(t => new TenantSummaryDto(
                t.Id, t.Name, t.Slug, t.AgreementNumber, t.IsActive, t.CreatedAt))
            .ToListAsync(ct);

        return Ok(tenants);
    }

    // GET api/tenants/{id} — SuperAdmin any; TenantAdmin own only
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var role = User.AppRole();
        if (role == UserRole.TenantAdmin && User.TenantId() != id) return Forbid();
        if (role != UserRole.SuperAdmin && role != UserRole.TenantAdmin) return Forbid();

        var tenant = await db.Tenants
            .Where(t => t.Id == id)
            .Select(t => new TenantSummaryDto(
                t.Id, t.Name, t.Slug, t.AgreementNumber, t.IsActive, t.CreatedAt))
            .FirstOrDefaultAsync(ct);

        if (tenant is null) return NotFound();
        return Ok(tenant);
    }

    // POST api/tenants
    [HttpPost]
    public async Task<IActionResult> Create(CreateTenantRequest request, CancellationToken ct)
    {
        if (User.AppRole() != UserRole.SuperAdmin) return Forbid();

        var slug = request.CompanyName.ToLowerInvariant()
                         .Replace(" ", "-")
                         .Replace("'", "");

        if (await db.Tenants.AnyAsync(t => t.Slug == slug, ct))
            return Conflict(new { error = "A tenant with that name already exists." });

        var agreementNumber = await GenerateUniqueAgreementNumberAsync(ct);

        var tenant = new Tenant
        {
            Id              = Guid.NewGuid(),
            Name            = request.CompanyName,
            Slug            = slug,
            AgreementNumber = agreementNumber,
            IsActive        = true,
            CreatedAt       = DateTime.UtcNow,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(ct);

        // Create and migrate the new tenant database file
        await tenantFactory.EnsureMigratedAsync(agreementNumber);

        // Open a fresh scope, set resolver BEFORE resolving UserManager
        using var scope      = scopeFactory.CreateScope();
        var resolver         = scope.ServiceProvider.GetRequiredService<TenantResolver>();
        resolver.AgreementNumber = agreementNumber;
        var userManager      = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        var admin = new User
        {
            Id        = Guid.NewGuid(),
            TenantId  = tenant.Id,
            FullName  = request.AdminName,
            Email     = request.AdminEmail,
            UserName  = request.AdminEmail,
            Role      = UserRole.TenantAdmin,
            IsActive  = true,
            CreatedAt = DateTime.UtcNow,
        };

        var result = await userManager.CreateAsync(admin, request.AdminPassword);
        if (!result.Succeeded)
        {
            db.Tenants.Remove(tenant);
            await db.SaveChangesAsync(ct);
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        // Register email → DB routing in master
        db.UserEmailLookups.Add(new UserEmailLookup
        {
            NormalizedEmail = request.AdminEmail.ToUpperInvariant(),
            AgreementNumber = agreementNumber,
        });
        await db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(List), new { },
            new TenantSummaryDto(tenant.Id, tenant.Name, tenant.Slug, tenant.AgreementNumber,
                tenant.IsActive, tenant.CreatedAt));
    }

    // POST api/tenants/{id}/toggle-active
    [HttpPost("{id:guid}/toggle-active")]
    public async Task<IActionResult> ToggleActive(Guid id, CancellationToken ct)
    {
        if (User.AppRole() != UserRole.SuperAdmin) return Forbid();

        var tenant = await db.Tenants.FindAsync([id], ct);
        if (tenant is null) return NotFound();

        tenant.IsActive = !tenant.IsActive;
        await db.SaveChangesAsync(ct);

        return Ok(new { tenant.Id, tenant.IsActive });
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private async Task<int> GenerateUniqueAgreementNumberAsync(CancellationToken ct)
    {
        while (true)
        {
            var candidate = Random.Shared.Next(100001, 1000000);
            if (!await db.Tenants.AnyAsync(t => t.AgreementNumber == candidate, ct))
                return candidate;
        }
    }
}

// ── DTOs ──────────────────────────────────────────────────────────────────────

public record TenantSummaryDto(
    Guid Id,
    string Name,
    string Slug,
    int AgreementNumber,
    bool IsActive,
    DateTime CreatedAt);

public record CreateTenantRequest(
    string CompanyName,
    string AdminName,
    string AdminEmail,
    string AdminPassword);
