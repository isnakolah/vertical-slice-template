namespace VerticalSlice.Api.Features.UserManagement.Entities;

// What a user promises, whatever is done to them. Checked by property-based tests (EntityPromisesTests) and after every
// request about one (RequestPromisesTests); listed in its promise snapshot.
public sealed partial class ApplicationUser : IHasPromises<ApplicationUser>
{
    public static void Promises(Promises<ApplicationUser> promises)
    {
        promises.Always("its normalized email is its email, trimmed and in lower case", user => user.NormalizedEmail == NormalizeEmail(user.Email));

        promises.When("a user registers", (string name, string email, string phoneNumber) =>
        {
            ApplicationUser user = Create(name, name, email, phoneNumber, passwordHash: "hash");

            Promise("a new user is inactive until they're activated", !user.IsActive);
            Promise("a new user's email isn't verified yet", !user.IsEmailVerified);
            Promise("a new user isn't a system admin", !user.IsSystemAdmin);
        });

        promises.When("a user signs in with a provider for the first time", (string name, string email) =>
        {
            ApplicationUser user = CreateFromProvider(name, name, email, providerName: "Google");

            Promise("a provider's user is active, with the email the provider verified", user.IsActive && user.IsEmailVerified);
            Promise("a new user isn't a system admin", !user.IsSystemAdmin);
        });

        promises.When("a user's details are changed", (ApplicationUser user, string firstName, string email, string phoneNumber) =>
        {
            ApplicationUser before = Snapshot(user);
            user.Update(firstName: firstName, email: email, phoneNumber: phoneNumber);

            Promise("a detail left blank stays as it was",
                user.LastName == before.LastName
                && (!string.IsNullOrWhiteSpace(firstName) || user.FirstName == before.FirstName)
                && (!string.IsNullOrWhiteSpace(email) || user.Email == before.Email)
                && (!string.IsNullOrWhiteSpace(phoneNumber) || user.PhoneNumber == before.PhoneNumber));
            Promise("changing details changes neither whether they're active nor whether they're a system admin",
                user.IsActive == before.IsActive && user.IsSystemAdmin == before.IsSystemAdmin);
        });

        promises.When("a user is activated", (ApplicationUser user) =>
        {
            user.Activate();

            Promise("an activated user is active", user.IsActive);
        });
    }
}
