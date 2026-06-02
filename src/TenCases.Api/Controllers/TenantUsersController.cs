using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenCases.Api.Data;
using TenCases.Api.Extensions;
using TenCases.Api.Models;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/tenants/{tenantId:guid}")]
[Authorize]
public class TenantUsersController(
    AppDbContext db,
    MasterDbContext masterDb,
    UserManager<User> userManager) : ControllerBase
{
    // ── Access rules ──────────────────────────────────────────────────────────
    //
    //  SuperAdmin  : full access to any tenant
    //  TenantAdmin : access only to their own tenant; cannot assign SuperAdmin role
    //  Everyone else: Forbid

    private UserRole CallerRole => User.AppRole();

    /// Returns true when the caller may manage the given tenant.
    private bool CanManageTenant(Guid tenantId) =>
        CallerRole == UserRole.SuperAdmin ||
        (CallerRole == UserRole.TenantAdmin && User.TenantId() == tenantId);

    /// Roles the caller is allowed to assign to another user.
    private static readonly UserRole[] TenantAdminAllowedRoles =
        [UserRole.Employee, UserRole.Manager, UserRole.TenantAdmin];

    private bool CanAssignRole(UserRole role) =>
        CallerRole == UserRole.SuperAdmin ||
        (CallerRole == UserRole.TenantAdmin && TenantAdminAllowedRoles.Contains(role));

    // ── Departments ───────────────────────────────────────────────────────────

    [HttpGet("departments")]
    public async Task<IActionResult> ListDepartments(Guid tenantId, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();

        var depts = await db.Departments
            .Where(d => d.TenantId == tenantId)
            .OrderBy(d => d.Name)
            .Select(d => new { d.Id, d.Name, d.ApprovalCycle, d.EntryMethod })
            .ToListAsync(ct);

        return Ok(depts);
    }

    [HttpPost("departments")]
    public async Task<IActionResult> CreateDepartment(
        Guid tenantId, CreateDepartmentRequest req, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();
        if (!await masterDb.Tenants.AnyAsync(t => t.Id == tenantId, ct)) return NotFound();

        var dept = new Department
        {
            Id            = Guid.NewGuid(),
            TenantId      = tenantId,
            Name          = req.Name,
            ApprovalCycle = req.ApprovalCycle,
            EntryMethod   = req.EntryMethod,
            CreatedAt     = DateTime.UtcNow,
        };
        db.Departments.Add(dept);
        await db.SaveChangesAsync(ct);

        return Ok(new { dept.Id, dept.Name, dept.ApprovalCycle, dept.EntryMethod });
    }

    // ── Users ─────────────────────────────────────────────────────────────────

    [HttpGet("users")]
    public async Task<IActionResult> ListUsers(Guid tenantId, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();

        var users = await db.Users
            .Where(u => u.TenantId == tenantId)
            .OrderBy(u => u.FullName)
            .Select(u => new UserDto(
                u.Id, u.FullName, u.Email!,
                u.Role, u.DepartmentId,
                u.Department != null ? u.Department.Name : null,
                u.IsActive, u.CreatedAt))
            .ToListAsync(ct);

        return Ok(users);
    }

    [HttpPost("users")]
    public async Task<IActionResult> CreateUser(
        Guid tenantId, CreateUserRequest req, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();
        if (!CanAssignRole(req.Role))
            return BadRequest(new { error = $"Du har ikke rettighed til at tildele rollen '{req.Role}'." });

        // Verify tenant exists in master
        var tenant = await masterDb.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null) return NotFound();

        var user = new User
        {
            Id           = Guid.NewGuid(),
            TenantId     = tenantId,
            DepartmentId = req.DepartmentId,
            FullName     = req.FullName,
            Email        = req.Email,
            UserName     = req.Email,
            Role         = req.Role,
            IsActive     = true,
            CreatedAt    = DateTime.UtcNow,
        };

        var result = await userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });

        // Register email routing in master
        var existing = await masterDb.UserEmailLookups
            .FindAsync([req.Email.ToUpperInvariant()], ct);
        if (existing is null)
        {
            masterDb.UserEmailLookups.Add(new UserEmailLookup
            {
                NormalizedEmail = req.Email.ToUpperInvariant(),
                AgreementNumber = tenant.AgreementNumber,
            });
            await masterDb.SaveChangesAsync(ct);
        }

        var deptName = req.DepartmentId.HasValue
            ? (await db.Departments.FindAsync([req.DepartmentId.Value], ct))?.Name
            : null;

        return Ok(new UserDto(
            user.Id, user.FullName, user.Email!, user.Role,
            user.DepartmentId, deptName, user.IsActive, user.CreatedAt));
    }

    [HttpPut("users/{userId:guid}")]
    public async Task<IActionResult> UpdateUser(
        Guid tenantId, Guid userId, UpdateUserRequest req, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();
        if (!CanAssignRole(req.Role))
            return BadRequest(new { error = $"Du har ikke rettighed til at tildele rollen '{req.Role}'." });

        var user = await db.Users
            .Include(u => u.Department)
            .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId, ct);
        if (user is null) return NotFound();

        // TenantAdmin cannot edit a SuperAdmin user
        if (CallerRole == UserRole.TenantAdmin && user.Role == UserRole.SuperAdmin)
            return Forbid();

        user.FullName     = req.FullName;
        user.Role         = req.Role;
        user.IsActive     = req.IsActive;
        user.DepartmentId = req.DepartmentId;

        if (!string.Equals(user.Email, req.Email, StringComparison.OrdinalIgnoreCase))
        {
            var oldNormalized = user.Email!.ToUpperInvariant();
            var setEmail = await userManager.SetEmailAsync(user, req.Email);
            if (!setEmail.Succeeded)
                return BadRequest(new { errors = setEmail.Errors.Select(e => e.Description) });
            await userManager.SetUserNameAsync(user, req.Email);

            // Update email routing in master
            var lookup = await masterDb.UserEmailLookups.FindAsync([oldNormalized], ct);
            if (lookup is not null)
            {
                masterDb.UserEmailLookups.Remove(lookup);
                var tenantNum = await masterDb.Tenants
                    .Where(t => t.Id == tenantId)
                    .Select(t => t.AgreementNumber)
                    .FirstOrDefaultAsync(ct);
                masterDb.UserEmailLookups.Add(new UserEmailLookup
                {
                    NormalizedEmail = req.Email.ToUpperInvariant(),
                    AgreementNumber = tenantNum,
                });
                await masterDb.SaveChangesAsync(ct);
            }
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }

        var deptName = req.DepartmentId.HasValue
            ? (await db.Departments.FindAsync([req.DepartmentId.Value], ct))?.Name
            : null;

        return Ok(new UserDto(
            user.Id, user.FullName, user.Email!, user.Role,
            user.DepartmentId, deptName, user.IsActive, user.CreatedAt));
    }

    [HttpPost("users/{userId:guid}/reset-password")]
    public async Task<IActionResult> ResetPassword(
        Guid tenantId, Guid userId, ResetPasswordRequest req, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();

        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId, ct);
        if (user is null) return NotFound();

        if (CallerRole == UserRole.TenantAdmin && user.Role == UserRole.SuperAdmin)
            return Forbid();

        var token  = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, req.NewPassword);
        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });

        return NoContent();
    }

    // POST api/tenants/{tenantId}/users/{userId}/toggle-active — block or reactivate a user
    [HttpPost("users/{userId:guid}/toggle-active")]
    public async Task<IActionResult> ToggleUserActive(
        Guid tenantId, Guid userId, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();

        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId, ct);
        if (user is null) return NotFound();

        if (CallerRole == UserRole.TenantAdmin && user.Role == UserRole.SuperAdmin)
            return Forbid();

        user.IsActive = !user.IsActive;
        await db.SaveChangesAsync(ct);

        return Ok(new { user.Id, user.IsActive });
    }

    [HttpDelete("users/{userId:guid}")]
    public async Task<IActionResult> DeleteUser(
        Guid tenantId, Guid userId, CancellationToken ct)
    {
        if (!CanManageTenant(tenantId)) return Forbid();

        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId, ct);
        if (user is null) return NotFound();

        if (CallerRole == UserRole.TenantAdmin && user.Role == UserRole.SuperAdmin)
            return Forbid();

        var hasEntries = await db.TimeEntries.AnyAsync(e => e.UserId == userId, ct);
        if (hasEntries)
        {
            user.IsActive = false;
            await db.SaveChangesAsync(ct);
            return Ok(new { softDeleted = true });
        }

        var result = await userManager.DeleteAsync(user);
        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });

        return Ok(new { softDeleted = false });
    }
}

// ── DTOs ──────────────────────────────────────────────────────────────────────

public record UserDto(
    Guid Id, string FullName, string Email,
    UserRole Role, Guid? DepartmentId, string? DepartmentName,
    bool IsActive, DateTime CreatedAt);

public record CreateUserRequest(
    string FullName, string Email, string Password,
    UserRole Role, Guid? DepartmentId);

public record UpdateUserRequest(
    string FullName, string Email, UserRole Role,
    Guid? DepartmentId, bool IsActive);

public record ResetPasswordRequest(string NewPassword);

public record CreateDepartmentRequest(
    string Name, ApprovalCycle ApprovalCycle, TimeEntryMethod EntryMethod);
