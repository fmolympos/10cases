using Microsoft.AspNetCore.Identity;
using TenCases.Api.Models;

namespace TenCases.Api.Data;

public static class DevSeeder
{
    // ── Fixed dev constants ────────────────────────────────────────────────────
    private const int    PlatformAgreementNumber = 100001;
    private const string PlatformAdminEmail      = "admin@tencases.dev";
    private const string PlatformAdminPassword   = "Admin1234!";

    private const int    AcmeAgreementNumber = 100002;
    private const string AcmeAdminEmail      = "admin@acme.dk";
    private const string AcmeAdminPassword   = "Admin1234!";

    // ── Entry point ────────────────────────────────────────────────────────────

    public static async Task SeedAsync(IServiceProvider services)
    {
        var logger      = services.GetRequiredService<ILogger<MasterDbContext>>();
        var masterDb    = services.GetRequiredService<MasterDbContext>();
        var factory     = services.GetRequiredService<TenantDbContextFactory>();
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();

        await SeedPlatformTenantAsync(logger, masterDb, factory, scopeFactory);
        await SeedAcmeTenantAsync(logger, masterDb, factory, scopeFactory);
        await SeedBetaCorpTenantAsync(logger, masterDb, factory, scopeFactory);
    }

    // ── Platform tenant (#100001) ──────────────────────────────────────────────

    private static async Task SeedPlatformTenantAsync(
        ILogger logger, MasterDbContext masterDb,
        TenantDbContextFactory factory, IServiceScopeFactory scopeFactory)
    {
        // ── Ensure tenant exists ──────────────────────────────────────────────
        var tenant = masterDb.Tenants.FirstOrDefault(t => t.AgreementNumber == PlatformAgreementNumber);
        if (tenant is null)
        {
            tenant = new Tenant
            {
                Id              = Guid.NewGuid(),
                Name            = "Platform",
                Slug            = "platform",
                AgreementNumber = PlatformAgreementNumber,
                IsActive        = true,
                CreatedAt       = DateTime.UtcNow,
            };
            masterDb.Tenants.Add(tenant);
            await masterDb.SaveChangesAsync();
            logger.LogInformation("DevSeeder: created Platform tenant in master.");
        }

        // ── Ensure tenant DB exists ───────────────────────────────────────────
        await factory.EnsureReadyAsync(PlatformAgreementNumber);

        using var scope = scopeFactory.CreateScope();
        var resolver    = scope.ServiceProvider.GetRequiredService<TenantResolver>();
        resolver.AgreementNumber = PlatformAgreementNumber;
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        // ── Ensure super admin user exists ────────────────────────────────────
        if (await userManager.FindByEmailAsync(PlatformAdminEmail) is null)
        {
            var superAdmin = new User
            {
                Id        = Guid.NewGuid(),
                TenantId  = tenant.Id,
                FullName  = "Super Admin",
                Email     = PlatformAdminEmail,
                UserName  = PlatformAdminEmail,
                Role      = UserRole.SuperAdmin,
                IsActive  = true,
                CreatedAt = DateTime.UtcNow,
            };

            var result = await userManager.CreateAsync(superAdmin, PlatformAdminPassword);
            if (!result.Succeeded)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                logger.LogError("DevSeeder: failed to create Super Admin — {Errors}", errors);
                throw new InvalidOperationException($"DevSeeder (Platform) failed: {errors}");
            }

            logger.LogInformation("DevSeeder: created {Email} in {N}.sqlite.", PlatformAdminEmail, PlatformAgreementNumber);
        }

