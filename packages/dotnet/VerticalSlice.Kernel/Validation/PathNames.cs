using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VerticalSlice.Kernel;

/// <summary>
/// Turns the C# expression a rule was written against, such as <c>this.Todo!.Title</c>, into the error key
/// clients see (<c>todo.title</c>, in the API's JSON casing) and the label messages use ("Title").
/// Only called for failures.
/// </summary>
internal static partial class PathNames
{
    /// <param name="bodyMember">A request's <c>[FromBody]</c> member: left out of the key when it comes first, since it's the JSON body itself.</param>
    public static string Key(string expression, int index, string? bodyMember = null)
    {
        string[] segments = Segments(expression);
        StringBuilder builder = new StringBuilder();
        int skip = bodyMember is not null && segments.Length > 0 && segments[0] == bodyMember ? 1 : 0;

        foreach (string? segment in segments.AsSpan(skip))
        {
            if (builder.Length > 0)
                builder.Append('.');

            builder.Append(JsonNamingPolicy.CamelCase.ConvertName(segment));
        }

        if (index >= 0)
            builder.Append('[').Append(index.ToString(CultureInfo.InvariantCulture)).Append(']');

        return builder.ToString();
    }

    /// <summary>"FirstName" gives "First name"; an item of Tags gives "Tags item 3".</summary>
    public static string Label(string? label, string expression, int index)
    {
        string name = label ?? Humanize(LastSegment(expression), startOfSentence: true);

        return index >= 0 ? $"{name} item {(index + 1).ToString(CultureInfo.InvariantCulture)}" : name;
    }

    /// <summary>
    /// How a compared-against value reads in a message: a sibling field or <c>rules.Today</c> by name
    /// ("start date", "today"), anything else, such as a constant or literal, by its value.
    /// </summary>
    public static string Describe<T>(string expression, T value)
    {
        string trimmed = expression.Replace("this.", "", StringComparison.Ordinal);
        bool isName = SimpleName().IsMatch(trimmed) || trimmed.StartsWith("rules.", StringComparison.Ordinal);

        if (isName)
            return Humanize(LastSegment(trimmed), startOfSentence: false);

        return value switch
        {
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTime time => time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            DateTimeOffset time => time.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value?.ToString() ?? "null",
        };
    }

    private static string[] Segments(string expression) =>
        expression
            .Replace("this.", "", StringComparison.Ordinal)
            .Replace("!", "", StringComparison.Ordinal)
            .Replace("?", "", StringComparison.Ordinal)
            .Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string LastSegment(string expression) =>
        Segments(expression) is [.., var last] ? last : expression;

    private static string Humanize(string identifier, bool startOfSentence)
    {
        MatchCollection words = Words().Matches(identifier);

        if (words.Count == 0)
            return identifier;

        StringBuilder builder = new StringBuilder();

        for (int i = 0; i < words.Count; i++)
        {
            string word = words[i].Value;
            bool isAcronym = word.Length > 1 && word.All(char.IsUpper);

            if (i > 0)
                builder.Append(' ');

            if (isAcronym)
                builder.Append(word);
            else if (i == 0 && startOfSentence)
                builder.Append(char.ToUpperInvariant(word[0])).Append(word.AsSpan(1).ToString().ToLowerInvariant());
            else
                builder.Append(word.ToLowerInvariant());
        }

        return builder.ToString();
    }

    // "URLPath" gives URL, Path; "FirstName" gives First, Name; "Line2" gives Line, 2.
    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+")]
    private static partial Regex Words();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex SimpleName();
}
