using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TenCases.Api.Auth;
using TenCases.Api.Data;
using TenCases.Api.Models;
using TenCases.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// ── Master database (fixed connection) ───────────────────────────────────────
var dbBasePath  = builder.Configuration.GetValue("TenantDb:BasePath", "")!;
var masterPath  = string.IsNullOrWhiteSpace(dbBasePath)
    ? "master.sqlite"
    : Path.Combine(dbBasePath, "master.sqlite");

if (!string.IsNullOrWhiteSpace(dbBasePath))
    Directory.CreateDirectory(dbBasePath);

builder.Services.AddDbContext<MasterDbContext>(options =>
    options.UseSqlite($"Data Source={masterPath}",
        b => b.MigrationsAssembly("TenCases.Api")));

// ── Tenant resolver (scoped — set per request by middleware) ─────────────────
builder.Services.AddScoped<TenantResolver>();

// ── Per-tenant database (dynamic connection, resolved via TenantResolver) ────
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    var resolver = sp.GetRequiredService<TenantResolver>();
    // Use a fallback so startup migrations don't throw;
    // real connection is set before any controller action runs.
    var connStr = resolver.AgreementNumber is > 0
        ? resolver.ConnectionString
        : "Data Source=_startup_placeholder.sqlite";
    options.UseSqlite(connStr);
});

// ── Tenant DB factory (creates + migrates new per-tenant databases) ──────────
// Singleton is fine: IConfiguration and ILogger are also singletons.
builder.Services.AddSingleton<TenantDbContextFactory>();

// ── Identity ──────────────────────────────────────────────────────────────────
builder.Services.AddIdentityCore<User>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.User.RequireUniqueEmail = true;
})
.AddRoles<IdentityRole<Guid>>()
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

// ── JWT ───────────────────────────────────────────────────────────────────────
var jwtSection = builder.Configuration.GetSection("JwtSettings");
builder.Services.Configure<JwtSettings>(jwtSection);
builder.Services.AddSingleton<TokenService>();

var secret = jwtSection["Secret"]
    ?? throw new InvalidOperationException("JwtSettings:Secret is not configured.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer           = true,
            ValidateAudience         = true,
            ValidateLifetime         = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer              = jwtSection["Issuer"],
            ValidAudience            = jwtSection["Audience"],
            IssuerSigningKey         = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            ClockSkew                = TimeSpan.Zero,
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();

// ── Services ──────────────────────────────────────────────────────────────────
builder.Services.AddScoped<PeriodService>();
builder.Services.AddScoped<ReportService>();

// ── API ───────────────────────────────────────────────────────────────────────
builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });
builder.Services.AddOpenApi();
var allowedOrigins = builder.Configuration
    .GetValue("Cors:AllowedOrigins", "http://localhost:5173")!
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

// ── Migrate all databases on startup ─────────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var masterDb      = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
    var tenantFactory = scope.ServiceProvider.GetRequiredService<TenantDbContextFactory>();
    var startupLogger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    // 1. Always migrate the master database first
    masterDb.Database.Migrate();
    startupLogger.LogInformation("Startup: master.sqlite is up to date.");

    // 2. Seed dev data (creates the platform tenant DB if missing)
    if (app.Environment.IsDevelopment())
        await DevSeeder.SeedAsync(scope.ServiceProvider);

    // 3. Ensure every existing tenant database is up to date.
    //    Uses migrations or EnsureCreated depending on TenantDb:UseMigrations setting.
    var tenants = masterDb.Tenants.Select(t => t.AgreementNumber).ToList();
    foreach (var agreementNumber in tenants)
    {
        await tenantFactory.EnsureReadyAsync(agreementNumber);
        startupLogger.LogInformation(
            "Startup: {AgreementNumber}.sqlite is up to date.", agreementNumber);
    }
}

// ── Middleware pipeline ───────────────────────────────────────────────────────
app.UseExceptionHandler(errApp => errApp.Run(async ctx =>
{
    var ex  = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
    var log = ctx.RequestServices.GetRequiredService<ILogger<Program>>();
    log.LogError(ex, "Unhandled exception");
    ctx.Response.StatusCode  = 500;
    ctx.Response.ContentType = "application/json";
    await ctx.Response.WriteAsJsonAsync(new { error = ex?.Message ?? "Unexpected error." });
}));

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseCors();

if (app.Environment.IsProduction())
    app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

// ── Tenant resolution middleware ──────────────────────────────────────────────
// Must run AFTER UseAuthentication/UseAuthorization so JWT claims are available,
// and BEFORE controllers are constructed (i.e. before MapControllers routing).
//
// Priority order:
//   1. Route contains /api/tenants/{guid}/  → target that tenant's DB
//      (SuperAdmin managing another tenant's data)
//   2. Authenticated JWT contains agreementNumber claim → use that
// This ensures AppDbContext gets the right connection string when constructed.

var tenantRouteRegex = new Regex(
    @"^/api/tenants/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/",
    RegexOptions.IgnoreCase | RegexOptions.Compiled);

app.Use(async (context, next) =>
{
    var resolver = context.RequestServices.GetRequiredService<TenantResolver>();

    // Priority 1: tenant management route — look up DB by tenantId in URL
    var path  = context.Request.Path.Value ?? "";
    var match = tenantRouteRegex.Match(path);
    if (match.Success && Guid.TryParse(match.Groups[1].Value, out var tenantIdFromRoute))
    {
        var masterDb = context.RequestServices.GetRequiredService<MasterDbContext>();
        var num = await masterDb.Tenants
            .Where(t => t.Id == tenantIdFromRoute)
            .Select(t => t.AgreementNumber)
            .FirstOrDefaultAsync();
        if (num > 0) resolver.AgreementNumber = num;
    }

    // Priority 2: read agreementNumber from JWT claim (covers all other routes)
    if (resolver.AgreementNumber is null or 0)
    {
        var claim = context.User.FindFirst(AppClaims.AgreementNumber)?.Value;
        if (int.TryParse(claim, out var numFromJwt) && numFromJwt > 0)
            resolver.AgreementNumber = numFromJwt;
    }

    await next();
});

app.MapControllers();

// ── Serve React SPA in production ─────────────────────────────────────────────
// Run `npm run build` in tencases-client first; copy the dist/ folder to wwwroot/.
if (!app.Environment.IsDevelopment())
{
    app.UseDefaultFiles();   // serves index.html for /
    app.UseStaticFiles();    // serves assets from wwwroot/
    // Fall back to index.html for client-side routes (React Router)
    app.MapFallbackToFile("index.html");
}

app.Run();
