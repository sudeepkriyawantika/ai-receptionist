# Health Agency Use Case — Phased Implementation & Portal Redesign Plan

> **Target pilot:** Victory Healthcare (South Orange, NJ) — serving Essex, Union, Bergen, Morris, Passaic, Hudson, and Middlesex counties.
> **Scope baseline:** Extends the completed Phase 1 AI Receptionist (`d:\Workspace\SelfImprovement\ai_receptionist`) with 4 Health Agency call flows, Twilio/Graph notifications, multi-seat training scheduling, and onboarding/admin portal updates.
> **Branching note:** Create a dedicated branch (`feature/health-agency-flows`) after committing the Phase 1 baseline (with secrets excluded via `.gitignore`).

---

## 1. Confirmed Requirements Summary

All decisions below were confirmed prior to this document:

| Area | Decision |
| --- | --- |
| **Operating Hours** | AI runs all 4 flows **24/7**. |
| **Language** | **English only** for now. |
| **Safety & Emergency (Jurisdiction-Aware)** | Medical emergencies immediately instruct the caller to hang up and call the tenant's **configured emergency number** (`911` for US, `999`/`112` for UK — never hardcoded). Non-clinical scope only (no medical/care/medication advice). Clinical concerns, missed visits, and abuse/neglect reports escalate to the on-call nurse / clinical supervisor. |
| **Flow 1 — Provider Referral** | Leave accept/reject decision to the **owner** (automated rules deferred to future phase). Capture **Provider**: Name, Company/Agency Name, Phone or Email, Preferred Follow-Up Method; **Patient**: Name, ID, City, Problem. Status saved as `Pending Owner Review`. |
| **Flow 2 — Patient Message / Issue** | Distinguish **911 emergencies** (direct to 911) vs. **urgent non-911 issues** (e.g., missed caregiver → immediate alert to agency email/inbox) vs. **routine messages**. Provide a spoken (and SMS) **confirmation / reference number**. |
| **Flow 3 — Job Applicant** | Capture: Name, Phone, Email, Certification (HHA/CNA/LPN/RN/etc.), Years of Experience, Preferred Counties, Full-Time/Part-Time. AI **spells out the email address letter-by-letter** to confirm before saving. Owner reviews and calls back. Confirmation email/SMS includes a **resume upload link** (stored in **Azure Blob Storage**, private per-tenant container; `careers@agency.com` inbox fallback for quick pilot MVP). |
| **Flow 4 — Training Appointments** | Start with **one course**, designed to be extendable to multiple courses later. Sessions run on specific days of the month with **multiple seats per time slot** (configurable max capacity per session). Support **waitlist** when full, **duplicate-booking prevention**, and **cancel / reschedule**. |
| **Database** | **Move away from SQLite completely** — **Azure SQL Database (SQL Server)** is the single source of truth to support onboarding multiple agencies safely with concurrent access and production backups. |
| **Portal Access Control (RBAC)** | **Role-Based Access Control** on `Receptionist.Portal`: `PlatformAdmin` sees and manages all tenants; agency users (`TenantOwner` / `TenantStaff`) only see their own tenant's call history, inbox, training, and details. |
| **Notifications & Integrations** | Reuse existing **Google Calendar** and **Microsoft Graph** integrations. Add **Twilio SMS** for caller confirmations, reference numbers, resume links, and urgent owner alerts (where configured). |

---

## 2. Current Phase 1 Baseline & Key Gaps

Based on the current repository structure:

- **Core AI & Voice:** `ReceptionistFactory` wires up `BookingPlugin`, `KnowledgePlugin`, and `CallControlPlugin` with Semantic Kernel, `SlidingWindowMemory`, and input/output guardrails.
- **Database (`BookingDbContext`):** Local SQLite (`bookings.db`) via `Microsoft.EntityFrameworkCore.Sqlite` (11.0.1) in `Receptionist.Infrastructure`, wired via `ReceptionistPaths.ConnectionString` across `Receptionist.Portal`, `Receptionist.Telephony`, and `Receptionist.Playground`. There are 5 tables: `CalendarTokens`, `Bookings`, `Embeddings`, `CallLogs`, `TenantConfigs`.
  - **Gap:** Local SQLite uses a single file lock and cannot safely scale across hosted Portal + Telephony instances in production. Migrating to **Azure SQL Database (SQL Server)** removes file-locking bottlenecks, enables automated backups/PITR, and prepares for multi-tenant production & compliance.
  - **Gap:** `BookingRow` has a unique index on `(TenantId, ServiceId, StartUtc)`, so it **cannot** represent multi-seat training sessions or waitlists.
  - **Gap:** No tables exist for provider referrals, patient messages, job applications, or training courses/sessions/enrollments.
- **Missing Tool:** `CallRecord.cs` already listens for `"take_message"`, but no `take_message` `[KernelFunction]` is implemented in `CallControlPlugin.cs` yet.
- **Existing Bug:** In `src/Receptionist.Ai/Tools/BookingPlugin.cs` (lines ~113–114), the `nearest` slot fallback uses `s.StartUtc.DateTime` instead of the `LocalStart(s)` helper defined right above it.
- **Portal (`Receptionist.Portal`):** ASP.NET Core Razor Pages app with 4 pages (`Index`, `Onboard`, `Config`, `Calls`), a single top bar (`_Layout.cshtml`), and clean CSS custom properties with dark mode support (`wwwroot/css/site.css`).
  - **Gap:** No pages for reviewing referrals, messages, job applications, or managing training dates/seats/waitlists.
  - **Gap:** No notification/SMS/training configuration fields in `TenantEntry`, `ConfigForm`, or `OnboardForm`.
  - **Gap:** `Receptionist.Portal` currently has **no authentication or RBAC** — anyone reaching the portal URL can see all tenants, configs, and call logs.
  - **Gap:** `Config.cshtml` is a single long vertical form; `Calls.cshtml` shows only UTC timestamps and basic metadata without filtering, search, or linked intake records.

