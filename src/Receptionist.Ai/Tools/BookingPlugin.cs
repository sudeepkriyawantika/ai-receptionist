using Microsoft.SemanticKernel;
using Receptionist.Abstractions;
using Receptionist.Ai.Booking;
using System.ComponentModel;
using System.Text.Json;

namespace Receptionist.Ai.Tools;

// The five receptionist tools as ONE Semantic Kernel plugin. The constructor closes
// over the tenant/calendar/tokens (same scoping trick as the old Create… factories);
// each [KernelFunction] method's SIGNATURE is the schema SK advertises to the model.
public sealed class BookingPlugin
{
    private readonly TenantPromptContext _tenant;
    private readonly Calendar _calendar;
    private string? _activeHoldId;
    private string? _callerName;
    private string? _callerPhone;
    private string? _lastServiceId;   // what the last check_availability was for —
    private DateOnly? _lastDate;      // so hold_slot can re-derive the real list itself

    public BookingPlugin(TenantPromptContext tenant, Calendar calendar)
    {
        _tenant = tenant;
        _calendar = calendar;
    }

    [KernelFunction("list_services")]
    [Description("Returns the services available to the caller. Call when the caller asks what services or help is available.")]
    public string ListServices()
    {
        var services = _tenant.Services.Select(s => new
        {
            name = s.Name,
            durationMinutes = s.DurationMinutes,
            price = s.PriceInfo, // PriceInfo may be null
            description = s.Description
        });
        return JsonSerializer.Serialize(services);
    }

    [KernelFunction("check_availability")]
    [Description("Find open appointment slots for a named service on a given date. Call before offering any times to the caller.")]
    public async Task<string> CheckAvailability(
        [Description("Service name, as returned by list_services.")] string service,
        [Description("Date to check, in yyyy-MM-dd format.")] string date)
    {
        // No args record. No hand-written JSON schema. No Deserialize, no null-guard,
        // no case-insensitive options — SK already bound `service` and `date` for you.
        // What REMAINS is the domain logic (reuse your old Invoke body from here down):
        var serviceObj = _tenant.Services.FirstOrDefault(s => s.Name.Equals(service, StringComparison.OrdinalIgnoreCase));
        if (serviceObj == null)
        {
            return JsonSerializer.Serialize(new { error = "unknown_service", message = $"No service named '{service}'." });
        }

        if (!DateOnly.TryParse(date, out var parsedDate))
        {
            return JsonSerializer.Serialize(new { error = "invalid_date", message = $"Invalid date format: '{date}'." });
        }

        if (!_calendar.IsOpenOn(parsedDate))
            return JsonSerializer.Serialize(new
            {
                closed = true,
                reason = "outside_business_days",
                next_open_date = _calendar.NextOpenDay(parsedDate)?.ToString("yyyy-MM-dd"),
                message = $"We're closed on {parsedDate.DayOfWeek}s."
            });

        var tz = _calendar.BusinessTimeZone;
        var slots = (await _calendar.OfferSlotsAsync(serviceObj.Id, parsedDate, serviceObj.DurationMinutes, CancellationToken.None, includeHoldId: _activeHoldId))
            .Select(slot => new { start = TimeZoneInfo.ConvertTime(slot.StartUtc, tz), slot_id = slot.SlotId });
        _lastServiceId = serviceObj.Id;
        _lastDate = parsedDate;
        return JsonSerializer.Serialize(slots);
    }

