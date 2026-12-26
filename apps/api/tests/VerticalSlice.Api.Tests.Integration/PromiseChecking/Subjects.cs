using CsCheck;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>An entity a request is about, described for failures, and how to put it in a world.</summary>
/// <param name="Description">The entity as a short phrase, such as <c>"a completed todo in Globex"</c>.</param>
/// <param name="ArrangeAsync">Saves it in the world, if it isn't one of the world's own, and returns its ID.</param>
internal sealed record SubjectSpec(string Description, Func<PromiseWorld, ApplicationDbContext, Task<object>> ArrangeAsync)
{
    public override string ToString() => Description;
}

/// <summary>Generates the entities requests are about, in every state and relation to the callers that matters.</summary>
internal static class Subjects
{
    private static readonly string[] OrganizationNames = ["Acme", "Globex", "Initech"];
    private static readonly string[] PeopleNames = ["Ada", "Bob", "Pete", "Olga", "Sam"];

    /// <summary>Returns a generator of the entities of a type.</summary>
    /// <param name="entity">The entity type, such as <c>typeof(Todo)</c>.</param>
    public static Gen<SubjectSpec> For(Type entity) =>
        entity == typeof(Todo) ? Todos
        : entity == typeof(ApplicationUser) ? Users
        : entity == typeof(Organization) ? Organizations
        : entity == typeof(Role) ? Roles
        : entity == typeof(Permission) ? Permissions
        : entity == typeof(Feature) ? Features
        : entity == typeof(OrganizationUser) ? Memberships
        : throw new NotSupportedException(
            $"There's no generator of {entity.Name}s for request promises: add one to {nameof(Subjects)}.");

    private static Gen<SubjectSpec> Todos { get; } = Gen.Select(
        Gen.Int[0, 2], Gen.Bool, RequestInputs.Text(1, 20), RequestInputs.OptionalText(30), RequestInputs.OptionalDate,
        (organization, completed, title, notes, dueDate) => new SubjectSpec(
            $"a{(completed ? " completed" : "n open")} todo in {OrganizationNames[organization]}{(dueDate is { } due ? $", due {due:yyyy-MM-dd}" : "")}",
            async (world, db) =>
            {
                Todo todo = Todo.Create(world.Organizations[organization].Id, title, notes);
                todo.SetDueDate(dueDate);

                if (completed)
                    todo.Complete(DateTime.UtcNow.AddMinutes(-5));

                db.Add(todo);
                await db.SaveChangesAsync();

                return todo.Id;
            }));

    // Whether the world's feature already has an override for the subject: none, on or off, and whether it's rolled out
    // to some of them between two dates. A toggle then adds one or changes the one there is, keeping the rollout.
    private static readonly Gen<(bool Enabled, bool RolledOut)?> ExistingOverride = Gen.OneOf(
        Gen.Const<(bool, bool)?>(() => null),
        Gen.Select(Gen.Bool, Gen.Bool, (enabled, rolledOut) => ((bool, bool)?)(enabled, rolledOut)));

    private static string Overridden((bool Enabled, bool RolledOut)? state) => state is not { } existing
        ? ""
        : $", with the feature overridden {(existing.Enabled ? "on" : "off")}{(existing.RolledOut ? ", rolled out to 30% for a week" : "")}";

