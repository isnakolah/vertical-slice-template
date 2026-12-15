using System.Text.Json.Serialization;

namespace VerticalSlice.Kernel;

/// <summary>
/// One page of a collection: <c>{ "data": [...], "nextCursor": "..." }</c>. <see cref="NextCursor"/> is left out of the
/// response on the last page, never sent as null, so its absence is the only end-of-list signal. No total is sent.
/// </summary>
/// <param name="Data">The items of this page, at most the request's <c>limit</c>.</param>
/// <param name="NextCursor">The opaque cursor for the next page, or null on the last page.</param>
public sealed record Page<T>(
    IReadOnlyList<T> Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor);

/// <summary>Builds pages.</summary>
public static class Page
{
    /// <summary>A whole, small collection sent in one page: <c>{ "data": [...] }</c>, with no <c>nextCursor</c>.</summary>
    /// <param name="items">All the items.</param>
    public static Page<T> Of<T>(IReadOnlyList<T> items) => new(items, NextCursor: null);
}
