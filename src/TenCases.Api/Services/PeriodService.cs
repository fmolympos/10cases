using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Models;

namespace TenCases.Api.Services;

/// <summary>
/// Resolves or creates the ApprovalPeriod that owns a given date for a given user.
/// Period boundaries follow the department's ApprovalCycle setting.
/// </summary>
public class PeriodService(AppDbContext db)
{
    public async Task<ApprovalPeriod> GetOrCreateAsync(
        Guid tenantId, Guid userId, Guid departmentId, DateOnly date,
        CancellationToken ct = default)
    {
        var department = await db.Departments.FindAsync([departmentId], ct)
            ?? throw new InvalidOperationException("Department not found.");

        var (start, end) = GetPeriodBounds(date, department.ApprovalCycle);

        var existing = await db.ApprovalPeriods.FirstOrDefaultAsync(
            p => p.TenantId == tenantId
              && p.UserId == userId
              && p.DepartmentId == departmentId
              && p.PeriodStart == start
              && p.PeriodEnd == end,
            ct);

        if (existing is not null)
            return existing;

        var period = new ApprovalPeriod
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            DepartmentId = departmentId,
            UserId = userId,
            PeriodStart = start,
            PeriodEnd = end,
            Status = PeriodStatus.Open,
            CreatedAt = DateTime.UtcNow,
        };

        db.ApprovalPeriods.Add(period);
        await db.SaveChangesAsync(ct);
        return period;
    }

    public static (DateOnly Start, DateOnly End) GetPeriodBounds(DateOnly date, ApprovalCycle cycle) =>
        cycle switch
        {
            ApprovalCycle.Monthly => (
                new DateOnly(date.Year, date.Month, 1),
                new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month))),
            ApprovalCycle.Weekly => (
                date.AddDays(-(int)date.DayOfWeek == 0 ? 6 : (int)date.DayOfWeek - 1), // Monday
                date.AddDays(-(int)date.DayOfWeek == 0 ? 0 : 7 - (int)date.DayOfWeek)), // Sunday
            _ => throw new ArgumentOutOfRangeException(nameof(cycle))
        };
}
