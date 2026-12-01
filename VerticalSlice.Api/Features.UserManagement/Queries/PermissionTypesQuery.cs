using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

[Authorize]
[Query(
    route: Routes.Users.PermissionTypes,
    summary: "Get all permission types",
    description: "Retrieves a list of all permission type names defined in the PermissionType enum."
)]
public sealed record PermissionTypesQuery 
    : IHttpRequest<IEnumerable<string>>;
    
public sealed class PermissionTypesQueryHandler 
    : IHttpRequestHandler<PermissionTypesQuery, IEnumerable<string>>
{
    public Task<ApiResponse<IEnumerable<string>>> HandleAsync(PermissionTypesQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult(ApiResult.Ok(Enum.GetNames<PermissionType>().AsEnumerable()));
    }
}
