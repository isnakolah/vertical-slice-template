using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Queries;

using PermissionGetByIdOutcome = Outcome<
    PermissionViewModel,
    AuthErrors.PermissionNotFound>;

/// <summary>Get a permission by ID</summary>
/// <remarks>Returns a permission, with its version in ETag. Send that ETag in If-Match when you update it.</remarks>
[Authorize]
[Query(Routes.Permissions.Item)]
public sealed record PermissionGetByIdQuery(
        [FromRoute] PermissionId Id
    ) : IHasRequestPromises<PermissionGetByIdQuery>
{
    public static void Promises(RequestPromises<PermissionGetByIdQuery> it) => it
        .IsAbout<Permission>().SeenBy(Audience.SignedIn).OthersGet<AuthErrors.PermissionNotFound>()
        .IsSentBy(Audience.SignedIn)
        .Reads();
}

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
