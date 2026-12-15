using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>Invalidates everything cached for a user. Publish it after the save.</summary>
/// <param name="UserId">The user whose data changed.</param>
public sealed record InvalidateUserCacheEvent(
        ApplicationUserId UserId
    ) : INotification;