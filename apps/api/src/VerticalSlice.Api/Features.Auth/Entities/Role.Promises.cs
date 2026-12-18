using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Entities;

// What a role promises. Checked by property-based tests (EntityPromisesTests) and after every request about one
// (RequestPromisesTests); listed in its promise snapshot.
public sealed partial class Role : IHasPromises<Role>
{
    public static void Promises(Promises<Role> promises)
    {
        promises.When("a role is created", (string name, Organization organization) =>
        {
            Role role = Create(name, description: name, organization);

            Promise("a new role is active, in the organization it was created for", role.IsActive && role.Organization == organization);
        });

        promises.When("a role is deactivated", (Role role) =>
        {
            role.Deactivate();

            Promise("a deactivated role is inactive", !role.IsActive);
        });

        promises.When("a role is activated", (Role role) =>
        {
            role.Activate();

            Promise("an activated role is active", role.IsActive);
        });
    }
}
