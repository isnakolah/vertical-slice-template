namespace VerticalSlice.Api;

public static class PagingErrors
{
    /// <summary>
    /// <c>lastId</c> names no row of this list: it was never one, it belongs to another organization, or it was
    /// removed for good. A row soft-deleted between pages still works. Start again from the first page.
    /// </summary>
    public sealed record CursorNotFound(string LastId)
        : ValidationError("paging.cursor_not_found", "lastId isn't a row of this list; request the first page again.", "lastId");
}
