using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

using PermissionTypesOutcome = Outcome<
    Page<PermissionType>,
    ServerErrors.Unexpected>;

[Authorize]
[Query(
    route: Routes.Permissions.Types,
    summary: "Get all permission types",
    description: "Returns every permission type name, as { data }. The list isn't paged."
)]
public sealed record PermissionTypesQuery;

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
