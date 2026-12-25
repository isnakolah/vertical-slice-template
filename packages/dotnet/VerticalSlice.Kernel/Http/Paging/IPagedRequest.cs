using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace VerticalSlice.Kernel;

/// <summary>
/// A list request: <c>?cursor=&amp;limit=&amp;sort=</c>. <see cref="Cursor"/> is a previous page's <c>nextCursor</c>,
/// <see cref="Limit"/> is 1 to 100 (default 20; larger values are lowered to 100), and <see cref="Sort"/> names a sort
/// field, with a leading <c>-</c> for descending. The handler answers with a <see cref="Page{T}"/>.
/// </summary>
/// <remarks>An endpoint's request implements <see cref="IPagedRequest{TSelf, TRow}"/>, which adds the sorts it offers.</remarks>
public interface IPagedRequest
{
    /// <summary>Gets the previous page's <c>nextCursor</c>, or null for the first page.</summary>
    string? Cursor { get; }

    /// <summary>Gets the number of items asked for, or null for the default.</summary>
    int? Limit { get; }

    /// <summary>Gets the sort asked for, such as <c>-createdAt</c>, or null for the default.</summary>
    string? Sort { get; }
}

/// <summary>A list endpoint's request, with the sorts it offers.</summary>
/// <typeparam name="TSelf">The request itself.</typeparam>
/// <typeparam name="TRow">The entity the list reads.</typeparam>
/// <remarks>
/// Every other member is a filter, and a cursor only works with the filters it was issued for. Check the limit and the sort
/// in <c>Validate</c>, before the rules of the filters.
/// </remarks>
/// <example>
/// <code>
/// public void Validate(Rules rules) => rules.Paging(this);
/// </code>
/// </example>
public interface IPagedRequest<TSelf, TRow> : IPagedRequest, IValidatable
    where TSelf : IPagedRequest<TSelf, TRow>
{
    /// <summary>The sorts the list offers, and the default.</summary>
    static abstract SortKeys<TRow> Sorts { get; }
}

/// <summary>The paging rules every list shares.</summary>
public static class Paging
{
    /// <summary>The default page size.</summary>
    public const int DefaultLimit = 20;

    /// <summary>The maximum page size. A larger limit is lowered to it.</summary>
    public const int MaxLimit = 100;

    /// <summary>Returns the page size to use, between 1 and <see cref="MaxLimit"/>.</summary>
    /// <param name="limit">The limit asked for, or null for <see cref="DefaultLimit"/>.</param>
    public static int LimitOf(int? limit) => Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);

    /// <summary>
    /// The rules for a list request's paging members: a limit of at least 1, and a sort that's one of
    /// <paramref name="sortFields"/>, ascending or with a leading <c>-</c>.
    /// </summary>
    /// <param name="rules">The rules to add to.</param>
    /// <param name="limit">The limit to check; null passes.</param>
    /// <param name="sort">The sort to check, such as <c>-createdAt</c>; null passes.</param>
    /// <param name="sortFields">The fields the list can be sorted by, case-sensitive.</param>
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

        if (!known)
            rules.Add(nameof(sort), $"sort must be one of {string.Join(", ", sortFields.ToArray())}, optionally with a leading '-' for descending.");
    }

    /// <inheritdoc cref="Validate(Rules, int?, string?, ReadOnlySpan{string})"/>
    public static void Validate(Rules rules, int? limit, string? sort, IReadOnlyList<string> sortFields) =>
        Validate(rules, limit, sort, sortFields.ToArray().AsSpan());

    /// <summary>Returns a hash of a list request's filters, which ties a cursor to them.</summary>
    /// <param name="request">The list request.</param>
    /// <remarks>The filters are the public settable members other than <c>Cursor</c>, <c>Limit</c> and <c>Sort</c>.</remarks>
    public static string HashRequestFilters(IPagedRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        PropertyInfo[] filters = FilterMembers.GetOrAdd(request.GetType(), static type => type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetIndexParameters().Length == 0 && property.SetMethod is { IsPublic: true } && !PagingMembers.Contains(property.Name))
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .ToArray());

        return HashFilterValues([.. filters.Select(property => property.GetValue(request))]);
    }

    /// <summary>A short, stable hash of filter values. <see cref="HashRequestFilters"/> is the usual way to get one.</summary>
    /// <param name="filters">The values to hash. Their order matters.</param>
    public static string HashFilterValues(params ReadOnlySpan<object?> filters)
    {
        StringBuilder text = new StringBuilder();

        foreach (object? filter in filters)
            text.Append(FormatFilterValue(filter)).Append('\u001f');

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())), 0, 8);
    }

    private static readonly HashSet<string> PagingMembers = [nameof(IPagedRequest.Cursor), nameof(IPagedRequest.Limit), nameof(IPagedRequest.Sort)];
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> FilterMembers = new ConcurrentDictionary<Type, PropertyInfo[]>();

    private static string FormatFilterValue(object? value) => value switch
    {
        null => "∅",
        string text => text,
        IEnumerable items => "[" + string.Join('\u001e', items.Cast<object?>().Select(FormatFilterValue)) + "]",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "∅",
    };
}

/// <summary>The paging rules, written as <c>rules.Paging(this)</c>.</summary>
public static class PagingRules
{
    /// <summary>Adds the rules for a list request's limit and sort. Call it from the request's <c>Validate</c>.</summary>
    /// <param name="rules">The rules to add to.</param>
    /// <param name="request">The list request, usually <c>this</c>.</param>
    public static void Paging<TSelf, TRow>(this Rules rules, IPagedRequest<TSelf, TRow> request)
        where TSelf : IPagedRequest<TSelf, TRow>
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(request);

        // Qualified, because Paging alone is this method.
        VerticalSlice.Kernel.Paging.Validate(rules, request.Limit, request.Sort, TSelf.Sorts.Fields);
    }
}

/// <summary>The order a list is read in: a field and a direction, from <c>sort=-createdAt</c>.</summary>
/// <param name="Field">The field as clients write it, without the <c>-</c>: <c>createdAt</c>.</param>
/// <param name="Descending">Highest or newest first. The ID that breaks ties follows the same direction.</param>
public readonly record struct SortOrder(string Field, bool Descending)
{
    /// <summary>Reads <c>sort</c>; <paramref name="fallback"/> when the client sent none.</summary>
    /// <param name="sort">The sort to read, such as <c>-createdAt</c>.</param>
    /// <param name="fallback">The sort to use if <paramref name="sort"/> is null or empty.</param>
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
