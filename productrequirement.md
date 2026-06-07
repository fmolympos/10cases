# Product Requirements — Time Registration System (10Cases)

## Summary

10Cases is a multi-tenant SaaS application for time registration. Employees log hours against cases or projects. Managers approve registered hours on a configurable weekly or monthly cycle. Managers and staff can view time across their teams. The system is built on the existing .NET Web API + React frontend in this repository.

---

## Goals and Success Criteria

| Goal | Success Metric |
|------|---------------|
| Employees can self-onboard | Any employee registers time correctly without training on day one |
| Fast approval flow | A manager completes a full monthly approval cycle in under 5 minutes |
| Data integrity | Zero time entries lost, overwritten, or editable after approval lock |

---

## Users and Roles

| Role | Description |
|------|-------------|
| **Employee** | Registers their own time on cases. Submits for approval. |
| **Manager** | Approves team hours per period. Views reports for their department. Configures entry method for their department. |
| **Tenant Admin** | Manages users, departments, and tenant-level settings. Can view all hours within the tenant. |
| **Super Admin** | Platform-level access across all tenants. Manages tenant provisioning. |

Staff (non-manager, non-admin) can view registered hours but cannot approve.

---

## Scope

**In scope**
- Multi-tenant architecture with complete data isolation between tenants
- Time entry against cases/projects (no sub-tasks in MVP)
- Configurable entry method per department: daily entries or weekly timesheet grid
- Monthly or weekly approval cycle (configurable per tenant or department)
- Period locking after manager approval (no edits after lock)
- Role-based access: Employee, Manager, Tenant Admin, Super Admin
- Case creation open to all roles within a tenant
- Reporting: hours per employee per period, hours per case, approval status overview
- Export to Excel/CSV
- In-app notifications (no email in MVP)
- Self-service tenant sign-up
- GDPR compliance and EU data residency
- Full audit log of all changes
- Mobile-friendly responsive web UI
- JWT-based username/password authentication
- SQLite for development; switchable to production DB via EF Core

**Out of scope**
- Payroll or salary system integration
- Leave and absence management
- Native iOS/Android mobile app
- Email notifications
- Client-facing portal
- Invoicing or billing

---

## Detailed Requirements

### 1. Multi-Tenancy

- Each tenant is fully isolated; no cross-tenant data access
- Tenant is identified by domain, subdomain, or tenant ID in JWT claims
- Tenant admin controls: user management, department setup, approval cycle setting, entry method per department

### 2. Case Management

- Any authenticated user can create a new case
- Case fields: name, description, status (active/archived)
- Employees can only log time on active cases they are assigned to (or all active cases — configurable by tenant admin)

### 3. Time Entry

- Entry method is set per department by the manager:
  - **Daily**: one or more entries per day, each linked to a case with duration in hours/minutes and optional note
  - **Weekly timesheet**: grid with days as columns and cases as rows; fill in hours per cell
- Employees can edit entries freely until the period is submitted or locked
- Entries belong to a period (week or month, matching the approval cycle)

### 4. Approval Workflow

- Approval cycle is configurable: weekly or monthly (set at tenant or department level)
- At end of period, employee submits their timesheet for approval
- Manager sees a list of all pending submissions from their team
- Manager can approve or reject (with a rejection note)
- On rejection, the period re-opens for the employee to correct and resubmit
- On approval, the period is **locked**: no further edits by the employee
- Managers can view historical approved periods

### 5. Reporting and Visibility

- **Hours per employee per period**: filter by department, period, employee
- **Hours per case/project**: filter by case, period, tenant-wide or per department
- **Approval status overview**: which employees have submitted, approved, or not yet submitted for the current period
- **Export**: all report views exportable to Excel (.xlsx) and CSV

### 6. Notifications (In-App)

- Employee is notified when their submission is approved or rejected
- Employee is reminded when a period is approaching its deadline and hours are missing or unsubmitted
- Manager is notified when a team member submits hours for approval
- Notification bell in the UI; unread count badge

