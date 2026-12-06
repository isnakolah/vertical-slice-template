using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api;

public sealed record InvalidateOrganizationCacheEvent(
        OrganizationId OrganizationId
    ) : INotification;