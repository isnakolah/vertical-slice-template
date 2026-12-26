using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using FeatureEntity = VerticalSlice.Api.Features.FeatureManagement.Entities.Feature;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>Someone in a <see cref="PromiseWorld"/>: who they are and the access token they send, if they can sign in.</summary>
/// <param name="Name">A short name for failures, such as <c>"ada"</c>.</param>
/// <param name="Id">Their user, or <see langword="default"/> for someone not signed in.</param>
/// <param name="Email">Their email address.</param>
/// <param name="IsSystemAdmin"><see langword="true"/> if they're a system admin; otherwise, <see langword="false"/>.</param>
/// <param name="Organization">The organization their access token is for.</param>
/// <param name="Token">Their access token, or <see langword="null"/> for someone not signed in.</param>
internal sealed record WorldPerson(
    string Name, ApplicationUserId Id, string Email, bool IsSystemAdmin, OrganizationId Organization, string? Token)
{
    public override string ToString() => Name;
}

/// <summary>A membership in a <see cref="PromiseWorld"/>.</summary>
internal sealed record WorldMembership(OrganizationId Organization, ApplicationUserId User, bool IsActive, bool IsAdmin);

/// <summary>
/// Three organizations and the people around them, saved fresh for every case so no case sees another's changes:
/// <list type="bullet">
/// <item>Acme: Ada its admin, Bob a member, and Pete, added but not yet activated, so he can't sign in;</item>
/// <item>Globex: Olga its admin;</item>
/// <item>Initech: Sam its admin, who is also a system admin.</item>
/// </list>
/// Each organization has a role, which nobody has yet. Each request is sent by one of Ada, Bob, Olga, Sam, or someone not
/// signed in.
/// </summary>
internal sealed class PromiseWorld
{
    /// <summary>The password everyone in every world has.</summary>
    public const string Password = "World-Password-1";

    private static int _worlds;
    private static int _phones;
    private readonly int _number = Interlocked.Increment(ref _worlds);
    private int _unique;

    private PromiseWorld()
    {
    }

    /// <summary>Gets Acme, Globex and Initech, in that order.</summary>
    public required (OrganizationId Id, string Name)[] Organizations { get; init; }

    /// <summary>Gets Ada, Bob, Pete, Olga and Sam, in that order.</summary>
    public required WorldPerson[] People { get; init; }

    /// <summary>Gets everyone who sends requests: someone not signed in, then Ada, Bob, Olga and Sam.</summary>
    public WorldPerson[] Callers => [Anonymous, People[0], People[1], People[3], People[4]];

    /// <summary>Gets someone not signed in.</summary>
    public static WorldPerson Anonymous { get; } = new("anonymous", default, "", false, default, null);

    /// <summary>Gets every membership.</summary>
    public required WorldMembership[] Memberships { get; init; }

    /// <summary>Gets a feature that's in the world for requests whose route names one but aren't about it.</summary>
    public required FeatureId Feature { get; init; }

    /// <summary>Gets the role of Acme, Globex and Initech, in that order.</summary>
    public required RoleId[] Roles { get; init; }

    /// <summary>Returns text no other world or call has used, for names, emails and slugs.</summary>
    public string Unique() => $"w{_number}x{Interlocked.Increment(ref _unique)}";

    /// <summary>Returns a phone number no other call has used, valid for every rule in the app.</summary>
    public static string UniquePhone() => $"+2547{Interlocked.Increment(ref _phones) % 90_000_000 + 10_000_000}";

