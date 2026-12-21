namespace Receptionist.Ai.Intake;

public sealed record ResumeUploadTicket(
    string ReferenceId,
    string TenantId,
    string ApplicantName,
    string Email,
    DateTimeOffset ExpiresUtc);

public sealed record ResumeFileMetadata(
    string BlobPath,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedUtc);

public interface IResumeStorage
{
    Task<string> SaveAsync(
        string tenantId,
        string referenceId,
        string safeFileName,
        string contentType,
        Stream content,
        CancellationToken ct);

    Task<Stream?> OpenReadAsync(string blobPath, CancellationToken ct);
}
