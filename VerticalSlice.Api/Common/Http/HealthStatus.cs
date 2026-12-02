namespace VerticalSlice.Api;

/// <summary>What <c>GET /health</c> answers with: <c>{ "status": "Healthy" }</c>, an object like every other success body.</summary>
public sealed record HealthStatus(string Status)
{
    public static readonly HealthStatus Healthy = new HealthStatus("Healthy");
}
