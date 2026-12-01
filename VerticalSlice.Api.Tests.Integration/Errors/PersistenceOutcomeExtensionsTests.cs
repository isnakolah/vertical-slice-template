using System.Reflection;
using EntityFramework.Exceptions.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Todos;
using VerticalSlice.Api.Features.Todos.Entities;
// The app's global alias for what SaveChangesOrErrorAsync returns; global aliases don't cross assemblies.
using SaveErrors = VerticalSlice.Api.Errors<
    VerticalSlice.Api.PersistenceErrors.Duplicate,
    VerticalSlice.Api.PersistenceErrors.ReferenceMissing,
    VerticalSlice.Api.PersistenceErrors.Changed,
    VerticalSlice.Api.PersistenceErrors.SaveFailed>;

namespace VerticalSlice.Api.Tests.Integration.Errors;

public class PersistenceOutcomeExtensionsTests
{
    private static readonly TodoErrors.NotFound Missing = new(default(TodoId));

    [Fact(DisplayName = "FirstOrErrorAsync: a match is returned as the value")]
    public async Task FirstOrErrorAsync_Match_ReturnsTheEntity()
    {
        await using ApplicationDbContext context = await Seeded();

        (Feature feature, TodoErrors.NotFound? error) = await context.GetQueryable<Feature>()
            .FirstOrErrorAsync(f => f.Name == "first", () => Missing, CancellationToken.None);

        error.Should().BeNull();
        feature.Name.Should().Be("first");
    }

    [Fact(DisplayName = "FirstOrErrorAsync: no match returns the caller's error")]
    public async Task FirstOrErrorAsync_NoMatch_ReturnsTheError()
    {
        await using ApplicationDbContext context = await Seeded();

        (Feature _, TodoErrors.NotFound? error) = await context.GetQueryable<Feature>()
            .FirstOrErrorAsync(f => f.Name == "missing", () => Missing, CancellationToken.None);

        error.Should().BeSameAs(Missing);
    }

    [Fact(DisplayName = "SaveChangesOrErrorAsync: a successful save returns no error")]
    public async Task SaveChangesOrErrorAsync_Saved_ReturnsNull()
    {
        SaveErrors? error = await SavingContext.That(() => Task.CompletedTask).SaveChangesOrErrorAsync(CancellationToken.None);

        error.Should().BeNull();
    }

    [Fact(DisplayName = "SaveChangesOrErrorAsync: a unique index refusal is Duplicate, naming each column at fault")]
    public async Task SaveChangesOrErrorAsync_UniqueConstraint_ReturnsDuplicate()
    {
        UniqueConstraintException refused = WithProperties(new UniqueConstraintException("Cannot insert duplicate key."), "Slug", "ContactEmail");

        SaveErrors? error = await SavingContext.That(() => throw refused).SaveChangesOrErrorAsync(CancellationToken.None);

        PersistenceErrors.Duplicate duplicate = error!.Value.Value.Should().BeOfType<PersistenceErrors.Duplicate>().Subject;
        duplicate.Code.Should().Be("persistence.duplicate");
        duplicate.FieldErrors.ByField.Should().BeEquivalentTo(new Dictionary<string, string[]>
        {
            ["slug"] = ["Slug is already in use."],
            ["contactEmail"] = ["Contact email is already in use."],
        });
    }

    [Fact(DisplayName = "SaveChangesOrErrorAsync: a foreign key refusal is ReferenceMissing")]
    public async Task SaveChangesOrErrorAsync_ReferenceConstraint_ReturnsReferenceMissing()
    {
        ReferenceConstraintException refused = WithProperties(new ReferenceConstraintException("The INSERT statement conflicted with the FOREIGN KEY constraint."), "OrganizationId");

        SaveErrors? error = await SavingContext.That(() => throw refused).SaveChangesOrErrorAsync(CancellationToken.None);

        error!.Value.Value.Should().BeOfType<PersistenceErrors.ReferenceMissing>()
            .Which.Properties.Should().Equal("OrganizationId");
    }

