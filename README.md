# AI Receptionist

A multi-tenant, voice-first AI receptionist and operations portal built in C#/.NET for **GTIME Consultancy Services (GCS)**. It answers calls as a named agent for each business, holds a natural spoken conversation, completes real workflows (appointments, referrals, urgent issues, job applications, multi-seat training, caregiver call-outs, client inquiries, and complaints), and feeds a role-protected management portal.

The same conversational brain runs two ways with **no changes to the agent**:

- **Locally** — talk to it through your computer's microphone and speakers.
- **Over the phone** — answer real inbound calls via [Twilio Media Streams](https://www.twilio.com/docs/voice/media-streams).

> The pilot tenant is **Victory Healthcare**. Full phased plan and setup checklist live in [`documents/`](documents/) ([Health_Agency_Phased_Implementation_Plan.md](documents/Health_Agency_Phased_Implementation_Plan.md), [Setup_Required_From_You.md](documents/Setup_Required_From_You.md)).

---

## Highlights

- 🎙️ **Full-duplex voice pipeline** — streaming Azure STT, Semantic Kernel LLM loop, and streaming Azure TTS with WebRTC VAD, turn-taking, and content-aware barge-in.
- 🏥 **Home Healthcare Agency flows (24/7 capable)**
  - **Provider Referrals** — captures provider + patient details with advisory non-clinical eligibility scoring (`PendingReview` for owner decision).
  - **Patient Messages & Urgent Issues** — distinguishes jurisdiction-aware emergencies (`911`/`999`/`112`) vs. urgent non-emergency operational issues (immediate high-priority email + SMS alert + reference #) vs. routine messages.
  - **Job Applicants** — spells out the email address to confirm, sends a 7-day hashed upload link via email/SMS, and stores resumes privately in **Azure Blob Storage** (5-min read-only SAS downloads in the Portal; local disk fallback for dev).
  - **Multi-Seat Training** — configurable seats per session, duplicate-booking prevention, waitlist with automatic promotion + SMS on cancellation, cancel/reschedule, CSV roster export, and multi-course catalog.
  - **Priority 1 & 2 Operational Modules** — caregiver call-outs, direct new client inquiries, and department-routed complaints/grievances.
- 🏢 **Multi-tenancy & RBAC Portal (`Receptionist.Portal`)**
  - ASP.NET Core Identity + tenant-scoped authorization (`PlatformAdmin`, `TenantOwner`, `TenantStaff`) with audit logging.
  - DB-backed **`/admins`** page — bootstrap the first admin from config, then grant/revoke `PlatformAdmin` access strictly from existing admins in the database.
  - Collapsible tenant sidebar (responsive mobile drawer), 3-step onboarding wizard, tabbed Configuration with sticky save bar, Owner Inbox, Training catalog & rosters, Call Log with local time & deep links, Team management, and light/dark mode.
  - Branded with the **GCS | GTIME Consultancy Services** logo and favicon.
- 📅 **Calendar & notifications** — Google Calendar, Microsoft Graph Calendar & high-priority email (`GraphEmailSender`), Twilio SMS (`TwilioSmsSender`), and Application Insights telemetry.
- 📚 **Per-tenant RAG & guardrails** — isolated FAQ knowledge base (with cached embeddings), input instruction-override defense, and output forbidden-topic filtering.
- 🔄 **Config hot-reload** — `POST /internal/reload-tenants` on `Receptionist.Telephony` (optionally protected by `Portal:ReloadApiKey` / `X-Reload-Key`).
- 🧪 **Unit tests & evaluation harness** — xUnit tests plus scripted scenarios scored by an LLM judge.

---

## Architecture

```mermaid
flowchart LR
  subgraph Local
    Mic[MicAudioInput] --- Spk[SpeakerAudioOutput]
  end
  subgraph Phone
    Caller -->|PSTN| Twilio
    Twilio -->|µ-law WebSocket| TM[TwilioMediaStream]
  end
  Mic & TM --> STT[Azure Speech-to-Text]
  STT --> Brain[ConversationEngine<br/>Semantic Kernel + Plugins]
  Brain --> TTS[Azure Text-to-Speech]
  TTS --> Spk & TM
  TM -->|µ-law WebSocket| Twilio --> Caller
  Brain --> DB[(Azure SQL Database)]
  Brain --> Notify[Graph Email + Twilio SMS]
  Portal[Receptionist.Portal<br/>RBAC + Inbox + Training] --> DB
  Portal --> Blob[Azure Blob Storage<br/>Private Resumes]
```

### Repository layout

| Project | Target | Role |
|---|---|---|
| `src/Receptionist.Abstractions` | net10.0 | Core contracts — `IAudioInput/Output`, `ISpeechToText`, `ITextToSpeech`, `IVoiceActivityDetector`, `ILlmClient`, `IEmbeddingClient`, `IPromptBuilder`, `AudioFormat`, tenant records. |
| `src/Receptionist.Ai` | net10.0 | The brain — Azure OpenAI LLM & embeddings, prompt builder, `ConversationEngine`, `BookingPlugin`, `IntakePlugin`, `TrainingPlugin`, `KnowledgePlugin`, `CallControlPlugin`, `ReferralEligibilityScorer`, guardrails, memory, eval harness, and `Voice/` pipeline. |
| `src/Receptionist.Infrastructure` | net11.0 | Persistence & adapters — EF Core SQL Server (`BookingDbContext`, migrations in `Migrations/SqlServer`), `Sql*Store` implementations, `GoogleCalendarProvider`, `GraphCalendarProvider`, `GraphEmailSender`, `TwilioSmsSender`, `AzureBlobResumeStorage`, `LocalResumeStorage`. |
| `src/Receptionist.Portal` | net11.0 | ASP.NET Core Razor Pages portal — Auth/RBAC (`PlatformAdmin`, `TenantOwner`, `TenantStaff`), `/admins`, `/Onboard` wizard, `/portal/{tenantId}/` (`overview`, `inbox`, `training`, `calls`, `team`, `config`), OAuth callbacks, and public token-gated `/apply/upload/{token}`. |
| `src/Receptionist.Telephony` | net11.0 | ASP.NET Core minimal-API host for Twilio — `/incoming-call` (TwiML), `/media` (Media Streams WebSocket), `/stream-status`, `/internal/reload-tenants`, and `/health`. |
| `src/Receptionist.Playground` | net11.0 | Console harness — text chat, local voice, loopback, `--isolation`, `--eval`, `--seed-tenants`, and calendar OAuth helpers. |
| `tests/Receptionist.Ai.UnitTests` | net11.0 | xUnit tests covering engine, VAD, turn-taking, sentence chunking, Health Agency flows, eligibility scoring, and call outcomes. |

### Audio format

The voice pipeline uses **8 kHz, 16-bit, mono PCM, 20 ms frames** (`AudioFormat.Telephony`, 320 bytes/frame). Twilio's µ-law is natively 8 kHz, so the phone path uses `MuLawCodec` with no resampling.

---

## Getting started

### Prerequisites

- **.NET SDK** (projects target `net10.0` / `net11.0`).
- **Azure SQL Database** (or local SQL Server) for shared state across Portal, Telephony, and Playground.
- **Azure OpenAI** (chat + embeddings deployments) and **Azure AI Speech**.
- **Azure Blob Storage** (private `resumes` container) — optional for local dev (`LocalResumeStorage` is used when unset).
- **Twilio** account (paid/upgraded account required for Media Streams; SMS-capable number + A2P 10DLC / verified Toll-Free for live US SMS).
- **Application Insights** connection string (used by `Receptionist.Telephony`).
- Optional: **Google Calendar** OAuth client and/or **Microsoft Entra / Graph** credentials for calendar & `GraphEmailSender`.

### Configuration

All secrets are stored in .NET user secrets locally (and **Azure Key Vault / App Service config** in production). See [`documents/Setup_Required_From_You.md`](documents/Setup_Required_From_You.md) for the full checklist.

Key settings (shared `UserSecretsId` on `src/Receptionist.Portal`):

```powershell
dotnet user-secrets set "ConnectionStrings:ReceptionistDb" "<azure-sql-connection-string>" --project src/Receptionist.Portal
dotnet user-secrets set "AzureStorage:ConnectionString" "<blob-connection-string>" --project src/Receptionist.Portal
dotnet user-secrets set "AzureStorage:ResumesContainer" "resumes" --project src/Receptionist.Portal
dotnet user-secrets set "Twilio:FromNumber" "+1XXXXXXXXXX" --project src/Receptionist.Portal
dotnet user-secrets set "Portal:ReloadApiKey" "<optional-random-secret>" --project src/Receptionist.Portal
```

First `PlatformAdmin` bootstrap uses `Portal:AdminEmail` and `Portal:AdminPassword` **only when zero admins exist in the database**; manage all admins afterward at **`/admins`**.

### Database migrations

`Microsoft.EntityFrameworkCore.Design` lives on `Receptionist.Infrastructure`, so pass it as both `--project` and `--startup-project`:

```cmd
set "RECEPTIONIST_DB_CONNECTION=<your-azure-sql-connection-string>"
dotnet ef database update --project src/Receptionist.Infrastructure --startup-project src/Receptionist.Infrastructure
```

*(Note: `Receptionist.Telephony` runs `MigrateAsync()` only in Development. Production deployments should run `dotnet ef database update` in CI/CD.)*

### Build & test

```powershell
dotnet build AiReceptionist.slnx
dotnet test tests/Receptionist.Ai.UnitTests/Receptionist.Ai.UnitTests.csproj
```

---

## Running it

### Management Portal

```powershell
dotnet run --project src/Receptionist.Portal
```

Open the portal URL, sign in as your `PlatformAdmin`, configure tenants under `/portal/{tenantId}/config`, manage global admins at `/admins`, and triage calls/intake under `Overview`, `Inbox`, `Training`, `Call log`, and `Team`.

### Telephony Host (Twilio)

```powershell
dotnet run --project src/Receptionist.Telephony
```

Expose port `5207` via a public HTTPS/WSS host or dev tunnel, then set your Twilio phone number's **Voice Webhook (POST)** to:

```
https://<your-telephony-host>/incoming-call
```

### Local Console / Playground

```powershell
dotnet run --project src/Receptionist.Playground -- --voice
```

| Flag | What it does |
|---|---|
| *(none)* | Text chat with the receptionist in the terminal. |
| `--voice` | Full local voice conversation through your mic and speakers. |
| `--mic-test` | Microphone → speaker loopback check. |
| `--isolation` | Asks every tenant the same question to verify tenant isolation. |
| `--eval` | Runs the LLM-judged evaluation suite. |
| `--seed-tenants` | Seeds `tenants.json` entries into SQL. |
| `--dialed <number>` | Simulates the dialed number to route to a specific tenant. |

---

## Tech stack

- **.NET 10 / 11**, C#, ASP.NET Core Razor Pages & Minimal APIs
- **Semantic Kernel** — tool/function-calling orchestration
- **Azure OpenAI** — chat + embeddings
- **Azure AI Speech** — streaming STT & TTS
- **Azure SQL Database** + **EF Core 11** (`SqlServer`)
- **Azure Blob Storage** — private resume storage with short-lived SAS URLs
- **ASP.NET Core Identity** — cookie auth, multi-tenant RBAC, audit logging
- **Twilio** — Media Streams (voice) & REST SMS
- **Google Calendar** & **Microsoft Graph** — calendar sync & high-priority email
- **Application Insights** — telemetry & call events
- **WebRtcVadSharp**, **NAudio**, **xUnit**

---

## Notes

- **Email delivery:** `GraphEmailSender` is enabled for tenants configured with Microsoft Graph calendar OAuth. Tenants on Google Calendar or without a calendar fall back to `NoOpEmailSender`.
- **Compliance:** Before routing real patient calls (Flows 1 & 2) in production, verify recording consent wording, minimum-necessary data collection, and required BAA/HIPAA agreements with your cloud and telephony vendors.
- **Echo cancellation:** Use headphones when testing locally with `--voice`.
