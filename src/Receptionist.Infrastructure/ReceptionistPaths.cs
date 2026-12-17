namespace Receptionist.Infrastructure;

// ONE shared home for all durable state, so Playground, Telephony and the `dotnet ef`
// design-time factory open the SAME database and the SAME DataProtection key-ring.
// Under LocalApplicationData (not bin/) -> shared across processes AND survives `dotnet clean`.
public static class ReceptionistPaths
{
    // Swap this one line for any absolute path you prefer (a repo .data/ folder, an env var, …).
    public static string DataDir { get; } = EnsureDir(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AiReceptionist"));

    public static string BookingDbPath => Path.Combine(DataDir, "bookings.db");
    public static string ConnectionString => $"Data Source={BookingDbPath}";
    public static string DataProtectionKeyDir => EnsureDir(Path.Combine(DataDir, "dp_keys"));

    private static string EnsureDir(string path) { Directory.CreateDirectory(path); return path; }
}