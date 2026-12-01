namespace VerticalSlice.Api.Tests.Integration;

public abstract class IntegrationTestBase(
        CustomWebApplicationFactory factory
    ) : IClassFixture<CustomWebApplicationFactory>
{
    protected readonly HttpClient Client = factory.CreateClient();
}

public static class HttpClientExtensions
{
    extension(HttpClient client)
    {
        public void SetBearerToken(string token)
        {
            client.DefaultRequestHeaders.Authorization = 
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }
    }
}