namespace VerticalSlice.Api;

/// <summary>
/// The links in the emails that confirm an address or reset a password, and how long each token works. Each link is a
/// URL of the client app with <c>{token}</c> where the token goes, such as
/// <c>https://app.example.com/reset-password?token={token}</c>: the app reads it and sends it to the API.
/// </summary>
[Options(nameof(AccountEmailSettings))]
public sealed class AccountEmailSettings
{
    public string ConfirmEmailLink { get; init; } = "";

    public string ResetPasswordLink { get; init; } = "";

    public TimeSpan EmailConfirmationLifetime { get; init; } = TimeSpan.FromHours(24);

    public TimeSpan PasswordResetLifetime { get; init; } = TimeSpan.FromMinutes(30);
}
