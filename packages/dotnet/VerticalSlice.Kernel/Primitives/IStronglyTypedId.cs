namespace VerticalSlice.Kernel;

/// <summary>
/// Cross-cutting abstraction for any strongly-typed ID (or raw ID internally).
/// Use this at app boundaries (logging, errors, telemetry).
/// </summary>
public interface IStronglyTypedId
{
    /// <summary>Gets the number the database stores. Clients get <see cref="ToString"/> instead.</summary>
    int Value { get; }

    /// <summary>Gets whether there's an ID at all.</summary>
    bool HasValue { get; }

    /// <summary>Returns the ID as clients see it, or an empty string if there's none.</summary>
    string ToString();
}
