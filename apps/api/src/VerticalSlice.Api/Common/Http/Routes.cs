namespace VerticalSlice.Api;

public partial class Routes
{
    /// <summary>The health check, <c>GET /health</c>. Outside <c>/api</c>: it's for whatever runs the server, not for clients.</summary>
    public const string Health = "health";
}