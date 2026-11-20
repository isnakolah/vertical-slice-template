using System.Security.Claims;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api;

public sealed class CurrentUserService(
        IHttpContextAccessor httpContextAccessor
    ) : ICurrentUserService
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public string Name =>
        User?.FindFirst(ClaimTypes.Name)?.Value
        ?? string.Empty;

    public ApplicationUserId UserId =>
        User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
        ?? null!;

    public string Email =>
        User?.FindFirst(ClaimTypes.Email)?.Value
        ?? string.Empty;

    public OrganizationId OrganizationId =>
        User?.FindFirst("organizationId")?.Value
        ?? null!;

    public IEnumerable<RoleId> RolesIDs =>
        User?
            .FindAll(ClaimTypes.Role)
            .Select(claim => (RoleId) claim.Value)
        ?? [];

    public bool IsOAuthBased => OAuthProvider.HasValue;

    public OAuthProvider? OAuthProvider => Enum.TryParse(
        User?.FindFirst("authProvider")?.Value,
        out OAuthProvider provider
    ) ? provider : null;
}
