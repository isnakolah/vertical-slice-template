using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Queries;

using RoleGetByIdOutcome = Outcome<
    RoleViewModel,
    AuthErrors.NoSuchRole>;

[Authorize]
[Query(
    route: Routes.Roles.Item,
    summary: "Get a role by ID",
    description: "Returns a role of the current user's organization, with its version in ETag. Another organization's role is a 404."
)]
public sealed record RoleGetByIdQuery(
        [FromRoute] RoleId Id
    );

public sealed class RoleGetByIdQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : IRequestHandler<RoleGetByIdQuery, RoleGetByIdOutcome>
{
    public async Task<RoleGetByIdOutcome> HandleAsync(RoleGetByIdQuery request, CancellationToken cancellationToken)
    {
        return await dbContext
            .GetQueryable<Role>()
            .Where(role => role.Id == request.Id && role.OrganizationId == currentUser.OrganizationId)
            .ProjectToRoleViewModel()
            .FirstOrErrorAsync(_ => true, () => new AuthErrors.NoSuchRole(request.Id), cancellationToken);
    }
}
