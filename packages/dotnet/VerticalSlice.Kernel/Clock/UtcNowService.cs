namespace VerticalSlice.Kernel;

public sealed class UtcNowService : IDateTimeService
{
    public DateTime UtcNow { get; } = DateTime.UtcNow;
}
