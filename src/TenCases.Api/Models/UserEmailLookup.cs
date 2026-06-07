namespace TenCases.Api.Models;

/// <summary>
/// Stored in the master DB. One row per (email, tenant) pair.
/// The same email can appear in multiple tenants with different roles.
/// Composite PK: (NormalizedEmail, AgreementNumber).
/// </summary>
public class UserEmailLookup
{
    public string NormalizedEmail { get; set; } = string.Empty;
    public int    AgreementNumber { get; set; }
}