> **Compliance reminder:** Before handling real patient data (Flow 1 / Flow 2) in production, confirm privacy wording, recording consent, minimum-necessary data collection, caller authentication/authorization checks, and required agreements (e.g., HIPAA / BAA with cloud/telephony vendors). Use synthetic data for development and pilot testing.

---

## 2B. Full Home Healthcare Agency Gap Assessment & Target Architecture

Comparing the current 4-flow design against all **13 responsibility areas** of a full home healthcare agency highlights what we should **retain as our foundation** and what to add in prioritized waves:

### Retained Strengths (Already Covered)
- Emergency-first screening before normal routing; urgency classification (urgent vs. routine).
- Referral tracking with `PendingReview` status; structured job applicant capture.
- Multi-seat training capacity checks, waitlist support, and Google Calendar / MS Graph sync.
- Full call traceability (logs, transcripts, reference numbers) and SMS/email notifications.

### Target Modular Architecture

```mermaid
flowchart TD
    Core["AI Virtual Receptionist (24/7 Greeting, Privacy Notice, Caller ID)"]
    Core --> Safety["Emergency & Safety (Jurisdiction 911/999/112, Clinical Escalation, Abuse/Neglect)"]
    Core --> Client["Client Services (Direct New Client Intake, Existing Patients, Assessments)"]
    Core --> Caregiver["Caregiver Services (Call-Outs, Shift Changes, Availability, EVV)"]
    Core --> Recruit["Recruitment & HR (Applicants, Interviews, App Status, Employee/HR)"]
    Core --> Partners["Healthcare Partners (Provider Referrals, Hospitals, Discharge/Case Managers)"]
    Core --> Finance["Finance & Billing (Medicare/Medicaid/Private Pay, Auth, Payroll/Timesheets)"]
    Core --> Admin["Training & Admin (Courses, Meetings, Complaints/Grievances, General Enquiries)"]
    Safety & Client & Caregiver & Recruit & Partners & Finance & Admin --> Ops["Centralised Operations (Azure SQL, Scheduling, Notifications, Handoff, Call Logs, Reporting)"]
```

### Prioritized Expansion Roadmap

| Priority | Additional Capabilities |
| --- | --- |
| **Priority 1 — Essential for Operations** *(build next after current 4 flows)* | 1. **Caregiver call-out / absence:** Capture caregiver ID, patient assignment, shift date, reason, notification time; alert scheduling immediately.<br>2. **Clinical concern / patient safety:** Route medical concerns, missed visits, and abuse/neglect reports to on-call nurse / clinical supervisor.<br>3. **Direct new client intake:** Prospective client details, care needs, service location, preferred schedule, payment/insurance info.<br>4. **Patient assessment / consultation scheduling:** Book, reschedule, or cancel assessments (reusing `BookingPlugin`).<br>5. **Department-based human transfer:** Route callers to Intake, Scheduling, HR, Billing, Clinical, or Management. |
| **Priority 2 — Operational Improvements** | 1. Billing & insurance enquiries (Medicare, Medicaid, private-pay, authorizations).<br>2. EVV (clock-in/clock-out), payroll & timesheet enquiries.<br>3. Hospital discharge planner, social worker & case manager calls.<br>4. Complaint & grievance management (record, assign owner, track resolution).<br>5. Recruitment interview scheduling & application status follow-ups.<br>6. Missed-call callback / voicemail processing & daily management reports (call volume, categories, unresolved cases, escalations). |
| **Priority 3 — Advanced Capabilities** | 1. Automated outbound follow-ups, appointment reminders & satisfaction surveys.<br>2. Multilingual voice support.<br>3. Management dashboards & analytics.<br>4. CRM & healthcare management system (EHR/EVV) integrations.<br>5. Advanced caller authentication & HIPAA authorization controls. |

---

## 3. Phased Implementation Plan

```mermaid
flowchart LR
    P0["Phase 0: Git Baseline & Bug Fix"] --> P1["Phase 1: Data Models & Tenant Config"]
    P1 --> P1B["Phase 1B: Azure SQL Cutover"]
    P1B --> P1C["Phase 1C: Portal Auth & RBAC"]
    P1C --> P2["Phase 2: Notifications (Graph + Twilio)"]
    P2 --> P3["Phase 3: SK Plugins & Prompts"]
    P3 --> P4["Phase 4: Portal Updates & UX Redesign"]
    P4 --> P5["Phase 5: Testing & Pilot Rollout"]
    P5 --> P6["Phase 6: Future Automation"]
```

### Phase 0 — Git Baseline, Hygiene & Quick Fixes
**Goal:** Establish safe version control and fix the minor Phase 1 timezone bug before adding features.

- Initialize Git in `d:\Workspace\SelfImprovement\ai_receptionist`, verify `.gitignore` excludes all secret/token files (`google_client_secret.json`, `graph_auth_record.json`, `google_token_store/`, local DB files if appropriate), commit Phase 1 baseline, and branch `feature/health-agency-flows`.
- Fix `BookingPlugin.cs` `nearest` fallback to sort and format using `LocalStart(s)` instead of `s.StartUtc.DateTime`.
- Run existing unit tests (`tests/Receptionist.Ai.UnitTests`) to confirm a green baseline.

**Exit criteria:** Clean branch created, no secrets tracked, unit tests pass.

---

### Phase 1 — Domain Models, Persistence & Tenant Configuration
**Goal:** Add isolated, multi-tenant storage for all 4 Health Agency flows without breaking existing 1:1 `Bookings`.

