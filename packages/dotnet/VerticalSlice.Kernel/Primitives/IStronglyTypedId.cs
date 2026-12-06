namespace VerticalSlice.Kernel;

/// <summary>
/// Cross-cutting abstraction for any strongly-typed ID (or raw ID internally).
/// Use this at app boundaries (logging, errors, telemetry).
/// </summary>
public interface IStronglyTypedId
{
   int Value { get; }
   bool HasValue { get; }

   string ToString();
}