using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Events;

public sealed class SendEmailConfirmationWhenUserCreatedEventHandler(
        ILogger<SendEmailConfirmationWhenUserCreatedEventHandler> logger,
        IApplicationDbContext dbContext,
        IEmailService emailService
    ) : INotificationHandler<UserCreatedEvent>
{
    public async Task Handle(UserCreatedEvent notification, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.Email == notification.User.Email, cancellationToken);

        if (await emailService.SendAsync(
                toEmail: user.Email, 
                subject: "Confirm your email",
                htmlMessage: "Email that asks you to confirm your email"))
        {
            logger.LogInformation("Email confirmation for user '{Email}' has been sent", notification.User.Email);
        }
    }
}
