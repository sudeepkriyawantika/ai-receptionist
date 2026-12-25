# Setup & Configuration Needed From You

Fill in the sections below (do **not** commit real secrets/passwords to Git — store them in `dotnet user-secrets` locally and **Azure Key Vault** in production).

---

## 1. Local `dotnet user-secrets` Gaps

Run from `src/Receptionist.Portal` (shared `UserSecretsId`: `554ee218-4f67-4dbd-8d27-f9b5c722d325`).

| Key | Currently Set? | Value Needed |
| --- | :---: | --- |
| `ConnectionStrings:ReceptionistDb` | ✅ | *(already configured)* |
| `Portal:AdminEmail` | ✅ | **Bootstrap only** — used only if zero `PlatformAdmin` users exist in Azure SQL. Manage admins afterwards in `/admins`. |
| `Portal:AdminPassword` | ✅ | **Bootstrap only** — ignored once at least one `PlatformAdmin` exists in Azure SQL. |
| `Portal:ReloadApiKey` | ❌ | Optional secret header (`X-Reload-Key`) to protect `POST /internal/reload-tenants` on `Receptionist.Telephony` for hot-reloading tenant configs. |
| `Twilio:AccountSid` | ✅ | *(already configured)* |
| `Twilio:AuthToken` | ✅ | *(already configured)* |
| `Twilio:FromNumber` | ❌ | Default E.164 SMS sender number (e.g., `+18564468931`), or leave blank if set per tenant |
| `Graph:ClientId` / `TenantId` / `ClientSecret` / `Mailbox` | ✅ | *(already configured)* |
| `AzureOpenAI:*` / `AzureSpeech:*` | ✅ | *(already configured)* |
| `ApplicationInsights:ConnectionString` | ✅ | *(already configured)* |
| `AzureStorage:ConnectionString` | ❌ | **Required for Azure Blob Storage** (private `resumes` container + 5-min read-only SAS download links). Falls back to `LocalResumeStorage` if unset. |
| `AzureStorage:BlobServiceUri` | ❌ | Alternative to `ConnectionString` when using Managed Identity in production (e.g., `https://<account>.blob.core.windows.net`). |
| `AzureStorage:ResumesContainer` | ❌ | Private container name (recommended: `resumes`). |

```powershell
dotnet user-secrets set "Twilio:FromNumber" "+1XXXXXXXXXX" --project src/Receptionist.Portal
dotnet user-secrets set "AzureStorage:ConnectionString" "<blob-connection-string>" --project src/Receptionist.Portal
dotnet user-secrets set "AzureStorage:ResumesContainer" "resumes" --project src/Receptionist.Portal
dotnet user-secrets set "Portal:ReloadApiKey" "<random-secret>" --project src/Receptionist.Portal
```

---

## 2. Victory Healthcare Tenant Configuration (in Portal or SQL)

`victory-healthcare` is seeded in `dbo.TenantConfigs` with phone number **`+18564468931`**. Open `/portal/victory-healthcare/config` (as `PlatformAdmin`) and fill in:

### Phone Numbers & Escalation
- [ ] **Inbound AI number:** `+18564468931` *(already seeded)*
- [ ] **Transfer number (general):** currently `+19734624871` — confirm this is the right live fallback number
- [ ] **Emergency number:** `911` *(default)*
- [ ] **Jurisdiction:** `US`
- [ ] **On-call nurse / clinical escalation number:** `________________`
- [ ] **After-hours escalation note:** `________________`
- [ ] **Department transfer numbers (optional):**
  - Intake: `________________`
  - Scheduling: `________________`
  - HR: `________________`
  - Billing: `________________`
  - Clinical: `________________`
  - Management: `________________`

### Call Flows & 24/7 Mode
- [ ] Enable **Run intake flows 24/7** (`Run24x7 = true`)
- [ ] Enable **Provider Referral** (Flow 1)
- [ ] Enable **Patient Message / Issue** (Flow 2)
- [ ] Enable **Job Application** (Flow 3)
- [ ] Enable **Training Booking** (Flow 4)
- [ ] Keep **Standard 1:1 Booking** enabled (or disable if not needed)

### Notifications & Resume Link
- [ ] **Owner Email** (`Notifications:OwnerEmail`): `________________`
- [ ] **Urgent Alert Email** (`Notifications:UrgentAlertEmail`, optional override): `________________`
- [ ] **Owner SMS Number** (`Notifications:OwnerSmsNumber`, E.164): `________________`
- [ ] **Twilio From Number** (`Notifications:TwilioFromNumber`, E.164): `________________` (e.g., `+18564468931`)
- [ ] **Reference Prefix** (`Notifications:ReferencePrefix`): `VH`
- [ ] **Resume Submission URL** (`Notifications:ResumeSubmissionUrl`):
  - Set to your **Portal base URL** (e.g., `https://portal.yourdomain.com`) — the app automatically generates a per-application hashed token link: `https://portal.yourdomain.com/apply/upload/{token}` (expires in 7 days).
