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
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var cases = await db.Cases
            .Where(c => c.TenantId == tenantId)
            .OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.Status })
            .ToListAsync(ct);
        return Ok(cases);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateCaseRequest request, CancellationToken ct)
    {
        var @case = new Case
        {
            Id = Guid.NewGuid(),
            TenantId = User.TenantId(),
            CreatedByUserId = User.UserId(),
            Name = request.Name,
            Description = request.Description,
            Status = CaseStatus.Active,
            CreatedAt = DateTime.UtcNow,
        };
        db.Cases.Add(@case);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), new { }, new { @case.Id, @case.Name, @case.Status });
    }
}

public record CreateCaseRequest(string Name, string? Description);
