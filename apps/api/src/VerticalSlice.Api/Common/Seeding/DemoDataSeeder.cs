using System.Diagnostics;
using System.Text;
using Bogus;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>
/// Makes the rows <see cref="SeedCommand"/> adds, from a fixed random seed, and saves them a few thousand at a time.
/// </summary>
/// <remarks>
/// Each save goes through its own <see cref="ApplicationDbContext"/>, which keeps the audit fields, versions and soft
/// deletes as every save does, with two differences: its clock is set back, so rows are created over the last three
/// years and not all in this second, and the events the rows raise go nowhere, so no activation emails are sent.
/// Organizations get members in a long tail: the first has thousands, the last a handful. Todos follow the members.
/// </remarks>
internal sealed class DemoDataSeeder(IServiceProvider services, SeedSize size, string[] taskTitles)
{
    public const string OwnerEmail = "seed.owner@example.com";
    public const string MemberEmail = "seed.member@example.com";

    private const string TaskTitlesResource = "VerticalSlice.Api.Seeding.TaskTitles";
    private const int RandomSeed = 4_821;
    private const int UsersPerSave = 2_000;

    // A save stamps one time on all it adds, so todos are saved in about this many steps, to spread them over the years.
    private const int TodoSaves = 200;

    // Each role, what it's for, and the permissions it has.
    private static readonly (string Name, string Description, string[] Permissions)[] Roles =
    [
        ("Owner", "Runs the organization: its settings, its people and all of its work.",
            ["todos.read", "todos.write", "todos.delete", "members.read", "members.manage", "roles.manage", "organization.manage", "reports.view"]),
        ("Manager", "Plans the work and looks after the team.",
            ["todos.read", "todos.write", "todos.delete", "members.read", "members.manage", "reports.view"]),
        ("Member", "Does the work: reads and writes todos.",
            ["todos.read", "todos.write", "members.read"]),
        ("Viewer", "Follows the work without changing it.",
            ["todos.read", "members.read"]),
    ];

    private static readonly Dictionary<string, string> PermissionDescriptions = new Dictionary<string, string>
    {
        ["todos.read"] = "Read the organization's todos.",
        ["todos.write"] = "Add todos, edit them and complete them.",
        ["todos.delete"] = "Delete todos.",
        ["members.read"] = "See who's in the organization.",
        ["members.manage"] = "Add members and change what they can do.",
        ["roles.manage"] = "Create roles and choose their permissions.",
        ["organization.manage"] = "Change the organization's details.",
        ["reports.view"] = "See reports on the organization's work.",
    };

    private readonly SeedClock clock = new SeedClock();

    // What WeightedRandom picks from, with how often.
    private static readonly OrganizationStatus[] OrganizationStatuses = [OrganizationStatus.Active, OrganizationStatus.Inactive, OrganizationStatus.Suspended];
    private static readonly float[] OrganizationStatusWeights = [0.92f, 0.05f, 0.03f];
    private static readonly OrganizationUserStatus[] MemberStatuses = [OrganizationUserStatus.Active, OrganizationUserStatus.Pending, OrganizationUserStatus.Inactive, OrganizationUserStatus.Suspended];
    private static readonly float[] MemberStatusWeights = [0.88f, 0.07f, 0.04f, 0.01f];
    private static readonly string[] MemberRoles = ["Manager", "Member", "Viewer"];
    private static readonly float[] MemberRoleWeights = [0.1f, 0.7f, 0.2f];

    private readonly NoEvents noEvents = new NoEvents();
    private readonly Faker faker = new Faker("en") { Random = new Randomizer(RandomSeed) };
    private readonly List<OrganizationId> organizationIds = [];
    private int membershipNumber;

    /// <summary>Reads the to-do titles built into the app, each starting with a capital; none when they're missing.</summary>
    public static string[] ReadTaskTitles()
    {
        using Stream? stream = typeof(DemoDataSeeder).Assembly.GetManifestResourceStream(TaskTitlesResource);

        if (stream is null)
            return [];

        using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
        List<string> titles = [];

        while (reader.ReadLine() is string line)
        {
            if (line.Length > 0)
                titles.Add(char.ToUpperInvariant(line[0]) + line[1..]);
        }

        return [.. titles];
    }

