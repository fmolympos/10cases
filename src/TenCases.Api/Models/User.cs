using Microsoft.AspNetCore.Identity;

namespace TenCases.Api.Models;

public enum UserRole { Employee, Manager, TenantAdmin, SuperAdmin }

public class User : IdentityUser<Guid>
{
    public Guid TenantId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Employee;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public Department? Department { get; set; }
    public ICollection<TimeEntry> TimeEntries { get; set; } = [];
    public ICollection<ApprovalPeriod> ApprovalPeriods { get; set; } = [];
}
