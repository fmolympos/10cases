namespace TenCases.Api.Models;

/// <summary>
/// Explicit join entity between User and SalaryPart.
/// Stores per-user price overrides; defaults are copied from SalaryPart on assignment.
/// </summary>
public class UserSalaryPart
{
    public Guid UserId       { get; set; }
    public Guid SalaryPartId { get; set; }

    /// <summary>Overridable cost price for this specific user (defaults to SalaryPart.CostPrice).</summary>
    public decimal CostPrice  { get; set; }

    /// <summary>Overridable sales price for this specific user (defaults to SalaryPart.SalesPrice).</summary>
    public decimal SalesPrice { get; set; }

    public User       User       { get; set; } = null!;
    public SalaryPart SalaryPart { get; set; } = null!;
}
