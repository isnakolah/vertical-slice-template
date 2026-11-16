namespace VerticalSlice.Api;

[Options(nameof(RefreshTokenSettings))]
public sealed class RefreshTokenSettings
{
    public required double ExpiryDays { get; init; }
}