using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>Invalidates cached responses by changing the version in their cache keys.</summary>
/// <remarks>
/// Handlers usually publish <see cref="InvalidateUserCacheEvent"/>, <see cref="InvalidateOrganizationCacheEvent"/> or
/// <see cref="InvalidateSystemWideCacheEvent"/> instead of calling this.
/// </remarks>
public interface ICacheVersionStore
{
    /// <summary>Returns a cache key that changes when the user's, organization's or system's version does.</summary>
    /// <param name="userId">The user the cached response is about.</param>
    /// <param name="organizationId">The organization the cached response is for.</param>
    /// <param name="key">The name of what's cached, such as <c>"features"</c>, unique to the query.</param>
    string GetCurrentVersion(ApplicationUserId userId, OrganizationId organizationId, string key = "");

    /// <summary>Invalidates everything cached for a user.</summary>
    /// <param name="userId">The user.</param>
    void IncrementUserVersion(ApplicationUserId userId);

    /// <summary>Invalidates everything cached for everyone.</summary>
    void IncrementSystemVersion();

    /// <summary>Invalidates everything cached for an organization's members.</summary>
    /// <param name="organizationId">The organization.</param>
    void IncrementOrganizationVersion(OrganizationId organizationId);
}