- [ ] **Resume Submission Email fallback** (`Notifications:ResumeSubmissionEmail`): e.g., `careers@victoryhealthcare.com`

### Compliance / Recording Notice
- [ ] **Recording & Privacy Consent Text** (`RecordingConsentText`): e.g., *"This call may be recorded for quality and follow-up purposes. Please do not share emergencies here — hang up and call 911."*
- [ ] Confirm **HIPAA / BAA agreements** with Azure, Twilio, and OpenAI before routing real patient calls (Flows 1 & 2).

### Training Schedule (Flow 4)
- [ ] Open `/portal/victory-healthcare/training` and schedule your real upcoming training course dates, times, max seats per session, and room/Zoom link.
- [ ] Confirm `DefaultMaxSeatsPerSession`, `AllowWaitlist`, and `AllowSelfReschedule`.

### Calendar OAuth Connection
- [ ] On `/portal/victory-healthcare/config`, connect **Google Calendar** (or **Microsoft Graph**) so both 1:1 bookings and `GraphEmailSender` (if using Graph) have live tokens.

---

## 3. Portal Users, Platform Admins & Agency Access

- [ ] **First `PlatformAdmin` bootstrap:** Seeded once from `Portal:AdminEmail` / `Portal:AdminPassword` **only when no `PlatformAdmin` exists in Azure SQL**.
- [ ] **Additional `PlatformAdmin` accounts:** Once signed in as an admin, open **`/admins`** in the Portal to grant or revoke `PlatformAdmin` access in the database (only existing admins can add/remove admins; self-removal and removing the last admin are blocked).
- [ ] Invite the Victory Healthcare owner / staff in `/portal/victory-healthcare/team`:
  - Agency Owner email (`TenantOwner`): `________________`
  - Optional Staff email(s) (`TenantStaff`): `________________`

---

## 3B. EF Core Migration for Phase 6 Tables

New tables added to `BookingDbContext` (`CaregiverCallouts`, `ClientInquiries`, `Complaints`). After restoring packages (`Azure.Storage.Blobs` was added), run:

```powershell
dotnet ef migrations add AddPhase6Tables --project src/Receptionist.Infrastructure --startup-project src/Receptionist.Infrastructure --output-dir Migrations/SqlServer

# Set your live Azure SQL connection string for database update:
$env:RECEPTIONIST_DB_CONNECTION = "<your-azure-sql-connection-string>"
dotnet ef database update --project src/Receptionist.Infrastructure --startup-project src/Receptionist.Infrastructure
```

Note: `Receptionist.Telephony` now runs `MigrateAsync()` **only in Development**. Production deployments should run `dotnet ef database update` in CI/CD.

---

## 4. Production Azure Infrastructure & Key Vault

| Item | Value / Action Needed |
| --- | --- |
| **Azure Key Vault URI** | `https://<your-kv>.vault.azure.net/` |
| **Managed Identity (Portal & Telephony hosts)** | Enable System-Assigned MI and grant `Key Vault Secrets User` + Azure SQL DB user + Blob `Storage Blob Data Contributor` |
| **Azure SQL Auth** | Switch connection string from SQL password to Managed Identity (`Authentication=Active Directory Default;`) in prod |
| **Azure SQL Networking** | Restrict firewall / configure Private Endpoint; enable Auditing & Defender for SQL |
| **Azure SQL Backups** | Confirm PITR retention (7–35 days) and zone redundancy |
| **Azure Blob Storage** | Create private `resumes` container (no public blob access) + enable soft delete |
| **Twilio Webhook URL** | Point `+18564468931` Voice webhook (`POST`) to `https://<telephony-host>/incoming-call` |
| **Public Portal Hostname** | `https://portal.yourdomain.com` (for OAuth callbacks `/oauth/google/callback`, `/oauth/graph/callback`, and `/apply/upload/{token}`) |
| **Production Migrations** | Run `dotnet ef database update` in CI/CD instead of relying on dev startup migration |

---

## 5. Legacy SQLite Data (If Any)

- [ ] If you have existing rows in a local `bookings.db` file that you want migrated into Azure SQL, share the file path so we can run a one-time copy and verify row counts.

---

## 6. Pilot Go-Live Decisions

- [ ] Confirm synthetic test phone number(s) for shadow testing all 4 flows + emergency refusal.
- [ ] Confirm after-hours pilot start date and who receives morning urgent-call digests.
- [ ] Confirm outbound system email sender (for production password-reset links on `/Account/ForgotPassword`).
