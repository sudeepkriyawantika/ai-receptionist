using Receptionist.Ai.Intake;

namespace Receptionist.Infrastructure;

// Local disk fallback implementing IResumeStorage for dev/sandbox testing.
// Swap for AzureBlobResumeStorage (private "resumes" container: resumes/{tenantId}/{referenceId}/{file})
// once Azure.Storage.Blobs is added.
public sealed class LocalResumeStorage : IResumeStorage
{
    private readonly string _rootDir;

    public LocalResumeStorage(string? rootDir = null)
    {
        _rootDir = rootDir ?? Path.Combine(ReceptionistPaths.DataDir, "resumes");
        Directory.CreateDirectory(_rootDir);
    }

    public async Task<string> SaveAsync(
        string tenantId,
        string referenceId,
        string safeFileName,
        string contentType,
        Stream content,
        CancellationToken ct)
    {
        var relative = Path.Combine(SanitizeSegment(tenantId), SanitizeSegment(referenceId), SanitizeSegment(safeFileName));
        var full = Path.Combine(_rootDir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        await using var fs = File.Create(full);
        await content.CopyToAsync(fs, ct);
        return relative.Replace('\\', '/');
    }

    public Task<Stream?> OpenReadAsync(string blobPath, CancellationToken ct)
    {
        var normalized = blobPath.Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(_rootDir, normalized));
        var root = Path.GetFullPath(_rootDir);

        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
            return Task.FromResult<Stream?>(null);

        Stream stream = File.OpenRead(full);
        return Task.FromResult<Stream?>(stream);
    }

    private static string SanitizeSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "file" : cleaned;
    }
}