    private static FeatureOverride Override(FeatureId feature, FeatureScope scope, (bool Enabled, bool RolledOut) state, OrganizationId? organization = null, ApplicationUserId? user = null) =>
        FeatureOverride.Create(
            feature, scope, organizationId: organization, userId: user, isEnabled: state.Enabled,
            rolloutPercentage: state.RolledOut ? 30 : null,
            startsOnUtc: state.RolledOut ? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) : null,
            endsOnUtc: state.RolledOut ? new DateTime(2026, 1, 8, 0, 0, 0, DateTimeKind.Utc) : null);

    // The world's own people: each request about a user is about Ada, Bob, Pete, Olga or Sam.
    private static Gen<SubjectSpec> Users { get; } = Gen.Select(Gen.Int[0, 4], ExistingOverride, (person, state) => new SubjectSpec(
        PeopleNames[person] + Overridden(state),
        async (world, db) =>
        {
            ApplicationUserId user = world.People[person].Id;

            if (state is { } existing)
            {
                db.Add(Override(world.Feature, FeatureScope.User, existing, user: user));
                await db.SaveChangesAsync();
            }

            return user;
        }));

    private static Gen<SubjectSpec> Organizations { get; } = Gen.Select(Gen.Int[0, 2], ExistingOverride, (organization, state) => new SubjectSpec(
        OrganizationNames[organization] + Overridden(state),
        async (world, db) =>
        {
            OrganizationId id = world.Organizations[organization].Id;

            if (state is { } existing)
            {
                db.Add(Override(world.Feature, FeatureScope.Organization, existing, organization: id));
                await db.SaveChangesAsync();
            }

            return id;
        }));

    private static Gen<SubjectSpec> Roles { get; } = Gen.Select(Gen.Int[0, 2], Gen.Bool, (organization, active) => new SubjectSpec(
        $"a{(active ? "n active" : "n inactive")} role in {OrganizationNames[organization]}",
        async (world, db) =>
        {
            OrganizationId organizationId = world.Organizations[organization].Id;
            Organization owner = await db.Set<Organization>().IgnoreQueryFilters().SingleAsync(existing => existing.Id == organizationId);
            Role role = Role.Create($"Role {world.Unique()}", "A role for a promise", owner);

            if (!active)
                role.Deactivate();

            db.Add(role);
            await db.SaveChangesAsync();

            return role.Id;
        }));

    private static Gen<SubjectSpec> Permissions { get; } = Gen.Bool.Select(active => new SubjectSpec(
        $"a{(active ? "n active" : "n inactive")} permission",
        async (world, db) =>
        {
            Permission permission = Permission.Create($"Permission {world.Unique()}", "A permission for a promise");

            if (!active)
                permission.Deactivate();

            db.Add(permission);
            await db.SaveChangesAsync();

            return permission.Id;
        }));

    private static Gen<SubjectSpec> Features { get; } = Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, (enabled, killed, deprecated) => new SubjectSpec(
        $"a {(deprecated ? "deprecated " : "")}feature that's {(enabled ? "on" : "off")}{(killed ? ", with its kill switch active" : "")}",
        async (world, db) =>
        {
            Feature feature = Feature.Create("Promises", world.Unique(), isEnabled: enabled, isKillSwitch: killed);

            if (deprecated)
                feature.MarkAsDeprecated();

            db.Add(feature);
            await db.SaveChangesAsync();

            return feature.Id;
        }));

    // Memberships of every kind a request can be about: a member with a role, some with one in another organization too,
    // a pending one, an admin with a second admin beside them and an organization's only admin, in each organization.
    private static Gen<SubjectSpec> Memberships { get; } = Gen.Int[0, 5].Select(kind => kind switch
    {
        0 => new SubjectSpec("Bob's membership of Acme, with a role in Acme and one in Globex", async (world, db) =>
        {
            await GiveRoleAsync(world, db, organization: 0, world.People[1].Id);
            await GiveRoleAsync(world, db, organization: 1, world.People[1].Id);
            return await MembershipOfAsync(db, world.Organizations[0].Id, world.People[1].Id);
        }),
        1 => new SubjectSpec("Pete's pending membership of Acme", (world, db) => MembershipOfAsync(db, world.Organizations[0].Id, world.People[2].Id)),
        2 => new SubjectSpec("Ada's admin membership of Acme, with a second admin and a role in Acme", async (world, db) =>
        {
            await AddMemberAsync(world, db, organization: 0, active: true, admin: true);
            await GiveRoleAsync(world, db, organization: 0, world.People[0].Id);
            return await MembershipOfAsync(db, world.Organizations[0].Id, world.People[0].Id);
        }),
        3 => new SubjectSpec("a new member of Globex, with a role in Globex and one in Acme", async (world, db) =>
        {
            OrganizationUser member = await AddMemberAsync(world, db, organization: 1, active: true, admin: false);
            await GiveRoleAsync(world, db, organization: 1, member.UserId);
            await GiveRoleAsync(world, db, organization: 0, member.UserId);
            return member.Id;
        }),
        4 => new SubjectSpec("a new pending member of Initech", async (world, db) => (await AddMemberAsync(world, db, organization: 2, active: false, admin: false)).Id),
        _ => new SubjectSpec("Ada's admin membership of Acme, its only admin", (world, db) => MembershipOfAsync(db, world.Organizations[0].Id, world.People[0].Id)),
    });

    private static async Task GiveRoleAsync(PromiseWorld world, ApplicationDbContext db, int organization, ApplicationUserId userId)
    {
        RoleId roleId = world.Roles[organization];
        Role role = await db.Set<Role>().IgnoreQueryFilters().SingleAsync(existing => existing.Id == roleId);
        ApplicationUser user = await db.Set<ApplicationUser>().IgnoreQueryFilters().SingleAsync(existing => existing.Id == userId);

        db.Add(UserRole.Create(role, user));
        await db.SaveChangesAsync();
    }

    private static async Task<object> MembershipOfAsync(ApplicationDbContext db, OrganizationId organization, ApplicationUserId user) =>
        await db.Set<OrganizationUser>()
            .IgnoreQueryFilters()
            .Where(membership => membership.OrganizationId == organization && membership.UserId == user)
            .Select(membership => membership.Id)
            .SingleAsync();

    private static async Task<OrganizationUser> AddMemberAsync(PromiseWorld world, ApplicationDbContext db, int organization, bool active, bool admin)
    {
        OrganizationId organizationId = world.Organizations[organization].Id;
        Organization owner = await db.Set<Organization>().IgnoreQueryFilters().SingleAsync(existing => existing.Id == organizationId);
        string tag = world.Unique();
        ApplicationUser user = ApplicationUser.Create("New", "Member", $"{tag}@promises.example", PromiseWorld.UniquePhone(), passwordHash: "unused");
        OrganizationUser membership = OrganizationUser.Create(user, owner, $"{tag}@{OrganizationNames[organization].ToLowerInvariant()}.example", PromiseWorld.UniquePhone());

        if (active)
        {
            user.Activate();
            membership.Activate();
        }

        membership.IsAdmin = admin;

        db.Add(membership);
        await db.SaveChangesAsync();

        return membership;
    }

    /// <summary>Returns the organizations an entity belongs to, as audiences mean it.</summary>
    /// <param name="world">The world it's in.</param>
    /// <param name="entity">The entity, as saved.</param>
    public static OrganizationId[] OrganizationsOf(PromiseWorld world, object entity) => entity switch
    {
        Organization organization => [organization.Id],
        ApplicationUser user => world.OrganizationsOf(user.Id),
        _ when entity.GetType().GetProperty("OrganizationId")?.GetValue(entity) is OrganizationId owner => [owner],
        _ => [],
    };
}
