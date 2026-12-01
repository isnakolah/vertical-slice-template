using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Events;

public sealed class SendEmailConfirmationWhenUserCreatedEventHandler(
        ILogger<SendEmailConfirmationWhenUserCreatedEventHandler> logger,
        IApplicationDbContext dbContext,
        IEmailService emailService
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

        SendEmailErrors? sendError = await emailService.SendAsync(
            toEmail: user.Email,
            subject: "Confirm your email",
            htmlMessage: "Email that asks you to confirm your email");

        if (sendError != null)
        {
            logger.LogEmailNotSent(sendError, purpose: "Email confirmation", userId: user.Id);
            return;
        }

        logger.LogInformation("Email confirmation for user {UserId} has been sent", user.Id);
    }
}
