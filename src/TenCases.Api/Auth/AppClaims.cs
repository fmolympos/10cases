namespace TenCases.Api.Auth;

// Custom claim type constants — used when issuing and reading JWTs
public static class AppClaims
{
    public const string TenantId = "tenantId";
    public const string DepartmentId = "departmentId";
    public const string Role = "appRole";      // avoids collision with ASP.NET Identity's role claim
    public const string FullName = "fullName";
    public const string IsImpersonating   = "isImpersonating";   // "true" when SuperAdmin has switched tenant
    public const string TenantName        = "tenantName";
    public const string AgreementNumber   = "agreementNumber";
    // departmentIds: JSON array of Guids e.g. ["guid1","guid2"]
    // kept as singular name for backward compat with older tokens
}
