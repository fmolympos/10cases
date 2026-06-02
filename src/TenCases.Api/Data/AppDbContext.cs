using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Models;

namespace TenCases.Api.Data;

/// <summary>
/// Per-tenant database context. Connected to {agreementNumber}.sqlite,
/// resolved at request time via TenantResolver.
/// Contains all business data for one tenant.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Case> Cases => Set<Case>();
    public DbSet<ApprovalPeriod> ApprovalPeriods => Set<ApprovalPeriod>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Tenant lives in master DB — ignore navigation properties on all entities
        modelBuilder.Entity<User>(e =>
        {
            e.Property(u => u.Role).HasConversion<string>();
            e.Ignore(u => u.Tenant);
            e.HasOne(u => u.Department)
             .WithMany(d => d.Users)
             .HasForeignKey(u => u.DepartmentId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Department>(e =>
        {
            e.Property(d => d.ApprovalCycle).HasConversion<string>();
            e.Property(d => d.EntryMethod).HasConversion<string>();
            e.Ignore(d => d.Tenant);
        });

        modelBuilder.Entity<Case>(e =>
        {
            e.Property(c => c.Status).HasConversion<string>();
            e.Ignore(c => c.Tenant);
            e.HasOne(c => c.CreatedByUser)
             .WithMany()
             .HasForeignKey(c => c.CreatedByUserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApprovalPeriod>(e =>
        {
            e.Property(p => p.Status).HasConversion<string>();
            e.Ignore(p => p.Tenant);
            e.HasOne(p => p.Department)
             .WithMany(d => d.ApprovalPeriods)
             .HasForeignKey(p => p.DepartmentId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(p => p.User)
             .WithMany(u => u.ApprovalPeriods)
             .HasForeignKey(p => p.UserId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(p => p.ApprovedByUser)
             .WithMany()
             .HasForeignKey(p => p.ApprovedByUserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TimeEntry>(e =>
        {
            e.Property(t => t.Hours).HasPrecision(5, 2);
            e.Ignore(t => t.Tenant);
            e.HasOne(t => t.User)
             .WithMany(u => u.TimeEntries)
             .HasForeignKey(t => t.UserId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(t => t.Case)
             .WithMany(c => c.TimeEntries)
             .HasForeignKey(t => t.CaseId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(t => t.ApprovalPeriod)
             .WithMany(p => p.TimeEntries)
             .HasForeignKey(t => t.ApprovalPeriodId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasIndex(a => new { a.TenantId, a.Timestamp });
            e.HasIndex(a => new { a.EntityType, a.EntityId });
        });
    }
}
