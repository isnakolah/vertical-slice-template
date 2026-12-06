namespace VerticalSlice.Api;

public interface IEmailService
{
    Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage);
}