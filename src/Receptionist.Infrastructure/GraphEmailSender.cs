using Microsoft.Graph;
using Microsoft.Graph.Me.SendMail;
using Microsoft.Graph.Models;
using Receptionist.Ai.Notifications;

namespace Receptionist.Infrastructure;

public sealed class GraphEmailSender : IEmailSender
{
    private readonly GraphServiceClient _graph;
    private readonly Action<string>? _trace;

    public GraphEmailSender(GraphServiceClient graph, Action<string>? trace = null)
    {
        _graph = graph;
        _trace = trace;
    }

    public async Task<bool> SendAsync(EmailMessage message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(message.ToEmail))
            return false;

        try
        {
            var body = new SendMailPostRequestBody
            {
                Message = new Message
                {
                    Subject = message.Subject,
                    Importance = message.IsHighPriority ? Importance.High : Importance.Normal,
                    Body = new ItemBody
                    {
                        ContentType = BodyType.Text,
                        Content = message.BodyText
                    },
                    ToRecipients =
                    [
                        new Recipient
                        {
                            EmailAddress = new EmailAddress { Address = message.ToEmail.Trim() }
                        }
                    ]
                },
                SaveToSentItems = true
            };

            await _graph.Me.SendMail.PostAsync(body, cancellationToken: ct);
            return true;
        }
        catch (Exception ex)
        {
            _trace?.Invoke($"[GraphEmailSender] Failed to send email to {message.ToEmail}: {ex.Message}");
            return false;
        }
    }
}
