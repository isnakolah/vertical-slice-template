using CsCheck;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Tests.Integration.PromiseChecking;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// Checks every entity's own promises (<see cref="IHasPromises{T}"/>) by property-based testing, and that
/// each one's snapshot (<c>Features/Contract/Promises/&lt;Entity&gt;.txt</c>) lists exactly the promises it keeps. Outside
/// CI a new promise is added to its snapshot here (see <see cref="PromiseSnapshots"/>). An entity that makes promises
/// needs a test here; <see cref="Every_entity_with_promises_is_checked"/> fails until it has one.
/// </summary>
public sealed class EntityPromisesTests
{
    private static readonly DateTime Epoch = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly Gen<DateTime> Times = Gen.Int[0, 60 * 24 * 30].Select(minutes => Epoch.AddMinutes(minutes));

    // Text with spaces inside and around it, and sometimes nothing but spaces: what a client may send.
    private static readonly Gen<string> AnyText = Gen.OneOf(RequestInputs.Text(1, 12), Gen.Const(""), Gen.Const("  "));

    private static readonly Gen<string?> Notes = RequestInputs.OptionalText(12);

    private static readonly Gen<string> Emails = Gen.Select(Gen.Char["aBz"].Array[1, 6], Gen.OneOf(Gen.Const(""), Gen.Const(" ")),
        (name, space) => $"{space}{new string(name)}@Example.com{space}");

    private static readonly Gen<ApplicationUser> Users = Gen.Select(RequestInputs.Text(1, 8), Emails, Gen.Bool, (name, email, active) =>
    {
        ApplicationUser user = ApplicationUser.Create(name, name, email, "+15550100", passwordHash: "hash");

        if (active)
            user.Activate();

        return user;
    });

    private static readonly Gen<Organization> Organizations = Gen.Select(RequestInputs.Text(1, 8), Gen.Char["aBz-"].Array[1, 8], Gen.Bool,
        (name, slug, withEmail) => Organization.Create(name, $" {new string(slug)} ", contactEmail: withEmail ? " Contact@Example.COM " : null));

    /// <summary>Gets each entity that makes promises, all of them checked here.</summary>
    internal static Type[] Checked { get; } =
    [
        typeof(Todo), typeof(ApplicationUser), typeof(Organization), typeof(OrganizationUser), typeof(Role), typeof(Permission),
        typeof(Feature), typeof(FeatureOverride), typeof(ApplicationUserRefreshToken), typeof(ApplicationUserEmailToken),
    ];

    [Fact(DisplayName = "Entity promises: every entity that makes promises is checked here")]
    public void Every_entity_with_promises_is_checked()
    {
        Type[] withPromises =
        [
            .. typeof(ApplicationDbContext).Assembly.GetTypes()
                .Where(type => type.GetInterfaces().Any(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IHasPromises<>))),
        ];