    /// <summary>Saves a new world and signs its people in.</summary>
    /// <param name="host">The API under test.</param>
    public static async Task<PromiseWorld> CreateAsync(PromiseHost host)
    {
        int number = Interlocked.Increment(ref _worlds);
        string Tag(string name) => $"{name}-{number}";

        using IServiceScope scope = host.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        ApplicationUser Person(string first, string last, bool active)
        {
            ApplicationUser user = ApplicationUser.Create(first, last, $"{Tag(first.ToLowerInvariant())}@promises.example", UniquePhone(), host.PasswordHash);

            if (active)
                user.Activate();

            return user;
        }

        ApplicationUser ada = Person("Ada", "Admin", active: true);
        ApplicationUser bob = Person("Bob", "Member", active: true);
        ApplicationUser pete = Person("Pete", "Pending", active: false);
        ApplicationUser olga = Person("Olga", "Outsider", active: true);
        ApplicationUser sam = Person("Sam", "System", active: true);
        sam.GrantSystemAdmin();

        Organization acme = Organization.Create("Acme", Tag("acme"));
        Organization globex = Organization.Create("Globex", Tag("globex"));
        Organization initech = Organization.Create("Initech", Tag("initech"));

        acme.AddAdminUser(ada, $"{Tag("ada")}@acme.example", UniquePhone());
        globex.AddAdminUser(olga, $"{Tag("olga")}@globex.example", UniquePhone());
        initech.AddAdminUser(sam, $"{Tag("sam")}@initech.example", UniquePhone());

        OrganizationUser bobInAcme = OrganizationUser.Create(bob, acme, $"{Tag("bob")}@acme.example", UniquePhone());
        bobInAcme.Activate();
        acme.OrganizationUsers.Add(bobInAcme);
        acme.OrganizationUsers.Add(OrganizationUser.Create(pete, acme, $"{Tag("pete")}@acme.example", UniquePhone()));

        FeatureEntity feature = FeatureEntity.Create("Promises", Tag("supporting-feature"));
        Role[] roles = [.. new[] { acme, globex, initech }.Select(organization => Role.Create("Helper", "A role for a promise", organization))];

        db.AddRange([ada, bob, pete, olga, sam]);
        db.AddRange([acme, globex, initech]);
        db.AddRange(roles);
        db.Add(feature);
        await db.SaveChangesAsync();

        ITokenGeneratorService tokens = scope.ServiceProvider.GetRequiredService<ITokenGeneratorService>();

        async Task<WorldPerson> SignedIn(string name, ApplicationUser user, Organization organization)
        {
            (IssuedAccessToken token, AuthErrors.TokenSigningFailed? error) = await tokens.GenerateUserTokenAsync(user, CancellationToken.None);

            if (error is not null)
                throw new InvalidOperationException($"{name}'s access token couldn't be signed: {error.Detail}");

            return new WorldPerson(name, user.Id, user.Email, user.IsSystemAdmin, organization.Id, token.Token);
        }

        return new PromiseWorld
        {
            Organizations = [(acme.Id, "Acme"), (globex.Id, "Globex"), (initech.Id, "Initech")],
            People =
            [
                await SignedIn("ada", ada, acme),
                await SignedIn("bob", bob, acme),
                new WorldPerson("pete", pete.Id, pete.Email, false, acme.Id, null),
                await SignedIn("olga", olga, globex),
                await SignedIn("sam", sam, initech),
            ],
            Memberships =
            [
                new(acme.Id, ada.Id, IsActive: true, IsAdmin: true),
                new(acme.Id, bob.Id, IsActive: true, IsAdmin: false),
                new(acme.Id, pete.Id, IsActive: false, IsAdmin: false),
                new(globex.Id, olga.Id, IsActive: true, IsAdmin: true),
                new(initech.Id, sam.Id, IsActive: true, IsAdmin: true),
            ],
            Feature = feature.Id,
            Roles = [.. roles.Select(role => role.Id)],
        };
    }

    /// <summary>Returns whether someone is in an audience, for an entity that belongs to some organizations.</summary>
    /// <param name="audience">The audience, as a request promise states it.</param>
    /// <param name="caller">Who sends the request.</param>
    /// <param name="organizations">The organizations the entity belongs to; for a user, every one they're a member of.</param>
    /// <param name="user">The user the entity is, if it's a user.</param>
    public bool Includes(Audience audience, WorldPerson caller, IReadOnlyCollection<OrganizationId> organizations, ApplicationUserId? user)
    {
        bool signedIn = caller.Token is not null;

        bool InIt(bool adminOnly) => signedIn && Memberships.Any(membership =>
            membership.User == caller.Id && membership.IsActive && (!adminOnly || membership.IsAdmin)
            && organizations.Contains(membership.Organization));

        return (audience.HasFlag(Audience.Anyone))
               || (audience.HasFlag(Audience.SignedIn) && signedIn)
               || (audience.HasFlag(Audience.SystemAdmins) && signedIn && caller.IsSystemAdmin)
               || (audience.HasFlag(Audience.ItsMembers) && InIt(adminOnly: false))
               || (audience.HasFlag(Audience.ItsAdmins) && InIt(adminOnly: true))
               || (audience.HasFlag(Audience.Itself) && signedIn && user == caller.Id);
    }

    /// <summary>Returns the organizations a user is a member of, in any status.</summary>
    /// <param name="user">The user.</param>
    public OrganizationId[] OrganizationsOf(ApplicationUserId user) =>
        [.. Memberships.Where(membership => membership.User == user).Select(membership => membership.Organization)];

    /// <summary>Returns an organization's name, such as <c>"Acme"</c>.</summary>
    /// <param name="organization">The organization.</param>
    public string NameOf(OrganizationId organization) =>
        Organizations.FirstOrDefault(known => known.Id == organization).Name ?? $"organization #{organization.Value}";
}
