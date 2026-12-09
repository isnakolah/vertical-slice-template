using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// <see cref="ApplicationDbContext.SaveChangesAsync"/> fills in who changed a row and when, moves its version on, and
/// turns a delete into a soft delete. It reads the user once a save and leaves rows that didn't change alone.
/// </summary>
public class AuditStampingTests
{
    private static readonly DateTime Created = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Updated = Created.AddHours(1);
    private static readonly DateTime Deleted = Created.AddHours(2);

    private readonly Clock _clock = new Clock(Created);
    private readonly CountingUser _user = new CountingUser(new ApplicationUserId(5));
    private readonly string _database = Guid.NewGuid().ToString();

    private ApplicationDbContext NewContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(_database).Options,
        _clock,
        new NoEvents(),
        _user);

    [Fact(DisplayName = "Audit: a new row gets its creator, creation time and first version")]
    public async Task Create_IsStamped()
    {
        await using ApplicationDbContext context = NewContext();
        Feature feature = Feature.Create("group", "created");

        context.Add(feature);
        await context.SaveChangesAsync();

        feature.CreatedOn.Should().Be(Created);
        feature.CreatedById.Should().Be(_user.Id);
        feature.Version.Should().Be(1);
        feature.LastUpdatedOn.Should().BeNull();
        feature.LastUpdatedById.Should().BeNull();
    }

    [Fact(DisplayName = "Audit: a changed row gets who changed it and when, and its next version; an unchanged one is left alone")]
    public async Task Update_IsStamped_AndUnchangedRowsAreNot()
    {
        await SeedAsync(Feature.Create("group", "changed"), Feature.Create("group", "untouched"));
        _clock.UtcNow = Updated;

        await using ApplicationDbContext context = NewContext();
        Feature changed = await context.Set<Feature>().SingleAsync(feature => feature.Name == "changed");
        Feature untouched = await context.Set<Feature>().SingleAsync(feature => feature.Name == "untouched");

        // Changed on the entity, not through the context: detected at save, as a handler's changes are.
        changed.Update(description: "new");
        await context.SaveChangesAsync();

        changed.LastUpdatedOn.Should().Be(Updated);
        changed.LastUpdatedById.Should().Be(_user.Id);
        changed.Version.Should().Be(2);
        context.Entry(changed).State.Should().Be(EntityState.Unchanged, "the save was accepted");

        untouched.LastUpdatedOn.Should().BeNull();
        untouched.Version.Should().Be(1);

        await using ApplicationDbContext reread = NewContext();
        (await reread.Set<Feature>().SingleAsync(feature => feature.Name == "changed")).Description.Should().Be("new");
    }

    [Fact(DisplayName = "Audit: a deleted row is kept, marked deleted with who deleted it and when, and its next version")]
    public async Task SoftDelete_IsStamped()
    {
        await SeedAsync(Feature.Create("group", "deleted"));
        _clock.UtcNow = Deleted;

        await using (ApplicationDbContext context = NewContext())
        {
            Feature feature = await context.Set<Feature>().SingleAsync();
            context.Delete(feature);
            await context.SaveChangesAsync();
        }

        await using ApplicationDbContext reread = NewContext();
        (await reread.Set<Feature>().AnyAsync()).Should().BeFalse("the soft-delete filter hides it");

        Feature stored = await reread.Set<Feature>().IgnoreQueryFilters([QueryFilters.SoftDelete]).SingleAsync();
        stored.IsDeleted.Should().BeTrue();
        stored.DeletedOn.Should().Be(Deleted);
        stored.DeletedById.Should().Be(_user.Id);
        stored.Version.Should().Be(2);
    }

    [Fact(DisplayName = "Audit: the user is read once a save, however many rows it writes, and not at all when nothing changed")]
    public async Task User_IsReadOncePerSave()
    {
        await using ApplicationDbContext context = NewContext();

        context.AddRange([Feature.Create("group", "one"), Feature.Create("group", "two"), Feature.Create("group", "three")]);
        await context.SaveChangesAsync();

        _user.Reads.Should().Be(1);

        await context.SaveChangesAsync();

        _user.Reads.Should().Be(1, "every tracked row is unchanged");
    }

    [Fact(DisplayName = "Audit: every auditable entity maps the audit fields the context sets")]
    public void AuditFields_AreMapped()
    {
        using ApplicationDbContext context = TestDbContexts.Relational();
        string[] fields =
        [
            nameof(Feature.CreatedOn), nameof(Feature.CreatedById),
            nameof(Feature.LastUpdatedOn), nameof(Feature.LastUpdatedById),
            nameof(Feature.DeletedOn), nameof(Feature.DeletedById), nameof(Feature.IsDeleted),
        ];

        IEntityType[] auditable = context.Model.GetEntityTypes()
            .Where(type => type.ClrType.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IAuditableEntity<>)))
            .ToArray();

        auditable.Should().Contain(type => type.ClrType == typeof(Organization));

        foreach (IEntityType type in auditable)
            fields.Where(field => type.FindProperty(field) is null).Should().BeEmpty($"{type.DisplayName()} is auditable");
    }

    private async Task SeedAsync(params Feature[] features)
    {
        await using ApplicationDbContext context = NewContext();
        context.AddRange(features);
        await context.SaveChangesAsync();
    }

    private sealed class Clock(DateTime now) : IDateTimeService
    {
        public DateTime UtcNow { get; set; } = now;
    }

    private sealed class NoEvents : IEventPublisher
    {
        public Task Publish(INotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class CountingUser(ApplicationUserId id) : ICurrentUserService
    {
        public ApplicationUserId Id { get; } = id;
        public int Reads { get; private set; }

        public ApplicationUserId UserId
        {
            get
            {
                Reads++;
                return Id;
            }
        }

        public string Name => "Test User";
        public string Email => "test@example.com";
        public OrganizationId OrganizationId => default;
        public IEnumerable<RoleId> RolesIDs => [];
    }
}
