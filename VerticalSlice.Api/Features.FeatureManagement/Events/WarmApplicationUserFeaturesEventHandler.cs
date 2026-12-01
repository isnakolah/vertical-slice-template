using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Features.FeatureManagement;
using VerticalSlice.Api.Features.FeatureManagement.Queries;

using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
namespace VerticalSlice.Api.Events;

/// <summary>Reads a user's features when they sign in, so the cache has them before they're asked for.</summary>
public sealed class WarmApplicationUserFeaturesEventHandler(
        ILogger<WarmApplicationUserFeaturesEventHandler> logger,
        IRequestPipeline<GetUserFeaturesQuery, GetUserFeaturesQueryOutcome> userFeatures
    ) : INotificationHandler<WarmApplicationUserFeaturesEvent>
{
    public async Task Handle(WarmApplicationUserFeaturesEvent notification, CancellationToken cancellationToken)
    {
        (IDictionary<string, IEnumerable<FeatureViewModel>> _, UserErrors.NotFound? error) = await userFeatures
            .SendAsync(new GetUserFeaturesQuery(notification.User.Id), cancellationToken);

        // Deleted between signing in and this running: there's nothing to warm, and nothing a later request can use.
        if (error is UserErrors.NotFound)
        {
            logger.LogWarning("Features of user {UserId} weren't warmed: {ErrorCode}", error.Id.ToString(), error.Code);

            return;
        }
    }
}
