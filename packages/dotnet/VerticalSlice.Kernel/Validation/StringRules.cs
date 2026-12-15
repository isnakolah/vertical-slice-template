using System.Text.RegularExpressions;

namespace VerticalSlice.Kernel;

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
    extension(Field<string?> field)
    {
        /// <summary>Makes the text required: null, <c>""</c> and whitespace fail, with "must not be empty".</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> NotEmpty(string? message = null) =>
            field.Check(!string.IsNullOrWhiteSpace(field.Value), "must not be empty", message);

        /// <summary>At most <paramref name="max"/> characters.</summary>
        /// <param name="max">The maximum number of characters, inclusive, such as <c>TodoLimits.TitleMaxLength</c>.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> MaxLength(int max, string? message = null) =>
            field.HasFailed || field.Value is null || field.Value.Length <= max
                ? field
                : field.Fail($"must be {max} characters or fewer", message);

        /// <summary>At least <paramref name="min"/> characters, when there's any text.</summary>
        /// <param name="min">The minimum number of characters, inclusive. Empty text passes.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> MinLength(int min, string? message = null) =>
            field.HasFailed || string.IsNullOrEmpty(field.Value) || field.Value.Length >= min
                ? field
                : field.Fail($"must be at least {min} characters", message);

        /// <summary>Between <paramref name="min"/> and <paramref name="max"/> characters, when there's any text.</summary>
        /// <param name="min">The minimum number of characters, inclusive. Empty text passes.</param>
        /// <param name="max">The maximum number of characters, inclusive.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> Length(int min, int max, string? message = null) =>
            field.HasFailed || string.IsNullOrEmpty(field.Value) || field.Value.Length is var length && length >= min && length <= max
                ? field
                : field.Fail($"must be {min} to {max} characters", message);

        /// <summary>Text in the format <paramref name="pattern"/> describes.</summary>
        /// <param name="pattern">The regular expression to match, anchored with <c>^</c> and <c>$</c>.</param>
        /// <param name="requirement">What the text must be, such as <c>"must be lowercase letters and hyphens"</c>.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> Matches(Regex pattern, string requirement = "is not in the correct format", string? message = null) =>
            field.Check(string.IsNullOrEmpty(field.Value) || pattern.IsMatch(field.Value), requirement, message);

        /// <summary>
        /// Something, an @, and a domain with a dot in it. Whether it exists is for a confirmation email to find out.
        /// Spaces around it are ignored, as pasted text often has them: trim the value before you store or compare it.
        /// </summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> Email(string? message = null) =>
            field.Check(string.IsNullOrEmpty(field.Value) || IsEmail(field.Value.AsSpan().Trim()), "must be a valid email address", message);

        /// <summary>E.164: an optional +, then up to 15 digits, not starting with 0. Spaces around it are ignored, as for <see cref="Email"/>.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> PhoneNumber(string? message = null) =>
            field.Check(string.IsNullOrEmpty(field.Value) || IsPhoneNumber(field.Value.AsSpan().Trim()), "must be a valid phone number", message);

        /// <summary>An absolute http or https URL, such as a redirect or an image a browser will load.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<string?> Url(string? message = null) =>
            field.Check(
                string.IsNullOrEmpty(field.Value)
                || Uri.TryCreate(field.Value, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
                "must be an absolute http or https URL",
                message);
    }

    // Plain loops rather than regular expressions: these run on every request with the field.
    private static bool IsEmail(ReadOnlySpan<char> value)
    {
        int at = value.IndexOf('@');

        if (at <= 0 || value.LastIndexOf('@') != at || value.ContainsAny(' ', '\t', '\n'))
            return false;

        ReadOnlySpan<char> domain = value[(at + 1)..];
        int dot = domain.LastIndexOf('.');

        return dot > 0 && dot < domain.Length - 1;
    }

    private static bool IsPhoneNumber(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> digits = value is ['+', .. var rest] ? rest : value;

        return digits.Length is >= 2 and <= 15 && digits[0] is >= '1' and <= '9' && !digits.ContainsAnyExceptInRange('0', '9');
    }
}
