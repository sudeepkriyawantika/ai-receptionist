using System.Text.Json;
using FluentValidation;
using Receptionist.Abstractions;
using Receptionist.Ai.Booking;
using static Receptionist.Abstractions.Utils;

namespace Receptionist.Ai.Tools;

public static class BookingTools
{
    // The shape we expect the model to put in its JSON arguments.
    // Nullable, because the model might omit a field — the validator catches that.
    private static readonly JsonSerializerOptions ArgsJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    public sealed record CheckAvailabilityArgs(string? Service, string? Date);

    public sealed record HoldSlotArgs(string? SlotToken);

    public sealed record BookAppointmentArgs(string? HoldId, string? CallerName, string? CallerPhone);

    public sealed record TakeMessageArgs(string? CallerName, string? CallerPhone, string? Message);

    // Stage 1: is the model's JSON WELL-FORMED? (Not "is it a real service".)
    public sealed class CheckAvailabilityArgsValidator : AbstractValidator<CheckAvailabilityArgs>
    {
        public CheckAvailabilityArgsValidator()
        {
            RuleFor(x => x.Service).NotEmpty().WithMessage("service is required.");

            RuleFor(x => x.Date).NotEmpty().WithMessage("date is required.")
                                 .Must(BeAParseableDate).WithMessage("date must be yyyy-MM-dd");
        }

        private static bool BeAParseableDate(string? s) => DateOnly.TryParse(s, out _);
    }

    public sealed class HoldSlotArgsValidator : AbstractValidator<HoldSlotArgs>
    {
        public HoldSlotArgsValidator()
        {
            RuleFor(x => x.SlotToken).NotEmpty().WithMessage("slotToken is required.");
        }
    }

    public sealed class BookAppointmentArgsValidator : AbstractValidator<BookAppointmentArgs>
    {
        public BookAppointmentArgsValidator()
        {
            RuleFor(x => x.HoldId).NotEmpty().WithMessage("holdId is required.");
            RuleFor(x => x.CallerName).NotEmpty().WithMessage("callerName is required.");
            RuleFor(x => x.CallerPhone).NotEmpty().WithMessage("callerPhone is required.");
        }
    }

    public sealed class TakeMessageArgsValidator : AbstractValidator<TakeMessageArgs>
    {
        public TakeMessageArgsValidator()
        {
            RuleFor(x => x.CallerName).NotEmpty().WithMessage("callerName is required.");
            RuleFor(x => x.CallerPhone).NotEmpty().WithMessage("callerPhone is required.");
            RuleFor(x => x.Message).NotEmpty().WithMessage("message is required.");
        }
    }

