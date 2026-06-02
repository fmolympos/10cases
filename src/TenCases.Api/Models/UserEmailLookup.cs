namespace TenCases.Api.Models;

/// <summary>
/// Stored in the master DB. Maps a normalised email address to its tenant's
/// agreement number, so we can open the right per-tenant database at login time.
/// </summary>
public class UserEmailLookup
{
    public string NormalizedEmail { get; set; } = string.Empty; // PK
    public int AgreementNumber { get; set; }
}
