using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
// The app's global alias for what SaveChangesOrErrorAsync returns; global aliases don't cross assemblies.
using SaveErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.PersistenceErrors.Duplicate,
    VerticalSlice.Api.PersistenceErrors.ReferenceMissing,
    VerticalSlice.Api.PersistenceErrors.Changed,
    VerticalSlice.Api.PersistenceErrors.SaveFailed>;

namespace VerticalSlice.Api.Tests.Integration.SqlServer;

/// <summary>
/// What the in-memory provider can't show: the migrations run on SQL Server, the unique index on
/// <see cref="ApplicationUser.NormalizedEmail"/> refuses a case-only duplicate, and the version token refuses a stale
/// save, each coming back from <c>SaveChangesOrErrorAsync</c> as the error a client sees. Skipped without
/// <see cref="SqlServerFactAttribute.ConnectionVariable"/>.
/// </summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerPersistenceTests(SqlServerDatabase database) : IClassFixture<SqlServerDatabase>
{
    private static string UniqueEmail(string local) => $"{local}-{Guid.NewGuid():N}@Example.com";

    private static ApplicationUser NewUser(string email) =>
        ApplicationUser.Create("Ann", "Lee", email, phoneNumber: "", passwordHash: "hash");

    [SqlServerFact(DisplayName = "SQL Server: every migration applies, and none is missing for the model")]
    public async Task Migrations_ApplyAndMatchTheModel()
    {
        await using ApplicationDbContext context = database.NewContext();

        (await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        context.Database.HasPendingModelChanges().Should().BeFalse();
    }

    [SqlServerFact(DisplayName = "SQL Server: an email differing only in case is a duplicate, reported against 'Email'")]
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

    [SqlServerFact(DisplayName = "SQL Server: a save based on a stale read is Changed, and the first save stands")]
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

    [SqlServerFact(DisplayName = "SQL Server: the NormalizedEmail migration fills the column from rows already there")]
    public async Task NormalizedEmailMigration_BackfillsExistingRows()
    {
        string email = UniqueEmail("Backfill.MixedCase");

        await using ApplicationDbContext context = database.NewContext();
        context.Add(NewUser(email));
        (await context.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();

        IMigrator migrator = context.GetService<IMigrator>();
        List<string> migrations = context.Database.GetMigrations().ToList();
        int normalizedEmail = migrations.FindIndex(id => id.EndsWith("_NormalizedEmail", StringComparison.Ordinal));
        normalizedEmail.Should().BePositive("the NormalizedEmail migration and one before it exist");

        // Down drops the column, so going back up runs the backfill over a row written without it.
        await migrator.MigrateAsync(migrations[normalizedEmail - 1]);
        await migrator.MigrateAsync(migrations[^1]);

        string stored = await context.Database
            .SqlQuery<string>($"SELECT [NormalizedEmail] AS [Value] FROM [ApplicationUser] WHERE [Email] = {email}")
            .SingleAsync();

        stored.Should().Be(ApplicationUser.NormalizeEmail(email));
    }
}