    public static AgentTool CreateCheckAvailability(TenantPromptContext tenant, InMemoryCalendar calendar, SlotTokenService tokens)
    {
        var definition = new LlmToolDefinition(
            Name: "check_availability",
            Description: "Find open appointment slots for a named service on a given date. "
                       + "Call this before offering any times to the caller.",
            ParametersJsonSchema: JsonSerializer.Serialize(new
            {
                type = "object",
                properties = new
                {
                    service = new { type = "string", description = "Service name, as returned by list_services." },
                    date = new { type = "string", description = "Date to check, in yyyy-MM-dd format." }
                },
                required = new[] { "service", "date" },
                additionalProperties = false
            }));

        var validator = new CheckAvailabilityArgsValidator();

        async Task<string> Invoke(string argumentsJson, CancellationToken ct)
        {
            // deserialize argumentsJson
            CheckAvailabilityArgs? args = null;
            try
            {
                args = JsonSerializer.Deserialize<CheckAvailabilityArgs>(argumentsJson, ArgsJsonOptions);
            }
            catch (JsonException ex)
            {
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = ex.Message });
            }
            if (args is null)
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = "No arguments provided." });

            // validator.Validate(args). If !IsValid, return a structured error carrying
            //   the messages, e.g. {"error":"invalid_arguments","details":[ "...", "..." ]}.
            var validationResult = validator.Validate(args);
            if (!validationResult.IsValid)
            {
                return JsonSerializer.Serialize(new { error = "invalid_arguments", details = validationResult.Errors.Select(e => e.ErrorMessage) });
            }

            // Find the service in tenant.Services by Name
            var service = tenant.Services.FirstOrDefault(s => s.Name.Equals(args!.Service, StringComparison.OrdinalIgnoreCase));
            if (service == null)
            {
                return JsonSerializer.Serialize(new { error = "unknown_service", message = $"We don't offer '{args!.Service}'." });
            }

            var date = DateOnly.Parse(args.Date);
            var slots = calendar.GetAvailability(service.Name, date, service.DurationMinutes);

            // for each slot payload, mint a token: tokens.Issue(payload).
            // This is the ONE place tokens are created — the model gets opaque strings back.
            var list = slots.Select(slot => new { start = slot.StartUtc, end = slot.EndUtc, slot_token = tokens.Issue(slot) });

            await Task.CompletedTask; // placeholder so the async signature compiles
            return JsonSerializer.Serialize(list);
        }

        return new AgentTool(definition, Invoke);
    }

    public static AgentTool CreateHoldSlot(InMemoryCalendar calendar, SlotTokenService tokens)
    {
        var definition = new LlmToolDefinition(
            Name: "hold_slot",
            Description: "Temporarily hold a slot for a caller. Call this after the model has chosen a slot to offer.",
            ParametersJsonSchema: JsonSerializer.Serialize(new
            {
                type = "object",
                properties = new
                {
                    slotToken = new { type = "string", description = "The token returned by check_availability." }
                },
                required = new[] { "slotToken" },
                additionalProperties = false
            }));
        var validator = new HoldSlotArgsValidator();
        async Task<string> Invoke(string argumentsJson, CancellationToken ct)
        {
            // deserialize argumentsJson
            HoldSlotArgs? args = null;
            try
            {
                args = JsonSerializer.Deserialize<HoldSlotArgs>(argumentsJson, ArgsJsonOptions);
            }
            catch (JsonException ex)
            {
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = ex.Message });
            }
            if (args is null)
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = "No arguments provided." });
            // validator.Validate(args). If !IsValid, return a structured error carrying
            //   the messages, e.g. {"error":"invalid_arguments","details":[ "...", "..." ]}.
            var validationResult = validator.Validate(args);
            if (!validationResult.IsValid)
            {
                return JsonSerializer.Serialize(new { error = "invalid_arguments", details = validationResult.Errors.Select(e => e.ErrorMessage) });
            }

            if (!tokens.TryRead(args!.SlotToken!, out var payload))
                return JsonSerializer.Serialize(new
                {
                    error = "invalid_slot_token",
                    message = "The slot token is invalid or has been tampered with."
                });

            var holdResult = calendar.TryHold(payload);
            return holdResult.Success
                ? JsonSerializer.Serialize(new { holdId = holdResult.HoldId, expiresUtc = holdResult.ExpiresUtc })
                : JsonSerializer.Serialize(new { error = holdResult.Error });
        }
        return new AgentTool(definition, Invoke);
    }

    public static AgentTool CreateBookAppointment(InMemoryCalendar calendar)
    {
        var definition = new LlmToolDefinition(
            Name: "book_appointment",
            Description: "Book an appointment for a caller. Call this after the model has collected the caller's name and phone number.",
            ParametersJsonSchema: JsonSerializer.Serialize(new
            {
                type = "object",
                properties = new
                {
                    holdId = new { type = "string", description = "The hold ID returned by hold_slot." },
                    callerName = new { type = "string", description = "The caller's name." },
                    callerPhone = new { type = "string", description = "The caller's phone number." }
                },
                required = new[] { "holdId", "callerName", "callerPhone" },
                additionalProperties = false
            }));
        var validator = new BookAppointmentArgsValidator();
        async Task<string> Invoke(string argumentsJson, CancellationToken ct)
        {
            // deserialize argumentsJson
            BookAppointmentArgs? args = null;
            try
            {
                args = JsonSerializer.Deserialize<BookAppointmentArgs>(argumentsJson, ArgsJsonOptions);
            }
            catch (JsonException ex)
            {
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = ex.Message });
            }
            if (args is null)
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = "No arguments provided." });
            // validator.Validate(args). If !IsValid, return a structured error carrying
            //   the messages, e.g. {"error":"invalid_arguments","details":[ "...", "..." ]}.
            var validationResult = validator.Validate(args);
            if (!validationResult.IsValid)
            {
                return JsonSerializer.Serialize(new { error = "invalid_arguments", details = validationResult.Errors.Select(e => e.ErrorMessage) });
            }
            var bookResult = calendar.TryBook(args!.HoldId!, args.CallerName!, args.CallerPhone!);
            if (bookResult.Success)
            {
                return JsonSerializer.Serialize(new { confirmationId = bookResult.ConfirmationId });
            }
            else
            {
                return JsonSerializer.Serialize(new { error = bookResult.Error });
            }
        }
        return new AgentTool(definition, Invoke);
    }

    public static AgentTool CreateTakeMessage()
    {
        var definition = new LlmToolDefinition(
            Name: "take_message",
            Description: "Take a message from a caller. Call this when the caller wants to leave a message instead of booking an appointment.",
            ParametersJsonSchema: JsonSerializer.Serialize(new
            {
                type = "object",
                properties = new
                {
                    callerName = new { type = "string", description = "The caller's name." },
                    callerPhone = new { type = "string", description = "The caller's phone number." },
                    message = new { type = "string", description = "The message from the caller." }
                },
                required = new[] { "callerName", "callerPhone", "message" },
                additionalProperties = false
            }));
        var validator = new TakeMessageArgsValidator();
        async Task<string> Invoke(string argumentsJson, CancellationToken ct)
        {
            // deserialize argumentsJson
            TakeMessageArgs? args = null;
            try
            {
                args = JsonSerializer.Deserialize<TakeMessageArgs>(argumentsJson, ArgsJsonOptions);
            }
            catch (JsonException ex)
            {
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = ex.Message });
            }
            if (args is null)
                return JsonSerializer.Serialize(new { error = "bad_arguments", message = "No arguments provided." });
            // validator.Validate(args). If !IsValid, return a structured error carrying
            //   the messages, e.g. {"error":"invalid_arguments","details":[ "...", "..." ]}.
            var validationResult = validator.Validate(args);
            if (!validationResult.IsValid)
            {
                return JsonSerializer.Serialize(new { error = "invalid_arguments", details = validationResult.Errors.Select(e => e.ErrorMessage) });
            }
            // Here you would normally store the message in a database or send it somewhere.
            // For this example, we'll just return a success response.
            return JsonSerializer.Serialize(new { success = true });
        }
        return new AgentTool(definition, Invoke);
    }

}