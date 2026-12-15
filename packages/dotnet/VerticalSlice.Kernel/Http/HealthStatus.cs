namespace VerticalSlice.Kernel;

/// <summary>What <c>GET /health</c> answers with: <c>{ "status": "Healthy" }</c>, an object like every other success body.</summary>
/// <param name="Status">The status text.</param>
public sealed record HealthStatus([property: Example("Healthy")] string Status)
{
    /// <summary>The healthy status.</summary>
    public static readonly HealthStatus Healthy = new HealthStatus("Healthy");
}
