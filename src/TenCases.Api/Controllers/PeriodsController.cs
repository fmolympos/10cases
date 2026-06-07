using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/periods")]
[Authorize]
public class PeriodsController(AppDbContext db) : ControllerBase
{
    // GET api/periods — current user's own periods
    [HttpGet]
    public async Task<IActionResult> ListMine(
        [FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var userId = User.UserId();

        var query = db.ApprovalPeriods
            .Where(p => p.TenantId == tenantId && p.UserId == userId);

        if (year.HasValue)
            query = query.Where(p => p.PeriodStart.Year == year.Value);
        if (month.HasValue)
            query = query.Where(p => p.PeriodStart.Month == month.Value);

        var periods = await query
            .Include(p => p.User)
            .OrderByDescending(p => p.PeriodStart)
            .Select(p => ToPeriodSummary(p))
            .ToListAsync(ct);

        return Ok(periods);
    }

    // GET api/periods/team — manager sees all periods for their department
    [HttpGet("team")]
    public async Task<IActionResult> ListTeam(
        [FromQuery] int? year, [FromQuery] int? month,
        [FromQuery] PeriodStatus? status, CancellationToken ct)
    {
        if (!User.IsManagerOrAbove())
            return Forbid();

        var tenantId = User.TenantId();
        var departmentId = User.DepartmentId();

        var query = db.ApprovalPeriods
            .Where(p => p.TenantId == tenantId);

        // Managers see all their departments; TenantAdmin/SuperAdmin see everything
        if (User.AppRole() == UserRole.Manager)
        {
            var managerDeptIds = User.DepartmentIds();
            if (departmentId.HasValue)
                query = query.Where(p => p.DepartmentId == departmentId.Value);
            else if (managerDeptIds.Count > 0)
                query = query.Where(p => managerDeptIds.Contains(p.DepartmentId));
        }

        if (year.HasValue)
            query = query.Where(p => p.PeriodStart.Year == year.Value);
        if (month.HasValue)
            query = query.Where(p => p.PeriodStart.Month == month.Value);
        if (status.HasValue)
            query = query.Where(p => p.Status == status.Value);

        var periods = await query
            .Include(p => p.User)
            .OrderByDescending(p => p.PeriodStart)
            .Select(p => ToPeriodSummary(p))
            .ToListAsync(ct);

        return Ok(periods);
    }

    // GET api/periods/{id}
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var period = await db.ApprovalPeriods
            .Include(p => p.User)
            .Include(p => p.TimeEntries).ThenInclude(e => e.Case)
            .Include(p => p.TimeEntries).ThenInclude(e => e.SalaryPart)
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == User.TenantId(), ct);

        if (period is null) return NotFound();

        // Employees can only see their own periods
        if (!User.IsManagerOrAbove() && period.UserId != User.UserId())
            return Forbid();

        return Ok(new PeriodDetailDto(
            period.Id, period.UserId, period.User?.FullName ?? "",
            period.DepartmentId,
            period.PeriodStart, period.PeriodEnd, period.Status,
            period.ApprovedByUserId, period.ApprovedAt, period.RejectionNote,
            period.TimeEntries.Select(e => new TimeEntryDto(
                e.Id, e.CaseId, e.Case.Name, e.ApprovalPeriodId,
                e.Date, e.Hours,
                e.SalaryPartId, e.SalaryPart?.Name,
                e.CostPrice, e.SalesPrice,
                e.Note, e.CreatedAt, e.UpdatedAt)).ToList()));
    }

    // POST api/periods/{id}/submit — employee submits their period for approval
    [HttpPost("{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, CancellationToken ct)
    {
        var period = await db.ApprovalPeriods
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == User.TenantId(), ct);

        if (period is null) return NotFound();
        if (period.UserId != User.UserId()) return Forbid();
        if (period.Status != PeriodStatus.Open)
            return Conflict(new { error = $"Period is already {period.Status}." });

        var hasEntries = await db.TimeEntries.AnyAsync(e => e.ApprovalPeriodId == id, ct);
        if (!hasEntries)
            return BadRequest(new { error = "Cannot submit an empty period." });

        period.Status = PeriodStatus.Submitted;
        await db.SaveChangesAsync(ct);

        return Ok(ToPeriodSummary(period));
    }

    // POST api/periods/{id}/approve — manager approves; locks all entries
    [HttpPost("{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, CancellationToken ct)
    {
        if (!User.IsManagerOrAbove()) return Forbid();

        var period = await db.ApprovalPeriods
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == User.TenantId(), ct);

        if (period is null) return NotFound();
        if (!CanManagePeriod(period)) return Forbid();
        if (period.Status != PeriodStatus.Submitted)
            return Conflict(new { error = $"Period must be Submitted to approve. Current status: {period.Status}." });

        period.Status = PeriodStatus.Approved;
        period.ApprovedByUserId = User.UserId();
        period.ApprovedAt = DateTime.UtcNow;
        period.RejectionNote = null;

        await db.SaveChangesAsync(ct);
        return Ok(ToPeriodSummary(period));
    }

    // POST api/periods/{id}/reject — manager rejects; re-opens for editing
    [HttpPost("{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, RejectRequest request, CancellationToken ct)
    {
        if (!User.IsManagerOrAbove()) return Forbid();

        var period = await db.ApprovalPeriods
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == User.TenantId(), ct);

        if (period is null) return NotFound();
        if (!CanManagePeriod(period)) return Forbid();
        if (period.Status != PeriodStatus.Submitted)
            return Conflict(new { error = $"Period must be Submitted to reject. Current status: {period.Status}." });

        period.Status = PeriodStatus.Open;
        period.RejectionNote = request.Note;
        period.ApprovedByUserId = null;
        period.ApprovedAt = null;

        await db.SaveChangesAsync(ct);
        return Ok(ToPeriodSummary(period));
    }

    // Managers can only act on their own department's periods;
    // TenantAdmin/SuperAdmin can act on any period in the tenant.
    private bool CanManagePeriod(ApprovalPeriod period)
    {
        var role = User.AppRole();
        if (role is UserRole.TenantAdmin or UserRole.SuperAdmin) return true;
        return User.DepartmentIds().Contains(period.DepartmentId);
    }

    private static PeriodSummaryDto ToPeriodSummary(ApprovalPeriod p) =>
        new(p.Id, p.UserId, p.User?.FullName ?? "",
            p.DepartmentId, p.PeriodStart, p.PeriodEnd,
            p.Status, p.ApprovedByUserId, p.ApprovedAt, p.RejectionNote);
}

public record PeriodSummaryDto(
    Guid Id, Guid UserId, string EmployeeName, Guid DepartmentId,
    DateOnly PeriodStart, DateOnly PeriodEnd,
    PeriodStatus Status,
    Guid? ApprovedByUserId, DateTime? ApprovedAt, string? RejectionNote);

public record PeriodDetailDto(
    Guid Id, Guid UserId, string EmployeeName, Guid DepartmentId,
    DateOnly PeriodStart, DateOnly PeriodEnd,
    PeriodStatus Status,
    Guid? ApprovedByUserId, DateTime? ApprovedAt, string? RejectionNote,
    List<TimeEntryDto> Entries);

public record RejectRequest(string Note);
