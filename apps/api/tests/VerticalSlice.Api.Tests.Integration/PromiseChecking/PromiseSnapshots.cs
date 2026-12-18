using System.Runtime.CompilerServices;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>
/// Reads and keeps each type's promise snapshot: <c>Features/Contract/Promises/&lt;Type&gt;.txt</c>, one promise a line, in
/// ordinal order. A snapshot is the reviewable record of what its type promises, so a change to one shows in review.
/// </summary>
/// <remarks>
/// Outside CI, <see cref="Record"/> adds a promise a snapshot is missing to the file in the source tree, so nobody pastes
/// lines by hand: commit what the tests add. On CI (<c>CI=true</c>) it writes nothing, and the missing lines fail the test.
/// Nothing here ever removes or changes a line. A promise that's no longer made is a change to who may do what, and only a
/// person approves removing it. See <c>docs/adr/0010-promises.md</c>.
/// </remarks>
public static class PromiseSnapshots
{
    private static readonly Lock Writing = new();

    /// <summary>Gets whether the tests may add missing promises to the snapshots: everywhere but CI.</summary>
    public static bool CanWrite { get; } = !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    // The source tree when the tests run from it, so lines just written are read back and a deleted snapshot is gone;
    // otherwise the copy built next to the tests.
    private static string Folder { get; } = Directory.Exists(SourceFolder())
        ? SourceFolder()
        : Path.Combine(AppContext.BaseDirectory, "Features", "Contract", "Promises");

    /// <summary>Returns the promises a type's snapshot lists, or none when it has no snapshot.</summary>
    /// <param name="typeName">The type's name, such as <c>"Todo"</c> or <c>"TodoCompleteCommand"</c>.</param>
    public static IReadOnlyList<string> For(string typeName)
    {
        string path = PathOf(typeName);

        lock (Writing)
            return File.Exists(path) ? [.. File.ReadAllLines(path).Where(line => line.Length > 0)] : [];
    }

    /// <summary>Returns the name of each type that has a snapshot.</summary>
    public static IReadOnlyList<string> Types() =>
        [.. Directory.EnumerateFiles(Folder, "*.txt").Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal)];

    /// <summary>Adds the promises a type makes that its snapshot doesn't list yet, where the snapshots may be written.</summary>
    /// <param name="typeName">The type's name, such as <c>"TodoCompleteCommand"</c>.</param>
    /// <param name="made">Every promise the type makes, as its lines read.</param>
    /// <returns>The promises still missing from the snapshot: none once they're written, and all of them on CI.</returns>
    public static IReadOnlyList<string> Record(string typeName, IEnumerable<string> made)
    {
        string[] missing = [.. made.Except(For(typeName)).Distinct().Order(StringComparer.Ordinal)];

        if (missing.Length == 0 || !CanWrite)
            return missing;

        lock (Writing)
        {
            string path = PathOf(typeName);
            string[] listed = File.Exists(path) ? File.ReadAllLines(path) : [];
            string[] lines = [.. listed.Concat(missing).Where(line => line.Length > 0).Distinct().Order(StringComparer.Ordinal)];

            Directory.CreateDirectory(Folder);
            File.WriteAllText(path, string.Concat(lines.Select(line => line + "\n")));
        }

        return [];
    }

    private static string PathOf(string typeName) => Path.Combine(Folder, $"{typeName}.txt");

    private static string SourceFolder([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "Features", "Contract", "Promises"));
}
