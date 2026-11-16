using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Events;

public sealed record WarmApplicationUserFeaturesEvent(
        ApplicationUser User
    ) : INotification;