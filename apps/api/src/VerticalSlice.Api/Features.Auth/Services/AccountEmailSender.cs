using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Events;

namespace VerticalSlice.Api;

/// <summary>Sends the account emails that carry a token.</summary>
/// <remarks>For event handlers, which have no client to answer: a token not saved or an email not sent is only logged.</remarks>
public interface IAccountEmailSender
{
    /// <summary>Sends a link to confirm the user's email address.</summary>
    /// <param name="user">The user to send it to.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task SendEmailConfirmationAsync(ApplicationUser user, CancellationToken cancellationToken);

    /// <summary>Sends a link to reset the user's password.</summary>
    /// <param name="user">The user to send it to.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task SendPasswordResetAsync(ApplicationUser user, CancellationToken cancellationToken);
}

/// <inheritdoc/>
public sealed class AccountEmailSender(
        IEmailTokenService emailTokenService,
        IApplicationDbContext dbContext,
        IEmailService emailService,
        IOptions<AccountEmailSettings> settings,
        ILogger<AccountEmailSender> logger
    ) : IAccountEmailSender
{
    /// <inheritdoc />
    public Task SendEmailConfirmationAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        SendAsync(
            user: user,
            purpose: EmailTokenPurpose.EmailConfirmation,
            subject: "Confirm your email",
            linkTemplate: settings.Value.ConfirmEmailLink,
            body: link => $"<p>Confirm that this is your email address:</p><p>{link}</p><p>The link works once, for {Describe(settings.Value.EmailConfirmationLifetime)}.</p>",
            cancellationToken: cancellationToken);

    /// <inheritdoc />
    public Task SendPasswordResetAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        SendAsync(
            user: user,
            purpose: EmailTokenPurpose.PasswordReset,
            subject: "Reset your password",
            linkTemplate: settings.Value.ResetPasswordLink,
            body: link => $"<p>Someone asked to reset the password for this email address. If it was you:</p><p>{link}</p><p>The link works once, for {Describe(settings.Value.PasswordResetLifetime)}. If it wasn't you, ignore this email: your password hasn't changed.</p>",
            cancellationToken: cancellationToken);

    private async Task SendAsync(
        ApplicationUser user,
        EmailTokenPurpose purpose,
        string subject,
        string linkTemplate,
        Func<string, string> body,
        CancellationToken cancellationToken)
    {
        IssuedEmailToken token = await emailTokenService.IssueAsync(user, purpose, cancellationToken);

        // Saved before it's sent: a link to a token that was never stored would only fail when used.
        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
        {
            logger.LogError("{Purpose} for user {UserId} wasn't sent: its token wasn't saved", subject, user.Id);
            return;
        }

        SendEmailErrors? sendError = await emailService.SendAsync(
            toEmail: user.Email,
            subject: subject,
            htmlMessage: body(LinkFor(linkTemplate, token.Token)));

        if (sendError != null)
        {
            logger.LogEmailNotSent(sendError, purpose: subject, userId: user.Id);
            return;
        }

        logger.LogInformation("{Purpose} for user {UserId} has been sent", subject, user.Id);
    }

    // Without a configured link the token itself is sent, for a client to have the user paste it.
    private static string LinkFor(string template, string token) =>
        string.IsNullOrWhiteSpace(template)
            ? $"Your code: <code>{token}</code>"
            : $"<a href=\"{template.Replace("{token}", Uri.EscapeDataString(token), StringComparison.Ordinal)}\">Continue</a>";

    private static string Describe(TimeSpan lifetime) =>
        lifetime.TotalHours >= 1 ? $"{lifetime.TotalHours:0} hours" : $"{lifetime.TotalMinutes:0} minutes";
}