    [Fact(DisplayName = "SaveChangesOrErrorAsync: a row changed or deleted since it was read is Changed")]
    public async Task SaveChangesOrErrorAsync_ConcurrencyConflict_ReturnsChanged()
    {
        SaveErrors? error = await SavingContext.That(() => throw new DbUpdateConcurrencyException("The row was deleted."))
            .SaveChangesOrErrorAsync(CancellationToken.None);

        error!.Value.Value.Should().BeOfType<PersistenceErrors.Changed>();
    }

    [Fact(DisplayName = "SaveChangesOrErrorAsync: any other database failure is SaveFailed, keeping the cause")]
    public async Task SaveChangesOrErrorAsync_OtherDatabaseFailure_ReturnsSaveFailed()
    {
        DbUpdateException refused = new DbUpdateException("String or binary data would be truncated in table 'dbo.Todos', column 'Title'.");

        SaveErrors? error = await SavingContext.That(() => throw refused).SaveChangesOrErrorAsync(CancellationToken.None);

        error!.Value.Value.Should().BeOfType<PersistenceErrors.SaveFailed>().Which.Cause.Should().BeSameAs(refused);
    }

    [Fact(DisplayName = "PersistenceErrors.SaveFailed: a 500 whose body says nothing about the cause")]
    public void SaveFailed_ProblemDetails_HideTheCause()
    {
        ProblemDetails problem = new PersistenceErrors.SaveFailed(new DbUpdateException("column 'Title' in table 'dbo.Todos'")).ToProblemDetails();

        problem.Status.Should().Be(500);
        problem.Extensions["code"].Should().Be("persistence.save_failed");
        problem.Detail.Should().Be("The request couldn't be saved. Try again later.");
        System.Text.Json.JsonSerializer.Serialize(problem).Should().NotContain("dbo.Todos").And.NotContain("Title");
    }

    [Fact(DisplayName = "SaveChangesOrErrorAsync: a failure that isn't the database's is a bug and still throws")]
    public async Task SaveChangesOrErrorAsync_NonDatabaseFailure_Throws()
    {
        IApplicationDbContext context = SavingContext.That(() => throw new InvalidOperationException("A bug."));

        await context.Invoking(c => c.SaveChangesOrErrorAsync(CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact(DisplayName = "PersistenceErrors.Duplicate: its problem details are a 409 with the columns in errors")]
    public void Duplicate_ProblemDetails_NameTheColumns()
    {
        ProblemDetails problem = new PersistenceErrors.Duplicate(["Slug"]).ToProblemDetails();

        problem.Status.Should().Be(409);
        problem.Extensions["code"].Should().Be("persistence.duplicate");
        problem.Should().BeOfType<HttpValidationProblemDetails>()
            .Which.Errors.Should().ContainKey("slug").WhoseValue.Should().Equal("Slug is already in use.");
    }

    // EntityFramework.Exceptions sets these from SQL Server's error; they have no public setter.
    private static TException WithProperties<TException>(TException exception, params string[] properties)
        where TException : DbUpdateException
    {
        PropertyInfo property = typeof(TException).GetProperty("ConstraintProperties")!;

        if (property.GetSetMethod(nonPublic: true) is { } setter)
            setter.Invoke(exception, [properties]);
        else
            typeof(TException).GetField("<ConstraintProperties>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(exception, properties);

        return exception;
    }

    private static async Task<ApplicationDbContext> Seeded()
    {
        ApplicationDbContext context = TestDbContexts.InMemory();
        context.Add(Feature.Create(group: "group", name: "first"));
        context.Add(Feature.Create(group: "group", name: "second"));
        await ((DbContext)context).SaveChangesAsync();

        return context;
    }

    /// <summary>An <see cref="IApplicationDbContext"/> whose SaveChangesAsync does what the test says; nothing else is called.</summary>
    public class SavingContext : DispatchProxy
    {
        private Func<Task> _save = () => Task.CompletedTask;

        public static IApplicationDbContext That(Func<Task> save)
        {
            IApplicationDbContext context = Create<IApplicationDbContext, SavingContext>();
            ((SavingContext)(object)context)._save = save;

            return context;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IApplicationDbContext.SaveChangesAsync)
                ? _save()
                : throw new NotSupportedException(targetMethod?.Name);
    }
}
