namespace VerticalSlice.Kernel;

/// <summary>Strong entity tags (RFC 9110 §8.8.3) built from a version, and the <c>If-Match</c> check against them.</summary>
public static class ETag
{
    /// <summary>The strong tag for a version: the number in quotes, such as <c>"7"</c>.</summary>
    /// <param name="version">The resource's <see cref="IVersioned.Version"/>.</param>
    public static string Of(long version) => $"\"{version}\"";

    /// <summary>
    /// Checks a request's <c>If-Match</c> against the resource's current version. No header means the client didn't ask
    /// for a conditional update, so it passes; <c>*</c> passes for any existing resource. Otherwise one of the listed tags
    /// must equal the current one under strong comparison, so a weak tag (<c>W/"7"</c>) never matches.
    /// </summary>
    /// <param name="ifMatch">The request's <c>If-Match</c> header; null passes.</param>
    /// <param name="currentVersion">The resource's current version.</param>
    /// <returns>Null when the update may go ahead, or the 412 to answer with.</returns>
    public static RequestErrors.PreconditionFailed? Check(string? ifMatch, long currentVersion)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
            return null;

        string current = Of(currentVersion);

        foreach (string candidate in ifMatch.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (candidate == "*" || candidate == current)
                return null;
        }

        return new RequestErrors.PreconditionFailed();
    }

    /// <summary>Whether an <c>If-None-Match</c> header names the tag, so a GET can answer 304 Not Modified (weak comparison).</summary>
    /// <param name="ifNoneMatch">The request's <c>If-None-Match</c> header; null doesn't match.</param>
    /// <param name="etag">The current version's tag, from <see cref="Of"/>.</param>
    public static bool NoneMatchHits(string? ifNoneMatch, string etag)
    {
        if (string.IsNullOrWhiteSpace(ifNoneMatch))
            return false;

        foreach (string candidate in ifNoneMatch.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string opaque = candidate.StartsWith("W/", StringComparison.Ordinal) ? candidate[2..] : candidate;

            if (candidate == "*" || opaque == etag)
                return true;
        }

        return false;
    }
}
