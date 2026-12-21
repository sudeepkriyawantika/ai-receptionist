namespace Receptionist.Ai.Notifications;

public sealed record EmailMessage(
    string ToEmail,
    string Subject,
    string BodyText,
    bool IsHighPriority = false);

public sealed record SmsMessage(
    string ToPhone,
    string Body,
    string? FromPhoneOverride = null);

public interface IEmailSender
{
    Task<bool> SendAsync(EmailMessage message, CancellationToken ct);
}

public interface ISmsSender
{
    Task<bool> SendAsync(SmsMessage message, CancellationToken ct);
}

public sealed class NoOpEmailSender : IEmailSender
{
    public Task<bool> SendAsync(EmailMessage message, CancellationToken ct) => Task.FromResult(false);
}

public sealed class NoOpSmsSender : ISmsSender
{
    public Task<bool> SendAsync(SmsMessage message, CancellationToken ct) => Task.FromResult(false);
}
