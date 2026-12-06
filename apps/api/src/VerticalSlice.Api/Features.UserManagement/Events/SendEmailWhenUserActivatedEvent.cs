using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Events;

public sealed class SendEmailWhenUserActivatedEvent(
        IApplicationDbContext dbContext,
        IEmailService emailService,
        ILogger<SendEmailWhenUserActivatedEvent> logger
    ) : INotificationHandler<UserActivatedEvent>
{
    public async Task Handle(UserActivatedEvent notification, CancellationToken cancellationToken)
    {
        (ApplicationUser user, UserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == notification.User.Id,
                onMissing: () => new UserErrors.NotFound(notification.User.Id),
                cancellationToken: cancellationToken);

        // Deleted before this ran: nobody to tell.
        if (error is UserErrors.NotFound)
        {
            logger.LogWarning("Activation email not sent: user {UserId} no longer exists ({ErrorCode})", error.Id, error.Code);
            return;
        }

        SendEmailErrors? sendError = await emailService.SendAsync(
            toEmail: user.Email,
            subject: "Your account has been activated",
            htmlMessage: "Your account has been activated.");

        if (sendError != null)
        {
            logger.LogEmailNotSent(sendError, purpose: "Activation email", userId: user.Id);
            return;
        }

        logger.LogInformation("User {UserId} has been activated", user.Id);
    }
}
