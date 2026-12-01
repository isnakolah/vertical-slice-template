using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

using PermissionTypesOutcome = Outcome<
    IEnumerable<string>,
    ServerErrors.Unexpected>;

[Authorize]
[Query(
    route: Routes.Users.PermissionTypes,
    summary: "Get all permission types",
    description: "Retrieves a list of all permission type names defined in the PermissionType enum."
)]
public sealed record PermissionTypesQuery;

// Reading an enum's names can't fail, but an Outcome needs at least one error: ServerErrors.Unexpected is the one
// every endpoint can already answer with, so listing it changes nothing on the wire or in the OpenAPI document.
public sealed class PermissionTypesQueryHandler
    : IRequestHandler<PermissionTypesQuery, PermissionTypesOutcome>
{
    public Task<PermissionTypesOutcome> HandleAsync(PermissionTypesQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult<PermissionTypesOutcome>(Enum.GetNames<PermissionType>().AsEnumerable());
    }
}
