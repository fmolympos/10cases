using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;
using TenCases.Api.Services;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/time-entries")]
[Authorize]
public class TimeEntriesController(AppDbContext db, PeriodService periodService) : ControllerBase
{
    // GET api/time-entries?periodId=...
    // Returns all entries for the calling user in a given period.
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] Guid? periodId,
        [FromQuery] DateOnly? startDate,
        [FromQuery] DateOnly? endDate,
        CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var userId = User.UserId();

        var query = db.TimeEntries
            .Where(e => e.TenantId == tenantId && e.UserId == userId);

        if (periodId.HasValue)
            query = query.Where(e => e.ApprovalPeriodId == periodId.Value);

        if (startDate.HasValue)
            query = query.Where(e => e.Date >= startDate.Value);

        if (endDate.HasValue)
            query = query.Where(e => e.Date <= endDate.Value);

        var entries = await query
            .OrderBy(e => e.Date)
            .Select(e => new TimeEntryDto(
                e.Id, e.CaseId, e.Case.Name, e.ApprovalPeriodId,
                e.Date, e.Hours,
                e.SalaryPartId, e.SalaryPart != null ? e.SalaryPart.Name : null,
                e.CostPrice, e.SalesPrice,
                e.Note, e.CreatedAt, e.UpdatedAt))
            .ToListAsync(ct);

        return Ok(entries);
    }

    // GET api/time-entries/{id}
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var entry = await db.TimeEntries
            .Include(e => e.Case)
            .Include(e => e.SalaryPart)
            .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == User.TenantId(), ct);

        if (entry is null) return NotFound();
        if (entry.UserId != User.UserId()) return Forbid();

        return Ok(ToDto(entry));

    }

    // POST api/time-entries
    [HttpPost]
    public async Task<IActionResult> Create(CreateTimeEntryRequest request, CancellationToken ct)
    {
        var tenantId    = User.TenantId();
        var userId      = User.UserId();
        var deptIds     = User.DepartmentIds();

        if (deptIds.Count == 0)
            return BadRequest(new { error = "User must belong to at least one department to register time." });

        // Employees and Managers may not register time in the future
        var role = User.AppRole();
        if (role is UserRole.Employee or UserRole.Manager &&
            request.Date > DateOnly.FromDateTime(DateTime.UtcNow))
            return BadRequest(new { error = "Time entries cannot be registered for future dates." });

        // If user has multiple departments, a departmentId must be specified in the request
        Guid effectiveDeptId;
        if (deptIds.Count == 1)
        {
            effectiveDeptId = deptIds[0];
        }
        else if (request.DepartmentId.HasValue && deptIds.Contains(request.DepartmentId.Value))
        {
            effectiveDeptId = request.DepartmentId.Value;
        }
        else
        {
            return BadRequest(new
            {
                error = "You belong to multiple departments. Specify which one to register time for.",
                departmentIds = deptIds,
            });
        }

        // Verify case belongs to tenant and is active
        var @case = await db.Cases.FirstOrDefaultAsync(
            c => c.Id == request.CaseId && c.TenantId == tenantId && c.Status == CaseStatus.Active, ct);
        if (@case is null)
            return BadRequest(new { error = "Case not found or not active." });

        // Resolve or create the period for this date
        var period = await periodService.GetOrCreateAsync(
            tenantId, userId, effectiveDeptId, request.Date, ct);

        if (period.Status != PeriodStatus.Open)
            return Conflict(new { error = $"Period is {period.Status} and cannot be modified." });

        // ── Resolve salary part prices ────────────────────────────────────────
        // Priority: (1) UserSalaryPart override, (2) SalaryPart default, (3) zeros
        Guid?   resolvedSalaryPartId = null;
        decimal resolvedCostPrice    = 0;
        decimal resolvedSalesPrice   = 0;
        string? resolvedPartName     = null;

        if (request.SalaryPartId.HasValue)
        {
            // Caller specified a salary part — look for user-level override first
            var usp = await db.UserSalaryParts
                .Include(x => x.SalaryPart)
                .FirstOrDefaultAsync(
                    x => x.UserId == userId && x.SalaryPartId == request.SalaryPartId.Value, ct);

            if (usp is not null)
            {
                resolvedSalaryPartId = usp.SalaryPartId;
                resolvedCostPrice    = usp.CostPrice;
                resolvedSalesPrice   = usp.SalesPrice;
                resolvedPartName     = usp.SalaryPart.Name;
            }
            else
            {
                // No user-level assignment; fall back to salary part defaults
                var sp = await db.SalaryParts.FirstOrDefaultAsync(
                    s => s.Id == request.SalaryPartId.Value && s.TenantId == tenantId, ct);
                if (sp is not null)
                {
                    resolvedSalaryPartId = sp.Id;
                    resolvedCostPrice    = sp.CostPrice;
                    resolvedSalesPrice   = sp.SalesPrice;
                    resolvedPartName     = sp.Name;
                }
            }
        }
        else
        {
            // No salary part specified — auto-resolve from user's single assignment (if any)
            var userParts = await db.UserSalaryParts
                .Include(x => x.SalaryPart)
                .Where(x => x.UserId == userId && x.SalaryPart.TenantId == tenantId && x.SalaryPart.IsActive)
                .ToListAsync(ct);

            if (userParts.Count == 1)
            {
                var usp = userParts[0];
                resolvedSalaryPartId = usp.SalaryPartId;
                resolvedCostPrice    = usp.CostPrice;
                resolvedSalesPrice   = usp.SalesPrice;
                resolvedPartName     = usp.SalaryPart.Name;
            }
            // If 0 or >1 salary parts and none specified, prices stay at 0
        }

        var entry = new TimeEntry
        {
            Id               = Guid.NewGuid(),
            TenantId         = tenantId,
            UserId           = userId,
            CaseId           = request.CaseId,
            ApprovalPeriodId = period.Id,
            Date             = request.Date,
            Hours            = request.Hours,
            SalaryPartId     = resolvedSalaryPartId,
            CostPrice        = resolvedCostPrice,
            SalesPrice       = resolvedSalesPrice,
            Note             = request.Note,
            CreatedAt        = DateTime.UtcNow,
            UpdatedAt        = DateTime.UtcNow,
        };

        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(Get), new { id = entry.Id },
            new TimeEntryDto(entry.Id, entry.CaseId, @case.Name, period.Id,
                entry.Date, entry.Hours,
                resolvedSalaryPartId, resolvedPartName,
                resolvedCostPrice, resolvedSalesPrice,
                entry.Note, entry.CreatedAt, entry.UpdatedAt));
    }

    // PUT api/time-entries/{id}
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateTimeEntryRequest request, CancellationToken ct)
    {
        var entry = await db.TimeEntries
            .Include(e => e.ApprovalPeriod)
            .Include(e => e.Case)
            .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == User.TenantId(), ct);

        if (entry is null) return NotFound();
        if (entry.UserId != User.UserId()) return Forbid();
        if (entry.ApprovalPeriod.Status != PeriodStatus.Open)
            return Conflict(new { error = $"Period is {entry.ApprovalPeriod.Status} and cannot be modified." });

        // Employees and Managers may not register time in the future
        var updateRole = User.AppRole();
        if (updateRole is UserRole.Employee or UserRole.Manager &&
            entry.Date > DateOnly.FromDateTime(DateTime.UtcNow))
            return BadRequest(new { error = "Time entries cannot be registered for future dates." });

        if (request.CaseId.HasValue)
        {
            var @case = await db.Cases.FirstOrDefaultAsync(
                c => c.Id == request.CaseId.Value && c.TenantId == User.TenantId() && c.Status == CaseStatus.Active, ct);
            if (@case is null)
                return BadRequest(new { error = "Case not found or not active." });
            entry.CaseId = request.CaseId.Value;
        }

        if (request.Hours.HasValue) entry.Hours = request.Hours.Value;
        if (request.Note is not null) entry.Note = request.Note;
        entry.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return Ok(ToDto(entry));
    }

    // DELETE api/time-entries/{id}
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var entry = await db.TimeEntries
            .Include(e => e.ApprovalPeriod)
            .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == User.TenantId(), ct);

        if (entry is null) return NotFound();
        if (entry.UserId != User.UserId()) return Forbid();
        if (entry.ApprovalPeriod.Status != PeriodStatus.Open)
            return Conflict(new { error = $"Period is {entry.ApprovalPeriod.Status} and cannot be modified." });

        db.TimeEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static TimeEntryDto ToDto(TimeEntry e) =>
        new(e.Id, e.CaseId, e.Case.Name, e.ApprovalPeriodId,
            e.Date, e.Hours,
            e.SalaryPartId, e.SalaryPart?.Name,
            e.CostPrice, e.SalesPrice,
            e.Note, e.CreatedAt, e.UpdatedAt);
}

public record TimeEntryDto(
    Guid Id, Guid CaseId, string CaseName, Guid ApprovalPeriodId,
    DateOnly Date, decimal Hours,
    Guid? SalaryPartId, string? SalaryPartName,
    decimal CostPrice, decimal SalesPrice,
    string? Note,
    DateTime CreatedAt, DateTime UpdatedAt);

public record CreateTimeEntryRequest(
    Guid CaseId, DateOnly Date, decimal Hours,
    string? Note, Guid? DepartmentId,
    Guid? SalaryPartId = null);

public record UpdateTimeEntryRequest(Guid? CaseId, decimal? Hours, string? Note);
