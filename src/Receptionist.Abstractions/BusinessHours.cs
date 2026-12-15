namespace Receptionist.Abstractions;

// Uniform open/close across OpenDays. Covers both demo tenants.
// (Per-day-varying hours — e.g. Sat 9-1 — is a later extension: make this a map
//  DayOfWeek -> (Open, Close)?. YAGNI until a tenant actually needs it.)
public sealed record BusinessHours(TimeOnly Open, TimeOnly Close, IReadOnlySet<DayOfWeek> OpenDays)
{
    public bool IsOpenOn(DayOfWeek day) => OpenDays.Contains(day);
}