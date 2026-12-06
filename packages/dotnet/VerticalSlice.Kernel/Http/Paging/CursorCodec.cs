using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace VerticalSlice.Kernel;

/// <summary>
/// What a page cursor holds: the last row's ID, the sort it was read in, and a hash of the filters. Never the tenant or
/// the caller: those come from the token on every page, so a cursor can't be replayed into someone else's list.
/// </summary>
public sealed record PageCursor(string LastId, string Sort, string Filter);

/// <summary>Turns a <see cref="PageCursor"/> into an opaque, tamper-evident string and back.</summary>
public interface ICursorCodec
{
    string Encode(PageCursor cursor);

    /// <summary>The cursor in <paramref name="token"/>, or <see cref="PagingErrors.InvalidCursor"/> for one this server didn't issue.</summary>
    Outcome<PageCursor, PagingErrors.InvalidCursor> Decode(string token);
}

/// <summary>
/// Protects cursors with ASP.NET Data Protection, so they can't be read or altered by a client: base64 alone would let
/// a client edit the ID and walk the table. Keys rotate with the app's Data Protection keys.
/// </summary>
public sealed class DataProtectionCursorCodec(IDataProtectionProvider provider) : ICursorCodec
{
    private readonly IDataProtector _protector = provider.CreateProtector("VerticalSlice.Api.Paging.Cursor.v1");

    public string Encode(PageCursor cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(cursor);

        return Base64UrlEncode(_protector.Protect(json));
    }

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

    /// <summary>A short, stable hash of a list's filters, so a cursor can only be used with the filters it was issued for.</summary>
    public static string HashFilters(params ReadOnlySpan<object?> filters)
    {
        StringBuilder text = new StringBuilder();

        foreach (object? filter in filters)
            text.Append(filter?.ToString() ?? "∅").Append('\u001f');

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())), 0, 8);
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string text)
    {
        string padded = text.Replace('-', '+').Replace('_', '/');

        return Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '='));
    }
}
