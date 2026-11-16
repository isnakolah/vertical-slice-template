using VerticalSlice.Api.Tests.Integration.Web;

namespace VerticalSlice.Api.Tests.Integration;

public abstract class IntegrationTestBase(
        CustomWebApplicationFactory factory
    ) : IClassFixture<CustomWebApplicationFactory>
{
    protected readonly HttpClient Client = factory.CreateClient();
}

public static class HttpClientExtensions
{
    public static void SetBearerToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
    }
}