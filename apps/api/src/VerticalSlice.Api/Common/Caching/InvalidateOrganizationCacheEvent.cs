using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api;

/// <summary>Invalidates everything cached for an organization's members. Publish it after the save.</summary>
/// <param name="OrganizationId">The organization that changed.</param>
public sealed record InvalidateOrganizationCacheEvent(
        OrganizationId OrganizationId
    ) : INotification;