        // ── Ensure email lookup exists ────────────────────────────────────────
        if (!masterDb.UserEmailLookups.Any(l => l.NormalizedEmail == PlatformAdminEmail.ToUpperInvariant()))
        {
            masterDb.UserEmailLookups.Add(new UserEmailLookup
            {
                NormalizedEmail = PlatformAdminEmail.ToUpperInvariant(),
                AgreementNumber = PlatformAgreementNumber,
            });
            await masterDb.SaveChangesAsync();
            logger.LogInformation("DevSeeder: registered email lookup for {Email}.", PlatformAdminEmail);
        }
    }

    // ── Salary parts — shared catalogue seeded into every non-platform tenant ─

    private static readonly (string Name, decimal CostPrice, decimal SalesPrice)[] DefaultSalaryParts =
    [
        // ── Standard hours ────────────────────────────────────────────────────
        ("Normal hours",                350.00m,  850.00m),
        ("Overtime 50%",                525.00m, 1200.00m),
        ("Overtime 100%",               700.00m, 1600.00m),
        ("Evening supplement",          400.00m,  950.00m),
        ("Night supplement",            420.00m, 1000.00m),
        ("Weekend supplement",          450.00m, 1050.00m),
        ("Public holiday",              700.00m, 1500.00m),

        // ── On-call & emergency ───────────────────────────────────────────────
        ("On-call (passive)",           175.00m,  400.00m),
        ("On-call (active)",            525.00m, 1200.00m),
        ("Emergency response",          700.00m, 1600.00m),

        // ── Travel ────────────────────────────────────────────────────────────
        ("Travel time",                 250.00m,  600.00m),
        ("Travel — domestic",           280.00m,  650.00m),
        ("Travel — international",      320.00m,  750.00m),

        // ── Consultant roles ──────────────────────────────────────────────────
        ("Junior consultant",           280.00m,  700.00m),
        ("Consultant",                  350.00m,  850.00m),
        ("Senior consultant",           500.00m, 1200.00m),
        ("Principal consultant",        600.00m, 1400.00m),
        ("Project management",          600.00m, 1400.00m),

        // ── Specialist work ───────────────────────────────────────────────────
        ("Architecture & design",       650.00m, 1500.00m),
        ("Analysis & requirements",     450.00m, 1050.00m),
        ("Workshop facilitation",       550.00m, 1300.00m),
        ("Code review",                 380.00m,  900.00m),
        ("Testing & QA",                300.00m,  700.00m),
        ("Support — 1st line",          250.00m,  600.00m),
        ("Internal administration",     200.00m,    0.00m),
    ];

    /// <summary>Seeds the 25 default salary parts into a tenant DB if they don't already exist.</summary>
    private static async Task SeedSalaryPartsAsync(
        ILogger logger, AppDbContext tenantDb, Guid tenantId, int agreementNumber)
    {
        var anyExisting = tenantDb.SalaryParts.Any(s => s.TenantId == tenantId);
        if (anyExisting)
            return; // idempotent — already seeded

        foreach (var (name, cost, sales) in DefaultSalaryParts)
        {
            tenantDb.SalaryParts.Add(new SalaryPart
            {
                Id         = Guid.NewGuid(),
                TenantId   = tenantId,
                Name       = name,
                CostPrice  = cost,
                SalesPrice = sales,
                IsActive   = true,
                CreatedAt  = DateTime.UtcNow,
            });
        }

        await tenantDb.SaveChangesAsync();
        logger.LogInformation(
            "DevSeeder: seeded {N} salary parts into {Agreement}.sqlite.",
            DefaultSalaryParts.Length, agreementNumber);
    }

    // ── Acme A/S (#100002) ────────────────────────────────────────────────────
    // Each sub-step is idempotent: it checks for existing data before inserting,
    // so adding items to the seed later never requires a full DB reset.

    private static readonly (string FullName, string Email, string Password, UserRole Role)[] AcmeUsers =
    [
        ("Acme Admin",    AcmeAdminEmail,                   AcmeAdminPassword,              UserRole.TenantAdmin),
        ("Jane Doe",      "jane.doe1@acme.invalid",         "jane.doe1@Acme.invalid",       UserRole.Employee),
        ("Sigurd Hansson","sigurd.hansson2@acme.invalid",   "sigurd.hansson2@Acme.invalid", UserRole.Employee),
    ];

    private static readonly (string CaseNo, string Name, string Description, DateTime? StartDate, DateTime? EndDate)[] AcmeCases =
    [
        ("CASE-001", "Website Redesign",       "Complete overhaul of the public-facing website.",                   new DateTime(2026, 1, 1),  new DateTime(2026, 6, 30)),
        ("CASE-002", "CRM Implementation",     "Roll out the new CRM system across all departments.",              new DateTime(2026, 2, 1),  new DateTime(2026, 8, 31)),
        ("CASE-003", "Annual Report 2025",     "Preparation and design of the annual report.",                     new DateTime(2026, 1, 15), new DateTime(2026, 3, 31)),
        ("CASE-004", "IT Security Audit",      "External security review and penetration testing.",                new DateTime(2026, 3, 1),  new DateTime(2026, 4, 30)),
        ("CASE-005", "HR System Migration",    "Migrate employee data to the new HR platform.",                    new DateTime(2026, 4, 1),  new DateTime(2026, 9, 30)),
        ("CASE-006", "Customer Portal v2",     "Build the next generation of the customer self-service portal.",   new DateTime(2026, 3, 1),  new DateTime(2026, 12, 31)),
        ("CASE-007", "Data Warehouse Setup",   "Design and implement the company data warehouse.",                 new DateTime(2026, 5, 1),  null),
        ("CASE-008", "Mobile App Development", "iOS and Android app for field service technicians.",               new DateTime(2026, 4, 1),  new DateTime(2026, 11, 30)),
        ("CASE-009", "Process Automation",     "Automate recurring finance and reporting workflows.",              new DateTime(2026, 6, 1),  null),
        ("CASE-010", "Cloud Infrastructure",   "Migrate on-premise servers to Azure cloud hosting.",               new DateTime(2026, 1, 1),  new DateTime(2026, 7, 31)),
    ];

    private static async Task SeedAcmeTenantAsync(
        ILogger logger, MasterDbContext masterDb,
        TenantDbContextFactory factory, IServiceScopeFactory scopeFactory)
    {
        // ── Ensure tenant exists in master ────────────────────────────────────
        var tenant = masterDb.Tenants.FirstOrDefault(t => t.AgreementNumber == AcmeAgreementNumber);
        if (tenant is null)
        {
            tenant = new Tenant
            {
                Id              = Guid.NewGuid(),
                Name            = "Acme A/S",
                Slug            = "acme-as",
                AgreementNumber = AcmeAgreementNumber,
                IsActive        = true,
                CreatedAt       = DateTime.UtcNow,
            };
            masterDb.Tenants.Add(tenant);
            await masterDb.SaveChangesAsync();
            logger.LogInformation("DevSeeder: created Acme A/S tenant in master.");
        }

        // ── Ensure tenant DB exists and is up to date ─────────────────────────
        await factory.EnsureReadyAsync(AcmeAgreementNumber);

        using var scope  = scopeFactory.CreateScope();
        var resolver     = scope.ServiceProvider.GetRequiredService<TenantResolver>();
        resolver.AgreementNumber = AcmeAgreementNumber;
        var userManager  = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var tenantDb     = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // ── Ensure department exists ──────────────────────────────────────────
        var department = tenantDb.Departments.FirstOrDefault(d => d.Name == "Consulting");
        if (department is null)
        {
            department = new Department
            {
                Id            = Guid.NewGuid(),
                TenantId      = tenant.Id,
                Name          = "Consulting",
                ApprovalCycle = ApprovalCycle.Monthly,
                EntryMethod   = TimeEntryMethod.Daily,
                CreatedAt     = DateTime.UtcNow,
            };
            tenantDb.Departments.Add(department);
            await tenantDb.SaveChangesAsync();
            logger.LogInformation("DevSeeder: created Consulting department.");
        }

        // ── Ensure each user exists ───────────────────────────────────────────
        foreach (var (fullName, email, password, role) in AcmeUsers)
        {
            if (await userManager.FindByEmailAsync(email) is not null)
                continue; // already exists

            var user = new User
            {
                Id          = Guid.NewGuid(),
                TenantId    = tenant.Id,
                Departments = [department],   // assign to Consulting department
                FullName    = fullName,
                Email       = email,
                UserName    = email,
                Role        = role,
                IsActive    = true,
                CreatedAt   = DateTime.UtcNow,
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                logger.LogError("DevSeeder: failed to create {Email} — {Errors}", email, errors);
                throw new InvalidOperationException($"DevSeeder (Acme) failed: {errors}");
            }

            // Register email routing in master if not already there
            if (!masterDb.UserEmailLookups.Any(l => l.NormalizedEmail == email.ToUpperInvariant()))
            {
                masterDb.UserEmailLookups.Add(new UserEmailLookup
                {
                    NormalizedEmail = email.ToUpperInvariant(),
                    AgreementNumber = AcmeAgreementNumber,
                });
            }

            logger.LogInformation("DevSeeder: created user {Email} in Acme A/S.", email);
        }
        await masterDb.SaveChangesAsync();

        // ── Ensure each case exists ───────────────────────────────────────────
        // Use the first TenantAdmin as the case creator
        var creator = await userManager.FindByEmailAsync(AcmeAdminEmail);
        if (creator is not null)
        {
            foreach (var (caseNo, name, description, startDate, endDate) in AcmeCases)
            {
                if (tenantDb.Cases.Any(c => c.CaseNo == caseNo))
                    continue; // already exists

                tenantDb.Cases.Add(new Case
                {
                    Id              = Guid.NewGuid(),
                    TenantId        = tenant.Id,
                    CreatedByUserId = creator.Id,
                    CaseNo          = caseNo,
                    Name            = name,
                    Description     = description,
                    StartDate       = startDate,
                    EndDate         = endDate,
                    Status          = CaseStatus.Active,
                    Departments     = [department],   // assign to the Consulting department
                    CreatedAt       = DateTime.UtcNow,
                });
                logger.LogInformation("DevSeeder: created case {CaseNo} '{Name}' in Acme A/S.", caseNo, name);
            }
            await tenantDb.SaveChangesAsync();
        }

        // ── Ensure default salary parts exist ────────────────────────────────
        await SeedSalaryPartsAsync(logger, tenantDb, tenant.Id, AcmeAgreementNumber);

        logger.LogInformation("DevSeeder: Acme A/S ({N}.sqlite) is fully seeded.", AcmeAgreementNumber);
    }

    // ── Beta Corp A/S (#100003) ───────────────────────────────────────────────
    // 2 departments, 1 admin, 2 managers, 17 employees (incl. jane.doe1@acme.invalid),
    // 20 cases.

    private const int    BetaAgreementNumber = 100003;
    private const string BetaAdminEmail      = "admin@betacorp.invalid";
    private const string BetaAdminPassword   = "Admin1234!";

    private static readonly (string FullName, string Email, string Password, UserRole Role, string Department)[] BetaUsers =
    [
        // TenantAdmin
        ("Beta Admin",         "admin@betacorp.invalid",            "Admin1234!",                   UserRole.TenantAdmin, "Development"),
        // Managers
        ("Alice Sørensen",     "alice.sorensen@betacorp.invalid",   "Alice.Sorensen1!",             UserRole.Manager,     "Development"),
        ("Mikkel Strand",      "mikkel.strand@betacorp.invalid",    "Mikkel.Strand1!",              UserRole.Manager,     "Operations"),
        // Employees – Development
        ("jane.doe1@acme.invalid – Jane Doe", "jane.doe1@acme.invalid", "jane.doe1@Acme.invalid", UserRole.Manager,     "Development"),
        ("Lasse Thomsen",      "lasse.thomsen@betacorp.invalid",    "Lasse.Thomsen1!",              UserRole.Employee,    "Development"),
        ("Nora Christensen",   "nora.christensen@betacorp.invalid", "Nora.Christensen1!",           UserRole.Employee,    "Development"),
        ("Erik Madsen",        "erik.madsen@betacorp.invalid",      "Erik.Madsen1!",                UserRole.Employee,    "Development"),
        ("Sara Nielsen",       "sara.nielsen@betacorp.invalid",     "Sara.Nielsen1!",               UserRole.Employee,    "Development"),
        ("Jonas Pedersen",     "jonas.pedersen@betacorp.invalid",   "Jonas.Pedersen1!",             UserRole.Employee,    "Development"),
        ("Maja Larsen",        "maja.larsen@betacorp.invalid",      "Maja.Larsen1!",                UserRole.Employee,    "Development"),
        ("Frederik Hansen",    "frederik.hansen@betacorp.invalid",  "Frederik.Hansen1!",            UserRole.Employee,    "Development"),
        ("Ida Jørgensen",      "ida.jorgensen@betacorp.invalid",    "Ida.Jorgensen1!",              UserRole.Employee,    "Development"),
        ("Oliver Jensen",      "oliver.jensen@betacorp.invalid",    "Oliver.Jensen1!",              UserRole.Employee,    "Development"),
        // Employees – Operations
        ("Emma Andersen",      "emma.andersen@betacorp.invalid",    "Emma.Andersen1!",              UserRole.Employee,    "Operations"),
        ("Lucas Poulsen",      "lucas.poulsen@betacorp.invalid",    "Lucas.Poulsen1!",              UserRole.Employee,    "Operations"),
        ("Sofia Møller",       "sofia.moller@betacorp.invalid",     "Sofia.Moller1!",               UserRole.Employee,    "Operations"),
        ("Mathias Lund",       "mathias.lund@betacorp.invalid",     "Mathias.Lund1!",               UserRole.Employee,    "Operations"),
        ("Freja Kristensen",   "freja.kristensen@betacorp.invalid", "Freja.Kristensen1!",           UserRole.Employee,    "Operations"),
        ("Anton Rasmussen",    "anton.rasmussen@betacorp.invalid",  "Anton.Rasmussen1!",            UserRole.Employee,    "Operations"),
        ("Clara Berg",         "clara.berg@betacorp.invalid",       "Clara.Berg1!",                 UserRole.Employee,    "Operations"),
        ("Victor Holm",        "victor.holm@betacorp.invalid",      "Victor.Holm1!",                UserRole.Employee,    "Operations"),
    ];

    private static readonly (string CaseNo, string Name, string Description, DateTime? StartDate, DateTime? EndDate)[] BetaCases =
    [
        ("BC-001", "ERP Migration",           "Migrate legacy ERP to SAP S/4HANA.",                  new DateTime(2026,1,1),  new DateTime(2026,9,30)),
        ("BC-002", "API Gateway",             "Design and deploy a central API gateway.",             new DateTime(2026,1,15), new DateTime(2026,6,30)),
        ("BC-003", "DevOps Pipeline",         "Build CI/CD pipelines for all microservices.",         new DateTime(2026,2,1),  new DateTime(2026,7,31)),
        ("BC-004", "Identity Platform",       "Implement SSO and MFA across all systems.",            new DateTime(2026,2,1),  new DateTime(2026,8,31)),
        ("BC-005", "Supply Chain Analytics",  "Build real-time analytics dashboards for logistics.",  new DateTime(2026,3,1),  null),
        ("BC-006", "Customer 360",            "Unified customer view across CRM and support.",        new DateTime(2026,3,1),  new DateTime(2026,10,31)),
        ("BC-007", "Data Lake",               "Centralise all raw data in a cloud data lake.",        new DateTime(2026,1,1),  new DateTime(2026,12,31)),
        ("BC-008", "Inventory Optimisation",  "ML-based demand forecasting for inventory.",           new DateTime(2026,4,1),  null),
        ("BC-009", "Compliance Portal",       "GDPR and ISO 27001 self-service compliance tool.",     new DateTime(2026,2,15), new DateTime(2026,11,30)),
        ("BC-010", "Warehouse App",           "Mobile app for warehouse scanning and pick-lists.",    new DateTime(2026,3,15), new DateTime(2026,9,30)),
        ("BC-011", "BI Dashboard v3",         "Third generation of the management BI suite.",         new DateTime(2026,1,1),  new DateTime(2026,6,30)),
        ("BC-012", "E-Commerce Platform",     "New headless commerce platform with microservices.",   new DateTime(2026,5,1),  null),
        ("BC-013", "HR Self-Service",         "Employee self-service portal for HR processes.",       new DateTime(2026,4,1),  new DateTime(2026,10,31)),
        ("BC-014", "Network Modernisation",   "Upgrade on-premise network to SD-WAN.",               new DateTime(2026,3,1),  new DateTime(2026,8,31)),
        ("BC-015", "Fraud Detection",         "Real-time transaction fraud detection service.",       new DateTime(2026,2,1),  new DateTime(2026,7,31)),
        ("BC-016", "Partner Portal",          "B2B portal for suppliers and partners.",               new DateTime(2026,5,1),  null),
        ("BC-017", "Quality Management",      "Digital quality control and audit management.",        new DateTime(2026,4,15), new DateTime(2026,12,31)),
        ("BC-018", "IoT Platform",            "Connect factory floor sensors to cloud analytics.",    new DateTime(2026,6,1),  null),
        ("BC-019", "Service Desk Automation", "AI-assisted ticket routing and resolution.",           new DateTime(2026,3,1),  new DateTime(2026,9,30)),
        ("BC-020", "Green IT Initiative",     "Measure and reduce cloud carbon footprint.",           new DateTime(2026,1,1),  new DateTime(2026,12,31)),
    ];

    private static async Task SeedBetaCorpTenantAsync(
        ILogger logger, MasterDbContext masterDb,
        TenantDbContextFactory factory, IServiceScopeFactory scopeFactory)
    {
        // ── Ensure tenant exists ──────────────────────────────────────────────
        var tenant = masterDb.Tenants.FirstOrDefault(t => t.AgreementNumber == BetaAgreementNumber);
        if (tenant is null)
        {
            tenant = new Tenant
            {
                Id              = Guid.NewGuid(),
                Name            = "Beta Corp A/S",
                Slug            = "beta-corp-as",
                AgreementNumber = BetaAgreementNumber,
                IsActive        = true,
                CreatedAt       = DateTime.UtcNow,
            };
            masterDb.Tenants.Add(tenant);
            await masterDb.SaveChangesAsync();
            logger.LogInformation("DevSeeder: created Beta Corp A/S tenant in master.");
        }

        await factory.EnsureReadyAsync(BetaAgreementNumber);

        using var scope  = scopeFactory.CreateScope();
        var resolver     = scope.ServiceProvider.GetRequiredService<TenantResolver>();
        resolver.AgreementNumber = BetaAgreementNumber;
        var userManager  = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var tenantDb     = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // ── Ensure departments exist ──────────────────────────────────────────
        var deptDev = tenantDb.Departments.FirstOrDefault(d => d.Name == "Development");
        if (deptDev is null)
        {
            deptDev = new Department
            {
                Id            = Guid.NewGuid(),
                TenantId      = tenant.Id,
                Name          = "Development",
                ApprovalCycle = ApprovalCycle.Monthly,
                EntryMethod   = TimeEntryMethod.WeeklyTimesheet,
                CreatedAt     = DateTime.UtcNow,
            };
            tenantDb.Departments.Add(deptDev);
        }

        var deptOps = tenantDb.Departments.FirstOrDefault(d => d.Name == "Operations");
        if (deptOps is null)
        {
            deptOps = new Department
            {
                Id            = Guid.NewGuid(),
                TenantId      = tenant.Id,
                Name          = "Operations",
                ApprovalCycle = ApprovalCycle.Weekly,
                EntryMethod   = TimeEntryMethod.Daily,
                CreatedAt     = DateTime.UtcNow,
            };
            tenantDb.Departments.Add(deptOps);
        }
        await tenantDb.SaveChangesAsync();

        // ── Ensure each user exists ───────────────────────────────────────────
        foreach (var (displayName, email, password, role, deptName) in BetaUsers)
        {
            if (await userManager.FindByEmailAsync(email) is not null)
                continue; // already exists

            var dept = deptName == "Development" ? deptDev : deptOps;

            // Jane Doe's full name in this tenant
            var fullName = email == "jane.doe1@acme.invalid" ? "Jane Doe" : displayName;

            var user = new User
            {
                Id          = Guid.NewGuid(),
                TenantId    = tenant.Id,
                Departments = [dept],
                FullName    = fullName,
                Email       = email,
                UserName    = email,
                Role        = role,
                IsActive    = true,
                CreatedAt   = DateTime.UtcNow,
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                logger.LogError("DevSeeder: failed to create {Email} in Beta Corp — {Errors}", email, errors);
                throw new InvalidOperationException($"DevSeeder (Beta Corp) failed: {errors}");
            }

            // Register email lookup — only add if not already pointing to this tenant
            var normalized = email.ToUpperInvariant();
            if (!masterDb.UserEmailLookups.Any(l =>
                    l.NormalizedEmail == normalized &&
                    l.AgreementNumber == BetaAgreementNumber))
            {
                masterDb.UserEmailLookups.Add(new UserEmailLookup
                {
                    NormalizedEmail = normalized,
                    AgreementNumber = BetaAgreementNumber,
                });
            }

            logger.LogInformation(
                "DevSeeder: created {Email} ({Role}, {Dept}) in Beta Corp A/S.",
                email, role, deptName);
        }
        await masterDb.SaveChangesAsync();

        // ── Ensure each case exists ───────────────────────────────────────────
        var creator = await userManager.FindByEmailAsync(BetaAdminEmail);
        if (creator is not null)
        {
            foreach (var (caseNo, name, description, startDate, endDate) in BetaCases)
            {
                if (tenantDb.Cases.Any(c => c.CaseNo == caseNo))
                    continue;

                tenantDb.Cases.Add(new Case
                {
                    Id              = Guid.NewGuid(),
                    TenantId        = tenant.Id,
                    CreatedByUserId = creator.Id,
                    CaseNo          = caseNo,
                    Name            = name,
                    Description     = description,
                    StartDate       = startDate,
                    EndDate         = endDate,
                    Departments     = [deptDev, deptOps],   // shared across both departments
                    Status          = CaseStatus.Active,
                    CreatedAt       = DateTime.UtcNow,
                });
                logger.LogInformation(
                    "DevSeeder: created case {CaseNo} '{Name}' in Beta Corp A/S.", caseNo, name);
            }
            await tenantDb.SaveChangesAsync();
        }

        // ── Ensure default salary parts exist ────────────────────────────────
        await SeedSalaryPartsAsync(logger, tenantDb, tenant.Id, BetaAgreementNumber);

        logger.LogInformation(
            "DevSeeder: Beta Corp A/S ({N}.sqlite) is fully seeded — 2 depts, {U} users, 20 cases.",
            BetaAgreementNumber, BetaUsers.Length);
    }
}
