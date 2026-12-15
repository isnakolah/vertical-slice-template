using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>
/// How someone becomes a system admin. No endpoint does it, so no request can: it takes access to the server and its
/// database. Run by an operator, for someone who has already registered:
/// <code>
/// dotnet VerticalSlice.Api.dll grant-system-admin  person@example.com
/// dotnet VerticalSlice.Api.dll revoke-system-admin person@example.com
/// </code>
/// </summary>
/// <remarks>
/// There's deliberately no setting that names an admin by email: whoever registered that address first would get it, and
/// registration doesn't prove the address is theirs.
/// </remarks>
public static class SystemAdminCommand
{
    private const string Grant = "grant-system-admin";
    private const string Revoke = "revoke-system-admin";
    private const string EmailKey = "DevDatabase:SystemAdmin:Email";
    private const string PasswordKey = "DevDatabase:SystemAdmin:Password";

    /// <summary>Determines whether the process was started to run this command.</summary>
    /// <param name="args">The process's arguments.</param>
    public static bool IsRequested(string[] args) => args is [Grant or Revoke, ..];

    /// <summary>Runs the command and writes the result to the console.</summary>
    /// <param name="args">The command, then the email of a registered user.</param>
    /// <param name="services">The app's services.</param>
    /// <returns>The exit code: 0 for success, 1 if the user isn't registered or couldn't be saved, 2 for wrong arguments.</returns>
    public static async Task<int> RunAsync(string[] args, IServiceProvider services)
    {
        if (args is not [string command, string email] || string.IsNullOrWhiteSpace(email))
        {
            Console.Error.WriteLine($"Usage: {args[0]} <email of a registered user>");
            return 2;
        }

        using IServiceScope scope = services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        string normalizedEmail = ApplicationUser.NormalizeEmail(email);

        (ApplicationUser user, AuthErrors.AccountNotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: existing => existing.NormalizedEmail == normalizedEmail,
                onMissing: () => new AuthErrors.AccountNotFound(email),
                cancellationToken: CancellationToken.None);

        if (error is AuthErrors.AccountNotFound)
        {
            Console.Error.WriteLine($"No user is registered with {email}. They need to register first.");
            return 1;
        }

        if (command == Grant)
            user.GrantSystemAdmin();
        else
            user.RevokeSystemAdmin();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(CancellationToken.None);

        if (saveError != null)
        {
            Error failure = saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

            Console.Error.WriteLine($"{email} wasn't changed ({failure.Code}): {failure.Detail}");
            return 1;
        }

        Console.WriteLine(command == Grant
            ? $"{email} is now a system admin."
            : $"{email} is no longer a system admin.");

        return 0;
    }

    /// <summary>
    /// Registers a system admin with the configured email and password, for local runs and API checks against the
    /// in-memory database. Does nothing unless both are set.
    /// </summary>
    /// <param name="configuration">The configuration to read <c>DevDatabase:SystemAdmin</c> from.</param>
    /// <param name="services">The app's services.</param>
    public static async Task SeedForInMemoryDatabaseAsync(IConfiguration configuration, IServiceProvider services)
    {
        if (configuration[EmailKey] is not { Length: > 0 } email || configuration[PasswordKey] is not { Length: > 0 } password)
            return;

        using IServiceScope scope = services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        IPasswordHasherService passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasherService>();

        ApplicationUser admin = ApplicationUser.Create(
            firstName: "System",
            lastName: "Admin",
            email: email,
            phoneNumber: "+15550100000",
            passwordHash: passwordHasher.HashPassword(password));

        admin.Activate();
        admin.GrantSystemAdmin();

        Organization organization = Organization.Create(name: "System", slug: "system", contactEmail: email);
        organization.AddAdminUser(user: admin, organizationEmail: email, organizationPhone: admin.PhoneNumber);

        dbContext.Add(organization);

        // Startup, not a request, on a database that was empty a moment ago: there's nothing to answer but to stop.
        if (await dbContext.SaveChangesOrErrorAsync(CancellationToken.None) is not null)
            throw new InvalidOperationException("The in-memory database's system admin couldn't be saved.");

        Console.WriteLine($"[startup] Seeded {email} as a system admin of the in-memory database");
    }
}
