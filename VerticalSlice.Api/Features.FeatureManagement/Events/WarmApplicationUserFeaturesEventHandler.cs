using VerticalSlice.Api.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Queries;

namespace VerticalSlice.Api.Events;

public sealed class WarmApplicationUserFeaturesEventHandler(
        IRequestPipeline<GetUserFeaturesQuery, ApiResponse<IDictionary<string, IEnumerable<FeatureGetDto>>>> userFeatures
    ) : INotificationHandler<WarmApplicationUserFeaturesEvent>
{
    public async Task Handle(WarmApplicationUserFeaturesEvent notification, CancellationToken cancellationToken)
    {
        await userFeatures.Send(new GetUserFeaturesQuery(notification.User.Id), cancellationToken);
    }
}
