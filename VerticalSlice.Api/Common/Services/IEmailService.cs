namespace VerticalSlice.Api.Common.Services;

public interface IEmailService
{
    Task<bool> SendAsync(string toEmail, string subject, string htmlMessage);
}