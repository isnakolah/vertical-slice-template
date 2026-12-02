namespace VerticalSlice.Api;

public static class PagingErrors
{
    /// <summary>
    /// <c>cursor</c> isn't one this list handed out: it was altered, it's from another list or another sort, the filters
    /// changed since it was issued, or the row it points after was removed for good. Request the first page again.
    /// </summary>
    public sealed record InvalidCursor()
        : ValidationError("paging.invalid_cursor", "The cursor isn't valid for this list, sort and filters. Request the first page again.", "cursor");
}
