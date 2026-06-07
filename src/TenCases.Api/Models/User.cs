using Microsoft.AspNetCore.Identity;

namespace TenCases.Api.Models;

public enum UserRole { Employee, Manager, TenantAdmin, SuperAdmin }

public class User : IdentityUser<Guid>
{
    public Guid TenantId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Employee;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public Guid? EmployeeTypeId { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public EmployeeType? EmployeeType { get; set; }
    public ICollection<Department> Departments { get; set; } = [];
    public ICollection<UserSalaryPart> UserSalaryParts { get; set; } = [];
    public ICollection<TimeEntry> TimeEntries { get; set; } = [];
    public ICollection<ApprovalPeriod> ApprovalPeriods { get; set; } = [];
}
