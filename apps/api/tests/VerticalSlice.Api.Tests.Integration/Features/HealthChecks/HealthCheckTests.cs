using System.Net;

namespace VerticalSlice.Api.Tests.Integration.Features.HealthChecks;

public class HealthCheckTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = $"GET {Routes.Health} → 200 & Healthy")]
    public async Task Health_Returns_Healthy()
    {
        HttpResponseMessage response = await Client.GetAsync(Routes.Health);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        System.Text.Json.JsonElement body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();

        // An object, like every other success body, so a client parses every response the same way.
        body.GetProperty("status").GetString().Should().Be("Healthy");
    }
}