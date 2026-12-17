// Written from apps/api/http/flows/recover-an-account.http. Edit it and it stops following the flow. (f25b602c)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class RecoverAccountJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Recover an account: Sign up → Ask for a password reset → Ask for one without a real email → Reset it with a made-up token → Ask for the confirmation email again → Confirm the email with a made-up token → See that nothing was confirmed → Sign in with the old password")]
    public async Task RecoverAccount_CompleteFlow_ShouldSucceed()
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
          "email": "otto-{{{{Guid.NewGuid()}}}}@example.com",
          "firstName": "Otto",
          "lastName": "Forgetful",
          "password": "Correct-Horse-7",
          "phoneNumber": "+4{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signUpResponse = await Client.SendAsync(signUpRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn;
        signUpResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        UserViewModel? signUpBody = await signUpResponse.Content.ReadResourceAsync<UserViewModel>();
        signUpBody!.FirstName.Should().Be("Otto");
        signUpBody.LastName.Should().Be("Forgetful");
        signUpBody.Email.Should().Contain("otto-");
        signUpBody.PhoneNumber.Should().Contain("+4");
        string email = signUpBody.Email;
        string userId = signUpBody.Id;

        // Step 2: Ask for a password reset
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn2 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage askForAPasswordResetRequest = new(HttpMethod.Post, Routes.Auth.ForgotPassword);
        askForAPasswordResetRequest.Content = new StringContent($$$$"""
        {
          "email": "{{{{email}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage askForAPasswordResetResponse = await Client.SendAsync(askForAPasswordResetRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn2;
        askForAPasswordResetResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 3: Ask for one without a real email
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn3 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage askForOneWithoutARealEmailRequest = new(HttpMethod.Post, Routes.Auth.ForgotPassword);
        askForOneWithoutARealEmailRequest.Content = new StringContent("""
        {
          "email": "not-an-email"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage askForOneWithoutARealEmailResponse = await Client.SendAsync(askForOneWithoutARealEmailRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn3;
        askForOneWithoutARealEmailResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement askForOneWithoutARealEmailBody = await askForOneWithoutARealEmailResponse.Content.ReadFromJsonAsync<JsonElement>();
        askForOneWithoutARealEmailBody.GetProperty("code").GetString().Should().Be("request.invalid");

        // Step 4: Reset it with a made-up token
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn4 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage resetItWithAMadeUpTokenRequest = new(HttpMethod.Post, Routes.Auth.ResetPassword);
        resetItWithAMadeUpTokenRequest.Content = new StringContent("""
        {
          "newPassword": "Better-Horse-8",
          "token": "made-up-reset-token"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage resetItWithAMadeUpTokenResponse = await Client.SendAsync(resetItWithAMadeUpTokenRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn4;
        resetItWithAMadeUpTokenResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement resetItWithAMadeUpTokenBody = await resetItWithAMadeUpTokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        resetItWithAMadeUpTokenBody.GetProperty("code").GetString().Should().Be("auth.reset_token_invalid");

        // Step 5: Ask for the confirmation email again
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn5 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage askForTheConfirmationEmailAgainRequest = new(HttpMethod.Post, Routes.Auth.ResendEmail);
        askForTheConfirmationEmailAgainRequest.Content = new StringContent($$$$"""
        {
          "email": "{{{{email}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage askForTheConfirmationEmailAgainResponse = await Client.SendAsync(askForTheConfirmationEmailAgainRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn5;
        askForTheConfirmationEmailAgainResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 6: Confirm the email with a made-up token
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn6 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage confirmTheEmailWithAMadeUpTokenRequest = new(HttpMethod.Post, Routes.Auth.ConfirmEmail);
        confirmTheEmailWithAMadeUpTokenRequest.Content = new StringContent("""
        {
          "token": "made-up-email-token"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage confirmTheEmailWithAMadeUpTokenResponse = await Client.SendAsync(confirmTheEmailWithAMadeUpTokenRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn6;
        confirmTheEmailWithAMadeUpTokenResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement confirmTheEmailWithAMadeUpTokenBody = await confirmTheEmailWithAMadeUpTokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        confirmTheEmailWithAMadeUpTokenBody.GetProperty("code").GetString().Should().Be("auth.email_token_invalid");

        // Step 7: See that nothing was confirmed
        HttpResponseMessage seeThatNothingWasConfirmedResponse = await Client.GetAsync(Routes.Organizations.MemberUser.Replace("{userId}", userId));
        seeThatNothingWasConfirmedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeThatNothingWasConfirmedBody = await seeThatNothingWasConfirmedResponse.Content.ReadResourceAsync<UserViewModel>();
        seeThatNothingWasConfirmedBody!.Id.Should().Be(userId);
        seeThatNothingWasConfirmedBody.Email.Should().Be(email);
        seeThatNothingWasConfirmedBody.EmailVerified.Should().BeFalse();

        // Step 8: Sign in with the old password
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn7 = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signInWithTheOldPasswordRequest = new(HttpMethod.Post, Routes.Auth.Login);
        signInWithTheOldPasswordRequest.Content = new StringContent($$$$"""
        {
          "email": "{{{{email}}}}",
          "password": "Correct-Horse-7"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signInWithTheOldPasswordResponse = await Client.SendAsync(signInWithTheOldPasswordRequest);
        Client.DefaultRequestHeaders.Authorization = signedIn7;
        signInWithTheOldPasswordResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement signInWithTheOldPasswordBody = await signInWithTheOldPasswordResponse.Content.ReadFromJsonAsync<JsonElement>();
        signInWithTheOldPasswordBody.GetProperty("tokenType").GetString().Should().Be("Bearer");
        signInWithTheOldPasswordBody.GetProperty("user").GetProperty("id").ToString().Should().Be(userId);
    }
}
