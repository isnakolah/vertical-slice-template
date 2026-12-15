namespace VerticalSlice.Kernel;

/// <summary>Provides the current time, which tests can replace.</summary>
public interface IDateTimeService
{
    /// <summary>Gets the current time, in UTC. It stays the same for a whole request.</summary>
    DateTime UtcNow { get; }
}
