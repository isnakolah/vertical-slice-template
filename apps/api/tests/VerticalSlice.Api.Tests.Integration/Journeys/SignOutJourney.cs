// Written from apps/api/http/flows/sign-out.http. Edit it and it stops following the flow. (f0061a4b)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class SignOutJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Sign out: See that you are signed in → Sign out → Sign out once more → Sign out without a sign-in → Ask who you are signed out")]
    public async Task SignOut_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: See that you are signed in
        HttpResponseMessage seeThatYouAreSignedInResponse = await Client.GetAsync(Routes.Users.Current);
        seeThatYouAreSignedInResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeThatYouAreSignedInBody = await seeThatYouAreSignedInResponse.Content.ReadResourceAsync<UserViewModel>();
        seeThatYouAreSignedInBody!.Active.Should().BeTrue();
        seeThatYouAreSignedInBody.Id.Should().NotBeNullOrEmpty();

        // Step 2: Sign out
        HttpResponseMessage signOutResponse = await Client.PostAsync(Routes.Auth.Logout, null);
        signOutResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 3: Sign out once more
        HttpResponseMessage signOutOnceMoreResponse = await Client.PostAsync(Routes.Auth.Logout, null);
        signOutOnceMoreResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 4: Sign out without a sign-in
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage signOutWithoutASignInResponse = await Client.PostAsync(Routes.Auth.Logout, null);
        Client.DefaultRequestHeaders.Authorization = signedIn;
        signOutWithoutASignInResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement signOutWithoutASignInBody = await signOutWithoutASignInResponse.Content.ReadFromJsonAsync<JsonElement>();
        signOutWithoutASignInBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");

        // Step 5: Ask who you are signed out
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn2 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage askWhoYouAreSignedOutResponse = await Client.GetAsync(Routes.Users.Current);
        Client.DefaultRequestHeaders.Authorization = signedIn2;
        askWhoYouAreSignedOutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement askWhoYouAreSignedOutBody = await askWhoYouAreSignedOutResponse.Content.ReadFromJsonAsync<JsonElement>();
        askWhoYouAreSignedOutBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
