namespace VerticalSlice.Kernel;

/// <summary>
/// The success value of an operation that has nothing to send back, such as a delete or a logout. The endpoint writer
/// answers it with <c>204 No Content</c>. A handler returns <see cref="Value"/>.
/// </summary>
public sealed record Done
{
    /// <summary>The single instance.</summary>
    public static readonly Done Value = new();

    private Done()
    {
    }
}
