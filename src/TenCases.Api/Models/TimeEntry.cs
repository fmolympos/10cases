namespace TenCases.Api.Models;

public class TimeEntry
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Guid CaseId { get; set; }
    public Guid ApprovalPeriodId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Hours { get; set; }

    /// <summary>The salary part used to price this entry (may be null if user has no salary parts).</summary>
    public Guid? SalaryPartId { get; set; }

    /// <summary>Cost price snapshotted from UserSalaryPart (or SalaryPart default) at creation time.</summary>
    public decimal CostPrice { get; set; }

    /// <summary>Sales price snapshotted from UserSalaryPart (or SalaryPart default) at creation time.</summary>
    public decimal SalesPrice { get; set; }

    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public User User { get; set; } = null!;
    public Case Case { get; set; } = null!;
    public ApprovalPeriod ApprovalPeriod { get; set; } = null!;
    public SalaryPart? SalaryPart { get; set; }
}
