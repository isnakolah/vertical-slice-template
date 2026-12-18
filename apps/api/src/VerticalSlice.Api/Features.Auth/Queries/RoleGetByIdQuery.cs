using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Queries;

using RoleGetByIdOutcome = Outcome<
    RoleViewModel,
    AuthErrors.NoSuchRole>;

/// <summary>Get a role by ID</summary>
/// <remarks>
/// Returns a role of an organization you belong to, with its version in ETag; a system admin can read any. Another
/// organization's role is a <see cref="AuthErrors.NoSuchRole">404</see>.
/// </remarks>
[Authorize]
[Query(Routes.Roles.Item)]
public sealed record RoleGetByIdQuery(
        [FromRoute] RoleId Id
    ) : IHasRequestPromises<RoleGetByIdQuery>
{
    public static void Promises(RequestPromises<RoleGetByIdQuery> it) => it
        .IsAbout<Role>().SeenBy(Audience.ItsMembers | Audience.SystemAdmins).OthersGet<AuthErrors.NoSuchRole>()
        .IsSentBy(Audience.ItsMembers | Audience.SystemAdmins)
        .Reads();
}

public sealed class RoleGetByIdQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access
    ) : IRequestHandler<RoleGetByIdQuery, RoleGetByIdOutcome>
{
    public async Task<RoleGetByIdOutcome> HandleAsync(RoleGetByIdQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Organization> organizations = await access.VisibleOrganizationsAsync(cancellationToken);

        return await dbContext
            .GetQueryable<Role>()
            .Where(role => role.Id == request.Id && organizations.Any(organization => organization.Id == role.OrganizationId))
            .ProjectToRoleViewModel()
            .FirstOrErrorAsync(_ => true, () => new AuthErrors.NoSuchRole(request.Id), cancellationToken);
    }
}
