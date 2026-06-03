# 10Cases — Technical Documentation

> Internal developer reference. Last updated: 2026-06-02.

---

## 0. Running the Application in Development

### Prerequisites

| Tool | Minimum version | Check |
|------|----------------|-------|
| .NET SDK | 10.0 | `dotnet --version` |
| Node.js | 20 LTS | `node --version` |
| npm | 10 | `npm --version` |
| EF Core CLI | 10.x | `dotnet ef --version` |

Install the EF Core CLI if missing:
```bash
dotnet tool install --global dotnet-ef
```

---

### First-time setup

Run these once after cloning the repository.

```bash
# Install frontend dependencies
cd src/tencases-client
npm install
```

The API has no separate restore step — `dotnet run` restores NuGet packages automatically.

---

### Starting the application

The API and frontend must run in **two separate terminals** simultaneously.

**Terminal 1 — API**

```bash
cd src/TenCases.Api
dotnet run --launch-profile http
```

The API starts on `http://localhost:5167`.

On first run, the following happens automatically:
1. `master.sqlite` is created and migrated.
2. The **DevSeeder** runs — it creates the Platform tenant and the SuperAdmin account.
3. `100001.sqlite` (the platform tenant database) is created with `EnsureCreated`.

Expected output when seeding completes:
```
info: TenCases.Api.Data.AppDbContext[0]
      DevSeeder: created admin@tencases.dev in 100001.sqlite
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://localhost:5167
```

**Terminal 2 — Frontend**

```bash
cd src/tencases-client
npm run dev
```

The frontend starts on `http://localhost:5173`. Vite proxies all `/api` requests to `http://localhost:5167` automatically — no configuration needed.

Open **http://localhost:5173** in your browser.

---

### Default dev credentials