    /// <summary>Whether this database was seeded before: its first account, deleted or not, is there.</summary>
    public async Task<bool> IsSeededAsync()
    {
        await using ApplicationDbContext dbContext = NewContext();
        string owner = ApplicationUser.NormalizeEmail(OwnerEmail);

        return await dbContext
            .GetQueryable<ApplicationUser>()
            .IgnoreQueryFilters()
            .AnyAsync(user => user.NormalizedEmail == owner);
    }

    /// <summary>Adds the permissions, then the organizations with their roles and members, then the todos.</summary>
    /// <param name="password">The password every seeded account signs in with.</param>
    public async Task<SaveErrors?> SeedAsync(string password)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        DateTime now = services.GetRequiredService<IDateTimeService>().UtcNow;
        DateTime start = now.AddYears(-3);

        // Hashed once: at the hasher's cost, hashing each account's would take hours.
        string passwordHash = services.GetRequiredService<IPasswordHasherService>().HashPassword(password);

        clock.UtcNow = start;
        SaveErrors? permissionsError = await AddMissingPermissionsAsync();

        if (permissionsError != null)
            return permissionsError;

        int[] memberCounts = MemberCounts();
        SaveErrors? organizationsError = await AddOrganizationsAsync(memberCounts, passwordHash, from: start, to: now.AddYears(-2));

        if (organizationsError != null)
            return organizationsError;

        Console.WriteLine($"[seed] Added {organizationIds.Count:N0} organizations and {memberCounts.Sum():N0} people in {elapsed.Elapsed:mm\\:ss}");

        SaveErrors? todosError = await AddTodosAsync(memberCounts, from: now.AddYears(-2), to: now);

        if (todosError != null)
            return todosError;

        Console.WriteLine($"[seed] Added {size.Todos:N0} todos; done in {elapsed.Elapsed:mm\\:ss}");

