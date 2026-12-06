using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api;

/// <summary>
/// A row that belongs to one organization. Implementing this is all it takes to scope an entity to its tenant:
/// <see cref="TenantQueryFilter"/> hides rows of organizations the signed-in user isn't an active member of, on
/// every query, so handlers don't filter by organization themselves.
/// </summary>
public interface IOrganizationOwned
{
    OrganizationId OrganizationId { get; }
}
