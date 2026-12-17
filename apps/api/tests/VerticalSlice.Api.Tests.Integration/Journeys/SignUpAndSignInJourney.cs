// Written from apps/api/http/flows/sign-up-and-sign-in.http. Edit it and it stops following the flow. (2fd60361)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class SignUpAndSignInJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Sign up and sign in: Sign up → Find the account as an admin → Sign in → Sign in with the wrong password → Sign up again with the same email → Sign up with a weak password → Sign in with a provider nobody set up")]
    public async Task SignUpAndSignIn_CompleteFlow_ShouldSucceed()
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
          "email": "ada-{{{{Guid.NewGuid()}}}}@example.com",
          "firstName": "Ada",
          "lastName": "Newman",
          "password": "Correct-Horse-7",
          "phoneNumber": "+1{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signUpResponse = await Client.SendAsync(signUpRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn;
        signUpResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        UserViewModel? signUpBody = await signUpResponse.Content.ReadResourceAsync<UserViewModel>();
        signUpBody!.FirstName.Should().Be("Ada");
        signUpBody.LastName.Should().Be("Newman");
        signUpBody.Email.Should().Contain("ada-");
        signUpBody.PhoneNumber.Should().Contain("+1");
        signUpBody.Active.Should().BeTrue();
        signUpBody.EmailVerified.Should().BeFalse();
        string email = signUpBody.Email;
        string userId = signUpBody.Id;

        // Step 2: Find the account as an admin
        HttpResponseMessage findTheAccountAsAnAdminResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", userId));
        findTheAccountAsAnAdminResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? findTheAccountAsAnAdminBody = await findTheAccountAsAnAdminResponse.Content.ReadResourceAsync<UserViewModel>();
        findTheAccountAsAnAdminBody!.Id.Should().Be(userId);
        findTheAccountAsAnAdminBody.Email.Should().Be(email);
        findTheAccountAsAnAdminBody.Role.Should().Be("SoloUser");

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
        (signInBody.GetProperty("accessToken").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();
        (signInBody.GetProperty("refreshToken").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();
        signInBody.GetProperty("user").GetProperty("id").ToString().Should().Be(userId);

        // Step 4: Sign in with the wrong password
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn3 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signInWithTheWrongPasswordRequest = new(HttpMethod.Post, Routes.Auth.Login);
        signInWithTheWrongPasswordRequest.Content = new StringContent($$$$"""
        {
          "email": "{{{{email}}}}",
          "password": "Wrong-Horse-7"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signInWithTheWrongPasswordResponse = await Client.SendAsync(signInWithTheWrongPasswordRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn3;
        signInWithTheWrongPasswordResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement signInWithTheWrongPasswordBody = await signInWithTheWrongPasswordResponse.Content.ReadFromJsonAsync<JsonElement>();
        signInWithTheWrongPasswordBody.GetProperty("code").GetString().Should().Be("auth.invalid_credentials");

        // Step 5: Sign up again with the same email
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn4 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signUpAgainWithTheSameEmailRequest = new(HttpMethod.Post, Routes.Auth.Register);
        signUpAgainWithTheSameEmailRequest.Content = new StringContent($$$$"""
        {
          "email": "{{{{email}}}}",
          "firstName": "Ada",
          "lastName": "Again",
          "password": "Correct-Horse-7",
          "phoneNumber": "+2{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signUpAgainWithTheSameEmailResponse = await Client.SendAsync(signUpAgainWithTheSameEmailRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn4;
        signUpAgainWithTheSameEmailResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        JsonElement signUpAgainWithTheSameEmailBody = await signUpAgainWithTheSameEmailResponse.Content.ReadFromJsonAsync<JsonElement>();
        signUpAgainWithTheSameEmailBody.GetProperty("code").GetString().Should().Be("user.details_taken");
        (signUpAgainWithTheSameEmailBody.GetProperty("errors").GetProperty("email").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 6: Sign up with a weak password
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn5 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signUpWithAWeakPasswordRequest = new(HttpMethod.Post, Routes.Auth.Register);
        signUpWithAWeakPasswordRequest.Content = new StringContent($$$$"""
        {
          "email": "weak-{{{{Guid.NewGuid()}}}}@example.com",
          "firstName": "Ada",
          "lastName": "Weak",
          "password": "abc",
          "phoneNumber": "+3{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signUpWithAWeakPasswordResponse = await Client.SendAsync(signUpWithAWeakPasswordRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn5;
        signUpWithAWeakPasswordResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement signUpWithAWeakPasswordBody = await signUpWithAWeakPasswordResponse.Content.ReadFromJsonAsync<JsonElement>();
        signUpWithAWeakPasswordBody.GetProperty("code").GetString().Should().Be("request.invalid");
        (signUpWithAWeakPasswordBody.GetProperty("errors").GetProperty("password").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 7: Sign in with a provider nobody set up
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn6 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signInWithAProviderNobodySetUpRequest = new(HttpMethod.Post, Routes.Auth.LoginWithProvider.Replace("{provider}", "Unknown"));
        signInWithAProviderNobodySetUpRequest.Content = new StringContent("""
        {
          "code": "any-code",
          "redirectUri": "https://app.example.com/signed-in"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signInWithAProviderNobodySetUpResponse = await Client.SendAsync(signInWithAProviderNobodySetUpRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn6;
        signInWithAProviderNobodySetUpResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement signInWithAProviderNobodySetUpBody = await signInWithAProviderNobodySetUpResponse.Content.ReadFromJsonAsync<JsonElement>();
        signInWithAProviderNobodySetUpBody.GetProperty("code").GetString().Should().Be("auth.provider_not_supported");
    }
}
