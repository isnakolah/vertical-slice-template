namespace VerticalSlice.Api.Common.Services;

public sealed class UtcNowService : IDateTimeService
{
    public DateTime UtcNow { get; } = DateTime.UtcNow;
}
