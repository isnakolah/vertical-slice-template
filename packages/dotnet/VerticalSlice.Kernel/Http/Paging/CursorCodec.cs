using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace VerticalSlice.Kernel;

/// <summary>
/// What a page cursor holds: the last row's ID, the sort it was read in, and a hash of the filters. Never the tenant or
/// the caller: those come from the token on every page, so a cursor can't be replayed into someone else's list.
/// </summary>
/// <param name="LastId">The ID of the last row sent.</param>
/// <param name="Sort">The sort the page was read in, such as <c>-createdAt</c>.</param>
/// <param name="Filter">The hash of the filters, from <see cref="Paging.HashRequestFilters"/>.</param>
public sealed record PageCursor(string LastId, string Sort, string Filter);

/// <summary>Turns a <see cref="PageCursor"/> into an opaque, tamper-evident string and back.</summary>
public interface ICursorCodec
{
    /// <summary>Encodes a cursor as URL-safe text.</summary>
    /// <param name="cursor">The cursor to encode.</param>
    string Encode(PageCursor cursor);

    /// <summary>The cursor in <paramref name="token"/>, or <see cref="PagingErrors.InvalidCursor"/> for one this server didn't issue.</summary>
    /// <param name="token">The text to decode.</param>
    Outcome<PageCursor, PagingErrors.InvalidCursor> Decode(string token);
}

/// <summary>
/// Protects cursors with ASP.NET Data Protection, so they can't be read or altered by a client: base64 alone would let
/// a client edit the ID and walk the table. Keys rotate with the app's Data Protection keys.
/// </summary>
/// <param name="provider">The Data Protection provider, whose keys every server must share.</param>
public sealed class DataProtectionCursorCodec(IDataProtectionProvider provider) : ICursorCodec
{
    private readonly IDataProtector _protector = provider.CreateProtector("VerticalSlice.Api.Paging.Cursor.v1");

    /// <inheritdoc/>
    public string Encode(PageCursor cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(cursor);

        return Base64UrlEncode(_protector.Protect(json));
    }

    /// <inheritdoc/>
    [ErrorAdapter]
    public Outcome<PageCursor, PagingErrors.InvalidCursor> Decode(string token)
    {
        try
        {
            byte[] json = _protector.Unprotect(Base64UrlDecode(token));

            return JsonSerializer.Deserialize<PageCursor>(json) is { } cursor
                ? cursor
                : new PagingErrors.InvalidCursor();
        }
        catch (FormatException)
        {
            return new PagingErrors.InvalidCursor();
        }
        catch (CryptographicException)
        {
            return new PagingErrors.InvalidCursor();
        }
        catch (JsonException)
        {
            return new PagingErrors.InvalidCursor();
        }
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string text)
    {
        string padded = text.Replace('-', '+').Replace('_', '/');

        return Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '='));
    }
}
