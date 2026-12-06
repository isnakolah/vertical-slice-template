namespace VerticalSlice.Kernel;

/// <summary>
/// The rows of one page, still a query so the handler can project them, and what's needed to finish the page: the
/// limit, and the cursor to hand out for the next one.
/// </summary>
public sealed class PageQuery<T>
{
    private readonly int _limit;
    private readonly PageCursor _next;
    private readonly ICursorCodec _cursors;

    public PageQuery(IQueryable<T> rows, int limit, PageCursor next, ICursorCodec cursors)
    {
        Rows = rows;
        _limit = limit;
        _next = next;
        _cursors = cursors;
    }

    /// <summary>The page's rows in order, plus one more when another page follows.</summary>
    public IQueryable<T> Rows { get; }

    /// <summary>
    /// The page to send: at most the limit's items, and a <c>nextCursor</c> after the last of them only when the query
    /// found a row beyond it. An exactly full last page therefore ends the list without an extra empty request.
    /// </summary>
    public Page<TItem> ToPage<TItem>(IReadOnlyList<TItem> fetched, Func<TItem, string> idOf)
    {
        ArgumentNullException.ThrowIfNull(fetched);
        ArgumentNullException.ThrowIfNull(idOf);

        if (fetched.Count <= _limit)
            return new Page<TItem>(fetched, NextCursor: null);

        TItem[] items = fetched.Take(_limit).ToArray();

        return new Page<TItem>(items, _cursors.Encode(_next with { LastId = idOf(items[^1]) }));
    }
}