        withPromises.Should().BeEquivalentTo(Checked, "every type that makes promises needs a test in EntityPromisesTests that generates it");
    }

    [Fact(DisplayName = "Entity promises: a todo keeps its promises")]
    public void Todo_keeps_its_promises() => Check(new PromiseChecker<Todo>()
        .Start(Gen.Select(Gen.Int[1, 3], RequestInputs.Text(1, 12), Notes, Gen.Bool, (organization, title, notes, completed) =>
        {
            Todo todo = Todo.Create(new OrganizationId(organization), title, notes);

            if (completed)
                todo.Complete(Epoch);

            return todo;
        }))
        .Describe(todo => $"a todo \"{todo.Title}\", {(todo.IsCompleted ? "completed" : "open")}")
        .Input(Gen.Int[1, 3].Select(organization => new OrganizationId(organization)))
        // Titles and notes alike: string? and string are one type at run time, and blank notes are no notes.
        .Input(AnyText)
        .Input(Times)
        .Input(RequestInputs.OptionalDate));

    [Fact(DisplayName = "Entity promises: a user keeps their promises")]
    public void User_keeps_their_promises() => Check(new PromiseChecker<ApplicationUser>()
        .Start(Users)
        .Describe(user => $"{user.Email}, {(user.IsActive ? "active" : "inactive")}")
        .Input(Gen.OneOf(AnyText, Emails)));

    [Fact(DisplayName = "Entity promises: an organization keeps its promises")]
    public void Organization_keeps_its_promises() => Check(new PromiseChecker<Organization>()
        .Start(Organizations)
        .Describe(organization => $"{organization.Name} ({organization.Slug})")
        .Input(AnyText)
        .Input(Users));

    [Fact(DisplayName = "Entity promises: a membership keeps its promises")]
    public void Membership_keeps_its_promises() => Check(new PromiseChecker<OrganizationUser>()
        .Start(Gen.Select(Users, Organizations, Gen.Bool, (user, organization, admin) =>
        {
            OrganizationUser member = OrganizationUser.Create(user, organization, "member@example.com", "+15550100");
            member.IsAdmin = admin;
            return member;
        }))
        .Describe(member => $"{member.Status}{(member.IsAdmin ? " admin" : "")}")
        .Input(Users)
        .Input(Organizations));

    [Fact(DisplayName = "Entity promises: a role keeps its promises")]
    public void Role_keeps_its_promises() => Check(new PromiseChecker<Role>()
        .Start(Gen.Select(RequestInputs.Text(1, 8), Organizations, (name, organization) => Role.Create(name, name, organization)))
        .Describe(role => $"{role.Name}, {(role.IsActive ? "active" : "inactive")}")
        .Input(AnyText)
        .Input(Organizations));

    [Fact(DisplayName = "Entity promises: a permission keeps its promises")]
    public void Permission_keeps_its_promises() => Check(new PromiseChecker<Permission>()
        .Start(Gen.Select(RequestInputs.Text(1, 8), AnyText, (name, description) => Permission.Create(name, description)))
        .Describe(permission => $"{permission.Name}, {(permission.IsActive ? "active" : "inactive")}")
        .Input(AnyText)
        .Input(Gen.Bool));

    [Fact(DisplayName = "Entity promises: a feature keeps its promises")]
    public void Feature_keeps_its_promises() => Check(new PromiseChecker<Feature>()
        .Start(Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, (enabled, killed, deprecated) =>
        {
            Feature feature = Feature.Create("Group", "feature", isEnabled: enabled, isKillSwitch: killed);

            if (deprecated)
                feature.MarkAsDeprecated();

            return feature;
        }))
        .Describe(feature => $"{(feature.IsEnabled ? "on" : "off")}{(feature.IsKillSwitch ? ", killed" : "")}{(feature.IsDeprecated ? ", deprecated" : "")}")
        .Input(Gen.Bool));

    [Fact(DisplayName = "Entity promises: an override keeps its promises")]
    public void Override_keeps_its_promises() => Check(new PromiseChecker<FeatureOverride>()
        .Start(Gen.Select(Gen.Int[0, 2], Gen.OneOf(Gen.Const<bool?>(true), Gen.Const<bool?>(false), Gen.Const<bool?>(() => null)), (scope, enabled) => scope switch
        {
            0 => FeatureOverride.Create(new FeatureId(1), FeatureScope.System, isEnabled: enabled),
            1 => FeatureOverride.ForOrganization(new OrganizationId(2), new FeatureId(1), enabled),
            _ => FeatureOverride.ForUser(new ApplicationUserId(3), new FeatureId(1), enabled),
        }))
        .Describe(featureOverride => $"for a {featureOverride.Scope}, {featureOverride.IsEnabled?.ToString() ?? "unset"}")
        .Input(Gen.Bool)
        .Input(Gen.Int[1, 3].Select(user => new ApplicationUserId(user)))
        .Input(Gen.Int[1, 3].Select(organization => new OrganizationId(organization)))
        .Input(Gen.Int[1, 3].Select(feature => new FeatureId(feature))));

    [Fact(DisplayName = "Entity promises: a refresh token keeps its promises")]
    public void Refresh_token_keeps_its_promises() => Check(new PromiseChecker<ApplicationUserRefreshToken>()
        .Start(Gen.Select(Users, Times, (user, expires) => ApplicationUserRefreshToken.Create(user, "hash", expires)))
        .Describe(token => $"expiring {token.ExpiresAt:yyyy-MM-dd HH:mm}")
        .Input(Times));

    [Fact(DisplayName = "Entity promises: an emailed token keeps its promises")]
    public void Email_token_keeps_its_promises() => Check(new PromiseChecker<ApplicationUserEmailToken>()
        .Start(Gen.Select(Users, Gen.Bool, Times, (user, confirmation, expires) => ApplicationUserEmailToken.Create(
            user, confirmation ? EmailTokenPurpose.EmailConfirmation : EmailTokenPurpose.PasswordReset, "hash", expires)))
        .Describe(token => $"{token.Purpose}, expiring {token.ExpiresAt:yyyy-MM-dd HH:mm}")
        .Input(Times));

    // Every promise must hold, have been kept at least once (a promise never reached proves nothing), and be in the
    // type's snapshot, which lists nothing the type no longer keeps.
    private static void Check<T>(PromiseChecker<T> checker) where T : class, IHasPromises<T>
    {
        PromiseReport report = checker.Run(iterations: 500);
        string[] kept = [.. report.Kept.Order(StringComparer.Ordinal)];

        foreach (string declared in report.Declared)
            report.Kept.Should().Contain(declared, $"each of {report.TypeName}'s promises must be reached by a generated case");

        PromiseSnapshots.Record(report.TypeName, kept).Should().BeEmpty(
            $"{report.TypeName}'s snapshot in Features/Contract/Promises lists each promise it keeps. Run the tests outside " +
            "CI to add the missing lines, and commit them");

        PromiseSnapshots.For(report.TypeName).Except(kept).Should().BeEmpty(
            $"{report.TypeName} no longer keeps these promises. Removing a line changes what it promises, which needs a " +
            "person's approval; once given, remove it from the snapshot");
    }
}
