using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

public static class OrganizationMembership
{
    /// <summary>The organizations a user can act in, read from the database so that a change applies before their token expires.</summary>
    public static IQueryable<OrganizationID> OrganizationsOf(this IApplicationDbContext dbContext, ApplicationUserID userId)
    {
        return dbContext
            .GetQueryable<OrganizationUser>()
            .Where(member =>
                member.UserID == userId
                && member.Status == OrganizationUserStatus.Active
                && !member.IsDeleted)
            .Select(member => member.OrganizationID);
    }
}
