namespace VerticalSlice.Kernel;

/// <summary>
/// A list request: <c>?cursor=&amp;limit=&amp;sort=</c>. <see cref="Cursor"/> is a previous page's <c>nextCursor</c>,
/// <see cref="Limit"/> is 1 to 100 (default 20; larger values are lowered to 100), and <see cref="Sort"/> names a sort
/// field, with a leading <c>-</c> for descending. The handler answers with a <see cref="Page{T}"/>.
/// </summary>
public interface IPagedRequest
{
    string? Cursor { get; }
    int? Limit { get; }
    string? Sort { get; }
}

/// <summary>The paging rules every list shares.</summary>
public static class Paging
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    /// <summary>
    /// The page size to use: the default when none is asked for, and <see cref="MaxLimit"/> when more is. A client that
    /// asks for 500 gets 100 and a <c>nextCursor</c>, so following cursors works whatever the limit.
    /// </summary>
    public static int LimitOf(int? limit) => Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);

    /// <summary>
    /// The rules for a list request's paging members: a limit of at least 1, and a sort that's one of
    /// <paramref name="sortFields"/>, ascending or with a leading <c>-</c>.
    /// </summary>
    public static void Validate(Rules rules, int? limit, string? sort, params ReadOnlySpan<string> sortFields)
    {
        // No upper bound: LimitOf lowers a larger one to MaxLimit.
        rules.For(limit).GreaterThan(0, $"limit must be at least 1; more than {MaxLimit} is lowered to {MaxLimit}.");

        if (sort is null)
            return;

        string field = sort.StartsWith('-') ? sort[1..] : sort;
        bool known = false;

        foreach (string candidate in sortFields)
            known |= string.Equals(candidate, field, StringComparison.Ordinal);

        rules.For(sort).Must(known, "a known sort field", $"sort must be one of {string.Join(", ", sortFields.ToArray())}, optionally with a leading '-' for descending.");
    }
}

/// <summary>The order a list is read in: a field and a direction, from <c>sort=-createdAt</c>.</summary>
public readonly record struct SortOrder(string Field, bool Descending)
{
    /// <summary>Reads <c>sort</c>; <paramref name="fallback"/> when the client sent none.</summary>
    public static SortOrder Parse(string? sort, string fallback)
    {
        string value = string.IsNullOrWhiteSpace(sort)
            ? fallback
            : sort;

        return value.StartsWith('-')
            ? new SortOrder(value[1..], Descending: true)
            : new SortOrder(value, Descending: false);
    }

    public override string ToString() => Descending ? "-" + Field : Field;
}
