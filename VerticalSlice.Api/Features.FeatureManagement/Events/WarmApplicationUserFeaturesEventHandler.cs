using VerticalSlice.Api.Features.FeatureManagement.Queries;

namespace VerticalSlice.Api.Events;

public sealed class WarmApplicationUserFeaturesEventHandler(
        ISender sender
    ) : INotificationHandler<WarmApplicationUserFeaturesEvent>
{
    public async Task Handle(WarmApplicationUserFeaturesEvent notification, CancellationToken cancellationToken)
    {
        await sender.Send(new GetUserFeaturesQuery(notification.User.ID), cancellationToken);
    }
}
