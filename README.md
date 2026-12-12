# AI Receptionist

A multi-tenant, voice-first AI receptionist built in C#/.NET. It answers calls as a named agent for a specific business, holds a natural spoken conversation, and completes real tasks — looking up services, checking availability, and booking appointments — while staying grounded in each tenant's own knowledge base and guardrails.

The same conversational brain runs two ways with **no changes to the agent**:

- **Locally** — talk to it through your computer's microphone and speakers.
- **Over the phone** — answer a real inbound call via [Twilio Media Streams](https://www.twilio.com/docs/voice/media-streams).

This is possible because audio is modelled as a transport-neutral stream of PCM frames; swapping a sound card for a phone line is just a different `IAudioInput`/`IAudioOutput` implementation.

> The demo tenant is **Victory Healthcare**, a fictional clinic. Full design docs live in [`documents/`](documents/).

---

## Highlights

- 🎙️ **Full-duplex voice pipeline** — streaming speech-to-text, a streaming LLM brain, and streaming text-to-speech, overlapped so the caller hears a reply as it is generated.
- ✋ **Content-aware barge-in** — the caller can interrupt mid-sentence; backchannels ("mm-hmm", "okay") are ignored, real interruptions cut the reply.
- 🧠 **Tool-calling agent** — service catalogue lookup, availability search, and appointment booking, orchestrated with Semantic Kernel.
- 📚 **Per-tenant RAG** — each business answers only from its own FAQ, retrieved by embedding similarity (with a cache).
- 🛡️ **Guardrails** — input instruction-override defence and output forbidden-topic filtering, configured per tenant.
- 🏢 **Multi-tenancy** — isolated agent, calendar, and knowledge base per business; the dialed number routes the call to the right tenant.
- 🧪 **Evaluation harness** — scripted scenarios scored by an LLM judge.
- ☎️ **Telephony transport** — Twilio Media Streams (µ-law 8 kHz over WebSocket) with a µ-law↔PCM16 codec at the edge.

---

## Architecture

```
          ┌─────────────────────────── the brain (transport-neutral) ───────────────────────────┐
Caller ↔  IAudioInput ─▶ Speech-to-Text ─▶ ConversationEngine ─▶ Text-to-Speech ─▶ IAudioOutput  ↔ Caller
                           (Azure)          (Semantic Kernel)       (Azure)
                              ▲                    │  ▲
                        VAD + TurnTaker            │  └─ Tools: booking · knowledge (RAG) · catalogue
                        + BargeInPolicy            └──── Memory + Guardrails + per-tenant prompt
```

The audio ends (`IAudioInput` / `IAudioOutput`) are the only things that differ between local and phone operation:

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
  STT --> Brain[ConversationEngine<br/>Semantic Kernel + Tools]
  Brain --> TTS[Azure Text-to-Speech]
  TTS --> Spk & TM
  TM -->|µ-law WebSocket| Twilio --> Caller
```

`TwilioMediaStream` implements **both** `IAudioInput` and `IAudioOutput` — a phone line is one bidirectional channel, so one object is the caller's "mic" and "speaker" at once.

### Repository layout

| Project | Target | Role |
|---|---|---|
| `src/Receptionist.Abstractions` | net10.0 | Contracts only — `IAudioInput/Output`, `ISpeechToText`, `ITextToSpeech`, `IVoiceActivityDetector`, `ILlmClient`, `IEmbeddingClient`, `IPromptBuilder`, `AudioFormat`, tenant records. |
| `src/Receptionist.Ai` | net10.0 | The brain. LLM + embeddings (Azure OpenAI), prompt building, `ConversationEngine` (Semantic Kernel), booking (calendar + signed slot tokens), knowledge base (RAG), guardrails, sliding-window memory, evaluation, and the whole `Voice/` pipeline (STT, TTS, VAD, turn-taking, barge-in, `VoiceLoop`). |
| `src/Receptionist.Infrastructure` | net11.0 | Persistence. EF Core + SQLite: `BookingDbContext`, `SqlBookingStore`, `SqlEmbeddingCache`, migrations. |
| `src/Receptionist.Playground` | net11.0 | Console entry point / demo harness — text chat, local voice, loopback, multi-tenant isolation demo, and the eval suite. |
| `src/Receptionist.Telephony` | net11.0 | ASP.NET Core minimal-API host for Twilio: `/incoming-call` (TwiML), `/media` (Media Streams WebSocket), `/stream-status`, `/health`; plus `TwilioMediaStream` and `MuLawCodec`. |
| `tests/Receptionist.Ai.UnitTests` | net11.0 | xUnit tests (turn-taking, VAD, sentence chunking, conversation engine). |

### Audio format

The pipeline speaks one format end to end: **8 kHz, 16-bit, mono PCM, 20 ms frames** (`AudioFormat.Telephony`, 320 bytes/frame). Each transport resamples/codecs at its own edge, so everything downstream sees identical frames. Twilio's µ-law is natively 8 kHz, so the phone path needs only a G.711 codec — no resampling.

---

## Getting started

### Prerequisites

- The **.NET SDK** (projects target `net10.0` / `net11.0` — install the matching SDK).
- An **Azure OpenAI** resource with a chat deployment and an embeddings deployment.
- An **Azure AI Speech** resource (for speech-to-text and text-to-speech).
- For local voice: a working microphone and speakers (uses [NAudio](https://github.com/naudio/NAudio), Windows).
- For telephony: a **Twilio** account with a voice-capable number, and a public HTTPS/WSS tunnel (e.g. Microsoft dev tunnels or ngrok). **Media Streams requires a paid (upgraded) Twilio account** — trial accounts silently ignore the `<Stream>` verb.

### Configuration

Secrets are read from .NET user secrets. Both the Playground and Telephony projects share the same user-secrets store, so set them once:

```powershell
dotnet user-secrets --project src/Receptionist.Ai set "AzureOpenAI:Endpoint"       "https://<your>.openai.azure.com/"
dotnet user-secrets --project src/Receptionist.Ai set "AzureOpenAI:ApiKey"         "<key>"
dotnet user-secrets --project src/Receptionist.Ai set "AzureOpenAI:DeploymentName" "<chat-deployment>"
dotnet user-secrets --project src/Receptionist.Ai set "AzureSpeech:..."            "<see AzureSpeechOptions>"
```

> Tenants are defined in `tenants.json` (business identity, services, FAQ, forbidden topics, and the phone numbers that route to each tenant). The system prompt template lives in [`prompts/`](prompts/).

### Build & test

```powershell
dotnet build AiReceptionist.slnx
```

```powershell
dotnet test
```

---

## Running it

### Local (console)

Run the Playground with a mode flag:

```powershell
dotnet run --project src/Receptionist.Playground -- --voice
```

| Flag | What it does |
|---|---|
| *(none)* | Text chat with the receptionist in the terminal. |
| `--voice` | Full local voice conversation through your mic and speakers. |
| `--mic-test` | Microphone → speaker loopback, to verify your audio devices. |
| `--isolation` | Asks every tenant the same question to prove each answers only from its own facts. |
| `--eval` | Runs the evaluation suite and exits with the failure count. |
| `--dialed <number>` | Simulates the dialed number so the call routes to that tenant (default: Victory). |

### Over the phone (Twilio)

1. Start the host:
   ```powershell
   dotnet run --project src/Receptionist.Telephony
   ```
2. Expose it with a public tunnel to port **5207**, e.g.:
   ```powershell
   devtunnel host -p 5207 --allow-anonymous
   ```
3. In the Twilio console, point your number's **"A call comes in"** webhook at `https://<tunnel>/incoming-call` (HTTP POST).
4. Call the number. You'll hear the agent greet you and can converse.

`/incoming-call` returns TwiML that opens a bidirectional `<Connect><Stream>` to `/media`; `TwilioMediaStream` decodes inbound µ-law into PCM frames for the brain and encodes the reply back. `/stream-status` logs Twilio's stream lifecycle (a free substitute for the paid Debugger).

---

## How the conversation works

1. **Listen** — inbound audio frames feed a voice-activity detector (WebRTC VAD) and a `TurnTaker` that decides when the caller has started and finished speaking; only those segments go to Azure speech-to-text.
2. **Think** — a finalized utterance enters the `ConversationEngine`. Semantic Kernel runs a tool-calling loop over the tenant's plugins (service catalogue, availability, booking) and its knowledge base, under input/output guardrails and a sliding-window memory.
3. **Speak** — the reply streams out sentence by sentence to Azure text-to-speech, whose audio is enqueued to the output while the next sentence is still being generated (two levels of pipelining).
4. **Interrupt** — while the agent speaks, the caller's first words are judged by `BargeInPolicy`; genuine content cancels the current reply, backchannels don't.

### Booking integrity

Availability lookups mint **HMAC-signed slot tokens**; holding a slot exchanges a token for an unguessable server-side hold id; booking consumes the hold id. The signature lets the agent pass a slot across the model boundary without trusting the model to preserve it.

---

## Tech stack

- **.NET 10 / 11**, C#
- **Semantic Kernel** — tool/function-calling orchestration
- **Azure OpenAI** — chat + embeddings
- **Azure AI Speech** — streaming STT and TTS
- **EF Core + SQLite** — bookings and embedding cache
- **NAudio** — local microphone/speaker I/O
- **WebRtcVadSharp** — voice-activity detection
- **Twilio Media Streams** — telephony transport
- **xUnit** — tests

---

## Project origin

This repository was built as a guided, build-it-from-scratch course covering, in order: LLM fundamentals, prompt engineering, tool/function calling, retrieval-augmented generation, memory + guardrails, evaluation, and finally multi-tenancy + the data layer + the voice/telephony pipeline.

---

## Notes & roadmap

- **Telephony is wired and builds**; a live end-to-end phone call needs an upgraded Twilio account (Media Streams is gated on trial).
- **Dialed-number → tenant routing** over the phone is stubbed to the demo tenant; passing the dialed number via a `<Parameter>` on the stream is the next step.
- **Acoustic echo cancellation** is not implemented — use headphones locally; a real phone line's carrier handles echo.
- The repo is indexed by [graft](https://www.npmjs.com/package/graft) (`graft/`, git-ignored); run `graft build` to refresh it.