        return null;
    }

    private async Task<SaveErrors?> AddMissingPermissionsAsync()
    {
        await using ApplicationDbContext dbContext = NewContext();
        string[] names = [.. PermissionDescriptions.Keys];

        // Deleted ones too: their names are still taken.
        List<string> existing = await dbContext
            .GetQueryable<Permission>()
            .IgnoreQueryFilters()
            .Where(permission => names.Contains(permission.Name))
            .Select(permission => permission.Name)
            .ToListAsync();

        foreach ((string name, string description) in PermissionDescriptions)
        {
            if (!existing.Contains(name))
                dbContext.Add(Permission.Create(name, description));
        }

        return await dbContext.SaveChangesOrErrorAsync(CancellationToken.None);
    }

    // The first organization is the largest, and each after it smaller: a long tail, as real tenants have.
    private int[] MemberCounts()
    {
        double[] weights = [.. Enumerable.Range(0, size.Organizations).Select(index => 1 / Math.Pow(index + 1, 0.9))];
        double total = weights.Sum();

        return [.. weights.Select(weight => Math.Max(2, (int)Math.Round(size.Users * weight / total)))];
    }

    private async Task<SaveErrors?> AddOrganizationsAsync(int[] memberCounts, string passwordHash, DateTime from, DateTime to)
    {
        int organization = 0;
        int userNumber = 0;

        while (organization < memberCounts.Length)
        {
            clock.UtcNow = Between(from, to, organization, memberCounts.Length);
            await using ApplicationDbContext dbContext = NewContext();

            string[] names = [.. PermissionDescriptions.Keys];
            List<Permission> permissions = await dbContext
                .GetQueryable<Permission>()
                .Where(permission => names.Contains(permission.Name))
                .ToListAsync();

            List<Organization> added = [];
            List<(ApplicationUser User, string Handle)> people = [];

            // Whole organizations to a save, so a member who joins a second organization is already in this one.
            while (organization < memberCounts.Length && (added.Count == 0 || people.Count + memberCounts[organization] <= UsersPerSave))
            {
                Organization newOrganization = NewOrganization(organization);
                Dictionary<string, Role> roles = AddRoles(dbContext, newOrganization, permissions);
                int alreadyHere = people.Count;

                for (int member = 0; member < memberCounts[organization]; member++)
                {
                    (ApplicationUser User, string Handle) person = NewUser(userNumber++, passwordHash);
                    people.Add(person);

                    // Its first member, the owner, is its admin; a few others are too.
                    bool isAdmin = member == 0 || person.Handle != "seed.member" && faker.Random.Bool(0.02f);
                    AddMember(newOrganization, roles, person, isAdmin, isFixed: member < 2);
                }

                // About one in ten members also belongs to another organization: some people of the ones before join it.
                int guests = Math.Min(alreadyHere, memberCounts[organization] / 10);
                HashSet<int> invited = [];

                for (int attempt = 0; invited.Count < guests && attempt < guests * 20; attempt++)
                {
                    int guest = faker.Random.Int(0, alreadyHere - 1);

                    if (people[guest].Handle is not ("seed.owner" or "seed.member") && invited.Add(guest))
                        AddMember(newOrganization, roles, people[guest], isAdmin: false, isFixed: false);
                }

                dbContext.Add(newOrganization);
                added.Add(newOrganization);
                organization++;
            }

            SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(CancellationToken.None);

            if (saveError != null)
                return saveError;

            organizationIds.AddRange(added.Select(saved => saved.Id));
        }

        return null;
    }

    private Organization NewOrganization(int index)
    {
        string name = faker.Company.CompanyName();
        string slug = $"{Slug(name, maxLength: 40)}-{index + 1}";

        OrganizationStatus status = index == 0
            ? OrganizationStatus.Active
            : faker.Random.WeightedRandom(OrganizationStatuses, OrganizationStatusWeights);

        Organization organization = Organization.Create(
            name: name.Length > 100 ? name[..100] : name,
            slug: slug,
            description: faker.Company.CatchPhrase(),
            status: status,
            websiteUrl: $"https://{slug}.example.com",
            contactEmail: $"hello@{slug}.example.com",
            contactPhone: $"+1557{index:D7}");

        if (faker.Random.Bool(0.6f))
        {
            organization.AddAddress(Address.Create(
                type: "Office",
                city: faker.Address.City(),
                state: faker.Address.State(),
                postalCode: faker.Address.ZipCode(),
                country: "United States",
                isPrimary: true,
                street: faker.Address.StreetAddress()));
        }

        return organization;
    }

    private static Dictionary<string, Role> AddRoles(ApplicationDbContext dbContext, Organization organization, List<Permission> permissions)
    {
        Dictionary<string, Role> roles = [];

        foreach ((string name, string description, string[] granted) in Roles)
        {
            Role role = Role.Create(name: name, description: description, organization: organization);

            foreach (Permission permission in permissions.Where(permission => granted.Contains(permission.Name)))
                permission.AddRole(role);

            dbContext.Add(role);
            roles[name] = role;
        }

        return roles;
    }

    private (ApplicationUser User, string Handle) NewUser(int number, string passwordHash)
    {
        string firstName = faker.Name.FirstName();
        string lastName = faker.Name.LastName();

        // The first two are the accounts to sign in with, so their addresses are known.
        string handle = number switch
        {
            0 => "seed.owner",
            1 => "seed.member",
            _ => $"{Letters(firstName)}.{Letters(lastName)}.{number}",
        };

        ApplicationUser user = ApplicationUser.Create(
            firstName: firstName,
            lastName: lastName,
            email: $"{handle}@example.com",
            phoneNumber: $"+1555{number:D7}",
            passwordHash: passwordHash);

        if (number < 2 || faker.Random.Bool(0.95f))
            user.Activate();

        if (number < 2 || faker.Random.Bool(0.9f))
            user.EmailVerified();

        return (user, handle);
    }

    private void AddMember(Organization organization, Dictionary<string, Role> roles, (ApplicationUser User, string Handle) person, bool isAdmin, bool isFixed)
    {
        int number = membershipNumber++;

        OrganizationUser membership = OrganizationUser.Create(
            user: person.User,
            organization: organization,
            organizationEmail: $"{person.Handle}@{organization.Slug}.example.com",
            organizationPhone: $"+1556{number:D7}");

        membership.IsAdmin = isAdmin;
        membership.Status = isAdmin || isFixed
            ? OrganizationUserStatus.Active
            : faker.Random.WeightedRandom(MemberStatuses, MemberStatusWeights);

        string role = isAdmin
            ? "Owner"
            : isFixed
                ? "Member"
                : faker.Random.WeightedRandom(MemberRoles, MemberRoleWeights);

        person.User.Roles.Add(UserRole.Create(role: roles[role], user: person.User));
        organization.OrganizationUsers.Add(membership);
    }

    private async Task<SaveErrors?> AddTodosAsync(int[] memberCounts, DateTime from, DateTime to)
    {
        // Busier organizations write more todos: each one's share follows its members, give or take half.
        double[] cumulative = new double[memberCounts.Length];
        double running = 0;

        for (int index = 0; index < memberCounts.Length; index++)
        {
            running += memberCounts[index] * faker.Random.Double(0.5, 1.5);
            cumulative[index] = running;
        }

        int todosPerSave = Math.Clamp(size.Todos / TodoSaves, 250, 5_000);
        int saves = (size.Todos + todosPerSave - 1) / todosPerSave;

        for (int save = 0; save < saves; save++)
        {
            // Oldest first, so each save's todos are created a little later than the last's, and the last's now.
            clock.UtcNow = Between(from, to, save + 1, saves);
            await using ApplicationDbContext dbContext = NewContext();
            double ageInDays = (to - clock.UtcNow).TotalDays;
            double maxHoursToComplete = Math.Min(ageInDays, 60) * 24;

            // Most old todos are done; the newest mostly aren't yet.
            float completedChance = ageInDays switch
            {
                > 30 => 0.85f,
                > 7 => 0.5f,
                _ => 0.2f,
            };

            for (int count = Math.Min(todosPerSave, size.Todos - save * todosPerSave); count > 0; count--)
            {
                Todo todo = Todo.Create(
                    organizationId: organizationIds[Pick(cumulative)],
                    title: faker.PickRandom(taskTitles),
                    notes: Notes());

                // Done within two months of being written, and never later than now.
                if (maxHoursToComplete >= 1 && faker.Random.Bool(completedChance))
                    todo.Complete(clock.UtcNow.AddHours(faker.Random.Double(0.5, maxHoursToComplete)));

                dbContext.Add(todo);
            }

            SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(CancellationToken.None);

            if (saveError != null)
                return saveError;

            if ((save + 1) % 40 == 0)
                Console.WriteLine($"[seed] {Math.Min(size.Todos, (save + 1) * todosPerSave):N0} of {size.Todos:N0} todos");
        }

        return null;
    }

    private string? Notes()
    {
        if (!faker.Random.Bool(0.25f))
            return null;

        return faker.Random.Int(0, 7) switch
        {
            0 => $"Due {faker.Date.Weekday()}.",
            1 => $"Waiting on {faker.Name.FirstName()}.",
            2 => $"Ask {faker.Name.FirstName()} before starting.",
            3 => $"Came up in {faker.Date.Weekday()}'s planning meeting.",
            4 => $"About {faker.Random.Int(1, 8)} hours of work.",
            5 => $"{faker.Random.Int(1, 4)} of 5 steps done.",
            6 => $"Blocked until {faker.Name.FirstName()} replies.",
            _ => $"Carried over from {faker.Date.Month()}.",
        };
    }

    // The index of a weight picked at random, each in proportion to its size.
    private int Pick(double[] cumulative)
    {
        int index = Array.BinarySearch(cumulative, faker.Random.Double() * cumulative[^1]);

        return Math.Min(index >= 0 ? index : ~index, cumulative.Length - 1);
    }

    private static DateTime Between(DateTime from, DateTime to, int step, int steps) =>
        from + (to - from) * (step / (double)steps);

    private static string Letters(string name) =>
        new string([.. name.ToLowerInvariant().Where(char.IsAsciiLetterLower)]);

    private static string Slug(string name, int maxLength)
    {
        StringBuilder slug = new StringBuilder();

        foreach (char character in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(character))
                slug.Append(character);
            else if (slug.Length > 0 && slug[^1] != '-')
                slug.Append('-');
        }

        string trimmed = slug.ToString(0, Math.Min(slug.Length, maxLength)).Trim('-');

        return trimmed.Length > 0 ? trimmed : "organization";
    }

    private ApplicationDbContext NewContext() =>
        ActivatorUtilities.CreateInstance<ApplicationDbContext>(services, clock, noEvents);

    // The time a save stamps on what it adds: set back by the seeder, step by step.
    private sealed class SeedClock : IDateTimeService
    {
        public DateTime UtcNow { get; set; }
    }

    // Seeded rows raise events as new ones do (a user created, a user activated); nobody should be emailed for them.
    private sealed class NoEvents : IEventPublisher
    {
        public Task Publish(INotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
