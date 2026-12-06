using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Caching.Events;

public sealed record InvalidateOrganizationCacheEvent(
        OrganizationId OrganizationId
    ) : INotification;