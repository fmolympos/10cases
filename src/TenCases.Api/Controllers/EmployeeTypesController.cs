using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/employee-types")]
[Authorize]
public class EmployeeTypesController(AppDbContext db) : ControllerBase
{
    private bool CanManage => User.AppRole() is UserRole.TenantAdmin or UserRole.SuperAdmin;

    // GET api/employee-types
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var types = await db.EmployeeTypes
            .Where(et => et.TenantId == tenantId)
            .OrderBy(et => et.Name)
            .Select(et => ToDto(et))
            .ToListAsync(ct);
        return Ok(types);
    }

    // GET api/employee-types/{id}
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var et = await db.EmployeeTypes
            .FirstOrDefaultAsync(et => et.Id == id && et.TenantId == User.TenantId(), ct);
        return et is null ? NotFound() : Ok(ToDto(et));
    }

    // POST api/employee-types
    [HttpPost]
    public async Task<IActionResult> Create(EmployeeTypeRequest req, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var et = new EmployeeType
        {
            Id          = Guid.NewGuid(),
            TenantId    = User.TenantId(),
            Name        = req.Name.Trim(),
            Description = req.Description?.Trim(),
            IsActive    = true,
            CreatedAt   = DateTime.UtcNow,
        };
        db.EmployeeTypes.Add(et);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = et.Id }, ToDto(et));
    }

    // PUT api/employee-types/{id}
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, EmployeeTypeRequest req, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var et = await db.EmployeeTypes
            .FirstOrDefaultAsync(et => et.Id == id && et.TenantId == User.TenantId(), ct);
        if (et is null) return NotFound();

        et.Name        = req.Name.Trim();
        et.Description = req.Description?.Trim();
        et.IsActive    = req.IsActive;
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(et));
    }

    // DELETE api/employee-types/{id}
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!CanManage) return Forbid();

        var et = await db.EmployeeTypes
            .Include(et => et.Users)
            .FirstOrDefaultAsync(et => et.Id == id && et.TenantId == User.TenantId(), ct);
        if (et is null) return NotFound();

        if (et.Users.Count > 0)
            return Conflict(new
            {
                error = $"Cannot delete — {et.Users.Count} user(s) are assigned this type. " +
                        "Reassign or deactivate it instead."
            });

        db.EmployeeTypes.Remove(et);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static EmployeeTypeDto ToDto(EmployeeType et) =>
        new(et.Id, et.Name, et.Description, et.IsActive, et.CreatedAt);
}

public record EmployeeTypeDto(
    Guid Id, string Name, string? Description, bool IsActive, DateTime CreatedAt);

public record EmployeeTypeRequest(
    string Name, string? Description = null, bool IsActive = true);