### 7. Authentication and Security

- JWT-based authentication with username and password
- Refresh token support
- Passwords hashed with bcrypt or ASP.NET Core Identity default
- Role claims embedded in JWT (role, tenant ID, department ID)
- All API endpoints require authentication; role-checked via middleware
- GDPR: personal data deletable on request; data stored in EU region

### 8. Audit Log

- Every create, update, delete, and approval action is logged
- Log fields: timestamp, user ID, tenant ID, entity type, entity ID, action, before/after snapshot
- Audit log is read-only (no deletions); accessible to Tenant Admin and Super Admin

### 9. Tenant Onboarding

- Self-service sign-up flow: company name, admin email, password
- Tenant starts in a provisioned state immediately (no manual activation in MVP)
- Super Admin can view, suspend, or delete tenants via admin panel

### 10. Technical Architecture

| Layer | Technology |
|-------|-----------|
| Backend | .NET 9 Web API (this repo: `src/TenCases.Api`) |
| Frontend | React 19 + TypeScript + Vite (this repo: `src/tencases-client`) |
| ORM | Entity Framework Core |
| Database (dev) | SQLite |
| Database (prod) | TBD — EF Core migration-compatible (SQL Server or PostgreSQL) |
| Auth | ASP.NET Core Identity + JWT Bearer |
| API style | RESTful JSON |

---

## Constraints and Dependencies

- GDPR compliance required from day one; data must reside in EU
- All data mutations must produce audit log entries — enforced at service layer
- UI must be fully usable on mobile (responsive, touch-friendly)
- EF Core migrations must support swapping SQLite for a production database without code changes

---

## Open Questions and Assumptions

| # | Question / Assumption |
|---|----------------------|
| 1 | **Assumption**: Employees are assigned to one department; managers own one department. Cross-department managers are out of scope for MVP. |
| 2 | **Open**: Maximum number of cases per tenant — any limit? |
| 3 | **Open**: Should employees see each other's hours, or only managers/staff? |
| 4 | **Open**: Is there a concept of "expected hours" per period (e.g. 37.5h/week) to compare against registered hours? |
| 5 | **Open**: Rejection flow — can a manager partially approve a period (some days yes, some no)? |
| 6 | **Assumption**: Self-signup tenants are active immediately; no email verification required in MVP. |
| 7 | **Open**: Pricing model / tenant tiers — any feature gating needed? |

---

## Next Steps

1. Set up EF Core with SQLite in `TenCases.Api` — define `Tenant`, `User`, `Department`, `Case`, `TimeEntry`, `ApprovalPeriod`, and `AuditLog` models
2. Implement ASP.NET Core Identity + JWT auth with tenant-scoped claims
3. Build core time entry API endpoints (CRUD for entries, submit, approve, lock)
4. Build React pages: Login, Time Entry (daily/weekly), My Submissions, Manager Approval Queue
5. Add reporting endpoints + CSV/Excel export

6. As super admin i want a page where i can create new tenants with their first tenant admin user and password, so we can get new tenants.
7. As super admin i want to be able to crud users and their roles for a tenant, so I can help the local admin.
8. As super admin i want tenant admin only to be able to assign following roles: manager, employee (medarbejder) and tenant admin, so a tenant admin can't see other data belonging to other tenants.
9. As super admin i want to be able to shift between tenants, so i can se data in other tenants.
10. as tenant admin i want to be able to create new, update, read and bar users and give them roles for my own tenant.

11. As tenant admin i want no time entry, periods and approval in the platform \#100001 tenant, so tenant admin doesn't confuses platform with a normal tenant.
12. As super admin i want cases to be added with following fields (caseno string unique for tenant, startdata datetime, enddate datetime)
13. as super admin i want casestatus in cases to be extended with following statuses ("NotStarted", "Paused")

14. As super admin, tenant admin, manager and employee I want to be able to crud cases for a tenant.