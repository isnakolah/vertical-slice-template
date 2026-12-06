namespace VerticalSlice.Kernel;

/// <summary>
/// Marks a <c>partial record struct</c> as a strongly typed ID: the generator writes it as a wrapper over
/// <see cref="Id"/>, with parsing, JSON, EF and type conversion, so an entity's ID can't be passed where another's
/// is expected.
/// <code>
/// [StrongId] public readonly partial record struct TodoId;
/// </code>
/// </summary>
[AttributeUsage(AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class StrongIdAttribute : Attribute
{
    /// <summary>Reserved for future use (e.g., control JSON shape). Currently JSON writes the Hashids string.</summary>
    public bool EmitJsonHash { get; init; } = true;
}