    [KernelFunction("hold_slot")]
    [Description("Hold the slot at the time the caller asked for, for the service and date last " +
             "checked. Pass the caller's requested time as HH:mm; the system verifies it against " +
             "real availability and, if it isn't open, returns the nearest times to read back.")]
    public async Task<string> HoldSlot(
    [Description("Requested start time, 24-hour HH:mm, e.g. \"09:15\".")] string time)
    {
        if (_lastServiceId is null || _lastDate is null)
            return JsonSerializer.Serialize(new { error = "no_availability_checked", message = "Call check_availability first." });

        if (!TimeOnly.TryParse(time, out var timeResult))
        {
            return JsonSerializer.Serialize(new { error = "bad_time", message = $"Couldn't read the time '{time}'." });
        }

        var svc = _tenant.Services.First(s => s.Id == _lastServiceId);

        var slots = await _calendar.OfferSlotsAsync(_lastServiceId!, _lastDate!.Value, svc.DurationMinutes,
            CancellationToken.None, includeHoldId: _activeHoldId);

        // TODO 3: the requested `time` is now LOCAL, so compare it to each slot's LOCAL start —
        //   not its UTC start. One helper keeps the match, the "nearest" fallback, and the echoed
        //   time all in the caller's timezone:
        var tz = _calendar.BusinessTimeZone;
        TimeOnly LocalStart(AvailableSlot s) => TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(s.StartUtc, tz).DateTime);
        //
        var match = slots.FirstOrDefault(s => LocalStart(s) == timeResult);
        //   // nearest fallback: order by Math.Abs(LocalStart(s).Ticks - timeResult.Ticks), format LocalStart(s)
        //   // held echo: time = timeResult.ToString("HH:mm")  // already local — fine as-is

        //var match = slots.FirstOrDefault(s => TimeOnly.FromDateTime(s.StartUtc.DateTime) == timeResult);

        if (match is null)
        {
            var nearest = slots.OrderBy(s => Math.Abs(TimeOnly.FromDateTime(s.StartUtc.DateTime).Ticks - timeResult.Ticks)).Take(2)
                .Select(s => TimeOnly.FromDateTime(s.StartUtc.DateTime).ToString("HH:mm")).ToArray();
            return JsonSerializer.Serialize(new { error = "not_available", requested = timeResult.ToString("HH:mm"), nearest = nearest });
        }

        var hold = await _calendar.TryHoldAsync(match.SlotId, CancellationToken.None);
        if (!hold.Success) return JsonSerializer.Serialize(new { error = hold.Error });
        _activeHoldId = hold.HoldId;
        return JsonSerializer.Serialize(new { held = true, time = timeResult.ToString("HH:mm") });
    }

    [KernelFunction("set_caller_details")]
    [Description("Record the caller's full name and phone number. Call this ONCE, as soon as the " +
                 "caller has given both. They are remembered for the entire call — never ask again.")]
    public string SetCallerDetails(
        [Description("The caller's full name, if given.")] string? callerName = null,
        [Description("The caller's phone number, if given.")] string? callerPhone = null)
    {
        if (!string.IsNullOrWhiteSpace(callerPhone))
        {
            var digits = new string(callerPhone.Where(char.IsDigit).ToArray());
            if (digits.Length < 7)
                return JsonSerializer.Serialize(new
                {
                    error = "invalid_phone",
                    message = "That phone number looks incomplete. Please give the full number."
                });
            _callerPhone = digits;
        }

        if (!string.IsNullOrWhiteSpace(callerName)) _callerName = callerName.Trim();

        return JsonSerializer.Serialize(new
        {
            nameKnown = _callerName is not null,
            phoneKnown = _callerPhone is not null
        });
    }

    [KernelFunction("book_appointment")]
    [Description("Book the slot currently on hold for the recorded caller. Call after hold_slot, once the " +
             "caller's name and phone have been recorded via set_caller_details. Takes no arguments.")]
    public async Task<string> BookAppointment()
    {
        if (_activeHoldId is null)
            return JsonSerializer.Serialize(new
            {
                error = "no_active_hold",
                message = "No slot is on hold. Call hold_slot first."
            });
        if (_callerName is null || _callerPhone is null)
            return JsonSerializer.Serialize(new
            {
                error = "missing_caller_details",
                message = "Caller name/phone not recorded. Call set_caller_details first."
            });

        var result = await _calendar.TryBookAsync(_activeHoldId, _callerName, _callerPhone, CancellationToken.None);

        if (result.Success)
        {
            _activeHoldId = null;
            return JsonSerializer.Serialize(new { confirmationId = result.ConfirmationId });
        }
        return JsonSerializer.Serialize(new { error = result.Error });
    }

    [KernelFunction("take_message")]
    [Description("Record a message when the caller does not want to book an appointment.")]
    public string TakeMessage(
        [Description("The caller's full name.")] string callerName,
        [Description("The caller's phone number.")] string callerPhone,
        [Description("The message to pass on.")] string message)
    {
        // For now, return {"success":true} (same placeholder as before).
        return JsonSerializer.Serialize(new { success = true });
    }
}