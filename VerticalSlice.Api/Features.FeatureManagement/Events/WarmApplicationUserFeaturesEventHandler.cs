using VerticalSlice.Api.Features.FeatureManagement.Queries;

using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
namespace VerticalSlice.Api.Events;

public sealed class WarmApplicationUserFeaturesEventHandler(
        IRequestPipeline<GetUserFeaturesQuery, ApiResponse<IDictionary<string, IEnumerable<FeatureViewModel>>>> userFeatures
    ) : INotificationHandler<WarmApplicationUserFeaturesEvent>
{
    public async Task Handle(WarmApplicationUserFeaturesEvent notification, CancellationToken cancellationToken)
    {
        await userFeatures.SendAsync(new GetUserFeaturesQuery(notification.User.Id), cancellationToken);
    }
}
