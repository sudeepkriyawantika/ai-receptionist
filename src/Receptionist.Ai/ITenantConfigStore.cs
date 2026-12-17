namespace Receptionist.Ai;

public interface ITenantConfigStore
{
    // Read side — what the app runs on. Caller wraps the list in a TenantStore.
    Task<IReadOnlyList<TenantConfig>> LoadAllAsync(CancellationToken ct);

    // Write side — the seed (and later the portal). Takes the DTO you edit/seed from.
    Task UpsertAsync(TenantEntry entry, CancellationToken ct);

    Task<TenantEntry?> GetEntryAsync(string tenantId, CancellationToken ct);
}