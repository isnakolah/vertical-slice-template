using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Events;

public sealed record SetupOrganizationAdminFeatureOverridesEvent(
        Organization Organization,
        ApplicationUser User
    ) : INotification;