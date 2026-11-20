using System.Text.RegularExpressions;

namespace VerticalSlice.Api;

/// <summary>
/// Rules for text. Each one except <see cref="NotEmpty"/> passes a null or empty value, so an optional field
/// is only checked when it's given: add <c>NotEmpty()</c> first to make it required.
/// </summary>
/// <remarks>
/// A rule returns the field untouched when it passes, and only builds its message on failure. Write your
/// own the same way, as an extension method on <see cref="Field{T}"/>, and it reads like these.
/// </remarks>
public static class StringRules
{
    public static Field<string?> NotEmpty(this Field<string?> field, string? message = null) =>
        field.Check(!string.IsNullOrWhiteSpace(field.Value), "must not be empty", message);

    public static Field<string?> MaxLength(this Field<string?> field, int max, string? message = null) =>
        field.HasFailed || field.Value is null || field.Value.Length <= max
            ? field
            : field.Fail($"must be {max} characters or fewer", message);

    public static Field<string?> MinLength(this Field<string?> field, int min, string? message = null) =>
        field.HasFailed || string.IsNullOrEmpty(field.Value) || field.Value.Length >= min
            ? field
            : field.Fail($"must be at least {min} characters", message);

    public static Field<string?> Length(this Field<string?> field, int min, int max, string? message = null) =>
        field.HasFailed || string.IsNullOrEmpty(field.Value) || field.Value.Length is var length && length >= min && length <= max
            ? field
            : field.Fail($"must be {min} to {max} characters", message);

    /// <summary>Pass a <see cref="GeneratedRegexAttribute"/> pattern: it's compiled once, at build time.</summary>
    public static Field<string?> Matches(this Field<string?> field, Regex pattern, string requirement = "is not in the correct format", string? message = null) =>
        field.Check(string.IsNullOrEmpty(field.Value) || pattern.IsMatch(field.Value), requirement, message);

    /// <summary>
    /// Something, an @, and a domain with a dot in it. Whether it exists is for a confirmation email to find out.
    /// Spaces around it are ignored, as pasted text often has them: trim the value before you store or compare it.
    /// </summary>
    public static Field<string?> Email(this Field<string?> field, string? message = null) =>
        field.Check(string.IsNullOrEmpty(field.Value) || IsEmail(field.Value.AsSpan().Trim()), "must be a valid email address", message);

    /// <summary>E.164: an optional +, then up to 15 digits, not starting with 0. Spaces around it are ignored, as for <see cref="Email"/>.</summary>
    public static Field<string?> PhoneNumber(this Field<string?> field, string? message = null) =>
        field.Check(string.IsNullOrEmpty(field.Value) || IsPhoneNumber(field.Value.AsSpan().Trim()), "must be a valid phone number", message);

    /// <summary>An absolute http or https URL, such as a redirect or an image a browser will load.</summary>
    public static Field<string?> Url(this Field<string?> field, string? message = null) =>
        field.Check(
            string.IsNullOrEmpty(field.Value)
            || Uri.TryCreate(field.Value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
            "must be an absolute http or https URL",
            message);

    // Plain loops rather than regular expressions: these run on every request with the field.
    private static bool IsEmail(ReadOnlySpan<char> value)
    {
        var at = value.IndexOf('@');

        if (at <= 0 || value.LastIndexOf('@') != at || value.ContainsAny(' ', '\t', '\n'))
            return false;

        var domain = value[(at + 1)..];
        var dot = domain.LastIndexOf('.');

        return dot > 0 && dot < domain.Length - 1;
    }

    private static bool IsPhoneNumber(ReadOnlySpan<char> value)
    {
        var digits = value is ['+', .. var rest] ? rest : value;

        return digits.Length is >= 2 and <= 15 && digits[0] is >= '1' and <= '9' && !digits.ContainsAnyExceptInRange('0', '9');
    }
}