1. **Extend `TenantEntry` (`src/Receptionist.Ai/TenantConfigDtos.cs`)** and `TenantPromptContext` (optional section so existing tenants remain compatible):
   - `EnabledFlows` flags: `ProviderReferral`, `PatientMessage`, `JobApplication`, `TrainingBooking` (plus legacy `StandardBooking`).
   - `Run24x7` (`bool`) — allows the 4 flows outside office hours while still disclosing office hours for callbacks.
   - `NotificationSettings`:
     - `OwnerEmail` (used by MS Graph mail sender)
     - `UrgentAlertEmail` (optional override; falls back to `OwnerEmail`)
     - `OwnerSmsNumber` (optional Twilio SMS target for urgent non-911 alerts)
     - `TwilioFromNumber` (optional per-tenant override)
     - `ResumeSubmissionEmail` / `ResumeSubmissionUrl` (sent to job applicants)
     - `ReferencePrefix` (e.g., `VH` → `VH-2026-0042`)
   - `RecordingConsentText` / `EmergencyDisclaimer` (configurable greeting/disclosure text).
   - **Jurisdiction & Escalation Settings:** `EmergencyNumber` (e.g., `"911"`, `"999"`, `"112"` — replaces hardcoded `911`), `Jurisdiction` (`US`/`UK`/etc.), `OnCallNurseNumber`, `AfterHoursEscalationNote`.
   - **Department Transfer Numbers:** `Intake`, `Scheduling`, `HR`, `Billing`, `Clinical`, `Management` (nullable per-tenant phone numbers for targeted human handoff).
   - `TrainingSettings`: `DefaultMaxSeatsPerSession`, `AllowWaitlist`, `AllowSelfReschedule`.

2. **Add EF Core Entities & `DbSet`s in `BookingDbContext` (`src/Receptionist.Infrastructure`)** — every table carries `TenantId` for strict tenant isolation:
   - **`ProviderReferralRow`**: `ReferenceId` (PK), `TenantId`, `CallId`, `ProviderName`, `CompanyName`, `ProviderPhone`, `ProviderEmail`, `PreferredFollowUp` (`Call`/`Email`), `PatientName`, `PatientId`, `PatientCity`, `ProblemSummary`, `Status` (`PendingReview`/`Accepted`/`Declined`/`Contacted`), `OwnerNotes`, `CreatedUtc`, `UpdatedUtc`.
   - **`PatientMessageRow`**: `ReferenceId` (PK), `TenantId`, `CallId`, `CallerName`, `CallerPhone`, `PatientName` (optional), `Category` (`Message`/`Issue`/`Complaint`/`Other`), `Priority` (`Urgent`/`Routine`), `MessageText`, `Status` (`New`/`InProgress`/`Resolved`), `OwnerNotes`, `CreatedUtc`, `ResolvedUtc`.
   - **`JobApplicationRow`**: `ReferenceId` (PK), `TenantId`, `CallId`, `ApplicantName`, `Phone`, `Email`, `Certification` (e.g., HHA/CNA/LPN/RN), `YearsExperience`, `PreferredCounties`, `EmploymentType` (`FullTime`/`PartTime`/`Either`), `Status` (`New`/`Interview`/`Hired`/`Rejected`), `ResumeLinkSentUtc`, `ResumeUploadTokenHash`, `ResumeUploadTokenExpiresUtc`, `ResumeBlobPath`, `ResumeFileName`, `ResumeContentType`, `ResumeSizeBytes`, `ResumeUploadedUtc`, `OwnerNotes`, `CreatedUtc`.
   - **`TrainingCourseRow`**: `CourseId` (PK), `TenantId`, `Name`, `Description`, `DurationMinutes`, `IsActive` (seeded with 1 course for Victory Healthcare, extendable to N later).
   - **`TrainingSessionRow`**: `SessionId` (PK), `TenantId`, `CourseId` (FK), `StartUtc`, `EndUtc`, `MaxCapacity` (`int`, configurable per session), `LocationOrLink`, `ExternalCalendarEventId` (optional Google/Graph sync), `IsCancelled`.
   - **`TrainingEnrollmentRow`**: `EnrollmentId` (PK), `ReferenceId` (unique), `TenantId`, `SessionId` (FK), `CourseId`, `CallerName`, `CallerPhone`, `CallerEmail`, `Status` (`Confirmed`/`Waitlisted`/`Cancelled`), `WaitlistPosition` (nullable), `CreatedUtc`, `UpdatedUtc`.
     - **Duplicate-booking prevention:** Filtered unique index on `(TenantId, SessionId, CallerPhone)` where `Status IN ('Confirmed', 'Waitlisted')` (plus normalized phone check in service layer).
   - Update `CallLogRow` with optional `ReferenceId` and `FlowType` (or link by `CallId`) so the portal can jump directly from a call log row to the referral/message/applicant/enrollment created during that call.
   - **Priority 1 Extension Entities (next wave, same `TenantId` isolation pattern):**
     - `CaregiverCalloutRow`: `ReferenceId` (PK), `TenantId`, `CallId`, `CaregiverId`, `CaregiverName`, `CaregiverPhone`, `PatientAssignment`, `ShiftDate`, `Reason`, `NotifiedUtc`, `Status` (`Open`/`Covered`/`Closed`), `OwnerNotes`.
     - `ClientInquiryRow`: `ReferenceId` (PK), `TenantId`, `CallId`, `ClientName`, `ContactPhone`, `ContactEmail`, `ServiceLocation`, `CareRequirements`, `PreferredSchedule`, `PaymentOrInsurance`, `Status` (`New`/`AssessmentBooked`/`Converted`/`Declined`), `OwnerNotes`, `CreatedUtc`.
     - `ComplaintRow` *(Priority 2)*: `ReferenceId` (PK), `TenantId`, `CallId`, `CallerName`, `CallerPhone`, `Category`, `Description`, `AssignedDepartment`, `Severity`, `Status` (`Open`/`Investigating`/`Resolved`), `ResolutionNotes`, `CreatedUtc`, `ResolvedUtc`.

