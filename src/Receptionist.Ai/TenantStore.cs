using Receptionist.Abstractions;
using Receptionist.Ai.Booking;

namespace Receptionist.Ai;

// A tenant's static configuration: who they are + their knowledge passages.
// (Soon this comes from JSON — for now Program builds it in code.)
public sealed record TenantConfig(TenantPromptContext Tenant, string[] Faq, IReadOnlyList<string> PhoneNumbers, CalendarConfig Calendar, string? TransferNumber, string? VoiceName = null);

// Every tenant the platform serves, keyed by TenantId.
public sealed class TenantStore
{
    private readonly IReadOnlyDictionary<string, TenantConfig> _byId;
    private readonly IReadOnlyDictionary<string, TenantConfig> _byPhone;

    public TenantStore(IEnumerable<TenantConfig> tenants)
    {
        // 1. build _byId from `tenants`, keyed by t.Tenant.TenantId, using
        //    StringComparer.OrdinalIgnoreCase (tenant ids are case-insensitive handles).
        _byId = tenants.ToDictionary(t => t.Tenant.TenantId, StringComparer.OrdinalIgnoreCase);

        // 1. build _byPhone — for each config, for each number in config.PhoneNumbers,
        //    map Normalize(number) -> config. If two tenants claim the SAME number, throw at
        //    startup (a config error we want to catch now, never mis-route a live call to).
        _byPhone = tenants.SelectMany(t => t.PhoneNumbers.Select(p => (Phone: p, Config: t)))
            .ToDictionary(x => Normalize(x.Phone), x => x.Config);
    }

    public TenantConfig ResolveByPhone(string dialedNumber)
    {
        var normalizedNumber = Normalize(dialedNumber);
        if (_byPhone.TryGetValue(normalizedNumber, out var config))
        {
            return config;
        }

        throw new KeyNotFoundException($"No tenant registered with phone number '{dialedNumber}'.");
    }

    // Carriers and callers format numbers every which way; canonicalize both sides before
    // comparing. (Real systems use E.164 + a library like libphonenumber — this is a crude
    // US-only canonical: keep digits, drop a leading country-code '1'.)
    public static string Normalize(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length == 11 && digits[0] == '1' ? digits[1..] : digits;
    }

    public IReadOnlyCollection<TenantConfig> All => _byId.Values.ToList();

    // 2. return the config for tenantId, or throw KeyNotFoundException with a message
    //    naming the unknown id. An unroutable call is an error we want to SEE, not swallow.
    public TenantConfig Get(string tenantId) =>
    _byId.TryGetValue(tenantId, out var config)
        ? config
        : throw new KeyNotFoundException($"No tenant registered with id '{tenantId}'.");
}