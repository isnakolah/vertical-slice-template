namespace VerticalSlice.Api.Features.UserManagement.Events;

public sealed class SendActivationRequestWhenUserCreatedEventHandler(
        ILogger<SendActivationRequestWhenUserCreatedEventHandler> logger
    ) : INotificationHandler<UserCreatedEvent>
{
    public async Task Handle(UserCreatedEvent notification, CancellationToken cancellationToken)
    {
        logger.LogInformation("Activation request for user with email '{UserEmail}' has been sent", notification.User.Email);
    }
}