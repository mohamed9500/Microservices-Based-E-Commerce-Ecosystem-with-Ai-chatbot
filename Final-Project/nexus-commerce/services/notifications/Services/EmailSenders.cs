using System.Net;
using System.Net.Mail;

namespace Nexus.Notifications.Services;

public sealed record EmailMessage(string To, string Subject, string Body);
public sealed record EmailResult(string Status, string Provider, string? Error);

public interface IEmailSender
{
    Task<EmailResult> SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>Development fallback: writes the email to the log instead of sending it.</summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task<EmailResult> SendAsync(EmailMessage m, CancellationToken ct)
    {
        logger.LogInformation("[DEV EMAIL - not actually sent] To: {To} | Subject: {Subject}\n{Body}", m.To, m.Subject, m.Body);
        return Task.FromResult(new EmailResult("Logged", "log", null));
    }
}

/// <summary>
/// Sends through an SMTP server. It never throws: an unreachable server, a rejected login or a bad address returns
/// a Failed result, so one email cannot dead-letter the order notification that carries it.
/// </summary>
public sealed class SmtpEmailSender(IConfiguration config, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task<EmailResult> SendAsync(EmailMessage m, CancellationToken ct)
    {
        try
        {
            var s = config.GetSection("Email:Smtp");
            using var client = new SmtpClient(s["Host"], s.GetValue("Port", 587))
            {
                EnableSsl = s.GetValue("EnableSsl", true),
                // A mail server that hangs must not hold the message open: the default is 100 seconds.
                Timeout = Math.Clamp(s.GetValue("TimeoutSeconds", 10), 1, 120) * 1000,
                Credentials = string.IsNullOrEmpty(s["User"]) ? null : new NetworkCredential(s["User"], s["Password"])
            };
            // Gmail (and most providers) only accept mail "from" the signed-in account, so fall back to the SMTP user.
            var from = new[] { config["Email:From"], s["User"], "no-reply@localhost" }.First(x => !string.IsNullOrWhiteSpace(x))!;
            using var mail = new MailMessage(from, m.To, m.Subject, m.Body) { BodyEncoding = System.Text.Encoding.UTF8, SubjectEncoding = System.Text.Encoding.UTF8 };
            await client.SendMailAsync(mail, ct);
            return new EmailResult("Sent", "smtp", null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Anything at all (socket errors, authentication failures, malformed addresses) is a failed email,
            // never an exception that kills the handler and dead-letters the order event.
            logger.LogError(ex, "SMTP send failed for {To}", m.To);
            return new EmailResult("Failed", "smtp", ex.Message.Length > 300 ? ex.Message[..300] : ex.Message);
        }
    }
}
