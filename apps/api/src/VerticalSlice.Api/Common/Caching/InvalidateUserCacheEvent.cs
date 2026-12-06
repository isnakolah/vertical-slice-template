using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

public sealed record InvalidateUserCacheEvent(
        ApplicationUserId UserId
    ) : INotification;