using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.Events;

/// <summary>
/// Someone asked for a new confirmation email for this normalized address. Raised for every request, whether an
/// account has the address or not: the work that depends on that happens here, in the background, so the response
/// takes the same time either way.
/// </summary>
public sealed record EmailConfirmationRequestedEvent(string Email) : INotification;

/// <summary>Someone asked to reset the password of this normalized address. Raised for every request, as above.</summary>
public sealed record PasswordResetRequestedEvent(string Email) : INotification;

public sealed class SendEmailConfirmationWhenRequestedEventHandler(
        IApplicationDbContext dbContext,
        IAccountEmailSender sender,
        ILogger<SendEmailConfirmationWhenRequestedEventHandler> logger
    ) : INotificationHandler<EmailConfirmationRequestedEvent>
{
    public async Task Handle(EmailConfirmationRequestedEvent notification, CancellationToken cancellationToken)
    {
        (ApplicationUser user, AuthErrors.AccountNotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: existing => existing.NormalizedEmail == notification.Email,
                onMissing: () => new AuthErrors.AccountNotFound(notification.Email),
                cancellationToken: cancellationToken);

        // Nobody to send it to; the address isn't logged.
        if (error is AuthErrors.AccountNotFound)
        {
            logger.LogInformation("Email confirmation not sent: no account has the address ({ErrorCode})", error.Code);
            return;
        }

        if (user.IsEmailVerified)
            return;

        await sender.SendEmailConfirmationAsync(user, cancellationToken);
    }
}

public sealed class SendPasswordResetWhenRequestedEventHandler(
        IApplicationDbContext dbContext,
        IAccountEmailSender sender,
        ILogger<SendPasswordResetWhenRequestedEventHandler> logger
    ) : INotificationHandler<PasswordResetRequestedEvent>
{
    public async Task Handle(PasswordResetRequestedEvent notification, CancellationToken cancellationToken)
    {
        (ApplicationUser user, AuthErrors.AccountNotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: existing => existing.NormalizedEmail == notification.Email,
                onMissing: () => new AuthErrors.AccountNotFound(notification.Email),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.AccountNotFound)
        {
            logger.LogInformation("Password reset not sent: no account has the address ({ErrorCode})", error.Code);
            return;
        }

        await sender.SendPasswordResetAsync(user, cancellationToken);
    }
}
