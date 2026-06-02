using Microsoft.EntityFrameworkCore;

namespace TenCases.Api.Data;

/// <summary>
/// Creates AppDbContext instances for specific agreement numbers and ensures
/// each tenant database has an up-to-date schema.
///
/// Two strategies (controlled by TenantDb:UseMigrations):
///   false — EnsureCreated: schema created from model, no migration files needed.
///           Use in development. Delete .sqlite files to reset schema.
///   true  — MigrateAsync: applies EF Core migration files one-by-one.
///           Use in production. Data is preserved across deployments.
///
/// Database files are written to TenantDb:BasePath (default: current directory).
/// In production set this to a persistent directory, e.g. /var/lib/tencases/
/// </summary>
public class TenantDbContextFactory(IConfiguration configuration, ILogger<TenantDbContextFactory> logger)
{
    private bool UseMigrations =>
        configuration.GetValue("TenantDb:UseMigrations", defaultValue: true);

    private string BasePath =>
        configuration.GetValue("TenantDb:BasePath", defaultValue: "")!;

    public string GetConnectionString(int agreementNumber)
    {
        var fileName = $"{agreementNumber}.sqlite";
        var path = string.IsNullOrWhiteSpace(BasePath)
            ? fileName
            : Path.Combine(BasePath, fileName);
        return $"Data Source={path}";
    }

    public AppDbContext CreateFor(int agreementNumber)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(GetConnectionString(agreementNumber))
            .Options;
        return new AppDbContext(options);
    }

    public async Task EnsureReadyAsync(int agreementNumber)
    {
        // Ensure directory exists
        if (!string.IsNullOrWhiteSpace(BasePath))
            Directory.CreateDirectory(BasePath);

        await using var db = CreateFor(agreementNumber);

        if (UseMigrations)
        {
            await db.Database.MigrateAsync();
            logger.LogDebug("Tenant {N}.sqlite: migrations applied.", agreementNumber);
        }
        else
        {
            var created = await db.Database.EnsureCreatedAsync();
            if (created)
                logger.LogInformation(
                    "Tenant {N}.sqlite: created with EnsureCreated.", agreementNumber);
        }
    }

    public Task EnsureMigratedAsync(int agreementNumber) => EnsureReadyAsync(agreementNumber);
}
