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
    private static ApplicationDbContext SqlServerContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=unused").Options, null!, null!, null!);

    private static ApplicationDbContext InMemoryContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, null!, null!, null!);

    [Fact]
    public void Several_new_rows_of_a_type_can_be_added_to_one_context()
    {
        using var context = SqlServerContext();

        var add = () =>
        {
            context.Add(Feature.Create(group: "group", name: "first"));
            context.Add(Feature.Create(group: "group", name: "second"));
        };

        add.Should().NotThrow("each new row needs its own temporary key");
    }

    [Fact]
    public void Migrations_match_the_model()
    {
        using var context = SqlServerContext();

        context.Database.HasPendingModelChanges().Should().BeFalse("run 'dotnet ef migrations add' after changing the model");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paging_returns_every_row_once_in_order_when_sort_keys_are_unique(bool descending)
    {
        await using var context = await SeededContext();

        var names = await WalkAsync(context.Set<Feature>(), feature => feature.Name, descending, row => row.Name);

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
        await using var context = await SeededContext();

        var names = await WalkAsync(context.Set<Feature>(), feature => feature.Group, descending, row => row.Name);

        names.Should().HaveCount(25).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Paging_finds_nothing_after_a_cursor_outside_the_filter()
    {
        await using var context = await SeededContext();

        var excluded = await context.Set<Feature>().FirstAsync(feature => feature.Name == "feature-00");
        var filtered = context.Set<Feature>().Where(feature => feature.Name != "feature-00");

        var page = await filtered.PageAsync(feature => feature.Name, false, feature => feature.Id, excluded.Id, 5, CancellationToken.None);

        (await page.ToListAsync()).Should().BeEmpty();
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
        var context = InMemoryContext();

        // Group has few values, so that sort has plenty of ties.
        for (var i = 0; i < 25; i++)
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

        var results = new List<string>();
        FeatureId? cursor = null;

        while (true)
        {
            var page = await (await query.PageAsync(sortKey, descending, feature => feature.Id, cursor, pageSize, CancellationToken.None)).ToListAsync();

            results.AddRange(page.Select(select));

            if (page.Count < pageSize)
            {
                return results;
            }

            cursor = page[^1].Id;
        }
    }
}
