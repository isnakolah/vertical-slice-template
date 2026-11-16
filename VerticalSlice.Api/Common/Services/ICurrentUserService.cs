using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api;

public interface ICurrentUserService
{
    public string Name { get; }
    public ApplicationUserID UserID { get; }
    public string Email { get; }
    public OrganizationID OrganizationID { get; }
    public IEnumerable<RoleID> RolesIDs { get; }
    public bool IsOAuthBased { get; }
    public OAuthProvider? OAuthProvider { get; }
}
