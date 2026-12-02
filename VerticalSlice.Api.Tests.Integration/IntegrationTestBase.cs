namespace VerticalSlice.Api.Tests.Integration;

public abstract class IntegrationTestBase(
        CustomWebApplicationFactory factory
    ) : IClassFixture<CustomWebApplicationFactory>
{
    protected readonly HttpClient Client = factory.CreateClient();

    /// <summary>Registers a user and makes them a system admin, then signs in and returns the token. See <see cref="TestAccount"/>.</summary>
    protected async Task<string> CreateSystemAdmin(string email, string password)
    {
        string token = await Client.CreateSoloUser(email, password);
        (await SystemAdminCommand.RunAsync(["grant-system-admin", email], factory.Services)).Should().Be(0);

        return token;
    }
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