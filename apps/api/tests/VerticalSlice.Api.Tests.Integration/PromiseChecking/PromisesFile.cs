namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>Reads <c>Features/Contract/promises.txt</c>: one <c>Type | promise</c> line for each promise, sorted.</summary>
public static class PromisesFile
{
    private static readonly Lazy<string[]> Lines = new(() =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Features", "Contract", "promises.txt")));

    /// <summary>Returns the promises listed for a type.</summary>
    /// <param name="typeName">The type's name, such as <c>"Todo"</c> or <c>"TodoCompleteCommand"</c>.</param>
    public static IReadOnlyList<string> For(string typeName) =>
    [
        .. Lines.Value
            .Select(line => line.Split(" | ", 2))
            .Where(parts => parts.Length == 2 && parts[0] == typeName)
            .Select(parts => parts[1]),
    ];
}
