using System.Security.Claims;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>
/// The signed-in user, read from <see cref="HttpContext.User"/>. Registered per scope: in a request, the filters, the
/// tenant query filter (once per query), access checks and <c>SaveChangesAsync</c> all share one instance.
/// </summary>
/// <remarks>
/// <see cref="UserId"/> and <see cref="OrganizationId"/> are parsed from their claims once, on first read, and kept
/// with the principal they came from. A read under a different principal parses again: authentication replaces
/// <see cref="HttpContext.User"/> partway through a request, and a background scope sees the request's user only until
/// the request ends, then nobody. Either way a read answers for the principal there at that moment, as it would
/// without the cache.
/// </remarks>
/// <param name="httpContextAccessor">Where the request's user is read. Outside a request there's none, and nobody is signed in.</param>
public sealed class CurrentUserService(
        IHttpContextAccessor httpContextAccessor
    ) : ICurrentUserService
{
    private ParsedClaim<ApplicationUserId>? _userId;
    private ParsedClaim<OrganizationId>? _organizationId;

    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    /// <inheritdoc/>
    public string Name =>
        User?.FindFirst(ClaimTypes.Name)?.Value
        ?? string.Empty;

    /// <inheritdoc/>
    public ApplicationUserId UserId =>
        Parse(ref _userId, ClaimTypes.NameIdentifier, static value => value);

    /// <inheritdoc/>
    public string Email =>
        User?.FindFirst(ClaimTypes.Email)?.Value
        ?? string.Empty;

    /// <inheritdoc/>
    public OrganizationId OrganizationId =>
        Parse(ref _organizationId, "organizationId", static value => value);

    /// <inheritdoc/>
    public IEnumerable<RoleId> RolesIDs =>
        User?
            .FindAll(ClaimTypes.Role)
            .Select(claim => (RoleId) claim.Value)
        ?? [];

    // The cache is one immutable object, swapped whole, so parallel readers in a background scope never see a value
    // paired with the wrong principal; at worst two of them both parse.
    private TId Parse<TId>(ref ParsedClaim<TId>? cache, string claimType, Func<string, TId> parse) where TId : struct
    {
        ClaimsPrincipal? user = User;

        if (user is null)
            return default;

        ParsedClaim<TId>? cached = cache;

        if (ReferenceEquals(cached?.Principal, user))
            return cached.Value;

        // A missing claim parses as an empty string does: no ID.
        TId value = parse(user.FindFirst(claimType)?.Value ?? string.Empty);
        cache = new ParsedClaim<TId>(user, value);

        return value;
    }

    private sealed record ParsedClaim<TId>(ClaimsPrincipal Principal, TId Value);
}
