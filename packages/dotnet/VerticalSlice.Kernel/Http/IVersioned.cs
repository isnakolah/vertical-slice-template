namespace VerticalSlice.Kernel;

/// <summary>
/// A row or resource with a version that changes on every save. An entity's version is its concurrency token; a view
/// model's is sent as its strong <c>ETag</c>, and a client sends it back in <c>If-Match</c> to update only that version.
/// </summary>
public interface IVersioned
{
    /// <summary>Gets the version, which the save sets to 1 and then increments on every change.</summary>
    long Version { get; }
}
