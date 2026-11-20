using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api;

public interface ICurrentUserService
{
    public string Name { get; }
    public ApplicationUserId UserId { get; }
    public string Email { get; }
    public OrganizationId OrganizationId { get; }
    public IEnumerable<RoleId> RolesIDs { get; }
    public bool IsOAuthBased { get; }
    public OAuthProvider? OAuthProvider { get; }
}
