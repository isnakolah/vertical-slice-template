using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api.Common.Services;

public sealed class EmailService(
        IOptions<EmailSettings> emailSettings,
        ILogger<EmailService> logger
    ) : IEmailService
{
    public async Task<bool> SendAsync(string toEmail, string subject, string htmlMessage)
    {
        try
        {
            // Validate inputs
            if (string.IsNullOrWhiteSpace(toEmail))
            {
                logger.LogWarning("Email send failed: recipient email is empty");
                return false;
            }

            if (string.IsNullOrWhiteSpace(subject))
            {
                logger.LogWarning("Email send failed: subject is empty");
                return false;
            }

            // Validate email settings
            var settings = emailSettings.Value;
            if (string.IsNullOrWhiteSpace(settings.SmtpServer) || 
                string.IsNullOrWhiteSpace(settings.FromEmail))
            {
                logger.LogError("Email configuration is invalid. Check EmailSettings in appsettings.json");
                return false;
            }

            logger.LogInformation(
                "Sending email to {ToEmail} with subject: {Subject}",
                toEmail,
                subject);

            using var mailMessage = new MailMessage();

            mailMessage.From = new MailAddress(settings.FromEmail, settings.FromName);
            mailMessage.Subject = subject;
            mailMessage.Body = htmlMessage;
            mailMessage.IsBodyHtml = true;

            mailMessage.To.Add(toEmail);

            using var smtpClient = new SmtpClient(settings.SmtpServer, settings.Port);

            smtpClient.UseDefaultCredentials = false;
            smtpClient.Credentials = new NetworkCredential(settings.Username, settings.Password);
            smtpClient.EnableSsl = settings.EnableSsl;

            await smtpClient.SendMailAsync(mailMessage);

            logger.LogInformation(
                "Email sent successfully to {ToEmail}",
                toEmail);

            return true;
        }
        catch (SmtpException ex)
        {
            logger.LogError(
                ex,
                "SMTP error sending email to {ToEmail}: {ErrorMessage}",
                toEmail,
                ex.Message);
            return false;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Unexpected error sending email to {ToEmail}: {ErrorMessage}",
                toEmail,
                ex.Message);
            return false;
        }
    }
}
