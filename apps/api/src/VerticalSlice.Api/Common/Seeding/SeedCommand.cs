using System.Security.Cryptography;

namespace VerticalSlice.Api;

/// <summary>
/// Fills a database with made-up organizations, members, roles and todos, to try the API, and measure it, at a realistic
/// size. Run it against any database:
/// <code>
/// dotnet run --project apps/api/src/VerticalSlice.Api -- seed large
/// </code>
/// </summary>
/// <remarks>
/// Sizes are <c>small</c>, <c>medium</c>, <c>large</c> (the default) and <c>huge</c>; the same size always makes the
/// same people and todos. Every seeded account signs in with <c>DevDatabase:Seed:Password</c>, or with a password the
/// command prints when that isn't set. It refuses to run in Production. With the in-memory database, setting
/// <c>DevDatabase:Seed:Size</c> seeds it at startup instead. Todo titles are real to-do items from Microsoft's MS-LaTTE
/// dataset; see <c>Common/Seeding/Data/README.md</c>.
/// </remarks>
public static class SeedCommand
{
    private const string Command = "seed";
    private const string SizeKey = "DevDatabase:Seed:Size";
    private const string PasswordKey = "DevDatabase:Seed:Password";

    /// <summary>Determines whether the process was started to run this command.</summary>
    /// <param name="args">The process's arguments.</param>
    public static bool IsRequested(string[] args) => args is [Command, ..];

    /// <summary>Seeds the database and writes what it added to the console.</summary>
    /// <param name="args">The command, then optionally the size: <c>small</c>, <c>medium</c>, <c>large</c> or <c>huge</c>.</param>
    /// <param name="configuration">The configuration to read <c>DevDatabase:Seed:Password</c> from.</param>
    /// <param name="environment">The app's environment. The command refuses to run in Production.</param>
    /// <param name="services">The app's services.</param>
    /// <returns>
    /// The exit code: 0 for success, or when the database is already seeded; 1 in Production, or when the database
    /// refuses a save; 2 for wrong arguments.
    /// </returns>
    public static async Task<int> RunAsync(string[] args, IConfiguration configuration, IHostEnvironment environment, IServiceProvider services)
    {
        string sizeName = args is [_, string named] ? named : SeedSize.Large.Name;

        if (args.Length > 2 || !SeedSize.TryFind(sizeName, out SeedSize size))
        {
            Console.Error.WriteLine($"Usage: {Command} [{string.Join('|', SeedSize.All.Select(known => known.Name))}]");

            foreach (SeedSize known in SeedSize.All)
                Console.Error.WriteLine($"  {known}");

            return 2;
        }

        // Thousands of accounts that share one password don't belong in a real database. Development and Staging only.
        if (environment.IsProduction())
        {
            Console.Error.WriteLine("Seeding is refused in Production. Run it with ASPNETCORE_ENVIRONMENT=Development, as `dotnet run` does.");
            return 1;
        }

        return await SeedAsync(size, configuration, services) ? 0 : 1;
    }

    /// <summary>
    /// Seeds the in-memory database at startup when <c>DevDatabase:Seed:Size</c> names a size, such as <c>medium</c>.
    /// Does nothing when it isn't set.
    /// </summary>
    /// <param name="configuration">The configuration to read <c>DevDatabase:Seed</c> from.</param>
    /// <param name="services">The app's services.</param>
    public static async Task SeedForInMemoryDatabaseAsync(IConfiguration configuration, IServiceProvider services)
    {
        if (configuration[SizeKey] is not { Length: > 0 } sizeName)
            return;

        if (!SeedSize.TryFind(sizeName, out SeedSize size))
        {
            Console.Error.WriteLine($"[startup] {SizeKey} is '{sizeName}'. Use one of {string.Join(", ", SeedSize.All.Select(known => known.Name))}. Nothing was seeded.");
            return;
        }

        await SeedAsync(size, configuration, services);
    }

    private static async Task<bool> SeedAsync(SeedSize size, IConfiguration configuration, IServiceProvider services)
    {
        string[] taskTitles = DemoDataSeeder.ReadTaskTitles();

        if (taskTitles.Length == 0)
        {
            Console.Error.WriteLine("[seed] The task titles aren't in the app. Run apps/api/scripts/import-task-titles.sh, then build again.");
            return false;
        }

        string password = configuration[PasswordKey] is { Length: > 0 } configured
            ? configured
            : $"Seed-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}";
        bool passwordConfigured = password == configuration[PasswordKey];

        using IServiceScope scope = services.CreateScope();
        DemoDataSeeder seeder = new DemoDataSeeder(scope.ServiceProvider, size, taskTitles);

        if (await seeder.IsSeededAsync())
        {
            Console.WriteLine($"[seed] Already seeded: {DemoDataSeeder.OwnerEmail} exists. Nothing was added.");
            return true;
        }

        Console.WriteLine($"[seed] Seeding {size}");

        SaveErrors? saveError = await seeder.SeedAsync(password);

        if (saveError != null)
        {
            Error failure = saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

            Console.Error.WriteLine($"[seed] The database refused a save ({failure.Code}): {failure.Detail}. What was saved before it stays.");
            return false;
        }

        Console.WriteLine($"[seed] Sign in as {DemoDataSeeder.OwnerEmail} (admin of the largest organization) or {DemoDataSeeder.MemberEmail} (a member of it).");
        Console.WriteLine(passwordConfigured
            ? $"[seed] Every seeded account's password is the one in {PasswordKey}."
            : $"[seed] Every seeded account's password is {password} (set {PasswordKey} to choose it).");

        return true;
    }
}
