using VerticalSlice.Api.Features.FeatureManagement.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Covers behaviour the in-memory database hides or that only shows on stored data: the relational provider's temporary
/// keys, migrations staying in step with the model, and paging across pages.
/// </summary>
public class PersistenceTests
{
    // Relational contexts are only used offline here: nothing below opens a connection.
    private static ApplicationDbContext RelationalContext() => TestDbContexts.Relational();

    private static ApplicationDbContext InMemoryContext() => TestDbContexts.InMemory();

    [Fact]
    public void Several_new_rows_of_a_type_can_be_added_to_one_context()
    {
        using ApplicationDbContext context = RelationalContext();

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
        using ApplicationDbContext context = RelationalContext();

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
    public async Task Paging_after_a_cursor_outside_the_filter_is_InvalidCursor()
    {
        await using ApplicationDbContext context = await SeededContext();
        SortOrder byName = new SortOrder("name", Descending: false);

        // A cursor after feature-00, the first row by name, handed out by the unfiltered list.
        string cursor = await FirstCursorAsync(context.Set<Feature>(), byName);
        IQueryable<Feature> filtered = context.Set<Feature>().Where(feature => feature.Name != "feature-00");

        (PageQuery<Feature> _, PagingErrors.InvalidCursor? error) = await filtered.PageAsync(
            request: new PageRequest(cursor, Limit: 5),
            sort: byName,
            filter: "",
            cursors: Cursors,
            sortKey: feature => feature.Name,
            idSelector: feature => feature.Id,
            cancellationToken: CancellationToken.None);

        // Was an empty page, which a client couldn't tell from the end of the list.
        error.Should().NotBeNull();
    }

    [Fact]
    public async Task A_cursor_is_refused_for_another_sort_or_other_filters_or_when_tampered_with()
    {
        await using ApplicationDbContext context = await SeededContext();
        SortOrder byName = new SortOrder("name", Descending: false);
        string cursor = await FirstCursorAsync(context.Set<Feature>(), byName);

        async Task<PagingErrors.InvalidCursor?> Page(string token, SortOrder sort, string filter)
        {
            (PageQuery<Feature> _, PagingErrors.InvalidCursor? error) = await context.Set<Feature>().PageAsync(
                request: new PageRequest(token, Limit: 5),
                sort: sort,
                filter: filter,
                cursors: Cursors,
                sortKey: feature => feature.Name,
                idSelector: feature => feature.Id,
                cancellationToken: CancellationToken.None);

            return error;
        }

        (await Page(cursor, byName, filter: "")).Should().BeNull("the cursor was made for this list");
        (await Page(cursor, byName with { Descending = true }, filter: "")).Should().NotBeNull("a cursor holds the sort it was made for");
        (await Page(cursor, byName, Paging.HashFilterValues("other"))).Should().NotBeNull("a cursor holds the filters it was made for");
        (await Page(cursor[..^2] + "xx", byName, filter: "")).Should().NotBeNull("a cursor is authenticated, so an edited one can't be read");
        (await Page("not-a-cursor", byName, filter: "")).Should().NotBeNull();
    }

    [Theory]
    [InlineData(null, 20)]
    [InlineData(0, 1)]
    [InlineData(1000, 100)]
    public void Page_size_is_limited(int? requested, int expected)
    {
        Paging.LimitOf(requested).Should().Be(expected);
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
        SortOrder sort = new SortOrder("key", descending);
        List<string> results = new List<string>();
        string? cursor = null;

        while (true)
        {
            (PageQuery<Feature> pageQuery, PagingErrors.InvalidCursor? error) = await query.PageAsync(
                request: new PageRequest(cursor, Limit: 7),
                sort: sort,
                filter: "",
                cursors: Cursors,
                sortKey: sortKey,
                idSelector: feature => feature.Id,
                cancellationToken: CancellationToken.None);

            error.Should().BeNull();
            Page<Feature> page = pageQuery.ToPage(await pageQuery.Rows.ToListAsync(), feature => feature.Id.ToString());

            results.AddRange(page.Data.Select(select));

            if (page.NextCursor is null)
            {
                return results;
            }

            cursor = page.NextCursor;
        }
    }

    private static async Task<string> FirstCursorAsync(IQueryable<Feature> query, SortOrder sort)
    {
        (PageQuery<Feature> pageQuery, PagingErrors.InvalidCursor? _) = await query.PageAsync(
            request: new PageRequest(Cursor: null, Limit: 1),
            sort: sort,
            filter: "",
            cursors: Cursors,
            sortKey: feature => feature.Name,
            idSelector: feature => feature.Id,
            cancellationToken: CancellationToken.None);

        return pageQuery.ToPage(await pageQuery.Rows.ToListAsync(), feature => feature.Id.ToString()).NextCursor!;
    }

    private static readonly ICursorCodec Cursors = new DataProtectionCursorCodec(new EphemeralDataProtectionProvider());

    private sealed record PageRequest(string? Cursor, int? Limit, string? Sort = null) : IPagedRequest;
}
