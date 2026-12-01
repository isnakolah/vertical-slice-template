using VerticalSlice.Api.Features.FeatureManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Covers behaviour the in-memory database hides or that only shows on stored data: SQL Server's temporary
/// keys, migrations staying in step with the model, and paging across pages.
/// </summary>
public class PersistenceTests
{
    // SQL Server contexts are only used offline here: nothing below opens a connection.
    private static ApplicationDbContext SqlServerContext() => TestDbContexts.SqlServer();

    private static ApplicationDbContext InMemoryContext() => TestDbContexts.InMemory();

    [Fact]
    public void Several_new_rows_of_a_type_can_be_added_to_one_context()
    {
        using ApplicationDbContext context = SqlServerContext();

        Action add = () =>
        {
            context.Add(Feature.Create(group: "group", name: "first"));
            context.Add(Feature.Create(group: "group", name: "second"));
        };

        add.Should().NotThrow("each new row needs its own temporary key");
    }

    [Fact]
    public void Migrations_match_the_model()
    {
        using ApplicationDbContext context = SqlServerContext();

        context.Database.HasPendingModelChanges().Should().BeFalse("run 'dotnet ef migrations add' after changing the model");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paging_returns_every_row_once_in_order_when_sort_keys_are_unique(bool descending)
    {
        await using ApplicationDbContext context = await SeededContext();

        List<string> names = await WalkAsync(context.Set<Feature>(), feature => feature.Name, descending, row => row.Name);

        names.Should().HaveCount(25).And.OnlyHaveUniqueItems();
        names.Should().Equal(descending
            ? names.OrderDescending(StringComparer.Ordinal)
            : names.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paging_returns_every_row_once_when_sort_keys_tie(bool descending)
    {
        await using ApplicationDbContext context = await SeededContext();

        List<string> names = await WalkAsync(context.Set<Feature>(), feature => feature.Group, descending, row => row.Name);

        names.Should().HaveCount(25).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Paging_after_a_cursor_outside_the_filter_is_CursorNotFound()
    {
        await using ApplicationDbContext context = await SeededContext();

        Feature excluded = await context.Set<Feature>().FirstAsync(feature => feature.Name == "feature-00");
        IQueryable<Feature> filtered = context.Set<Feature>().Where(feature => feature.Name != "feature-00");

        (IQueryable<Feature> _, PagingErrors.CursorNotFound? error) = await filtered.PageAsync(feature => feature.Name, false, feature => feature.Id, excluded.Id, 5, CancellationToken.None);

        // Was an empty page, which a client couldn't tell from the end of the list.
        error.Should().NotBeNull();
        error!.LastId.Should().Be(excluded.Id.ToString());
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(0, 1)]
    [InlineData(1000, 100)]
    public void Page_size_is_limited(int? requested, int expected)
    {
        IQueryableExtensions.ClampPageSize(requested).Should().Be(expected);
    }

    private static async Task<ApplicationDbContext> SeededContext()
    {
        ApplicationDbContext context = InMemoryContext();

        // Group has few values, so that sort has plenty of ties.
        for (int i = 0; i < 25; i++)
        {
            context.Add(Feature.Create(group: $"group-{i % 3}", name: $"feature-{i:00}"));
        }

        // The base method: ApplicationDbContext's own needs services these tests don't set up.
        await ((DbContext)context).SaveChangesAsync();

        return context;
    }

    private static async Task<List<string>> WalkAsync<TKey>(
        IQueryable<Feature> query,
        System.Linq.Expressions.Expression<Func<Feature, TKey>> sortKey,
        bool descending,
        Func<Feature, string> select)
    {
        const int pageSize = 7;

        List<string> results = new List<string>();
        FeatureId? cursor = null;

        while (true)
        {
            (IQueryable<Feature> pageQuery, PagingErrors.CursorNotFound? error) = await query.PageAsync(sortKey, descending, feature => feature.Id, cursor, pageSize, CancellationToken.None);

            error.Should().BeNull();
            List<Feature> page = await pageQuery.ToListAsync();

            results.AddRange(page.Select(select));

            if (page.Count < pageSize)
            {
                return results;
            }

            cursor = page[^1].Id;
        }
    }
}
