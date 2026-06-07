using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/departments")]
[Authorize]
public class DepartmentsController(AppDbContext db) : ControllerBase
{
    // GET api/departments — returns all departments in the caller's tenant.
    // Available to all authenticated roles so the frontend can read EntryMethod.
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var tenantId = User.TenantId();
        var depts = await db.Departments
            .Where(d => d.TenantId == tenantId)
            .OrderBy(d => d.Name)
            .Select(d => new { d.Id, d.Name, d.ApprovalCycle, d.EntryMethod })
            .ToListAsync(ct);
        return Ok(depts);
    }
}