| Field | Value |
|-------|-------|
| Email | `admin@tencases.dev` |
| Password | `Admin1234!` |
| Role | SuperAdmin |
| Tenant | Platform (#100001) |

The SuperAdmin is in the platform tenant, which has no time-entry features. To test time registration, create a regular tenant first via the **Tenants** page.

---

### Resetting the database

If you change a data model and need a clean slate:

```bash
# Stop the API first, then from src/TenCases.Api:
Remove-Item *.sqlite          # Windows PowerShell
# or
rm *.sqlite                   # macOS / Linux
```

Then restart the API — all databases are recreated from scratch and the DevSeeder re-seeds the SuperAdmin account.

> **Note:** Only tenant databases (`100001.sqlite`, `482317.sqlite` etc.) need to be deleted after a schema change. `master.sqlite` uses EF Core migrations and must **not** be deleted unless you also want to lose the tenant registry.

If you only changed the master schema (Tenants, UserEmailLookups, RefreshTokens):

```bash
# Generate a master migration from src/TenCases.Api
dotnet ef migrations add <Name> --context MasterDbContext --output-dir Data/MasterMigrations
# Restart — migration is applied automatically
```

If you only changed the tenant schema (Users, Departments, Cases, TimeEntries etc.):

```bash
# Delete only the tenant .sqlite files, not master.sqlite
Remove-Item *.sqlite -Exclude master.sqlite    # Windows PowerShell
# or
rm $(ls *.sqlite | grep -v master.sqlite)      # macOS / Linux
# Restart — EnsureCreated recreates tenant DBs from the current model
```

---

### Useful dev endpoints

The OpenAPI schema is available while running in Development:

```
http://localhost:5167/openapi/v1.json
```

Import it into Postman, Insomnia, or Bruno for a full list of endpoints with request/response shapes.

---

## 1. Project Overview

10Cases is a multi-tenant SaaS platform for time registration. Employees log hours against cases/projects. Managers approve hours per period (weekly or monthly). The system provides full data isolation per tenant, role-based access control, Excel/CSV export, and an internal audit log.

**Technology stack:**

| Layer | Technology |
|-------|-----------|
| Backend | .NET 10 Web API |
| Frontend | React 19 + TypeScript + Vite |
| ORM | Entity Framework Core 10 |
| Auth | ASP.NET Core Identity + JWT Bearer |
| DB (dev) | SQLite via EnsureCreated |
| DB (prod) | SQLite via migrations (switchable to PostgreSQL) |
| Export | ClosedXML (.xlsx) + built-in CSV |

---

## 2. Architecture

### Monorepo Structure

```
10cases/
├── productrequirement.md
├── techdoc.md
└── src/
    ├── TenCases.Api/               # .NET 10 Web API
    │   ├── Auth/                   # JWT settings, TokenService, claim constants
    │   ├── Controllers/            # API endpoints
    │   ├── Data/                   # DbContexts, TenantResolver, TenantDbContextFactory, DevSeeder
    │   ├── Data/Migrations/        # AppDbContext (tenant) migrations
    │   ├── Data/MasterMigrations/  # MasterDbContext migrations
    │   ├── Extensions/             # ClaimsPrincipal helpers
    │   ├── Models/                 # EF Core entities
    │   └── Services/               # PeriodService, ReportService, ExportService
    └── tencases-client/            # React 19 + TypeScript + Vite
        └── src/
            ├── api/                # Typed fetch client, endpoint modules
            ├── context/            # AuthContext (JWT parsing, tenant switching)
            ├── components/         # Layout, PrivateRoute
            └── pages/              # Login, TimeEntry, MySubmissions, ApprovalQueue, Reports, Tenants etc.
```

### Overall Flow

In **development** the API runs on `http://localhost:5167` and the frontend on `http://localhost:5173`. Vite's dev server proxies all `/api` requests to the API.

In **production** the frontend is built (`npm run build`) and the `dist/` output is copied into the API's `wwwroot/`. The API then serves both the React app and all API endpoints from a single process and port. React Router routes are handled by `MapFallbackToFile("index.html")`.

Alternatively, the frontend and API can be hosted on separate servers by setting `VITE_API_BASE_URL` at frontend build time.

---

## 3. Database Architecture

### Two Database Levels

The system uses one **master database** and one **per-tenant database** per tenant.

#### master.sqlite

A single, fixed database always named `master.sqlite`. Contains only cross-tenant platform data:

| Table | Purpose |
|-------|---------|
| `Tenants` | Tenant registry: name, slug, agreement number, active/inactive |
| `UserEmailLookups` | Maps normalised email → agreement number (used at login to find the correct tenant DB) |
| `RefreshTokens` | Refresh tokens with user ID and agreement number reference (the user lives in the tenant DB) |

#### {agreementNumber}.sqlite

A separate SQLite file per tenant, named after the tenant's unique 6-digit agreement number (e.g. `482317.sqlite`). Contains all business data for that tenant:

| Table | Contents |
|-------|---------|
| ASP.NET Identity tables | `AspNetUsers`, `AspNetRoles` etc. |
| `Departments` | Departments with approval cycle and entry method |
| `Cases` | Cases/projects |
| `ApprovalPeriods` | One period per employee per cycle with status |
| `TimeEntries` | The actual time registrations |
| `AuditLogs` | Read-only log of all changes |

**Why two levels?**
Full data isolation per tenant. One tenant can never access another tenant's data — neither in code nor at the database level. The master database is the bridge: it knows which file belongs to which tenant, but knows nothing about the business data.

#### File Location

In dev, `.sqlite` files are created in the project directory (current directory). In production, set `TenantDb:BasePath` (e.g. `/var/lib/tencases/databases`) and all files will be created there. The directory is created automatically on startup.

---

## 4. Data Models

### Tenant *(master.sqlite)*

| Field | Type | Notes |
|-------|------|-------|
| `Id` | `Guid` | PK |
| `Name` | `string` | Company name |
| `Slug` | `string` | URL-friendly name, unique index |
| `AgreementNumber` | `int` | Unique 6-digit number (100001–999999), used as the DB filename |
| `IsActive` | `bool` | Can be set to `false` by SuperAdmin to suspend the tenant |
| `CreatedAt` | `DateTime` | |

### UserEmailLookup *(master.sqlite)*

| Field | Type | Notes |
|-------|------|-------|
| `NormalizedEmail` | `string` | PK — uppercase email |
| `AgreementNumber` | `int` | Which tenant DB the user lives in |

### RefreshToken *(master.sqlite)*

| Field | Type | Notes |
|-------|------|-------|
| `Id` | `Guid` | PK |
| `UserId` | `Guid` | Reference to user — no FK, user lives in tenant DB |
| `AgreementNumber` | `int` | Which tenant DB the user's account belongs to |
| `Token` | `string` | Cryptographically random base64 string, unique index |
| `ExpiresAt` | `DateTime` | 7 days from issuance |
| `IsRevoked` | `bool` | Set to `true` on rotation or logout |
| `CreatedAt` | `DateTime` | |

### User *(tenant DB)*

Inherits from `IdentityUser<Guid>` (providing `Email`, `UserName`, `PasswordHash` etc. from Identity).

| Field | Type | Notes |
|-------|------|-------|
| `TenantId` | `Guid` | Which tenant the user belongs to |
| `DepartmentId` | `Guid?` | Can be null |
| `FullName` | `string` | |
| `Role` | `UserRole` (enum) | `Employee`, `Manager`, `TenantAdmin`, `SuperAdmin` |
| `IsActive` | `bool` | Inactive users cannot log in |
| `CreatedAt` | `DateTime` | |

### Department *(tenant DB)*

| Field | Type | Notes |
|-------|------|-------|
| `Id` | `Guid` | PK |
| `TenantId` | `Guid` | |
| `Name` | `string` | |
| `ApprovalCycle` | `ApprovalCycle` (enum) | `Weekly` or `Monthly` |
| `EntryMethod` | `TimeEntryMethod` (enum) | `Daily` or `WeeklyTimesheet` |
| `CreatedAt` | `DateTime` | |

### Case *(tenant DB)*

| Field | Type | Notes |
|-------|------|-------|
| `Id` | `Guid` | PK |
| `TenantId` | `Guid` | |
| `CreatedByUserId` | `Guid` | FK → User (Restrict) |
| `Name` | `string` | |
| `Description` | `string?` | |
| `Status` | `CaseStatus` (enum) | `Active` or `Archived` |
| `CreatedAt` | `DateTime` | |

### ApprovalPeriod *(tenant DB)*

One record per employee per period. Created automatically the first time an employee registers time in a new period (`PeriodService.GetOrCreateAsync`).

| Field | Type | Notes |
|-------|------|-------|
| `Id` | `Guid` | PK |
| `TenantId` | `Guid` | |
| `DepartmentId` | `Guid` | FK → Department |
| `UserId` | `Guid` | FK → User |
| `PeriodStart` | `DateOnly` | First day of the period |
| `PeriodEnd` | `DateOnly` | Last day of the period |
| `Status` | `PeriodStatus` (enum) | `Open`, `Submitted`, `Approved` |
| `ApprovedByUserId` | `Guid?` | Who approved it |
| `ApprovedAt` | `DateTime?` | |
| `RejectionNote` | `string?` | Filled in on rejection |
| `CreatedAt` | `DateTime` | |

**PeriodStatus flow:**

```
Open ──(submit)──► Submitted ──(approve)──► Approved (locked)
                       │
                   (reject + note)
                       │
                       ▼
                     Open (employee can edit again)
```

Once a period is `Approved`, no time entries linked to it can be created, modified, or deleted.

### TimeEntry *(tenant DB)*

| Field | Type | Notes |
|-------|------|-------|
| `Id` | `Guid` | PK |
| `TenantId` | `Guid` | |
| `UserId` | `Guid` | FK → User |
| `CaseId` | `Guid` | FK → Case |
| `ApprovalPeriodId` | `Guid` | FK → ApprovalPeriod |
| `Date` | `DateOnly` | Registration date |
| `Hours` | `decimal(5,2)` | e.g. 7.50 |
| `Note` | `string?` | Optional |
| `CreatedAt` | `DateTime` | |
| `UpdatedAt` | `DateTime` | |

### AuditLog *(tenant DB)*

| Field | Type | Notes |
|-------|------|-------|
| `Id` | `Guid` | PK |
| `TenantId` | `Guid` | Index: (TenantId, Timestamp) |
| `UserId` | `Guid` | Who performed the action |
| `EntityType` | `string` | e.g. `"TimeEntry"`, `"ApprovalPeriod"` |
| `EntityId` | `Guid` | Index: (EntityType, EntityId) |
| `Action` | `string` | e.g. `"Created"`, `"Approved"` |
| `Before` | `string?` | JSON snapshot before the change |
| `After` | `string?` | JSON snapshot after the change |
| `Timestamp` | `DateTime` | |

> **Note:** The AuditLog infrastructure (model + indexes) is in place, but the actual writes to the audit log have not yet been implemented in controllers and services.

---

## 5. Authentication and JWT

### Login Flow (step by step)

1. Client sends `POST /api/auth/login` with email + password.
2. The API looks up `UserEmailLookups` in **master.sqlite** → finds the `AgreementNumber`.
3. A new DI scope is created with `TenantResolver.AgreementNumber` set to the found number.
4. `UserManager` finds the user in the correct **tenant DB** and validates the password via ASP.NET Identity.
5. `TokenService.CreateAccessToken()` issues a JWT access token (60 min).
6. A refresh token is generated and stored in **master.sqlite** with the `AgreementNumber`.
7. Both tokens are returned to the client.

The frontend stores tokens in `localStorage` and sends the access token as `Authorization: Bearer <token>`.

### JWT Token Claims

| Claim | Code Constant | Contents |
|-------|--------------|---------|
| `sub` | `JwtRegisteredClaimNames.Sub` | User's `Guid` |
| `email` | `JwtRegisteredClaimNames.Email` | Email address |
| `jti` | `JwtRegisteredClaimNames.Jti` | Unique token ID |
| `tenantId` | `AppClaims.TenantId` | Tenant `Guid` |
| `tenantName` | `AppClaims.TenantName` | Tenant name (for UI display) |
| `agreementNumber` | `AppClaims.AgreementNumber` | 6-digit number — used for DB routing |
| `appRole` | `AppClaims.Role` | `Employee`, `Manager`, `TenantAdmin` or `SuperAdmin` |
| `fullName` | `AppClaims.FullName` | User's full name |
| `departmentId` | `AppClaims.DepartmentId` | Only present if the user has a department |
| `isImpersonating` | `AppClaims.IsImpersonating` | `"true"` only during tenant switching |

The `appRole` claim is prefixed to avoid collision with ASP.NET Identity's own role claims.

### Refresh Token Rotation

`POST /api/auth/refresh` works on a rotation principle:
1. The submitted token is validated (exists, not revoked, not expired).
2. The `AgreementNumber` from the stored token is used to open the correct tenant DB.
3. The old token is marked `IsRevoked = true`.
4. A new refresh token is stored in master.
5. A new access token is issued.

Refresh tokens are valid for 7 days.

### Tenant Switching / Impersonation (SuperAdmin only)

`POST /api/auth/switch-tenant/{tenantId}` returns an **impersonation token** with `isImpersonating: "true"` and a fixed expiry of 60 minutes. The token carries the selected tenant's `tenantId`, `tenantName` and `agreementNumber` — so the middleware routes all DB queries to the correct tenant DB. No new refresh token is issued for impersonation.

The frontend saves the original access token in `localStorage.originalAccessToken` and restores it on exit.

---

## 6. Role System

| Role | Permissions |
|------|------------|
| **Employee** | Register own time, edit open periods, submit for approval, view own cases and periods |
| **Manager** | Everything Employee can + view team's periods (own department), approve/reject submitted periods, view department reports |
| **TenantAdmin** | Everything Manager can + manage users and departments for own tenant, view all reports across the tenant, assign roles Employee/Manager/TenantAdmin |
| **SuperAdmin** | Everything + manage all tenants, switch to other tenants (impersonation), assign all roles including SuperAdmin |

**TenantAdmin cannot:**
- Assign the SuperAdmin role
- Edit a user who is already a SuperAdmin
- View or access data in other tenants

---

## 7. API Endpoints

All endpoints require authentication unless otherwise stated. Base path: `/api`.

### Auth

| Method | Path | Description | Access |
|--------|------|-------------|--------|
| POST | `/auth/register-tenant` | Self-service creation of a new tenant | Anonymous |
| POST | `/auth/login` | Login, returns access + refresh token | Anonymous |
| POST | `/auth/refresh` | Issue new token (rotation) | Anonymous |
| POST | `/auth/switch-tenant/{tenantId}` | Impersonation token for another tenant | SuperAdmin |
| POST | `/auth/logout` | Revoke refresh token | Authenticated |

### Tenants

| Method | Path | Description | Access |
|--------|------|-------------|--------|
| GET | `/tenants` | List all tenants | SuperAdmin |
| GET | `/tenants/{id}` | Get single tenant | SuperAdmin, TenantAdmin (own only) |
| POST | `/tenants` | Create new tenant with TenantAdmin | SuperAdmin |
| POST | `/tenants/{id}/toggle-active` | Activate/deactivate tenant | SuperAdmin |

### Users and Departments — `api/tenants/{tenantId}/...`

Middleware matches `/api/tenants/{guid}/...` and sets `TenantResolver` to the relevant tenant's DB so `AppDbContext` opens the correct file.

| Method | Path | Description | Access |
|--------|------|-------------|--------|
| GET | `.../departments` | List departments | SuperAdmin, TenantAdmin |
| POST | `.../departments` | Create department | SuperAdmin, TenantAdmin |
| GET | `.../users` | List users | SuperAdmin, TenantAdmin |
| POST | `.../users` | Create user | SuperAdmin, TenantAdmin |
| PUT | `.../users/{userId}` | Update user (role, email, department, active) | SuperAdmin, TenantAdmin |
| POST | `.../users/{userId}/reset-password` | Reset password | SuperAdmin, TenantAdmin |
| POST | `.../users/{userId}/toggle-active` | Block/reactivate user | SuperAdmin, TenantAdmin |
| DELETE | `.../users/{userId}` | Delete (soft delete if time entries exist) | SuperAdmin, TenantAdmin |

### Cases

| Method | Path | Description | Access |
|--------|------|-------------|--------|
| GET | `/cases` | List all active/archived cases in the tenant | All |
| POST | `/cases` | Create new case | All |

### Time Entries

| Method | Path | Description | Access |
|--------|------|-------------|--------|
| GET | `/time-entries?periodId=` | List own time entries | All |
| GET | `/time-entries/{id}` | Get single entry | Owner |
| POST | `/time-entries` | Create entry (period auto-created if needed) | All |
| PUT | `/time-entries/{id}` | Update entry (open period only) | Owner |
| DELETE | `/time-entries/{id}` | Delete entry (open period only) | Owner |

### Periods

| Method | Path | Description | Access |
|--------|------|-------------|--------|
| GET | `/periods?year=&month=` | List own periods | All |
| GET | `/periods/team?year=&month=&status=` | List team's periods | Manager+ |
| GET | `/periods/{id}` | Get period with time entries | Owner or Manager+ |
| POST | `/periods/{id}/submit` | Submit for approval | Owner |
| POST | `/periods/{id}/approve` | Approve (locks all entries) | Manager+ |
| POST | `/periods/{id}/reject` | Reject with note (reopens for editing) | Manager+ |

### Reports

All report endpoints accept `?format=json|csv|xlsx`. CSV and XLSX are returned as file downloads.

| Method | Path | Description | Access |
|--------|------|-------------|--------|
| GET | `/reports/hours-by-employee` | Hours per employee per period | Manager+ |
| GET | `/reports/hours-by-case` | Hours per case per period | Manager+ |
| GET | `/reports/approval-status` | Approval status overview | Manager+ |

Shared filters: `year`, `month`, `departmentId`. Managers only see their own department. TenantAdmin/SuperAdmin see all.

---

## 8. Multi-Tenant Middleware

### How TenantResolver Works

`TenantResolver` is a **scoped** service (one per HTTP request). It has a single property: `AgreementNumber`. `AppDbContext` reads this property in its DI options factory to build the connection string to the correct `.sqlite` file.

```
Request
  → [UseAuthentication]    JWT is validated, claims are populated
  → [UseAuthorization]     Role check
  → [Tenant middleware]    TenantResolver.AgreementNumber is set
  → [Controller ctor]      AppDbContext is constructed with CorrectDb.sqlite
  → [Action]               Queries run against the correct DB
```

### Resolution Priority

1. **Route match**: URL matches `/api/tenants/{guid}/...` → looks up the tenant GUID in master.sqlite → sets `AgreementNumber`. Covers SuperAdmin managing another tenant's data.

2. **JWT claim**: If not set by route match, the `agreementNumber` claim is read from the JWT. Covers all normal requests (including impersonation, which carries the selected tenant's number in the token).

### AppDbContext Startup Fallback

During startup (migration loop) there is no HTTP request to set `TenantResolver`. `AppDbContext` uses a fallback connection string (`_startup_placeholder.sqlite`) when `AgreementNumber` is 0 or null. Tenant DB migrations are run via `TenantDbContextFactory.CreateFor(agreementNumber)` which builds its own `DbContextOptions` outside of DI.

### Important: Lazy Resolution of UserManager

`AppDbContext` options are baked in at construction time. Therefore `UserManager<User>` must **never** be constructor-injected in controllers that need to use a different DB than what the JWT claim indicates (e.g. login, tenant creation).

Correct pattern:

```csharp
using var scope = scopeFactory.CreateScope();
var resolver = scope.ServiceProvider.GetRequiredService<TenantResolver>();
resolver.AgreementNumber = targetAgreementNumber; // FIRST
var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>(); // THEN
```

---

## 9. Migration Strategy

Controlled by `TenantDb:UseMigrations` in appsettings.

### Development (`UseMigrations: false`)

`EnsureCreated()` is used. EF Core creates the schema directly from the model definition. No migration files are needed for tenant DBs.

**When the schema changes in dev:** Delete the tenant `.sqlite` files and restart. They are recreated automatically with the new schema.

```bash
cd src/TenCases.Api
Remove-Item *.sqlite -Exclude master.sqlite
dotnet run --launch-profile http
```

The master database ALWAYS uses migrations and must never be deleted.

### Production (`UseMigrations: true`)

`MigrateAsync()` is used. Migrations are applied in order. Data is preserved.

**Startup sequence:**

```
1. masterDb.Database.Migrate()         — always run migrations on master
2. DevSeeder.SeedAsync()               — Development environment only
3. for each tenant: EnsureReadyAsync() — migrations or EnsureCreated per strategy
```

### Adding a Migration (for Production)

```bash
# From src/TenCases.Api

# Schema change in tenant DBs (Users, Departments, Cases etc.):
dotnet ef migrations add <Name> --context AppDbContext --output-dir Data/Migrations

# Schema change in master DB (Tenants, UserEmailLookups, RefreshTokens):
dotnet ef migrations add <Name> --context MasterDbContext --output-dir Data/MasterMigrations
```

On the next server restart, the new migrations are automatically applied to all existing tenant DBs and master.

---

## 10. Dev vs. Production

| Aspect | Development | Production |
|--------|------------|------------|
| `ASPNETCORE_ENVIRONMENT` | `Development` | `Production` |
| JWT Secret | `appsettings.Development.json` | **Environment variable** `JwtSettings__Secret` |
| DB strategy (tenant) | `EnsureCreated` | `MigrateAsync` |
| DB file location | Project directory | `TenantDb:BasePath` (e.g. `/var/lib/tencases/databases`) |
| DevSeeder | Runs automatically — creates Platform tenant + SuperAdmin | Does not run |
| OpenAPI (`/openapi/v1.json`) | Available | Not available |
| HTTPS redirect | Disabled | Active (`UseHttpsRedirection`) |
| CORS allowed origins | `http://localhost:5173` (default) | `Cors:AllowedOrigins` in appsettings |
| React SPA | Served by Vite dev server | Served by .NET via `wwwroot/` |
| Log level | Information | Warning |
| Dev login | `admin@tencases.dev` / `Admin1234!` | No automatic users |

---

## 11. Production Checklist

### Environment Variables That MUST Be Set

```
ASPNETCORE_ENVIRONMENT=Production
JwtSettings__Secret=<at least 64 random characters>
```

Optional (can also be set in `appsettings.Production.json`):

```
TenantDb__BasePath=/var/lib/tencases/databases
Cors__AllowedOrigins=https://your-domain.com
```

### First-Time Server Setup

```bash
# 1. Create directory for databases and grant the .NET process write access
mkdir -p /var/lib/tencases/databases
chown www-data:www-data /var/lib/tencases/databases

# 2. Build the frontend
cd src/tencases-client
npm ci
npm run build

# 3. Copy the build to the API's wwwroot
mkdir -p ../TenCases.Api/wwwroot
cp -r dist/* ../TenCases.Api/wwwroot/

# 4. Publish the API
cd ../TenCases.Api
dotnet publish -c Release -o /opt/tencases

# 5. Start (or set up as a systemd service)
cd /opt/tencases
dotnet TenCases.Api.dll
```

On startup, the master.sqlite migration runs automatically. No tenant databases exist yet.

### Create the First Tenant

```http
POST /api/auth/register-tenant
Content-Type: application/json

{
  "companyName": "Acme Ltd",
  "adminName": "Admin User",
  "email": "admin@acme.com",
  "password": "StrongPassword123!"
}
```

This creates:
- A new `Tenant` record in master.sqlite
- A new `{agreementNumber}.sqlite` file with a fully migrated schema
- A `TenantAdmin` user in the tenant DB
- An email lookup record in master.sqlite

### Subsequent Deployments

```bash
# 1. Build and copy frontend (if there are changes)
cd src/tencases-client && npm run build
cp -r dist/* ../TenCases.Api/wwwroot/

# 2. Publish and replace the binary
cd ../TenCases.Api
dotnet publish -c Release -o /opt/tencases

# 3. Restart the service
systemctl restart tencases
```

All tenant migrations run automatically on startup.

---

## 12. Switching to PostgreSQL

The system is designed so that PostgreSQL can be connected without changing models or controllers.

### 1. Replace NuGet Package

```xml
<!-- TenCases.Api.csproj — remove SQLite, add Npgsql -->
<PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.*" />
```

### 2. Update Program.cs (3 places)

```csharp
// Master DB
options.UseNpgsql(masterConnectionString,
    b => b.MigrationsAssembly("TenCases.Api"));

// Per-tenant DB (AppDbContext options factory)
options.UseNpgsql(connStr);
```

### 3. Update TenantDbContextFactory

```csharp
public string GetConnectionString(int agreementNumber) =>
    $"Host=db-host;Database=tenant_{agreementNumber};Username=app;Password=secret";

// Options builder:
options.UseNpgsql(GetConnectionString(agreementNumber));
```

The connection string pattern can be parameterised via configuration.

### 4. Delete and Recreate Migrations

Existing SQLite migrations are not compatible with PostgreSQL:

```bash
# Delete all existing migrations
rm Data/Migrations/*.cs
rm Data/MasterMigrations/*.cs

# Recreate
dotnet ef migrations add InitialCreate --context AppDbContext --output-dir Data/Migrations
dotnet ef migrations add InitialCreate --context MasterDbContext --output-dir Data/MasterMigrations
```

### What Does NOT Need to Change

- Models, controllers, services — no changes required
- `AppDbContext.OnModelCreating()` — EF Core configuration is provider-agnostic
- `HasPrecision(5, 2)` on `TimeEntry.Hours` — supported by Npgsql
- Enum-to-string conversion — supported by Npgsql

---

## Appendix: Frontend API Client

The frontend uses a minimal typed fetch wrapper in `src/api/client.ts`. The access token is retrieved from `localStorage`. All non-2xx responses throw an `ApiError` with the HTTP status code and message from the API's error format (`{ error }`, `{ title }` or `{ detail }`).

In dev, Vite proxies all `/api` requests to `http://localhost:5167`. In production the proxy is not active — all requests are same-origin since .NET serves the SPA from `wwwroot/`.

To run the frontend and API on separate servers in production, set `VITE_API_BASE_URL` as a build-time variable:

```bash
VITE_API_BASE_URL=https://api.your-domain.com npm run build
```
