namespace TenCases.Api.Data;

/// <summary>
/// Scoped service. Set by middleware before any controller/DbContext is
/// resolved. AppDbContext reads AgreementNumber to build its connection string.
/// </summary>
public class TenantResolver
{
    public int? AgreementNumber { get; set; }

    public string ConnectionString =>
        AgreementNumber is > 0
            ? $"Data Source={AgreementNumber}.sqlite"
            : throw new InvalidOperationException(
                "TenantResolver has no AgreementNumber set. " +
                "Ensure the tenant resolution middleware has run.");
}
