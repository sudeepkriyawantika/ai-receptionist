using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.Intake;
using Receptionist.Infrastructure;

namespace Receptionist.Portal.Pages.Apply;

public sealed class UploadModel : PageModel
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".doc", ".docx" };
    private const long MaxFileBytes = 10 * 1024 * 1024;

    private readonly DbContextOptions<BookingDbContext> _dbOptions;
    private readonly IResumeStorage _storage;

    public UploadModel(DbContextOptions<BookingDbContext> dbOptions, IResumeStorage storage)
    {
        _dbOptions = dbOptions;
        _storage = storage;
    }

    public bool IsValidToken { get; private set; }
    public bool Uploaded { get; private set; }
    public string ApplicantName { get; private set; } = "";
    public string ReferenceId { get; private set; } = "";
    public string? ErrorMessage { get; private set; }

    [BindProperty] public IFormFile? ResumeFile { get; set; }

    public async Task<IActionResult> OnGetAsync(string token, CancellationToken ct)
    {
        var row = await FindValidApplicationAsync(token, ct);
        if (row is null)
        {
            ErrorMessage = "This upload link is invalid or has expired. Please contact the agency for a new link.";
            return Page();
        }

        IsValidToken = true;
        ApplicantName = row.ApplicantName;
        ReferenceId = row.ReferenceId;
        Uploaded = row.ResumeUploadedUtc.HasValue;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string token, CancellationToken ct)
    {
        var row = await FindValidApplicationAsync(token, ct);
        if (row is null)
        {
            ErrorMessage = "This upload link is invalid or has expired.";
            return Page();
        }

        IsValidToken = true;
        ApplicantName = row.ApplicantName;
        ReferenceId = row.ReferenceId;

        if (ResumeFile is null || ResumeFile.Length == 0)
        {
            ErrorMessage = "Please select a resume file to upload.";
            return Page();
        }
        if (ResumeFile.Length > MaxFileBytes)
        {
            ErrorMessage = "File exceeds the 10 MB limit.";
            return Page();
        }

        var ext = Path.GetExtension(ResumeFile.FileName);
        if (!AllowedExtensions.Contains(ext))
        {
            ErrorMessage = "Only .pdf, .doc, and .docx files are accepted.";
            return Page();
        }

        var safeName = Path.GetFileName(ResumeFile.FileName);
        var contentType = string.IsNullOrWhiteSpace(ResumeFile.ContentType) ? "application/octet-stream" : ResumeFile.ContentType;

        await using var stream = ResumeFile.OpenReadStream();
        var blobPath = await _storage.SaveAsync(row.TenantId, row.ReferenceId, safeName, contentType, stream, ct);

        await using var db = new BookingDbContext(_dbOptions);
        var target = await db.JobApplications.FirstAsync(x => x.ReferenceId == row.ReferenceId && x.TenantId == row.TenantId, ct);
        target.ResumeBlobPath = blobPath;
        target.ResumeFileName = safeName;
        target.ResumeContentType = contentType;
        target.ResumeSizeBytes = ResumeFile.Length;
        target.ResumeUploadedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        Uploaded = true;
        return Page();
    }

    private async Task<JobApplicationRow?> FindValidApplicationAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var hash = ResumeTokenHelper.HashToken(token);
        var now = DateTime.UtcNow;
        await using var db = new BookingDbContext(_dbOptions);
        return await db.JobApplications.FirstOrDefaultAsync(
            x => x.ResumeUploadTokenHash == hash &&
                 (x.ResumeUploadTokenExpiresUtc == null || x.ResumeUploadTokenExpiresUtc >= now), ct);
    }
}
