using Microsoft.EntityFrameworkCore;
using TenCases.Api.Models;

namespace TenCases.Api.Data;

/// <summary>
/// Fixed database (master.sqlite). Stores only cross-tenant platform data:
/// tenant registry, email-to-database routing, and refresh tokens.
/// </summary>
public class MasterDbContext(DbContextOptions<MasterDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<UserEmailLookup> UserEmailLookups => Set<UserEmailLookup>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(e =>
        {
            e.HasIndex(t => t.Slug).IsUnique();
            e.HasIndex(t => t.AgreementNumber).IsUnique();
            // Navigation collections live in per-tenant DBs — ignore them here
            e.Ignore(t => t.Users);
            e.Ignore(t => t.Departments);
            e.Ignore(t => t.Cases);
            e.Ignore(t => t.ApprovalPeriods);
        });

        modelBuilder.Entity<UserEmailLookup>(e =>
        {
            // Composite PK — same email can belong to multiple tenants
            e.HasKey(u => new { u.NormalizedEmail, u.AgreementNumber });
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasIndex(r => r.Token).IsUnique();
            // User lives in tenant DB — no FK here, just a plain Guid column
        });
    }
}
