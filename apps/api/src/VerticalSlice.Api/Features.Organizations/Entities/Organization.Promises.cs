using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Entities;

// What an organization promises, whatever is done to it. Checked by property-based tests (EntityPromisesTests) and
// after every request about one (RequestPromisesTests); listed in its promise snapshot.
public sealed partial class Organization : IHasPromises<Organization>
{
    public static void Promises(Promises<Organization> promises)
    {
        promises.Always("its name isn't blank, and has no space around it", organization => organization.Name.Length > 0 && organization.Name == organization.Name.Trim());
        promises.Always("its slug is in lower case, with no space around it", organization => organization.Slug == organization.Slug.Trim().ToLowerInvariant());
        promises.Always("its contact email, if it has one, is in lower case", organization => organization.ContactEmail is null || organization.ContactEmail == organization.ContactEmail.ToLowerInvariant());

        promises.When("an organization is created", (string name, string slug) =>
        {
            Given("the name and slug aren't blank", !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(slug));

            Organization organization = Create(name, slug);

            Promise("a new organization is active unless it's created otherwise", organization.Status == OrganizationStatus.Active);
        });

        promises.When("someone is made an admin", (Organization organization, ApplicationUser user) =>
        {
            organization.AddAdminUser(user, organizationEmail: " admin@example.com ", organizationPhone: " +15550100 ");

            Promise("whoever is made an admin is an active admin of it",
                organization.OrganizationUsers.Any(member => member.User == user && member.IsAdmin && member.Status == OrganizationUserStatus.Active));
        });

        promises.When("an organization's details are changed", (Organization organization, string name, string slug) =>
        {
            Organization before = Snapshot(organization);
            organization.Update(name: name, slug: slug);

            Promise("a detail left blank stays as it was",
                (!string.IsNullOrWhiteSpace(name) || organization.Name == before.Name)
                && (!string.IsNullOrWhiteSpace(slug) || organization.Slug == before.Slug)
                && organization.Status == before.Status);
        });
    }
}
