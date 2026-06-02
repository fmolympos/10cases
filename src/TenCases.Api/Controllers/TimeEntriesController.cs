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
    public async Task<IActionResult> List([FromQuery] Guid? periodId, CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var userId = User.UserId();

        var query = db.TimeEntries
            .Where(e => e.TenantId == tenantId && e.UserId == userId);

        if (periodId.HasValue)
            query = query.Where(e => e.ApprovalPeriodId == periodId.Value);

        var entries = await query
            .OrderBy(e => e.Date)
            .Select(e => new TimeEntryDto(
                e.Id, e.CaseId, e.Case.Name, e.ApprovalPeriodId,
                e.Date, e.Hours, e.Note, e.CreatedAt, e.UpdatedAt))
            .ToListAsync(ct);

        return Ok(entries);
    }

    // GET api/time-entries/{id}
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var entry = await db.TimeEntries
            .Include(e => e.Case)
            .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == User.TenantId(), ct);

        if (entry is null) return NotFound();
        if (entry.UserId != User.UserId()) return Forbid();

        return Ok(ToDto(entry));
    }

    // POST api/time-entries
    [HttpPost]
    public async Task<IActionResult> Create(CreateTimeEntryRequest request, CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var userId = User.UserId();
        var departmentId = User.DepartmentId();

        if (departmentId is null)
            return BadRequest(new { error = "User must belong to a department to register time." });

        // Verify case belongs to tenant and is active
        var @case = await db.Cases.FirstOrDefaultAsync(
            c => c.Id == request.CaseId && c.TenantId == tenantId && c.Status == CaseStatus.Active, ct);
        if (@case is null)
            return BadRequest(new { error = "Case not found or not active." });

        // Resolve or create the period for this date
        var period = await periodService.GetOrCreateAsync(
            tenantId, userId, departmentId.Value, request.Date, ct);

        if (period.Status != PeriodStatus.Open)
            return Conflict(new { error = $"Period is {period.Status} and cannot be modified." });

        var entry = new TimeEntry
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = userId,
            CaseId = request.CaseId,
            ApprovalPeriodId = period.Id,
            Date = request.Date,
            Hours = request.Hours,
            Note = request.Note,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(Get), new { id = entry.Id },
            new TimeEntryDto(entry.Id, entry.CaseId, @case.Name, period.Id,
                entry.Date, entry.Hours, entry.Note, entry.CreatedAt, entry.UpdatedAt));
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
            e.Date, e.Hours, e.Note, e.CreatedAt, e.UpdatedAt);
}

public record TimeEntryDto(
    Guid Id, Guid CaseId, string CaseName, Guid ApprovalPeriodId,
    DateOnly Date, decimal Hours, string? Note,
    DateTime CreatedAt, DateTime UpdatedAt);

public record CreateTimeEntryRequest(Guid CaseId, DateOnly Date, decimal Hours, string? Note);
public record UpdateTimeEntryRequest(Guid? CaseId, decimal? Hours, string? Note);
