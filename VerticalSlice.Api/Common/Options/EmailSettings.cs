namespace VerticalSlice.Api;

[Options(nameof(EmailSettings))]
public sealed class EmailSettings
{
    public string SmtpServer { get; init; } = string.Empty;
    public int Port { get; init; }
    public bool EnableSsl { get; init; } = true;
    public string Username { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string FromEmail { get; init; } = string.Empty;
    public string FromName { get; init; } = string.Empty;
}
