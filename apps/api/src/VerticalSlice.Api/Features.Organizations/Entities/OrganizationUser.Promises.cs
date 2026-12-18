using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Entities;

// What a membership promises. Checked by property-based tests (EntityPromisesTests); listed in its promise snapshot.
public sealed partial class OrganizationUser : IHasPromises<OrganizationUser>
{
    public static void Promises(Promises<OrganizationUser> promises)
    {
        promises.When("someone is added to an organization", (ApplicationUser user, Organization organization) =>
        {
            OrganizationUser member = Create(user, organization, "member@example.com", "+15550100");

            Promise("a new member is pending, and not an admin", member.Status == OrganizationUserStatus.Pending && !member.IsAdmin);
        });

        promises.When("a membership is activated", (OrganizationUser member) =>
        {
            bool wasAdmin = member.IsAdmin;
            member.Activate();

            Promise("an activated membership is active, and an admin only if it was one", member.Status == OrganizationUserStatus.Active && member.IsAdmin == wasAdmin);
        });
    }
}
