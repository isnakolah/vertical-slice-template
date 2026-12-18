namespace VerticalSlice.Api.Features.UserManagement.Entities;

// What a permission promises. Checked by property-based tests (EntityPromisesTests) and after every request about one
// (RequestPromisesTests); listed in its promise snapshot.
public sealed partial class Permission : IHasPromises<Permission>
{
    public static void Promises(Promises<Permission> promises)
    {
        promises.When("a permission is created", (string name, string description) =>
        {
            Permission permission = Create(name, description);

            Promise("a new permission is active", permission.IsActive);
        });

        promises.When("a permission's description is changed", (Permission permission, string description) =>
        {
            Permission before = Snapshot(permission);
            permission.UpdateDescription(description);

            Promise("its new description has no space around it", permission.Description == description.Trim());
            Promise("changing its description changes neither its name nor whether it's active",
                permission.Name == before.Name && permission.IsActive == before.IsActive);
        });

        promises.When("a permission is switched on or off", (Permission permission, bool active) =>
        {
            if (active)
                permission.Activate();
            else
                permission.Deactivate();

            Promise("a permission is active exactly when it was last activated", permission.IsActive == active);
        });
    }
}
