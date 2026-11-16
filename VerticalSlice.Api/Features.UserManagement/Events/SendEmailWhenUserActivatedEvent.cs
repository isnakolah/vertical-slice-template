using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Events;

public sealed class SendEmailWhenUserActivatedEvent(
        IApplicationDbContext dbContext,
        IEmailService emailService,
        ILogger<SendEmailWhenUserActivatedEvent> logger
    ) : INotificationHandler<UserActivatedEvent>
{
    public async Task Handle(UserActivatedEvent notification, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.ID == notification.User.ID, cancellationToken);

        await emailService.SendAsync(user.Email, "Your account has been activated", "Your account has been activated.");

        logger.LogInformation("User {UserId} has been activated", notification.User.ID);
    }
}