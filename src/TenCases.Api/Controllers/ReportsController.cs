using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TenCases.Api.Extensions;
using TenCases.Api.Models;
using TenCases.Api.Services;

namespace TenCases.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize]
public class ReportsController(ReportService reports) : ControllerBase
{
    // ── Hours by employee ─────────────────────────────────────────────────────
    // GET api/reports/hours-by-employee?year=2026&month=5&departmentId=...&userId=...&format=json|csv|xlsx

    [HttpGet("hours-by-employee")]
    public async Task<IActionResult> HoursByEmployee(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? userId,
        [FromQuery] string format = "json",
        CancellationToken ct = default)
    {
        if (!User.IsManagerOrAbove()) return Forbid();

        var filter = BuildFilter(departmentId, year, month, userId, null);
        var data = await reports.HoursByEmployeeAsync(filter, ct);

        return format.ToLower() switch
        {
            "csv"  => CsvResult(ExportService.ToCsv(data,
                          ExportService.Columns.HoursByEmployee,
                          ExportService.Columns.HoursByEmployeeValues),
                          "hours-by-employee"),
            "xlsx" => XlsxResult(ExportService.ToExcel(data,
                          "Timer pr. medarbejder",
                          ExportService.Columns.HoursByEmployee,
                          ExportService.Columns.HoursByEmployeeValues),
                          "hours-by-employee"),
            _      => Ok(data),
        };
    }

    // ── Hours by case ─────────────────────────────────────────────────────────
    // GET api/reports/hours-by-case?year=2026&month=5&caseId=...&departmentId=...&format=json|csv|xlsx

    [HttpGet("hours-by-case")]
    public async Task<IActionResult> HoursByCase(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? caseId,
        [FromQuery] string format = "json",
        CancellationToken ct = default)
    {
        if (!User.IsManagerOrAbove()) return Forbid();

        var filter = BuildFilter(departmentId, year, month, null, caseId);
        var data = await reports.HoursByCaseAsync(filter, ct);

        return format.ToLower() switch
        {
            "csv"  => CsvResult(ExportService.ToCsv(data,
                          ExportService.Columns.HoursByCase,
                          ExportService.Columns.HoursByCaseValues),
                          "hours-by-case"),
            "xlsx" => XlsxResult(ExportService.ToExcel(data,
                          "Timer pr. sag",
                          ExportService.Columns.HoursByCase,
                          ExportService.Columns.HoursByCaseValues),
                          "hours-by-case"),
            _      => Ok(data),
        };
    }

    // ── Approval status overview ──────────────────────────────────────────────
    // GET api/reports/approval-status?year=2026&month=5&departmentId=...&format=json|csv|xlsx

    [HttpGet("approval-status")]
    public async Task<IActionResult> ApprovalStatus(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? userId,
        [FromQuery] string format = "json",
        CancellationToken ct = default)
    {
        if (!User.IsManagerOrAbove()) return Forbid();

        var filter = BuildFilter(departmentId, year, month, userId, null);
        var data = await reports.ApprovalStatusAsync(filter, ct);

        return format.ToLower() switch
        {
            "csv"  => CsvResult(ExportService.ToCsv(data,
                          ExportService.Columns.ApprovalStatus,
                          ExportService.Columns.ApprovalStatusValues),
                          "approval-status"),
            "xlsx" => XlsxResult(ExportService.ToExcel(data,
                          "Godkendelsesstatus",
                          ExportService.Columns.ApprovalStatus,
                          ExportService.Columns.ApprovalStatusValues),
                          "approval-status"),
            _      => Ok(data),
        };
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private ReportFilter BuildFilter(
        Guid? departmentId, int? year, int? month, Guid? userId, Guid? caseId)
    {
        // Managers are scoped to their own department unless overridden by TenantAdmin/SuperAdmin
        var effectiveDept = User.AppRole() == UserRole.Manager
            ? (departmentId ?? User.DepartmentId())
            : departmentId;

        return new ReportFilter(User.TenantId(), effectiveDept, year, month, userId, caseId);
    }

    private FileContentResult CsvResult(byte[] bytes, string name) =>
        File(bytes, "text/csv; charset=utf-8", $"{name}-{DateLabel()}.csv");

    private FileContentResult XlsxResult(byte[] bytes, string name) =>
        File(bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"{name}-{DateLabel()}.xlsx");

    private static string DateLabel() =>
        DateTime.UtcNow.ToString("yyyy-MM-dd");
}
