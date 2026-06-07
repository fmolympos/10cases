namespace TenCases.Api.Models;

public enum ApprovalCycle { Weekly, Monthly }
public enum TimeEntryMethod { Daily, WeeklyTimesheet }

public class Department
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public ApprovalCycle ApprovalCycle { get; set; } = ApprovalCycle.Monthly;
    public TimeEntryMethod EntryMethod { get; set; } = TimeEntryMethod.Daily;
    public DateTime CreatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public ICollection<User> Users { get; set; } = [];
    public ICollection<ApprovalPeriod> ApprovalPeriods { get; set; } = [];
    public ICollection<Case> Cases { get; set; } = [];
}
