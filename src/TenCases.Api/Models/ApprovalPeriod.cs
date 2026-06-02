namespace TenCases.Api.Models;

public enum PeriodStatus { Open, Submitted, Approved, Rejected }

public class ApprovalPeriod
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid UserId { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public PeriodStatus Status { get; set; } = PeriodStatus.Open;
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectionNote { get; set; }
    public DateTime CreatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public Department Department { get; set; } = null!;
    public User User { get; set; } = null!;
    public User? ApprovedByUser { get; set; }
    public ICollection<TimeEntry> TimeEntries { get; set; } = [];
}
