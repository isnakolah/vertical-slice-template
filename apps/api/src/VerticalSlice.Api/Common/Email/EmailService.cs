using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api;

/// <summary>Sends email with .NET's SMTP client. Inject <see cref="IEmailService"/> rather than this.</summary>
/// <param name="emailSettings">The server, account and sender to use.</param>
/// <param name="logger">The logger. Email bodies are never logged.</param>
public sealed class EmailService(
        IOptions<EmailSettings> emailSettings,
        ILogger<EmailService> logger
    ) : IEmailService
{
    /// <inheritdoc/>
    /// <remarks>SMTP's exceptions become <see cref="EmailErrors.SendFailed"/>.</remarks>
    [ErrorAdapter]
    public async Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage)
    {
        if (string.IsNullOrWhiteSpace(toEmail) || !MailAddress.TryCreate(toEmail, out MailAddress? to))
            return new EmailErrors.RecipientInvalid();

        if (string.IsNullOrWhiteSpace(subject))
            return new EmailErrors.SubjectMissing();

        EmailSettings settings = emailSettings.Value;

        if (string.IsNullOrWhiteSpace(settings.SmtpServer) || !MailAddress.TryCreate(settings.FromEmail, settings.FromName, out MailAddress? from))
        {
            logger.LogError("Email configuration is invalid. Check EmailSettings in appsettings.json");
            return new EmailErrors.NotConfigured();
        }

        logger.LogInformation("Sending email to {ToEmail} with subject: {Subject}", toEmail, subject);

        using MailMessage mailMessage = new MailMessage(from, to);
        mailMessage.Subject = subject;
        mailMessage.Body = htmlMessage;
        mailMessage.IsBodyHtml = true;

        using SmtpClient smtpClient = new SmtpClient(settings.SmtpServer, settings.Port);
        smtpClient.UseDefaultCredentials = false;
        smtpClient.Credentials = new NetworkCredential(settings.Username, settings.Password);
        smtpClient.EnableSsl = settings.EnableSsl;

        try
        {
            await smtpClient.SendMailAsync(mailMessage);
        }
        catch (SmtpException exception)
        {
            logger.LogError(exception, "SMTP error sending email to {ToEmail}", toEmail);
            return new EmailErrors.SendFailed(exception);
        }

        logger.LogInformation("Email sent successfully to {ToEmail}", toEmail);

        return null;
    }
}
