namespace VerticalSlice.Kernel;

/// <summary>What a list can refuse about a page. Every paged handler's outcome lists it.</summary>
public static class PagingErrors
{
    /// <summary>
    /// <c>cursor</c> isn't one this list handed out: it was altered, it's from another list or another sort, the filters
    /// changed since it was issued, or the row it points after was removed for good. Request the first page again.
    /// </summary>
    public sealed record InvalidCursor()
        : ValidationError("paging.invalid_cursor", "The cursor isn't valid", "cursor")
    {
        public override string Detail => "The cursor isn't one this list issued for this sort and these filters. Leave cursor out to get the first page, then follow nextCursor.";
    }
}
