namespace VerticalSlice.Api.Common.Services;

public interface IEmailService
{
    Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage);
}