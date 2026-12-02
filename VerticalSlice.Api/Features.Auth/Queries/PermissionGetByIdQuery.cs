using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Queries;

using PermissionGetByIdOutcome = Outcome<
    PermissionViewModel,
    AuthErrors.PermissionNotFound>;

[Authorize]
[Query(
    route: Routes.Permissions.Item,
    summary: "Get a permission by ID",
    description: "Returns a permission, with its version in ETag. Send that ETag in If-Match when you update it."
)]
public sealed record PermissionGetByIdQuery(
        [FromRoute] PermissionId Id
    );

public sealed class PermissionGetByIdQueryHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<PermissionGetByIdQuery, PermissionGetByIdOutcome>
{
    public async Task<PermissionGetByIdOutcome> HandleAsync(PermissionGetByIdQuery request, CancellationToken cancellationToken)
    {
        return await dbContext
            .GetQueryable<Permission>()
            .Where(permission => permission.Id == request.Id)
            .ProjectToPermissionViewModel()
            .FirstOrErrorAsync(_ => true, () => new AuthErrors.PermissionNotFound(request.Id), cancellationToken);
    }
}
