namespace VerticalSlice.Api;

/// <summary>The SMTP settings, from the <c>EmailSettings</c> configuration section.</summary>
[Options(nameof(EmailSettings))]
public sealed class EmailSettings
{
    /// <summary>Gets the server's host name, such as <c>smtp.example.com</c>.</summary>
    public string SmtpServer { get; init; } = string.Empty;

    /// <summary>Gets the server's port, usually 587.</summary>
    public int Port { get; init; }

    /// <summary>Gets whether the connection is encrypted. The default is <see langword="true"/>.</summary>
    public bool EnableSsl { get; init; } = true;

    /// <summary>Gets the user name to sign in to the server with.</summary>
    public string Username { get; init; } = string.Empty;

    /// <summary>Gets the password to sign in to the server with. Set it outside appsettings.</summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Gets the address email is sent from.</summary>
    public string FromEmail { get; init; } = string.Empty;

    /// <summary>Gets the display name email is sent from.</summary>
    public string FromName { get; init; } = string.Empty;
}
