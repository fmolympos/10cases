using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TenCases.Api.Models;

namespace TenCases.Api.Auth;

public class TokenService(IOptions<JwtSettings> jwtOptions)
{
    private readonly JwtSettings _jwt = jwtOptions.Value;

    public string CreateAccessToken(User user, string tenantName, int agreementNumber)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var deptIds = user.Departments.Select(d => d.Id.ToString()).ToList();

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub,  user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email!),
            new(JwtRegisteredClaimNames.Jti,  Guid.NewGuid().ToString()),
            new(AppClaims.TenantId,        user.TenantId.ToString()),
            new(AppClaims.TenantName,      tenantName),
            new(AppClaims.AgreementNumber, agreementNumber.ToString()),
            new(AppClaims.Role,            user.Role.ToString()),
            new(AppClaims.FullName,        user.FullName),
            // departmentIds stored as JSON array: ["guid1","guid2"]
            new(AppClaims.DepartmentId,    JsonSerializer.Serialize(deptIds)),
        };

        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer,
            audience: _jwt.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_jwt.ExpiryMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// Issues a short-lived token (60 min) scoped to a different tenant.
    public string CreateImpersonationToken(
        User superAdmin, Guid targetTenantId, string targetTenantName, int targetAgreementNumber)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub,   superAdmin.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, superAdmin.Email!),
            new(JwtRegisteredClaimNames.Jti,   Guid.NewGuid().ToString()),
            new(AppClaims.TenantId,        targetTenantId.ToString()),
            new(AppClaims.TenantName,      targetTenantName),
            new(AppClaims.AgreementNumber, targetAgreementNumber.ToString()),
            new(AppClaims.Role,            superAdmin.Role.ToString()),
            new(AppClaims.FullName,        superAdmin.FullName),
            new(AppClaims.DepartmentId,    JsonSerializer.Serialize(new List<string>())),
            new(AppClaims.IsImpersonating, "true"),
        };

        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer,
            audience: _jwt.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(60),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static string CreateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
}
