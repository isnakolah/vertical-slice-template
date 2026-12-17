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
        : throw new NotSupportedException(
            $"There's no generator of {entity.Name}s for request promises: add one to {nameof(Subjects)}.");

    private static Gen<SubjectSpec> Todos { get; } = Gen.Select(
        Gen.Int[0, 2], Gen.Bool, RequestInputs.Text(1, 20), RequestInputs.OptionalText(30),
        (organization, completed, title, notes) => new SubjectSpec(
            $"a{(completed ? " completed" : "n open")} todo in {OrganizationNames[organization]}",
            async (world, db) =>
            {
                Todo todo = Todo.Create(world.Organizations[organization].Id, title, notes);

                if (completed)
                    todo.Complete(DateTime.UtcNow.AddMinutes(-5));

                db.Add(todo);
                await db.SaveChangesAsync();

                return todo.Id;
            }));

    // Whether the world's feature already has an override for the subject: none, on or off. A toggle then adds one or
    // changes the one there is.
    private static readonly Gen<bool?> ExistingOverride = Gen.OneOf(Gen.Const<bool?>(() => null), Gen.Const<bool?>(true), Gen.Const<bool?>(false));

    private static string Overridden(bool? state) => state is null ? "" : $", with the feature overridden {(state.Value ? "on" : "off")}";

    // The world's own people: each request about a user is about Ada, Bob, Pete, Olga or Sam.
    private static Gen<SubjectSpec> Users { get; } = Gen.Select(Gen.Int[0, 4], ExistingOverride, (person, state) => new SubjectSpec(
        PeopleNames[person] + Overridden(state),
        async (world, db) =>
        {
            ApplicationUserId user = world.People[person].Id;

            if (state is { } enabled)
            {
                db.Add(FeatureOverride.Create(world.Feature, FeatureScope.User, userId: user, isEnabled: enabled));
                await db.SaveChangesAsync();
            }

            return user;
        }));

    private static Gen<SubjectSpec> Organizations { get; } = Gen.Select(Gen.Int[0, 2], ExistingOverride, (organization, state) => new SubjectSpec(
        OrganizationNames[organization] + Overridden(state),
        async (world, db) =>
        {
            OrganizationId id = world.Organizations[organization].Id;

            if (state is { } enabled)
            {
                db.Add(FeatureOverride.Create(world.Feature, FeatureScope.Organization, organizationId: id, isEnabled: enabled));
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

    private static Gen<SubjectSpec> Features { get; } = Gen.Select(Gen.Bool, Gen.Bool, (enabled, killed) => new SubjectSpec(
        $"a feature that's {(enabled ? "on" : "off")}{(killed ? ", with its kill switch active" : "")}",
        async (world, db) =>
        {
            Feature feature = Feature.Create("Promises", world.Unique(), isEnabled: enabled, isKillSwitch: killed);

            db.Add(feature);
            await db.SaveChangesAsync();

            return feature.Id;
        }));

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
