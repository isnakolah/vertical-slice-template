using System.Text.RegularExpressions;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Pieces of SQL as the app's database provider writes them, for tests that read what <c>ToQueryString()</c> sends.
/// Each test states what a query must say once, and this says how the provider spells it.
/// </summary>
internal static partial class Sql
{
#if (UseSqlServer)
    /// <summary>A table or column name.</summary>
    public static string Name(string name) => $"[{name}]";

    /// <summary>A column of the table a query calls <paramref name="alias"/>.</summary>
    public static string Column(string alias, string name) => $"[{alias}].[{name}]";

    /// <summary>A string constant.</summary>
    public static string Text(string value) => $"N'{value}'";

    /// <summary>A test that the bool column <paramref name="name"/> of any table is true.</summary>
    public static Regex IsTrue(string name) => new($@"\[\w+\]\.\[{name}\] = CAST\(1 AS bit\)");

    /// <summary>A test that a bool column is false.</summary>
    public static string IsFalse(string alias, string name) => $"{Column(alias, name)} = CAST(0 AS bit)";

    /// <summary>The line that gives the parameter <paramref name="name"/> its value, which it captures as "value".</summary>
    public static Regex ParameterValue(string name) => new($@"^DECLARE @{name} int = (?<value>\d+);", RegexOptions.Multiline);

    /// <summary>Every line that gives a parameter its value.</summary>
    public static Regex ParameterLines() => DeclareLines();

    [GeneratedRegex(@"^DECLARE .*$", RegexOptions.Multiline)]
    private static partial Regex DeclareLines();
#elif (UsePostgres)
    /// <summary>A table or column name.</summary>
    public static string Name(string name) => $"\"{name}\"";

    /// <summary>A column of the table a query calls <paramref name="alias"/>.</summary>
    public static string Column(string alias, string name) => $"{alias}.\"{name}\"";

    /// <summary>A string constant.</summary>
    public static string Text(string value) => $"'{value}'";

    /// <summary>A test that the bool column <paramref name="name"/> of any table is true: the column alone, as a condition.</summary>
    public static Regex IsTrue(string name) => new($@"(WHERE|AND|OR|\() \w+\.""{name}""(?!\s*(=|<>|IS))");

    /// <summary>A test that a bool column is false.</summary>
    public static string IsFalse(string alias, string name) => $"NOT ({Column(alias, name)})";

    /// <summary>The line that gives the parameter <paramref name="name"/> its value, which it captures as "value".</summary>
    public static Regex ParameterValue(string name) => new($@"^-- @{name}='(?<value>\d+)'", RegexOptions.Multiline);

    /// <summary>Every line that gives a parameter its value.</summary>
    public static Regex ParameterLines() => CommentLines();

    [GeneratedRegex(@"^-- @.*$", RegexOptions.Multiline)]
    private static partial Regex CommentLines();
#elif (UseSqlite)
    /// <summary>A table or column name.</summary>
    public static string Name(string name) => $"\"{name}\"";

    /// <summary>A column of the table a query calls <paramref name="alias"/>.</summary>
    public static string Column(string alias, string name) => $"\"{alias}\".\"{name}\"";

    /// <summary>A string constant.</summary>
    public static string Text(string value) => $"'{value}'";

    /// <summary>A test that the bool column <paramref name="name"/> of any table is true: the column alone, as a condition.</summary>
    public static Regex IsTrue(string name) => new($@"(WHERE|AND|OR|\() ""\w+""\.""{name}""(?!\s*(=|<>|IS))");

    /// <summary>A test that a bool column is false.</summary>
    public static string IsFalse(string alias, string name) => $"NOT ({Column(alias, name)})";

    /// <summary>The line that gives the parameter <paramref name="name"/> its value, which it captures as "value".</summary>
    public static Regex ParameterValue(string name) => new($@"^\.param set @{name} (?<value>\d+)", RegexOptions.Multiline);

    /// <summary>Every line that gives a parameter its value.</summary>
    public static Regex ParameterLines() => ParamLines();

    [GeneratedRegex(@"^\.param set .*$", RegexOptions.Multiline)]
    private static partial Regex ParamLines();
#endif
}
