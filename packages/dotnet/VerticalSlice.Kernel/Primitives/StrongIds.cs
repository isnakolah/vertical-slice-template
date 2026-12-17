namespace VerticalSlice.Kernel;

/// <summary>Provides the text clients see for strong IDs, in a form database queries leave to C#.</summary>
/// <remarks>
/// A view model's projection reads IDs with these instead of a cast to <see cref="string"/>. EF Core turns that cast
/// into a SQL <c>CAST</c> of the column, which sends clients the raw row number, such as <c>"8"</c>. It can't translate
/// these methods, so it reads the number and calls them in C#.
/// </remarks>
public static class StrongIds
{
    /// <summary>Returns the text clients see for an ID, or an empty string if there's none.</summary>
    /// <typeparam name="TId">The ID's type, declared with <see cref="StrongIdAttribute"/>.</typeparam>
    /// <param name="id">The ID to encode.</param>
    /// <example><code>Id = StrongIds.Encode(todo.Id), // "k5Yq2wLmR8x"</code></example>
    public static string Encode<TId>(TId id) where TId : struct, IStronglyTypedId => id.ToString();

    /// <summary>Returns the text clients see for an ID, or <see langword="null"/> if there's none.</summary>
    /// <typeparam name="TId">The ID's type, declared with <see cref="StrongIdAttribute"/>.</typeparam>
    /// <param name="id">The ID to encode, or <see langword="null"/>.</param>
    public static string? Encode<TId>(TId? id) where TId : struct, IStronglyTypedId => id?.ToString();
}
