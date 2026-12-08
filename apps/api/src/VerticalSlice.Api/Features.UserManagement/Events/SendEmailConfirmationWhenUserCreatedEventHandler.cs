using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Events;

/// <summary>Emails a new user a link that confirms their address, unless a provider already vouched for it.</summary>
public sealed class SendEmailConfirmationWhenUserCreatedEventHandler(
        ILogger<SendEmailConfirmationWhenUserCreatedEventHandler> logger,
        IApplicationDbContext dbContext,
        IAccountEmailSender sender
    ) : INotificationHandler<UserCreatedEvent>
{
    public async Task Handle(UserCreatedEvent notification, CancellationToken cancellationToken)
    {
        (ApplicationUser user, UserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == notification.User.Id,
                onMissing: () => new UserErrors.NotFound(notification.User.Id),
                cancellationToken: cancellationToken);

        // Deleted before this ran: nobody to confirm.
        if (error is UserErrors.NotFound)
        {
            logger.LogWarning("Email confirmation not sent: user {UserId} no longer exists ({ErrorCode})", error.Id, error.Code);
            return;
        }

        if (user.IsEmailVerified)
            return;

        await sender.SendEmailConfirmationAsync(user, cancellationToken);
    }
}
