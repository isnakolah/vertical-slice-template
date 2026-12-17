using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

using PermissionTypesOutcome = Outcome<
    Page<PermissionType>,
    ServerErrors.Unexpected>;

/// <summary>Get all permission types</summary>
/// <remarks>Returns every permission type name, as { <see cref="Page{T}.Data"/> }. The list isn't paged.</remarks>
[Authorize]
[Query(Routes.Permissions.Types)]
public sealed record PermissionTypesQuery : IHasRequestPromises<PermissionTypesQuery>
{
    public static void Promises(RequestPromises<PermissionTypesQuery> promises) => promises
        .Allows(Audience.SignedIn)
        .Answers();
}

// Reading an enum's names can't fail, but an Outcome needs at least one error: ServerErrors.Unexpected is the one
// every endpoint can already answer with, so listing it changes nothing on the wire or in the OpenAPI document.
public sealed class PermissionTypesQueryHandler
    : IRequestHandler<PermissionTypesQuery, PermissionTypesOutcome>
{
    public Task<PermissionTypesOutcome> HandleAsync(PermissionTypesQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult<PermissionTypesOutcome>(Page.Of(Enum.GetValues<PermissionType>()));
    }
}
