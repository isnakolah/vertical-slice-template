using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>Provides the signed-in user's details from their access token.</summary>
/// <remarks>
/// The details are as they were when the token was issued. To check what the user may see or do, use
/// <see cref="ICurrentUserAccess"/>, which asks the database.
/// </remarks>
public interface ICurrentUserService
{
    /// <summary>Gets the user's name, or an empty string if nobody is signed in.</summary>
    public string Name { get; }

    /// <summary>Gets the user's ID, or an ID with no value if nobody is signed in.</summary>
    public ApplicationUserId UserId { get; }

    /// <summary>Gets the user's email address, or an empty string if nobody is signed in.</summary>
    public string Email { get; }

    /// <summary>Gets the organization the user is acting for, or an ID with no value if there's none.</summary>
    /// <remarks>If the user is a member of several, one is picked when they sign in.</remarks>
    public OrganizationId OrganizationId { get; }

    /// <summary>Gets the IDs of the user's roles.</summary>
    public IEnumerable<RoleId> RolesIDs { get; }
}
