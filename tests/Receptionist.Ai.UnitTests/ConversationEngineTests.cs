using System.Text.Json;
using Receptionist.Ai;
using Receptionist.Ai.Booking;
using Receptionist.Ai.Tools;
using Receptionist.Abstractions;
using static Receptionist.Abstractions.Utils;
using static Receptionist.Abstractions.Enums;

namespace Receptionist.Ai.UnitTests;

public class ConversationEngineTests
{
    [Fact]
    public async Task ForgedSlotToken_IsRejected_AndCalendarIsNeverTouched()
    {
        // ----- Arrange -----
        var realTokens = new SlotTokenService("server-side-secret");    // the tool verifies with THIS
        var attackerTokens = new SlotTokenService("attacker-wrong-guess");  // the forger signs with THIS
        var calendar = new InMemoryCalendar();

        var slot = new SlotTokenPayload(
            "Home Care Consultation",
            new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 8, 14, 30, 0, TimeSpan.Zero));

        // Perfect shape, WRONG signature — TryRead with realTokens must reject it.
        var forged = attackerTokens.Issue(slot);

        // One registry, wired to the REAL key. new[] { ... } infers AgentTool[] (an IEnumerable<AgentTool>).
        var registry = new ToolRegistry(new[]
        {
            BookingTools.CreateHoldSlot(calendar, realTokens)
        });

        // Scripted model: step 1 tries to hold the forged slot; step 2 answers after seeing the error.
        var llm = new ScriptedLlmClient(
            new LlmToolCompletion(
                Text: null,
                ToolCalls: new[] { new LlmToolCall("call_1", "hold_slot", $"{{\"slotToken\":\"{forged}\"}}") }),
            new LlmToolCompletion(
                Text: "Sorry, that time isn't available.",
                ToolCalls: Array.Empty<LlmToolCall>()));

        var traces = new List<string>();
        var engine = new ConversationEngine(llm, registry, trace: traces.Add);
        var history = new List<LlmMessage>
        {
            new(LlmRole.System, "system"),
            new(LlmRole.User, "hold 2pm")
        };

        // ----- Act -----
        var reply = await engine.RunTurnAsync(history, CancellationToken.None);

        // ----- Assert -----
        // (1) the tool REJECTED the forgery.
        Assert.Contains(traces, t => t.Contains("invalid_slot_token"));

        // (2) the calendar was NEVER mutated — the slot is still free, so a legit hold now succeeds.
        Assert.True(calendar.TryHold(slot).Success);
    }

    [Fact]
    public async Task HappyPath_CheckHoldBook_ReturnsConfirmationId()
    {
        // ----- Arrange -----
        var tokens = new SlotTokenService("server-side-secret");
        var calendar = new InMemoryCalendar();
        var tenant = TestTenant();

        var registry = new ToolRegistry(new[]
        {
            BookingTools.CreateCheckAvailability(tenant, calendar, tokens),
            BookingTools.CreateHoldSlot(calendar, tokens),
            BookingTools.CreateBookAppointment(calendar),
        });

        // Four model steps. Steps 2 and 3 READ the previous tool result out of history —
        // the only way to get the runtime slot_token and hold_id.
        var llm = new ScriptedLlmClient(
            _ => Call("c1", "check_availability", """{"service":"Home Care Consultation","date":"2026-12-08"}"""),
            history => Call("c2", "hold_slot", $$"""{"slotToken":"{{FirstSlotToken(history)}}"}"""),
            history => Call("c3", "book_appointment", $$"""{"holdId":"{{LastHoldId(history)}}","callerName":"Jane Doe","callerPhone":"201-555-0142"}"""),
            _ => Say("You're all booked, Jane."));

        var engine = new ConversationEngine(llm, registry);
        var history = new List<LlmMessage>
        {
            new(LlmRole.System, "system"),
            new(LlmRole.User, "book me a home care consultation on the 8th")
        };

        // ----- Act -----
        await engine.RunTurnAsync(history, CancellationToken.None);

        // ----- Assert -----
        // The last tool result is book_appointment's — it must carry a non-empty confirmationId.
        using var doc = JsonDocument.Parse(LastToolContent(history));
        Assert.True(doc.RootElement.TryGetProperty("confirmationId", out var id));
        Assert.False(string.IsNullOrWhiteSpace(id.GetString()));
    }

    // ---- helpers ----------------------------------------------------------
    private static LlmToolCompletion Call(string id, string name, string argsJson)
        => new(Text: null, ToolCalls: new[] { new LlmToolCall(id, name, argsJson) });

    private static LlmToolCompletion Say(string text)
        => new(Text: text, ToolCalls: Array.Empty<LlmToolCall>());

    private static string LastToolContent(IReadOnlyList<LlmMessage> history)
        => history.Last(m => m.Role == LlmRole.Tool).Content;

    private static string FirstSlotToken(IReadOnlyList<LlmMessage> history)
    {
        using var doc = JsonDocument.Parse(LastToolContent(history)); // check_availability -> JSON array
        return doc.RootElement[0].GetProperty("slot_token").GetString()!;
    }

    private static string LastHoldId(IReadOnlyList<LlmMessage> history)
    {
        using var doc = JsonDocument.Parse(LastToolContent(history)); // hold_slot -> { holdId, expiresUtc }
        return doc.RootElement.GetProperty("holdId").GetString()!;
    }

    private static TenantPromptContext TestTenant() => new(
    TenantId: "test",
    BusinessName: "Test Clinic",
    AgentName: "Test",
    Location: "Nowhere",
    TimeZoneId: "UTC",
    BusinessHours: new BusinessHours(               // <-- ADD THIS (required param)
        new TimeOnly(9, 0),
        new TimeOnly(17, 0),
        new HashSet<DayOfWeek>
        {
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
            DayOfWeek.Thursday, DayOfWeek.Friday,
        }),
    ToneInstructions: "n/a",
    ServiceArea: "n/a",
    Services: new[] { new TenantServiceInfo(
        Id: "home-care",
        Name: "Home Care Consultation",
        Description: "desc",
        DurationMinutes: 30,
        PriceInfo: null) },
    OffTopicReply: "Sorry, I can't help with that.");
}