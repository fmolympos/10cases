namespace TenCases.Api.Models;

public class Tenant
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty; // used in URLs / tenant identification
    public int AgreementNumber { get; set; }          // unique 6-digit number, e.g. 482317
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public ICollection<User> Users { get; set; } = [];
    public ICollection<Department> Departments { get; set; } = [];
    public ICollection<Case> Cases { get; set; } = [];
    public ICollection<ApprovalPeriod> ApprovalPeriods { get; set; } = [];
}
