using Microsoft.AspNetCore.Identity;
using TenCases.Api.Models;

namespace TenCases.Api.Data;

public static class DevSeeder
{
    private const string AdminEmail    = "admin@tencases.dev";
    private const string AdminPassword = "Admin1234!";
    private const int    PlatformAgreementNumber = 100001;

    public static async Task SeedAsync(IServiceProvider services)
    {
        var logger    = services.GetRequiredService<ILogger<MasterDbContext>>();
        var masterDb  = services.GetRequiredService<MasterDbContext>();
        var factory   = services.GetRequiredService<TenantDbContextFactory>();

        // ── 1. Ensure platform tenant exists in master ────────────────────────
        if (masterDb.Tenants.Any())
        {
            logger.LogInformation("DevSeeder: master already seeded, skipping.");
            return;
        }

        logger.LogInformation("DevSeeder: seeding master + platform tenant DB…");

        var tenant = new Tenant
        {
            Id              = Guid.NewGuid(),
            Name            = "Platform",
            Slug            = "platform",
            AgreementNumber = PlatformAgreementNumber,
            IsActive        = true,
            CreatedAt       = DateTime.UtcNow,
        };
        masterDb.Tenants.Add(tenant);
        await masterDb.SaveChangesAsync();

        // ── 2. Create + migrate the platform tenant database ──────────────────
        await factory.EnsureMigratedAsync(PlatformAgreementNumber);

        // ── 3. Create the super-admin user in the tenant DB ───────────────────
        // Create a child scope and set TenantResolver BEFORE resolving UserManager,
        // so AppDbContext is constructed with the correct connection string.
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();
        using var tenantScope  = scopeFactory.CreateScope();
        var resolver = tenantScope.ServiceProvider.GetRequiredService<TenantResolver>();
        resolver.AgreementNumber = PlatformAgreementNumber;
        var userManager = tenantScope.ServiceProvider.GetRequiredService<UserManager<User>>();

        var superAdmin = new User
        {
            Id        = Guid.NewGuid(),
            TenantId  = tenant.Id,
            FullName  = "Super Admin",
            Email     = AdminEmail,
            UserName  = AdminEmail,
            Role      = UserRole.SuperAdmin,
            IsActive  = true,
            CreatedAt = DateTime.UtcNow,
        };

        var result = await userManager.CreateAsync(superAdmin, AdminPassword);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            logger.LogError("DevSeeder: failed to create super admin — {Errors}", errors);
            throw new InvalidOperationException($"DevSeeder failed: {errors}");
        }

        // ── 4. Register the email in master so login routing works ────────────
        masterDb.UserEmailLookups.Add(new UserEmailLookup
        {
            NormalizedEmail = AdminEmail.ToUpperInvariant(),
            AgreementNumber = PlatformAgreementNumber,
        });
        await masterDb.SaveChangesAsync();

        logger.LogInformation(
            "DevSeeder: created {Email} in {AgreementNumber}.sqlite",
            AdminEmail, PlatformAgreementNumber);
    }
}
