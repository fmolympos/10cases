namespace TenCases.Api.Models;

/// <summary>
/// Stored in the master DB. Includes AgreementNumber so we know which
/// per-tenant database to open when the token is redeemed.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public int AgreementNumber { get; set; }   // which tenant DB the user lives in
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime CreatedAt { get; set; }
    // No navigation to User — User lives in a different (tenant) database
}
