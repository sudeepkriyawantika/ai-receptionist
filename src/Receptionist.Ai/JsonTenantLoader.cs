using System.Text.Json;
using Receptionist.Abstractions;
using Receptionist.Ai.Booking;

namespace Receptionist.Ai;

// Loads tenant configuration from a JSON file into a TenantStore.
// The DTO types mirror the FILE's shape, not the domain model — we deserialize into them,
// then map to the domain record ourselves (the DTO boundary).
public static class JsonTenantLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true   // System.Text.Json is case-SENSITIVE by default (Module 3 gotcha)
    };

    public static TenantStore Load(string path)
    {
        var fullPath = Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path);
        var file = JsonSerializer.Deserialize<TenantFile>(File.ReadAllText(fullPath), Options)
            ?? throw new InvalidOperationException($"Could not parse tenants from '{fullPath}'.");

        return new TenantStore(file.Tenants.Select(TenantConfigMapper.ToConfig).ToList());
    }

    public static IReadOnlyList<TenantEntry> ReadEntries(string path)
    {
        var fullPath = Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path);
        var file = JsonSerializer.Deserialize<TenantFile>(File.ReadAllText(fullPath), Options)
            ?? throw new InvalidOperationException($"Could not parse tenants from '{fullPath}'.");
        return file.Tenants;
    }
}