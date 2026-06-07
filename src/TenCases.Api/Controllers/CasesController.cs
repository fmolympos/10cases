using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/cases")]
[Authorize]
public class CasesController(AppDbContext db) : ControllerBase
{
    // GET api/cases?departmentId=...&status=Active
    // Employees/Managers: filter by their own department if no explicit filter is given.
    // TenantAdmin/SuperAdmin: return all cases in the tenant.
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] Guid? departmentId,
        [FromQuery] CaseStatus? status,
        CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var role     = User.AppRole();

        // Resolve effective department filter
        Guid? effectiveDeptId = departmentId;
        if (effectiveDeptId is null &&
            role is UserRole.Employee or UserRole.Manager)
        {
            effectiveDeptId = User.DepartmentId();
        }

        var query = db.Cases
            .Include(c => c.Departments)
            .Where(c => c.TenantId == tenantId);

        if (effectiveDeptId.HasValue)
            query = query.Where(c => c.Departments.Any(d => d.Id == effectiveDeptId.Value));

        if (status.HasValue)
            query = query.Where(c => c.Status == status.Value);

        var cases = await query
            .OrderBy(c => c.CaseNo)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

        return Ok(cases);
    }

    // GET api/cases/{id}
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var c = await db.Cases
            .Include(c => c.Departments)
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == User.TenantId(), ct);
        if (c is null) return NotFound();
        return Ok(ToDto(c));
    }

    // POST api/cases
    [HttpPost]
    public async Task<IActionResult> Create(CreateCaseRequest request, CancellationToken ct)
    {
        var tenantId = User.TenantId();

        if (await db.Cases.AnyAsync(c => c.TenantId == tenantId && c.CaseNo == request.CaseNo, ct))
            return Conflict(new { error = $"Case number '{request.CaseNo}' already exists." });

        var departments = await ResolveDepartmentsAsync(tenantId, request.DepartmentIds, ct);

        var @case = new Case
        {
            Id              = Guid.NewGuid(),
            TenantId        = tenantId,
            CreatedByUserId = User.UserId(),
            CaseNo          = request.CaseNo,
            Name            = request.Name,
            Description     = request.Description,
            StartDate       = request.StartDate,
            EndDate         = request.EndDate,
            Status          = CaseStatus.Active,
            Departments     = departments,
            CreatedAt       = DateTime.UtcNow,
        };

        db.Cases.Add(@case);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = @case.Id }, ToDto(@case));
    }

    // PUT api/cases/{id}
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateCaseRequest request, CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var @case = await db.Cases
            .Include(c => c.Departments)
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, ct);
        if (@case is null) return NotFound();

        if (request.CaseNo != @case.CaseNo &&
            await db.Cases.AnyAsync(c => c.TenantId == tenantId && c.CaseNo == request.CaseNo && c.Id != id, ct))
            return Conflict(new { error = $"Case number '{request.CaseNo}' already exists." });

        @case.CaseNo      = request.CaseNo;
        @case.Name        = request.Name;
        @case.Description = request.Description;
        @case.StartDate   = request.StartDate;
        @case.EndDate     = request.EndDate;
        @case.Status      = request.Status;

        // Replace departments
        var departments = await ResolveDepartmentsAsync(tenantId, request.DepartmentIds, ct);
        @case.Departments.Clear();
        foreach (var d in departments) @case.Departments.Add(d);

        await db.SaveChangesAsync(ct);
        return Ok(ToDto(@case));
    }

    // DELETE api/cases/{id}
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var @case = await db.Cases
            .Include(c => c.Departments)
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == User.TenantId(), ct);
        if (@case is null) return NotFound();

        var hasEntries = await db.TimeEntries.AnyAsync(e => e.CaseId == id, ct);
        if (hasEntries)
            return Conflict(new { error = "Cannot delete a case that has time entries. Archive it instead." });

        db.Cases.Remove(@case);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private async Task<List<Department>> ResolveDepartmentsAsync(
        Guid tenantId, List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        return await db.Departments
            .Where(d => d.TenantId == tenantId && ids.Contains(d.Id))
            .ToListAsync(ct);
    }

    private static CaseDto ToDto(Case c) => new(
        c.Id, c.CaseNo, c.Name, c.Description,
        c.StartDate, c.EndDate, c.Status,
        c.Departments.Select(d => new DeptRef(d.Id, d.Name)).ToList());
}

public record DeptRef(Guid Id, string Name);

public record CaseDto(
    Guid Id,
    string CaseNo,
    string Name,
    string? Description,
    DateTime? StartDate,
    DateTime? EndDate,
    CaseStatus Status,
    List<DeptRef> Departments);

public record CreateCaseRequest(
    string CaseNo,
    string Name,
    string? Description,
    DateTime? StartDate,
    DateTime? EndDate,
    List<Guid> DepartmentIds);

public record UpdateCaseRequest(
    string CaseNo,
    string Name,
    string? Description,
    DateTime? StartDate,
    DateTime? EndDate,
    CaseStatus Status,
    List<Guid> DepartmentIds);
