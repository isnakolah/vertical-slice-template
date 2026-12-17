// Written from apps/api/http/flows/stay-signed-in.http. Edit it and it stops following the flow. (f07bb88c)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class StaySignedInJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Stay signed in: Sign up → Find the account as an admin → Sign in → Renew the session → Use the first token again → Find that the newest token ended too")]
    public async Task StaySignedIn_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await CreateSystemAdmin(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Step 1: Sign up
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signUpRequest = new(HttpMethod.Post, Routes.Auth.Register);
        signUpRequest.Content = new StringContent($$$$"""
        {
          "email": "rosa-{{{{Guid.NewGuid()}}}}@example.com",
          "firstName": "Rosa",
          "lastName": "Returning",
          "password": "Correct-Horse-7",
          "phoneNumber": "+1{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signUpResponse = await Client.SendAsync(signUpRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn;
        signUpResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        UserViewModel? signUpBody = await signUpResponse.Content.ReadResourceAsync<UserViewModel>();
        signUpBody!.FirstName.Should().Be("Rosa");
        signUpBody.LastName.Should().Be("Returning");
        signUpBody.Email.Should().Contain("rosa-");
        signUpBody.PhoneNumber.Should().Contain("+1");
        string email = signUpBody.Email;
        string userId = signUpBody.Id;

        // Step 2: Find the account as an admin
        HttpResponseMessage findTheAccountAsAnAdminResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", userId));
        findTheAccountAsAnAdminResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? findTheAccountAsAnAdminBody = await findTheAccountAsAnAdminResponse.Content.ReadResourceAsync<UserViewModel>();
        findTheAccountAsAnAdminBody!.Id.Should().Be(userId);
        findTheAccountAsAnAdminBody.Email.Should().Be(email);

        // Step 3: Sign in
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn2 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signInRequest = new(HttpMethod.Post, Routes.Auth.Login);
        signInRequest.Content = new StringContent($$$$"""
        {
          "email": "{{{{email}}}}",
          "password": "Correct-Horse-7"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signInResponse = await Client.SendAsync(signInRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn2;
        signInResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement signInBody = await signInResponse.Content.ReadFromJsonAsync<JsonElement>();
        signInBody.GetProperty("tokenType").GetString().Should().Be("Bearer");
        signInBody.GetProperty("user").GetProperty("id").ToString().Should().Be(userId);
        string firstToken = signInBody.GetProperty("refreshToken").ToString();

        // Step 4: Renew the session
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn3 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage renewTheSessionRequest = new(HttpMethod.Post, Routes.Auth.Refresh);
        renewTheSessionRequest.Content = new StringContent($$$$"""
        {
          "refreshToken": "{{{{firstToken}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage renewTheSessionResponse = await Client.SendAsync(renewTheSessionRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn3;
        renewTheSessionResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        LoginResponseDTO? renewTheSessionBody = await renewTheSessionResponse.Content.ReadResourceAsync<LoginResponseDTO>();
        renewTheSessionBody!.TokenType.Should().Be("Bearer");
        renewTheSessionBody.AccessToken.Should().NotBeNullOrEmpty();
        renewTheSessionBody.RefreshToken.Should().NotBeNullOrEmpty();
        renewTheSessionBody.RefreshToken.Should().NotBe(firstToken);
        string secondToken = renewTheSessionBody.RefreshToken;

        // Step 5: Use the first token again
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn4 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage useTheFirstTokenAgainRequest = new(HttpMethod.Post, Routes.Auth.Refresh);
        useTheFirstTokenAgainRequest.Content = new StringContent($$$$"""
        {
          "refreshToken": "{{{{firstToken}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage useTheFirstTokenAgainResponse = await Client.SendAsync(useTheFirstTokenAgainRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn4;
        useTheFirstTokenAgainResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement useTheFirstTokenAgainBody = await useTheFirstTokenAgainResponse.Content.ReadFromJsonAsync<JsonElement>();
        useTheFirstTokenAgainBody.GetProperty("code").GetString().Should().Be("auth.invalid_refresh_token");

        // Step 6: Find that the newest token ended too
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn5 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage findThatTheNewestTokenEndedTooRequest = new(HttpMethod.Post, Routes.Auth.Refresh);
        findThatTheNewestTokenEndedTooRequest.Content = new StringContent($$$$"""
        {
          "refreshToken": "{{{{secondToken}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage findThatTheNewestTokenEndedTooResponse = await Client.SendAsync(findThatTheNewestTokenEndedTooRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn5;
        findThatTheNewestTokenEndedTooResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement findThatTheNewestTokenEndedTooBody = await findThatTheNewestTokenEndedTooResponse.Content.ReadFromJsonAsync<JsonElement>();
        findThatTheNewestTokenEndedTooBody.GetProperty("code").GetString().Should().Be("auth.invalid_refresh_token");
    }
}
