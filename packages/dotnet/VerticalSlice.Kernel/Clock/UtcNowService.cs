namespace VerticalSlice.Kernel;

/// <summary>The real time, read once when this is created: once per request, as it's registered per scope.</summary>
public sealed class UtcNowService : IDateTimeService
{
    /// <inheritdoc/>
    public DateTime UtcNow { get; } = DateTime.UtcNow;
}
