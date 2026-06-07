using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Models;

namespace TenCases.Api.Services;

// ── DTOs ─────────────────────────────────────────────────────────────────────

public record HoursByEmployeeRow(
    Guid UserId,
    string FullName,
    string Email,
    Guid DepartmentId,
    string DepartmentName,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    PeriodStatus PeriodStatus,
    decimal TotalHours);

public record HoursByCaseRow(
    Guid CaseId,
    string CaseName,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    int EntryCount,
    decimal TotalHours);

public record ApprovalStatusRow(
    Guid UserId,
    string FullName,
    string Email,
    Guid DepartmentId,
    string DepartmentName,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    PeriodStatus Status,
    decimal TotalHours,
    DateTime? ApprovedAt);

// ── Filters ───────────────────────────────────────────────────────────────────

public record ReportFilter(
    Guid TenantId,
    Guid? DepartmentId,
    int? Year,
    int? Month,
    Guid? UserId,
    Guid? CaseId);

// ── Service ───────────────────────────────────────────────────────────────────

public class ReportService(AppDbContext db)
{
    // Hours per employee per period
    public async Task<List<HoursByEmployeeRow>> HoursByEmployeeAsync(
        ReportFilter f, CancellationToken ct = default)
    {
        // Step 1: flat period rows (no aggregation — EF translates this cleanly)
        var periodQuery = db.ApprovalPeriods
            .Where(p => p.TenantId == f.TenantId);

        periodQuery = ApplyDepartmentFilter(periodQuery, f.DepartmentId);
        if (f.Year.HasValue)   periodQuery = periodQuery.Where(p => p.PeriodStart.Year  == f.Year);
        if (f.Month.HasValue)  periodQuery = periodQuery.Where(p => p.PeriodStart.Month == f.Month);
        if (f.UserId.HasValue) periodQuery = periodQuery.Where(p => p.UserId == f.UserId);

        var periods = await periodQuery
            .Select(p => new
            {
                p.Id,
                p.UserId,
                FullName       = p.User.FullName,
                Email          = p.User.Email!,
                p.DepartmentId,
                DepartmentName = p.Department.Name,
                p.PeriodStart,
                p.PeriodEnd,
                p.Status,
            })
            .ToListAsync(ct);

        if (periods.Count == 0) return [];

        // Step 2: sum hours per period in a single query
        var periodIds = periods.Select(p => p.Id).ToList();
        var hoursByPeriod = await db.TimeEntries
            .Where(e => periodIds.Contains(e.ApprovalPeriodId))
            .GroupBy(e => e.ApprovalPeriodId)
            .Select(g => new { PeriodId = g.Key, Total = g.Sum(e => e.Hours) })
            .ToDictionaryAsync(x => x.PeriodId, x => x.Total, ct);

        // Step 3: join in memory
        return periods
            .Select(p => new HoursByEmployeeRow(
                p.UserId,
                p.FullName,
                p.Email,
                p.DepartmentId,
                p.DepartmentName,
                p.PeriodStart,
                p.PeriodEnd,
                p.Status,
                hoursByPeriod.GetValueOrDefault(p.Id, 0m)))
            .OrderBy(r => r.PeriodStart)
            .ThenBy(r => r.FullName)
            .ToList();
    }

    // Hours per case per period
    public async Task<List<HoursByCaseRow>> HoursByCaseAsync(
        ReportFilter f, CancellationToken ct = default)
    {
        var entryQuery = db.TimeEntries
            .Where(e => e.TenantId == f.TenantId);

        if (f.DepartmentId.HasValue)
            entryQuery = entryQuery.Where(e =>
                e.User.Departments.Any(d => d.Id == f.DepartmentId.Value));
        if (f.Year.HasValue)
            entryQuery = entryQuery.Where(e => e.ApprovalPeriod.PeriodStart.Year  == f.Year);
        if (f.Month.HasValue)
            entryQuery = entryQuery.Where(e => e.ApprovalPeriod.PeriodStart.Month == f.Month);
        if (f.CaseId.HasValue)
            entryQuery = entryQuery.Where(e => e.CaseId == f.CaseId);

        // Flat projection, then group in memory
        var flat = await entryQuery
            .Select(e => new
            {
                e.CaseId,
                CaseName    = e.Case.Name,
                PeriodStart = e.ApprovalPeriod.PeriodStart,
                PeriodEnd   = e.ApprovalPeriod.PeriodEnd,
                e.Hours,
            })
            .ToListAsync(ct);

        return flat
            .GroupBy(e => new { e.CaseId, e.CaseName, e.PeriodStart, e.PeriodEnd })
            .Select(g => new HoursByCaseRow(
                g.Key.CaseId,
                g.Key.CaseName,
                g.Key.PeriodStart,
                g.Key.PeriodEnd,
                g.Count(),
                g.Sum(e => e.Hours)))
            .OrderBy(r => r.PeriodStart)
            .ThenBy(r => r.CaseName)
            .ToList();
    }

    // Approval status overview
    public async Task<List<ApprovalStatusRow>> ApprovalStatusAsync(
        ReportFilter f, CancellationToken ct = default)
    {
        var periodQuery = db.ApprovalPeriods
            .Where(p => p.TenantId == f.TenantId);

        periodQuery = ApplyDepartmentFilter(periodQuery, f.DepartmentId);
        if (f.Year.HasValue)   periodQuery = periodQuery.Where(p => p.PeriodStart.Year  == f.Year);
        if (f.Month.HasValue)  periodQuery = periodQuery.Where(p => p.PeriodStart.Month == f.Month);
        if (f.UserId.HasValue) periodQuery = periodQuery.Where(p => p.UserId == f.UserId);

        var periods = await periodQuery
            .Select(p => new
            {
                p.Id,
                p.UserId,
                FullName       = p.User.FullName,
                Email          = p.User.Email!,
                p.DepartmentId,
                DepartmentName = p.Department.Name,
                p.PeriodStart,
                p.PeriodEnd,
                p.Status,
                p.ApprovedAt,
            })
            .ToListAsync(ct);

        if (periods.Count == 0) return [];

        var periodIds = periods.Select(p => p.Id).ToList();
        var hoursByPeriod = await db.TimeEntries
            .Where(e => periodIds.Contains(e.ApprovalPeriodId))
            .GroupBy(e => e.ApprovalPeriodId)
            .Select(g => new { PeriodId = g.Key, Total = g.Sum(e => e.Hours) })
            .ToDictionaryAsync(x => x.PeriodId, x => x.Total, ct);

        return periods
            .Select(p => new ApprovalStatusRow(
                p.UserId,
                p.FullName,
                p.Email,
                p.DepartmentId,
                p.DepartmentName,
                p.PeriodStart,
                p.PeriodEnd,
                p.Status,
                hoursByPeriod.GetValueOrDefault(p.Id, 0m),
                p.ApprovedAt))
            .OrderBy(r => r.PeriodStart)
            .ThenBy(r => r.DepartmentName)
            .ThenBy(r => r.FullName)
            .ToList();
    }

    private static IQueryable<ApprovalPeriod> ApplyDepartmentFilter(
        IQueryable<ApprovalPeriod> q, Guid? departmentId) =>
        departmentId.HasValue ? q.Where(p => p.DepartmentId == departmentId) : q;
}
