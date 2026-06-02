namespace TenCases.Api.Models;

public class AuditLog
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string EntityType { get; set; } = string.Empty; // e.g. "TimeEntry", "ApprovalPeriod"
    public Guid EntityId { get; set; }
    public string Action { get; set; } = string.Empty;     // e.g. "Created", "Updated", "Approved"
    public string? Before { get; set; }                    // JSON snapshot
    public string? After { get; set; }                     // JSON snapshot
    public DateTime Timestamp { get; set; }
}
