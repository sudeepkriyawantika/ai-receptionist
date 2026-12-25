using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Receptionist.Ai.Intake;

namespace Receptionist.Infrastructure;

/// <summary>
/// Private Azure Blob Storage implementation of <see cref="IResumeStorage"/>.
/// Stores resumes under: {container}/{tenantId}/{referenceId}/{safeFileName}.
/// Supports connection strings (with optional SAS URL generation) or Managed Identity via BlobServiceUri.
/// </summary>
public sealed class AzureBlobResumeStorage : IResumeStorage
{
    public const string DefaultContainerName = "resumes";

    private readonly BlobContainerClient _container;
    private readonly bool _canGenerateSas;

    public AzureBlobResumeStorage(string? connectionString, string? blobServiceUri, string? containerName = null)
    {
        var container = string.IsNullOrWhiteSpace(containerName) ? DefaultContainerName : containerName.Trim();

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            var service = new BlobServiceClient(connectionString.Trim());
            _container = service.GetBlobContainerClient(container);
            _canGenerateSas = _container.CanGenerateSasUri;
        }
        else if (!string.IsNullOrWhiteSpace(blobServiceUri))
        {
            var service = new BlobServiceClient(new Uri(blobServiceUri.Trim()), new DefaultAzureCredential());
            _container = service.GetBlobContainerClient(container);
            _canGenerateSas = false;
        }
        else
        {
            throw new InvalidOperationException(
                "Configure either AzureStorage:ConnectionString or AzureStorage:BlobServiceUri for AzureBlobResumeStorage.");
        }
    }

    public async Task<string> SaveAsync(
        string tenantId,
        string referenceId,
        string safeFileName,
        string contentType,
        Stream content,
        CancellationToken ct)
    {
        await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);

        var blobPath = $"{SanitizeSegment(tenantId)}/{SanitizeSegment(referenceId)}/{SanitizeSegment(safeFileName)}";
        var blob = _container.GetBlobClient(blobPath);

        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders
            {
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType
            }
        };

        await blob.UploadAsync(content, options, ct);
        return blobPath;
    }

    public async Task<Stream?> OpenReadAsync(string blobPath, CancellationToken ct)
    {
        var blob = _container.GetBlobClient(blobPath);
        if (!await blob.ExistsAsync(ct))
            return null;

        var response = await blob.DownloadStreamingAsync(cancellationToken: ct);
        return response.Value.Content;
    }

    public Task<string?> GetDownloadUrlAsync(string blobPath, TimeSpan lifetime, CancellationToken ct)
    {
        if (!_canGenerateSas || string.IsNullOrWhiteSpace(blobPath))
            return Task.FromResult<string?>(null);

        var blob = _container.GetBlobClient(blobPath);
        var sas = new BlobSasBuilder(BlobSasPermissions.Read, DateTimeOffset.UtcNow.Add(lifetime))
        {
            BlobContainerName = _container.Name,
            BlobName = blobPath,
            Resource = "b"
        };

        var uri = blob.GenerateSasUri(sas);
        return Task.FromResult<string?>(uri.ToString());
    }

    private static string SanitizeSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(c => invalid.Contains(c) || c is '/' or '\\' ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "file" : cleaned;
    }
}
