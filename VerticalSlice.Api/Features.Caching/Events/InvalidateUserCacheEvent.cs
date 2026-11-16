using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Caching.Events;

public sealed record InvalidateUserCacheEvent(
        ApplicationUserID UserID
    ) : INotification;