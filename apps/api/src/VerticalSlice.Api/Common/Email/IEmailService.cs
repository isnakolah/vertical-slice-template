namespace VerticalSlice.Api;

/// <summary>Sends email through the SMTP server in <see cref="EmailSettings"/>.</summary>
public interface IEmailService
{
    /// <summary>Sends an email.</summary>
    /// <param name="toEmail">The recipient's email address.</param>
    /// <param name="subject">The subject line. It's logged, so don't put secrets in it.</param>
    /// <param name="htmlMessage">The HTML body. Encode any user input in it.</param>
    /// <returns>Null if the server accepted the email; otherwise, the error.</returns>
    Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage);
}
