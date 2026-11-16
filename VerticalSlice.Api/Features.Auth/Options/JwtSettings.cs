namespace VerticalSlice.Api;

[Options(nameof(JwtSettings))]
public class JwtSettings
{
    public required string Secret { get; init; }
    public required string Issuer { get; init; }
    public required string Audience { get; init; }
    public required double ExpiryMinutes { get; init; }
}