// Written from apps/api/http/flows/check-that-the-api-is-up.http. Edit it and it stops following the flow. (d38f6114)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class CheckThatAPIIsUpJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Check that the API is up: Ask whether it runs → Ask whether it is ready → Ask for something that needs a sign-in")]
    public async Task CheckThatAPIIsUp_CompleteFlow_ShouldSucceed()
    {
        // Step 1: Ask whether it runs
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage askWhetherItRunsResponse = await Client.GetAsync("/health");
        Client.DefaultRequestHeaders.Authorization = signedIn;
        askWhetherItRunsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement askWhetherItRunsBody = await askWhetherItRunsResponse.Content.ReadFromJsonAsync<JsonElement>();
        askWhetherItRunsBody.GetProperty("status").GetString().Should().Be("Healthy");

        // Step 2: Ask whether it is ready
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn2 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage askWhetherItIsReadyResponse = await Client.GetAsync("/health/ready");
        Client.DefaultRequestHeaders.Authorization = signedIn2;
        askWhetherItIsReadyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement askWhetherItIsReadyBody = await askWhetherItIsReadyResponse.Content.ReadFromJsonAsync<JsonElement>();
        askWhetherItIsReadyBody.GetProperty("status").GetString().Should().Be("Healthy");

        // Step 3: Ask for something that needs a sign-in
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn3 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage askForSomethingThatNeedsASignInResponse = await Client.GetAsync(Routes.Users.Current);
        Client.DefaultRequestHeaders.Authorization = signedIn3;
        askForSomethingThatNeedsASignInResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement askForSomethingThatNeedsASignInBody = await askForSomethingThatNeedsASignInResponse.Content.ReadFromJsonAsync<JsonElement>();
        askForSomethingThatNeedsASignInBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
