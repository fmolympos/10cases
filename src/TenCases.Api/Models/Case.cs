namespace TenCases.Api.Models;

public enum CaseStatus { NotStarted, Active, Paused, Archived }

public class Case
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public string CaseNo { get; set; } = string.Empty;  // unique per tenant
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public CaseStatus Status { get; set; } = CaseStatus.Active;
    public DateTime CreatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public User CreatedByUser { get; set; } = null!;
    public ICollection<TimeEntry> TimeEntries { get; set; } = [];
    public ICollection<Department> Departments { get; set; } = [];
}
