using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/salary-parts")]
[Authorize]
public class SalaryPartsController(AppDbContext db) : ControllerBase
{
    private bool CanManage => User.AppRole() is UserRole.TenantAdmin or UserRole.SuperAdmin;

    // ── Salary part catalogue ────────────────────────────────────────────────

    // GET api/salary-parts
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var parts = await db.SalaryParts
            .Where(s => s.TenantId == tenantId)
            .OrderBy(s => s.Name)
            .Select(s => ToDto(s))
            .ToListAsync(ct);
        return Ok(parts);
    }

    // GET api/salary-parts/{id}
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var s = await db.SalaryParts.FirstOrDefaultAsync(
            s => s.Id == id && s.TenantId == User.TenantId(), ct);
        return s is null ? NotFound() : Ok(ToDto(s));
    }

    // POST api/salary-parts
    [HttpPost]
    public async Task<IActionResult> Create(SalaryPartRequest req, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var part = new SalaryPart
        {
            Id         = Guid.NewGuid(),
            TenantId   = User.TenantId(),
            Name       = req.Name,
            CostPrice  = req.CostPrice,
            SalesPrice = req.SalesPrice,
            IsActive   = true,
            CreatedAt  = DateTime.UtcNow,
        };
        db.SalaryParts.Add(part);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = part.Id }, ToDto(part));
    }

    // PUT api/salary-parts/{id}
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, SalaryPartRequest req, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var part = await db.SalaryParts.FirstOrDefaultAsync(
            s => s.Id == id && s.TenantId == User.TenantId(), ct);
        if (part is null) return NotFound();

        part.Name       = req.Name;
        part.CostPrice  = req.CostPrice;
        part.SalesPrice = req.SalesPrice;
        part.IsActive   = req.IsActive;
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(part));
    }

    // DELETE api/salary-parts/{id}
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var part = await db.SalaryParts
            .Include(s => s.UserSalaryParts)
            .FirstOrDefaultAsync(s => s.Id == id && s.TenantId == User.TenantId(), ct);
        if (part is null) return NotFound();

        if (part.UserSalaryParts.Count > 0)
            return Conflict(new { error = "Cannot delete a salary part that is assigned to users. Deactivate it instead." });

        db.SalaryParts.Remove(part);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── Per-user assignment (with price overrides) ───────────────────────────

    // GET api/salary-parts/my  — returns the calling user's own salary part assignments
    [HttpGet("my")]
    public async Task<IActionResult> GetMy(CancellationToken ct)
    {
        var userId   = User.UserId();
        var tenantId = User.TenantId();

        var assignments = await db.UserSalaryParts
            .Where(usp => usp.UserId == userId && usp.SalaryPart.TenantId == tenantId && usp.SalaryPart.IsActive)
            .Include(usp => usp.SalaryPart)
            .OrderBy(usp => usp.SalaryPart.Name)
            .ToListAsync(ct);

        return Ok(assignments.Select(usp => ToAssignmentDto(usp)).ToList());
    }

    // GET api/salary-parts/user/{userId}
    // Returns the user's assignments including their individual prices.
    [HttpGet("user/{userId:guid}")]
    public async Task<IActionResult> GetForUser(Guid userId, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var tenantId = User.TenantId();

        // Verify the user belongs to this tenant
        var userExists = await db.Users.AnyAsync(
            u => u.Id == userId && u.TenantId == tenantId, ct);
        if (!userExists) return NotFound();

        var assignments = await db.UserSalaryParts
            .Where(usp => usp.UserId == userId && usp.SalaryPart.TenantId == tenantId)
            .Include(usp => usp.SalaryPart)
            .OrderBy(usp => usp.SalaryPart.Name)
            .ToListAsync(ct);

        return Ok(assignments.Select(usp => ToAssignmentDto(usp)).ToList());
    }

    // PUT api/salary-parts/user/{userId}
    // Replaces all assignments for a user.
    // Each item carries optional price overrides; omit to inherit the salary part's defaults.
    [HttpPut("user/{userId:guid}")]
    public async Task<IActionResult> SetForUser(
        Guid userId, SetUserSalaryPartsRequest req, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var tenantId = User.TenantId();
        var user = await db.Users.FirstOrDefaultAsync(
            u => u.Id == userId && u.TenantId == tenantId, ct);
        if (user is null) return NotFound();

        // Load the referenced salary parts
        var partIds = req.Assignments.Select(a => a.SalaryPartId).ToList();
        var parts   = await db.SalaryParts
            .Where(s => s.TenantId == tenantId && partIds.Contains(s.Id))
            .ToListAsync(ct);

        var partMap = parts.ToDictionary(p => p.Id);

        // Remove existing assignments
        var existing = await db.UserSalaryParts
            .Where(usp => usp.UserId == userId)
            .ToListAsync(ct);
        db.UserSalaryParts.RemoveRange(existing);

        // Add new assignments with price overrides (or defaults)
        foreach (var a in req.Assignments)
        {
            if (!partMap.TryGetValue(a.SalaryPartId, out var part)) continue;

            db.UserSalaryParts.Add(new UserSalaryPart
            {
                UserId       = userId,
                SalaryPartId = part.Id,
                CostPrice    = a.CostPrice  ?? part.CostPrice,
                SalesPrice   = a.SalesPrice ?? part.SalesPrice,
            });
        }

        await db.SaveChangesAsync(ct);

        // Return the saved assignments
        var saved = await db.UserSalaryParts
            .Where(usp => usp.UserId == userId && usp.SalaryPart.TenantId == tenantId)
            .Include(usp => usp.SalaryPart)
            .OrderBy(usp => usp.SalaryPart.Name)
            .ToListAsync(ct);

        return Ok(saved.Select(usp => ToAssignmentDto(usp)).ToList());
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static SalaryPartDto ToDto(SalaryPart s) =>
        new(s.Id, s.Name, s.CostPrice, s.SalesPrice, s.IsActive, s.CreatedAt);

    private static UserSalaryPartDto ToAssignmentDto(UserSalaryPart usp) =>
        new(usp.SalaryPartId,
            usp.SalaryPart.Name,
            usp.SalaryPart.CostPrice,
            usp.SalaryPart.SalesPrice,
            usp.CostPrice,
            usp.SalesPrice,
            usp.SalaryPart.IsActive);
}

// ── DTOs ─────────────────────────────────────────────────────────────────────

public record SalaryPartDto(
    Guid Id, string Name,
    decimal CostPrice, decimal SalesPrice,
    bool IsActive, DateTime CreatedAt);

/// <summary>
/// Assignment DTO — carries both the salary part's default prices and the user's overrides.
/// </summary>
public record UserSalaryPartDto(
    Guid   SalaryPartId,
    string Name,
    decimal DefaultCostPrice,
    decimal DefaultSalesPrice,
    decimal CostPrice,
    decimal SalesPrice,
    bool   IsActive);

public record SalaryPartRequest(
    string Name, decimal CostPrice, decimal SalesPrice, bool IsActive = true);

public record SalaryPartAssignmentItem(
    Guid     SalaryPartId,
    decimal? CostPrice  = null,
    decimal? SalesPrice = null);

public record SetUserSalaryPartsRequest(List<SalaryPartAssignmentItem> Assignments);