3. **Create Store Interfaces & Implementations** (following the `IBookingStore` / `SqlBookingStore` pattern):
   - `IIntakeStore` / `SqlIntakeStore` (referrals, messages, job applications, sequential/random readable ref # generation).
   - `ITrainingStore` / `SqlTrainingStore` (list open sessions with live `SeatsRemaining = MaxCapacity - ConfirmedCount`, atomic seat booking/waitlist inside a transaction, duplicate check, cancel + auto-promote waitlist or notify owner, reschedule).

**Exit criteria:** EF migration generated and applied cleanly; unit/integration tests verify atomic capacity enforcement, duplicate prevention, and tenant isolation.

---

### Phase 1B — Move Away from SQLite to Azure SQL Database (SQL Server)
**Goal:** **Fully retire SQLite (`bookings.db`)** and standardize on **Azure SQL Database** so the platform is ready to onboard multiple health agencies safely with concurrent Telephony + Portal writes, automated backups, encryption, and resilient retries.

#### 1. Azure Provisioning & Recommended Tiers
- **Region:** Deploy in **East US / East US 2** to stay co-located with your existing Azure OpenAI and Application Insights resources (lowest query latency during live calls).
- **Recommended Tiers:**
  - **Dev / Sandbox:** Azure SQL Database **Serverless** (`General Purpose`, `GP_S_Gen5_1`, auto-pause after 60 min) or **Basic (5 DTU)** to keep idle costs near zero.
  - **Pilot / Production:** **Standard S1–S2** or **General Purpose (Provisioned, 1–2 vCore)** with **Zone Redundancy**, **Transparent Data Encryption (TDE)** (on by default), and **Point-in-Time Restore (PITR)** retention (7–35 days).
- **Security & Networking:**
  - Store connection strings in **Azure Key Vault** (production) and `dotnet user-secrets` / env vars (local dev) — never in `appsettings.json` or Git.
  - Prefer **Microsoft Entra ID (Managed Identity)** authentication in Azure App Service / Container Apps so no SQL passwords need to be rotated.
  - Restrict the Azure SQL firewall to trusted dev IPs during development; use **Private Endpoint** (or Azure-service firewall rules) in production.
  - Enable **Microsoft Defender for SQL** / **Auditing** for compliance review (especially before storing real Flow 1 / Flow 2 data).

#### 2. EF Core & Code Changes
- **`src/Receptionist.Infrastructure/Receptionist.Infrastructure.csproj`**
  - Add `Microsoft.EntityFrameworkCore.SqlServer` (`11.0.x` matching existing EF Core 11.0.1 packages).
  - **Retire `Microsoft.EntityFrameworkCore.Sqlite`** once the one-time data copy from `bookings.db` is verified, so all environments run on SQL Server (a dedicated **Dev Azure SQL DB** or local SQL Server Express / Docker container for offline work).
- **Connection String Configuration** (`ReceptionistPaths.cs` / shared DI extension `AddReceptionistDatabase(IConfiguration)`):
  - Read `ConnectionStrings:ReceptionistDb` from `dotnet user-secrets` (local dev) or **Azure Key Vault / App Service config** (Azure).
  - Wire `UseSqlServer(...)` into all three hosts:
    - `src/Receptionist.Portal/Program.cs`
    - `src/Receptionist.Telephony/Program.cs`
    - `src/Receptionist.Playground/Program.cs`
  - Configure transient-fault resiliency for Azure SQL:
    ```csharp
    options.UseSqlServer(connStr, sql =>
        sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null));
    ```
- **`src/Receptionist.Infrastructure/DesignTimeBookingDbContextFactory.cs`**
  - Update to build exclusively against SQL Server so `dotnet ef migrations add` generates SQL Server-compatible migrations (`nvarchar`, `datetime2`, filtered indexes).
- **Clean SQL Server Migration Baseline**
  - Place SQL Server migrations in `Migrations/SqlServer` (clean baseline) rather than reusing SQLite migration scripts, since SQLite and SQL Server DDL differ.

#### 3. SQLite → SQL Server Schema & Concurrency Checklist
- **String key/index lengths:** SQL Server cannot index `nvarchar(max)`. Add explicit `[MaxLength]` / `.HasMaxLength(...)` on indexed columns (`TenantId`, `ConfirmationId`, `ReferenceId`, `ServiceId`, `CourseId`, `SessionId`, `CallId`, `CallerPhone`, `Status`, `Provider`, `DataKey`).
- **UTC Timestamps:** Map all `*Utc` properties to `datetime2` (kind = `Utc`).
- **Filtered unique index for duplicate training bookings:**
  ```csharp
  modelBuilder.Entity<TrainingEnrollmentRow>()
      .HasIndex(x => new { x.TenantId, x.SessionId, x.CallerPhone })
      .IsUnique()
      .HasFilter("[Status] IN ('Confirmed', 'Waitlisted')");
  ```
- **Atomic seat capacity (avoid overbooking):** Wrap `book_training_seat` and `reschedule_training_booking` in a database transaction (e.g., `UPDLOCK`/`HOLDLOCK` or a `rowversion` concurrency token on `TrainingSessionRow`) so two concurrent callers cannot grab the last seat.
- **Startup strategy:** Replace any `EnsureCreated()` calls with controlled `dotnet ef database update` (or CI/CD migration step) in production — reserve auto-migrate for dev only.
- **One-time data copy:** Run a small console export/import script to copy existing `TenantConfigs`, `CalendarTokens`, `Bookings`, and `CallLogs` from `bookings.db` into Azure SQL, then verify row counts per `TenantId`.

**Exit criteria:** Azure SQL Database provisioned; all 3 hosts (`Portal`, `Telephony`, `Playground`) connect to SQL Server only; `bookings.db` data copied & verified; SQLite package removed; concurrent training-seat test passes with zero overbooking.

---

### Phase 1C — Portal Authentication & Multi-Tenant RBAC
**Goal:** Secure `Receptionist.Portal` so **admins see and manage all agencies**, while **each agency's users can only view and manage their own tenant's call history, inbox, training, and settings**.

#### 1. Roles & Permission Matrix

| Capability | `PlatformAdmin` | `TenantOwner` (Agency Owner) | `TenantStaff` (Optional / Extendable) |
| --- | :---: | :---: | :---: |
| List all tenants (`/`) & onboard new tenants (`/Onboard`) | ✅ | ❌ | ❌ |
| Switch between tenants | ✅ | ❌ *(own tenant only, or assigned tenants)* | ❌ |
| View own tenant Overview, Call Log & transcripts | ✅ (any) | ✅ (own) | ✅ (own) |
| View & triage Inbox (Referrals, Urgent Messages, Job Apps) | ✅ (any) | ✅ (own) | ✅ (own) |
| Manage Training sessions, rosters & waitlists | ✅ (any) | ✅ (own) | ✅ (view/check-in) |
| Edit tenant Configuration (hours, flows, alerts, prompts) | ✅ (any) | ✅ (own) | ❌ |
| Connect Google / Microsoft Calendar OAuth | ✅ (any) | ✅ (own) | ❌ |
| Manage portal users & invites | ✅ (any) | ✅ (own tenant staff — later) | ❌ |

#### 2. Authentication Stack (Stored in Azure SQL)
- **Recommended start:** **ASP.NET Core Identity** backed by the same **Azure SQL Database** (cookie auth, `HttpOnly` + `Secure` + `SameSite=Lax`, password hashing, account lockout, email confirmation & password reset).
- **Future SSO option:** Keep claims abstracted (`sub`, `email`, `role`, `tenant_id`) so you can plug in **Microsoft Entra External ID** later without rewriting page authorization.
- **Additional Azure SQL Entities:**
  - Identity tables (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, etc.) — can share `BookingDbContext` or use a dedicated `AuthDbContext` in the same database.
  - **`TenantUserMembershipRow`**: `Id` (PK), `UserId` (FK), `TenantId` (FK/indexed), `Role` (`TenantOwner` / `TenantStaff`), `IsActive`, `InvitedByUserId`, `CreatedUtc`. Supports a user belonging to 1 agency today or multiple agencies later.
  - **`PortalAuditLogRow`** *(recommended for healthcare agencies)*: `Id`, `UserId`, `TenantId`, `Action`, `TargetType`, `TargetId`, `TimestampUtc` — tracks who accessed/updated referrals, messages, configs, or call logs.

#### 3. Authorization Enforcement (Defense in Depth)
- **Global fallback policy:** Require authentication on all Portal pages by default (allow anonymous **only** on `/Account/Login`, `/Account/ForgotPassword`, `/Account/ResetPassword`, and OAuth callback validation).
- **Route-level `TenantAccessRequirement` (`IAuthorizationHandler`):**
  - Applied to every `/portal/{tenantId}/...` page model and POST handler (including calendar OAuth connect routes).
  - Allows `PlatformAdmin` across all `tenantId` values; verifies an active `TenantUserMembershipRow` matching `(currentUserId, routeTenantId)` and required role for non-admins.
  - Returns `403 Forbidden` (custom Access Denied page) if an authenticated user tampers with another agency's `tenantId` in the URL.
- **Data-layer isolation:** Every `Sql*Store` query continues requiring explicit `tenantId` — never trust UI hiding alone.
- **Smart landing redirect:**
  - `PlatformAdmin` logs in → `/` (All Tenants dashboard).
  - `TenantOwner` / `TenantStaff` logs in → directly to `/portal/{theirTenantId}/overview` (hiding the global tenant list & `/Onboard`).

**Exit criteria:** Unauthenticated access redirects to Login; a `TenantOwner` for Agency A gets `403` when requesting Agency B's `/calls`, `/inbox`, `/training`, or `/config`; `PlatformAdmin` can access all agencies; audit entries recorded for sensitive actions.

---

### Phase 2 — Notifications & Messaging Services
**Goal:** Deliver reliable email and SMS alerts without blocking voice response latency.

1. **Email Notification Service (`IEmailSender`)**
   - Implement `GraphEmailSender` reusing existing Microsoft Graph authentication (`GraphCalendarAuth` / `MsalTokenCredential`).
   - Support templates for:
     - Owner: New provider referral (status: pending review).
     - Owner: Patient message (**high-priority subject/banner when `Priority = Urgent`**).
     - Owner: New job application.
     - Caller/Applicant (when email provided): Reference #, resume upload/email instructions, training booking/waitlist/cancel/reschedule confirmation.
2. **SMS Notification Service (`ISmsSender`)**
   - Implement `TwilioSmsSender` using Twilio credentials from user-secrets / environment config.
   - Send:
     - Caller confirmation SMS with Reference # (Flow 2).
     - Applicant SMS with resume submission email/link (Flow 3).
     - Training confirmation, waitlist, or cancellation SMS (Flow 4).
     - Optional urgent non-911 alert SMS to owner (Flow 2).
3. **Resume Storage — Azure Blob Storage (Flow 3)**
   - **Why Blob Storage (not Azure SQL):** Storing PDF/DOCX bytes inside Azure SQL bloats DB size, backups, and DTU/vCore cost.
   - **Private container & path convention:** Private `resumes` container (no public access), organized per tenant:
     `resumes/{tenantId}/{referenceId}/{safe-filename}`
   - **Candidate upload flow (no login required):**
     - `submit_job_application` generates a cryptographically random, single-purpose upload token (expires in **7 days**, stored **hashed** on `JobApplicationRow`).
     - SMS and email send `https://<portal-host>/apply/upload/{token}`.
     - The `/apply/upload/{token}` Razor Page validates the token, enforces allowed extensions (`.pdf`, `.doc`, `.docx`) and max size (e.g., 5–10 MB), streams the file to Azure Blob Storage, and records `ResumeUploadedUtc` + metadata in Azure SQL.
   - **Owner download flow (RBAC-protected):**
     - Inside `/portal/{tenantId}/inbox`, clicking **View / Download Resume** checks tenant membership, writes an entry to `PortalAuditLogRow`, and serves a short-lived **read-only SAS URL** (e.g., 5 minutes) or streams the file through the Portal.
   - **Quick pilot MVP fallback:** Before wiring Blob Storage, `ResumeSubmissionEmail` can point candidates to an agency inbox (e.g., `careers@agency.com`) asking them to include their `ReferenceId` in the subject line.
4. **Resilience & Non-Blocking Behavior**
   - Log notification failures cleanly without failing the database save or interrupting the phone call.
   - Store delivery status or timestamps (`OwnerNotifiedUtc`, `ResumeLinkSentUtc`) so the portal can show whether alerts went out.

**Exit criteria:** Test emails/SMS send for all 4 flows in a dev environment; failure of email/SMS never drops a saved intake record.

---

### Phase 3 — Semantic Kernel Plugins, Call Tracking & Prompt Engineering
**Goal:** Wire the 4 flows into the live AI receptionist while keeping token usage low for `gpt-4.1-mini`.

1. **New `IntakePlugin` (`src/Receptionist.Ai/Tools/IntakePlugin.cs`)**
   - `submit_provider_referral(providerName, companyName, providerPhone, providerEmail, preferredFollowUp, patientName, patientId, patientCity, problemSummary)`
   - `leave_patient_message(callerName, callerPhone, messageText, category, isUrgent, patientName?)` — also satisfies the existing `take_message` intent cleanly.
   - `submit_job_application(applicantName, phone, email, certification, yearsExperience, preferredCounties, employmentType)`
   - Every function validates required fields, persists via `IIntakeStore`, triggers `IEmailSender` / `ISmsSender`, and returns JSON `{ success: true, referenceId: "..." }`.

2. **New `TrainingPlugin` (`src/Receptionist.Ai/Tools/TrainingPlugin.cs`)**
   - `list_training_sessions(courseName?, month?)` — returns upcoming dates, local start/end times, `seatsRemaining`, and `isFull`.
   - `book_training_seat(sessionId, callerName, callerPhone, callerEmail?)` — checks duplicate booking; books if seat available, else offers waitlist.
   - `join_training_waitlist(sessionId, callerName, callerPhone, callerEmail?)` — adds to waitlist with position number.
   - `find_training_bookings(callerPhoneOrRefId)` — lets caller confirm which session they want to cancel/reschedule.
   - `cancel_training_booking(referenceId)` — cancels booking and marks seat open / notifies waitlisted or owner.
   - `reschedule_training_booking(referenceId, newSessionId)` — atomically moves enrollment if new session has capacity (or waitlists).
   - *Keep `BookingPlugin` untouched for 1:1 bookings so existing non-agency tenants continue working.*

3. **Update `ReceptionistFactory` (`src/Receptionist.Ai/ReceptionistFactory.cs`)**
   - Conditionally register `IntakePlugin` and `TrainingPlugin` only for tenants that have those flows enabled in `TenantEntry`.

4. **Update `CallRecord` & `CallOutcome` (`src/Receptionist.Ai/CallLog/`)**
   - Recognize the new tool names in `CallRecord.Observe(...)`.
   - Extend `CallOutcome` enum with clear agency outcomes: `ReferralTaken`, `MessageTaken` (with urgent indicator), `ApplicationReceived`, `TrainingBooked`, `TrainingWaitlisted`, `TrainingCancelled`.
   - Capture `ReferenceId` on `CallLogRow`.

5. **Update Prompt Template (`prompts/receptionist.v1.md`)**
   - Add a **24/7 mode** instruction (when `Run24x7` is enabled, accept all 4 flows regardless of business hours; mention callback expectations based on office hours).
   - Add concise **Flow Routing & Slot-Filling** rules:
     - Confirm critical details back to the caller before saving (especially Patient ID, phone number, and training date/time).
     - **Spell out applicant email before sending the resume link (Flow 3):** Read back the email address clearly in short chunks / letter-by-letter (e.g., *"s-u-d-e-e-p dot s at gmail dot com"*) and wait for explicit confirmation before calling `submit_job_application`. Use phonetic clarification (e.g., *"B as in Bravo"*) only if the caller corrects a letter. Sending the link via **SMS as well as email** acts as a safety net against typos.
     - Distinguish 911 emergency → hang up and call 911 vs. urgent non-911 operational issue (e.g., missed caregiver) → set `isUrgent = true` and give ref #.
     - Keep instructions tight so per-turn prompt tokens stay minimal.

**Exit criteria:** All 4 flows execute end-to-end via Playground text/voice tests, including duplicate training booking, full-slot waitlist, and cancel/reschedule.

---

### Phase 4 — Onboarding & Admin Portal Changes (`Receptionist.Portal`)
Detailed breakdown in Sections 4 and 5 below.

- Update Onboarding (`Onboard.cshtml`) and Configuration (`Config.cshtml`) for Health Agency settings.
- Add Owner **Inbox** (Referrals, Messages/Issues, Job Applications) and **Training Schedule & Enrollments** pages.
- Upgrade Call Log (`Calls.cshtml`) with local time display, filtering, and links to intake records.
- Apply the Look & Feel redesign so the portal feels like a cohesive, modern SaaS workspace rather than a dev admin form.

---

### Phase 5 — Testing, Synthetic Data & Pilot Readiness
- **Unit tests:** `IntakePlugin`, `TrainingPlugin` (full slot, waitlist, duplicate booking, cancel/reschedule, timezone formatting), `CallRecord.Observe`.
- **Scripted synthetic call tests:** End-to-end scenarios covering all 4 flows + 911 emergency + non-clinical advice refusal + after-hours callback messaging.
- **Pilot rollout gates** (aligned with Victory Healthcare case study):
  1. **Shadow / Sandbox:** Synthetic calls only; verify every saved record, email, SMS, and reference #.
  2. **After-Hours:** Live after-hours calls; morning digest check; **gate: zero missed urgent calls**.
  3. **Full 24/7:** AI answers first; **gate: 60%+ calls handled without transfer**, <1% booking mistakes, zero cross-tenant data access.

---

### Phase 6 — Future Enhancements (Deferred)
   - **Priority 1 & 2 Deferred Modules (post-pilot):**
     - Caregiver call-out / absence alerts (`CaregiverCalloutRow`) + EVV / payroll / timesheet routing.
     - Clinical concern escalation (on-call nurse / clinical supervisor) + abuse/neglect & missed-visit protocols.
     - Direct prospective client intake (`ClientInquiryRow`) + Medicare/Medicaid/private-pay billing enquiries.
     - Hospital discharge planner / social worker / case manager routing.
     - Complaint & grievance tracking (`ComplaintRow`) with department assignment.
     - Daily management report (call volume, categories, unresolved cases, escalations) & missed-call/voicemail follow-up.
     - Recruitment interview scheduling & application status lookups.
- **Automated Flow 1 eligibility rules** (supported NJ counties + non-clinical criteria scoring before owner review).
- **Multi-course training catalog UI** (extending `TrainingCourseRow` beyond the initial 1 course).
- **Waitlist auto-promotion SMS** (when someone cancels, automatically text the next waitlisted caller with a time-limited claim link).
- **Outbound automation (Priority 3):** Follow-up calls, appointment reminders & satisfaction surveys.
- **CRM / EHR / EVV integrations & management analytics dashboards (Priority 3).**
- **Advanced caller authentication & HIPAA authorization checks (Priority 3).**
- **Multi-language support** (e.g., Spanish).
- **Hot-reload tenant config** (eliminate the "Restart the receptionist host" requirement after saving portal changes).

---

## 4. Onboarding & Admin Portal Changes (`Receptionist.Portal`)

### 4.1 Updates to Existing Pages

| Page / File | Changes Needed |
| --- | --- |
| **`Onboard.cshtml` / `OnboardForm.cs`** | Add optional **Industry / Template** selector (`General Business` vs. `Home Healthcare Agency`). When `Home Healthcare Agency` is selected, pre-populate sensible defaults: 24/7 flows enabled, non-clinical/911 safety rules, default `ReferencePrefix`, and seed 1 placeholder training course. Keep Step 1 fast by adding a **2-step or 3-step wizard** (1. Identity & Template → 2. Notifications & Flows → 3. Review & Connect Calendar). |
| **`Config.cshtml` / `ConfigForm.cs`** | Split the single long scrolling form into **sub-tabs or anchored sections**:<br>• **General & Identity** (business name, agent name, location, timezone, phone numbers, transfer number)<br>• **Hours & 24/7 Mode** (open/close/days + toggle for *"Run intake flows 24/7"*)<br>• **Enabled Call Flows** (checkboxes for Provider Referral, Patient Message/Issue, Job Application, Training Booking, Standard 1:1 Booking)<br>• **Notifications & Alerts** (`OwnerEmail`, `UrgentAlertEmail`, `OwnerSmsNumber`, `TwilioFromNumber`, `ResumeSubmissionEmail`, `ResumeSubmissionUrl`, `ReferencePrefix`, plus a **"Send Test Alert"** button)<br>• **Safety & Prompt** (Tone, Service Area/Counties, Recording Consent Text, Forbidden Topics, Off-Topic Reply, Prompt Additions)<br>• **Services & FAQ** (existing tables/textarea)<br>• **Calendar** (existing Google/Microsoft Graph connect cards + status badge) |
| **`Calls.cshtml` / `CallsModel`** | Display timestamps in the **tenant's local timezone** (with UTC tooltip/toggle), add **search & filter bar** (by Outcome, Flow Type, Date range), show **new outcome badges** (`ReferralTaken`, `UrgentMessage`, `ApplicationReceived`, `TrainingBooked`, `TrainingWaitlisted`, `TrainingCancelled`), and add a **clickable Reference #** linking straight to the record in the Inbox or Training page. |
| **`Index.cshtml` (Tenants List)** | **Admin-only (`PlatformAdmin`).** Add quick stats per tenant (e.g., open urgent messages, pending referrals, active flows, calendar status dot) and a direct **"Inbox"** link next to Edit and Calls. Non-admin users are redirected straight to their own `/portal/{tenantId}/overview`. |
| **`_Layout.cshtml` (App Shell)** | Add authenticated user menu (email, **role badge** `Admin` / `Owner` / `Staff`, Sign Out), **Tenant Switcher** (shown only to `PlatformAdmin` or multi-tenant users), and hide global `Tenants` / `+ New tenant` links from single-tenant users. |

### 4.2 New Portal Pages to Add

Route prefix keeps existing tenant isolation: `/portal/{tenantId}/...`

1. **Overview / Dashboard** — `/portal/{tenantId}/overview`
   - At-a-glance KPI cards: Urgent Issues Open, Pending Provider Referrals, New Job Applications, Upcoming Training Seats Filled, Total Calls (7 days).
   - Recent urgent alerts & quick links to act on them.
2. **Owner Inbox** — `/portal/{tenantId}/inbox`
   - Unified triage view with filter tabs: **Urgent** | **Referrals (Flow 1)** | **Messages & Issues (Flow 2)** | **Job Applicants (Flow 3)**.
   - Side drawer / split-pane detail view showing full structured fields (e.g., Provider + Patient details cleanly separated, Certification/Experience/Counties for applicants).
   - Owner actions: **Status dropdown** (`Pending Review` / `Accepted` / `Declined` / `In Progress` / `Resolved`), **Internal Notes**, and quick links (`tel:` call back / `mailto:` reply).
   - For Job Applicants: **View / Download Resume** button (RBAC-checked short-lived SAS URL from Azure Blob Storage + audit log entry) and **"Resend Resume Link"** button with editable email in case of a typo.
   - Visual indicator showing whether email/SMS confirmation, resume link, and resume upload were completed.
3. **Training Schedule & Enrollments** — `/portal/{tenantId}/training`
   - Course selector (1 course active now, ready for multiple later) + **"+ Add Session"** modal/form (date, start/end time in tenant timezone, max capacity, location/link).
   - Session cards/table showing **seat utilization bar** (e.g., `14 / 20 booked · 3 waitlisted`), status badge (`Open`, `Full`, `Cancelled`).
   - Clicking a session opens its **Roster & Waitlist**: enrolled callers, phone/email, ref #, manual **Cancel / Promote from Waitlist / Move Session** buttons, and CSV export.
4. **Team & Access** — `/portal/{tenantId}/team` *(Admin & TenantOwner)*
   - Lists users with access to this tenant, their role (`TenantOwner` / `TenantStaff`), status (`Active` / `Invited` / `Disabled`), and last sign-in.
   - Invite new agency user (email + role), resend invite, change role, or revoke access immediately.
5. **Account, Auth & Public Upload Pages** — `/Account/Login`, `/Account/ForgotPassword`, `/Account/ResetPassword`, `/Account/AccessDenied`, and `/apply/upload/{token}` *(anonymous token-gated resume upload page)*
   - Clean, branded cards matching the portal theme (plus a friendly `403` Access Denied page that links back to the user's own tenant).

---

## 5. Look & Feel Redesign Recommendations

Your current portal (`wwwroot/css/site.css`) already has a solid foundation: clean teal primary (`#0f766e`), semantic status colors, crisp borders, and automatic dark mode via `prefers-color-scheme`. The main opportunity is upgrading **information architecture, visual hierarchy, and operational polish** so a busy agency owner can triage urgent calls in seconds.

### 5.1 Navigation & Layout
- **Move from top-only tabs to a collapsible left sidebar** inside a tenant workspace (e.g., `Overview`, `Inbox` with an unread/urgent red count badge, `Training`, `Call Log`, `Team` *(Admin/Owner)*, `Configuration`). Keep a slim top bar with tenant switcher breadcrumb *(Admin only)*, role pill, live AI status indicator, user menu/logout, and quick `+ New tenant` button *(Admin only)*.
- **Widen content container** from `1040px` to `1280px` on desktop so tables, split-pane inboxes, and training rosters breathe comfortably without cramped wrapping.

### 5.2 Visual Hierarchy & Design Tokens
- **Typography:** Pair a refined geometric sans (e.g., `Inter` or `Plus Jakarta Sans` via local/system fallback) with tighter heading tracking and consistent `tabular-nums` for all phone numbers, reference IDs, counts, and timestamps.
- **Refine color palette & contrast:** Keep your calming healthcare-friendly teal (`#0f766e`) as primary, soften the page canvas slightly (`#f4f7f8` in light mode) so white cards pop cleanly, and add a subtle **pulse/accent left border** on Urgent patient issue rows/cards (`border-left: 4px solid var(--danger)`).
- **Consistent card density & elevation:** Group related settings into compact summary cards with icon headers (using lightweight inline SVG icons — e.g., Lucide-style, no heavy JS framework required).

### 5.3 Better Forms & Onboarding UX
- **Multi-step Onboarding Wizard** with a visual step indicator (`1. Business & Template` → `2. Flows & Alerts` → `3. Ready`), instant tenant-handle preview (`victory-healthcare`), and live phone number formatting hint.
- **Sticky Save Bar** at the bottom of `Config.cshtml` that appears only when there are unsaved changes (showing *"Unsaved changes"* + `Discard` / `Save changes`).
- **Interactive Tag/Chip Controls** for Open Days and Service Counties instead of plain checkboxes/textareas, and **clean toggle switches** for boolean settings (like *24/7 mode*, *Allow waitlist*, *Enabled flows*).
- **Replace plain-text FAQ textarea** with a structured Q&A list editor (add/remove rows) later or provide a helpful live line counter & preview.

### 5.4 Richer Operational Components
- **Inbox Split View:** List on the left (filterable by Urgent / Status / Search), full details + owner notes + one-click Call/Email buttons on the right.
- **Training Capacity Progress Bars:** Small inline horizontal progress bar on every session row (`green` < 75%, `amber` 75–99%, `red/full` 100% + waitlist pill).
- **Toast Notifications** instead of static full-width top banners that push page content down, paired with clear inline validation messages.
- **Clear "Live Status" Pill:** Differentiate between *"Saved to DB"* and *"Active on phone line"* (and show a friendly amber chip if host restart is still required in Phase 4, until hot-reload is built in Phase 6).
- **Actionable Empty States:** Include a subtle icon, one-line explanation, and primary CTA button (e.g., on Training page: *"No upcoming sessions scheduled"* → **`+ Schedule first session`**).
- **Mobile & Tablet Responsiveness:** Make `.field-grid` collapse cleanly to 1 column below `768px`, and turn the sidebar into a slide-over drawer so an agency owner can check an urgent issue from their phone.
- **Manual Dark/Light Theme Toggle:** You already wrote full dark-mode tokens in `site.css`; adding a small sun/moon toggle stored in `localStorage` makes it usable on demand regardless of OS setting.

---

## 6. Recommended Execution Order

1. **Commit Phase 1 baseline & branch `feature/health-agency-flows`** (Phase 0).
2. **Database schema + `TenantEntry` + bug fix** (Phase 1 + Phase 0 bug fix).
3. **Provision Azure SQL Database, migrate data & retire SQLite** (Phase 1B).
4. **Add ASP.NET Core Identity & multi-tenant RBAC to `Receptionist.Portal`** (Phase 1C).
5. **Graph Email + Twilio SMS services** (Phase 2).
6. **`IntakePlugin` + `TrainingPlugin` + `CallRecord` + Prompt** (Phase 3).
7. **Portal navigation shell, auth screens & CSS upgrade, followed by Inbox, Training, Team, and Config/Onboard updates** (Phase 4).
8. **Synthetic call test matrix, cross-tenant RBAC security tests & pilot checklist** (Phase 5).
