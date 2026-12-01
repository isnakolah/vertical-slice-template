using System.Net;

namespace VerticalSlice.Api.Tests.Integration.Features.HealthChecks;

public class HealthCheckTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = $"GET {Routes.Health} → 200 & Healthy")]
    public async Task Health_Returns_Healthy()
    {
        HttpResponseMessage response = await Client.GetAsync(Routes.Health);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        string? text = await response.Content.ReadFromJsonAsync<string>();

        text.Should().Be("Healthy");
    }
}