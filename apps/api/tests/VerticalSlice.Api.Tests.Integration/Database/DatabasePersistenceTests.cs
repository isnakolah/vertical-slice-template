using System.Text.Json;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.EntityFrameworkCore;
// The app's global alias for what SaveChangesOrErrorAsync returns; global aliases don't cross assemblies.
using SaveErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.PersistenceErrors.Duplicate,
    VerticalSlice.Api.PersistenceErrors.ReferenceMissing,
    VerticalSlice.Api.PersistenceErrors.Changed,
    VerticalSlice.Api.PersistenceErrors.SaveFailed>;

namespace VerticalSlice.Api.Tests.Integration.Database;

/// <summary>
/// What the in-memory provider can't show, on the app's real database: the migrations apply and match the model, the
/// unique indexes refuse what they should, and the version token refuses a stale save, each coming back from
/// <c>SaveChangesOrErrorAsync</c> as the error a client sees.
/// </summary>
[Trait("Category", "Database")]
public sealed class DatabasePersistenceTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static string UniqueEmail(string local) => $"{local}-{Guid.NewGuid():N}@Example.com";

    private static ApplicationUser NewUser(string email) =>
        ApplicationUser.Create("Ann", "Lee", email, phoneNumber: "", passwordHash: "hash");

    [DatabaseFact(DisplayName = "Database: every migration applies, and none is missing for the model")]
    public async Task Migrations_ApplyAndMatchTheModel()
    {
        await using ApplicationDbContext context = database.NewContext();

        (await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        context.Database.HasPendingModelChanges().Should().BeFalse();
    }

    [DatabaseFact(DisplayName = "Database: an email differing only in case is a duplicate, reported against 'Email'")]
    public async Task CaseOnlyDuplicateEmail_IsDuplicateOnEmail()
    {
        string email = UniqueEmail("ann");

        await using (ApplicationDbContext first = database.NewContext())
        {
            first.Add(NewUser(email));
            (await first.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
        }

        await using ApplicationDbContext second = database.NewContext();
        second.Add(NewUser("  " + email.ToUpperInvariant() + " "));

        SaveErrors? error = await second.SaveChangesOrErrorAsync(CancellationToken.None);

        error.Should().NotBeNull();
        error!.Value.Value.Should().BeOfType<PersistenceErrors.Duplicate>()
            .Which.Properties.Should().Equal("Email");
    }

    [DatabaseFact(DisplayName = "Database: a save based on a stale read is Changed, and the first save stands")]
    public async Task StaleSave_IsChanged()
    {
        string email = UniqueEmail("stale");

        await using (ApplicationDbContext setup = database.NewContext())
        {
            setup.Add(NewUser(email));
            (await setup.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
        }

        string normalized = ApplicationUser.NormalizeEmail(email);
        await using ApplicationDbContext mine = database.NewContext();
        await using ApplicationDbContext theirs = database.NewContext();
        ApplicationUser myCopy = await mine.Set<ApplicationUser>().IgnoreQueryFilters().SingleAsync(user => user.NormalizedEmail == normalized);
        ApplicationUser theirCopy = await theirs.Set<ApplicationUser>().IgnoreQueryFilters().SingleAsync(user => user.NormalizedEmail == normalized);

        theirCopy.Update(firstName: "Theirs");
        (await theirs.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();

        myCopy.Update(firstName: "Mine");
        SaveErrors? error = await mine.SaveChangesOrErrorAsync(CancellationToken.None);

        error.Should().NotBeNull();
        error!.Value.Value.Should().BeOfType<PersistenceErrors.Changed>();

        await using ApplicationDbContext check = database.NewContext();
        (await check.Set<ApplicationUser>().IgnoreQueryFilters().SingleAsync(user => user.NormalizedEmail == normalized))
            .FirstName.Should().Be("Theirs");
    }

    [DatabaseFact(DisplayName = "Database: a second live override for everyone, or for one user, is a duplicate")]
    public async Task SecondLiveOverrideForATarget_IsDuplicate()
    {
        // The targets with an empty column: the index must count two empty columns as equal to refuse these.
        Feature feature = Feature.Create(group: "tests", name: $"feature-{Guid.NewGuid():N}");
        ApplicationUser user = NewUser(UniqueEmail("override"));

        await using (ApplicationDbContext setup = database.NewContext())
        {
            setup.Add(feature);
            setup.Add(user);
            (await setup.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();

            setup.Add(FeatureOverride.Create(feature.Id, FeatureScope.System, isEnabled: true));
            setup.Add(FeatureOverride.Create(feature.Id, FeatureScope.User, userId: user.Id, isEnabled: true));
            (await setup.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull("one override per target is allowed");
        }

        await using (ApplicationDbContext forEveryone = database.NewContext())
        {
            forEveryone.Add(FeatureOverride.Create(feature.Id, FeatureScope.System, isEnabled: false));
            (await forEveryone.SaveChangesOrErrorAsync(CancellationToken.None))!.Value.Value.Should().BeOfType<PersistenceErrors.Duplicate>();
        }

        await using ApplicationDbContext forTheUser = database.NewContext();
        forTheUser.Add(FeatureOverride.Create(feature.Id, FeatureScope.User, userId: user.Id, isEnabled: false));
        (await forTheUser.SaveChangesOrErrorAsync(CancellationToken.None))!.Value.Value.Should().BeOfType<PersistenceErrors.Duplicate>();
    }

    [DatabaseFact(DisplayName = "Database: a time comes back as the UTC it was saved as, so JSON writes it with its Z")]
    public async Task Times_ComeBackAsUtc()
    {
        ApplicationUser user = NewUser(UniqueEmail("time"));

        await using (ApplicationDbContext setup = database.NewContext())
        {
            setup.Add(user);
            (await setup.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
        }

        await using ApplicationDbContext context = database.NewContext();
        ApplicationUser read = await context.Set<ApplicationUser>().SingleAsync(existing => existing.Id == user.Id);
        UserViewModel projected = await context.Set<ApplicationUser>().Where(existing => existing.Id == user.Id).ProjectToUserViewModel().SingleAsync();

        read.CreatedOn.Should().Be(user.CreatedOn).And.BeIn(DateTimeKind.Utc);
        projected.CreatedAt.Should().BeIn(DateTimeKind.Utc, "the projection reads the column too");
        projected.UpdatedAt.Should().BeIn(DateTimeKind.Utc, "COALESCE(LastUpdatedOn, CreatedOn) is still a time column");
        JsonSerializer.Serialize(projected.CreatedAt).Should().EndWith("Z\"");
    }
}
