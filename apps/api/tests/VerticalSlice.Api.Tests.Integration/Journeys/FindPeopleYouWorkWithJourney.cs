// Written from apps/api/http/flows/find-people-you-work-with.http. Edit it and it stops following the flow. (1d3657e6)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class FindPeopleYouWorkWithJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Find people you work with: See who you are → Search by email → Open the one you found → Open it again unchanged → Sort by something unknown → Ask for a page that doesn't exist → Search signed out")]
    public async Task FindPeopleYouWorkWith_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: See who you are
        HttpResponseMessage seeWhoYouAreResponse = await Client.GetAsync(Routes.Users.Current);
        seeWhoYouAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeWhoYouAreBody = await seeWhoYouAreResponse.Content.ReadResourceAsync<UserViewModel>();
        seeWhoYouAreBody!.Active.Should().BeTrue();
        seeWhoYouAreBody.Role.Should().Be("SoloUser");
        string userEmail = seeWhoYouAreBody.Email;
        string userId = seeWhoYouAreBody.Id;

        // Step 2: Search by email
        HttpResponseMessage searchByEmailResponse = await Client.GetAsync(Routes.Users.Collection + $"?q={userEmail}&active=true&sort=email");
        searchByEmailResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement searchByEmailBody = await searchByEmailResponse.Content.ReadFromJsonAsync<JsonElement>();
        searchByEmailBody.GetProperty("data").GetArrayLength().Should().Be(1);
        searchByEmailBody.GetProperty("data")[0].GetProperty("id").ToString().Should().Be(userId);

        // Step 3: Open the one you found
        HttpResponseMessage openTheOneYouFoundResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", userId));
        openTheOneYouFoundResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement openTheOneYouFoundBody = await openTheOneYouFoundResponse.Content.ReadFromJsonAsync<JsonElement>();
        openTheOneYouFoundBody.GetProperty("id").ToString().Should().Be(userId);
        openTheOneYouFoundBody.GetProperty("email").ToString().Should().Be(userEmail);
        string version = openTheOneYouFoundResponse.Headers.GetValues("ETag").First();

        // Step 4: Open it again unchanged
        using HttpRequestMessage openItAgainUnchangedRequest = new(HttpMethod.Get, Routes.Users.Item.Replace("{id}", userId));
        openItAgainUnchangedRequest.Headers.TryAddWithoutValidation("If-None-Match", $"{version}");
        HttpResponseMessage openItAgainUnchangedResponse = await Client.SendAsync(openItAgainUnchangedRequest);
        openItAgainUnchangedResponse.StatusCode.Should().Be(HttpStatusCode.NotModified);

        // Step 5: Sort by something unknown
        HttpResponseMessage sortBySomethingUnknownResponse = await Client.GetAsync(Routes.Users.Collection + "?sort=shoeSize");
        sortBySomethingUnknownResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement sortBySomethingUnknownBody = await sortBySomethingUnknownResponse.Content.ReadFromJsonAsync<JsonElement>();
        sortBySomethingUnknownBody.GetProperty("code").GetString().Should().Be("request.invalid");

        // Step 6: Ask for a page that doesn't exist
        HttpResponseMessage askForAPageThatDoesnTExistResponse = await Client.GetAsync(Routes.Users.Collection + "?cursor=made-up");
        askForAPageThatDoesnTExistResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement askForAPageThatDoesnTExistBody = await askForAPageThatDoesnTExistResponse.Content.ReadFromJsonAsync<JsonElement>();
        askForAPageThatDoesnTExistBody.GetProperty("code").GetString().Should().Be("paging.invalid_cursor");

        // Step 7: Search signed out
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage searchSignedOutResponse = await Client.GetAsync(Routes.Users.Collection);
        Client.DefaultRequestHeaders.Authorization = signedIn;
        searchSignedOutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement searchSignedOutBody = await searchSignedOutResponse.Content.ReadFromJsonAsync<JsonElement>();
        searchSignedOutBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
