// Written from apps/api/http/flows/update-your-profile.http. Edit it and it stops following the flow. (697ca049)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class UpdateYourProfileJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Update your profile: See who you are → Open your profile → Replace your name → Change it from the old version → Change only your first name → Change your email to something that isn't one → Read it back")]
    public async Task UpdateYourProfile_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        // Lower case, as the flow's account: a profile change answers with the email in lower case.
        string userToken = await Client.CreateSoloUser(userCredentials.Email.ToLowerInvariant(), userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: See who you are
        HttpResponseMessage seeWhoYouAreResponse = await Client.GetAsync(Routes.Users.Current);
        seeWhoYouAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeWhoYouAreBody = await seeWhoYouAreResponse.Content.ReadResourceAsync<UserViewModel>();
        seeWhoYouAreBody!.Active.Should().BeTrue();
        seeWhoYouAreBody.Role.Should().Be("SoloUser");
        string ownEmail = seeWhoYouAreBody.Email;
        string ownPhone = seeWhoYouAreBody.PhoneNumber;
        string userId = seeWhoYouAreBody.Id;

        // Step 2: Open your profile
        HttpResponseMessage openYourProfileResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", userId));
        openYourProfileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement openYourProfileBody = await openYourProfileResponse.Content.ReadFromJsonAsync<JsonElement>();
        openYourProfileBody.GetProperty("id").ToString().Should().Be(userId);
        openYourProfileBody.GetProperty("email").ToString().Should().Be(ownEmail);
        string firstVersion = openYourProfileResponse.Headers.GetValues("ETag").First();

        // Step 3: Replace your name
        using HttpRequestMessage replaceYourNameRequest = new(HttpMethod.Put, Routes.Users.Item.Replace("{id}", userId));
        replaceYourNameRequest.Headers.TryAddWithoutValidation("If-Match", $"{firstVersion}");
        replaceYourNameRequest.Content = JsonContent.Create(new UserUpdateRequestDTO
        {
            Email = $"{ownEmail}",
            FirstName = "Vera",
            LastName = "Traveller",
            PhoneNumber = $"{ownPhone}",
            ProfileImageUrl = "https://app.example.com/people/vera.png",
        });
        HttpResponseMessage replaceYourNameResponse = await Client.SendAsync(replaceYourNameRequest);
        replaceYourNameResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? replaceYourNameBody = await replaceYourNameResponse.Content.ReadResourceAsync<UserViewModel>();
        replaceYourNameBody!.Id.Should().Be(userId);
        replaceYourNameBody.FirstName.Should().Be("Vera");
        replaceYourNameBody.LastName.Should().Be("Traveller");
        replaceYourNameBody.Email.Should().Be(ownEmail);
        replaceYourNameBody.PhoneNumber.Should().Be(ownPhone);

        // Step 4: Change it from the old version
        using HttpRequestMessage changeItFromTheOldVersionRequest = new(HttpMethod.Patch, Routes.Users.Item.Replace("{id}", userId));
        changeItFromTheOldVersionRequest.Headers.TryAddWithoutValidation("If-Match", $"{firstVersion}");
        changeItFromTheOldVersionRequest.Content = new StringContent("""
        {
          "firstName": "Toolate"
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeItFromTheOldVersionResponse = await Client.SendAsync(changeItFromTheOldVersionRequest);
        changeItFromTheOldVersionResponse.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        JsonElement changeItFromTheOldVersionBody = await changeItFromTheOldVersionResponse.Content.ReadFromJsonAsync<JsonElement>();
        changeItFromTheOldVersionBody.GetProperty("code").GetString().Should().Be("request.precondition_failed");

        // Step 5: Change only your first name
        using HttpRequestMessage changeOnlyYourFirstNameRequest = new(HttpMethod.Patch, Routes.Users.Item.Replace("{id}", userId));
        changeOnlyYourFirstNameRequest.Content = new StringContent("""
        {
          "firstName": "Victor"
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeOnlyYourFirstNameResponse = await Client.SendAsync(changeOnlyYourFirstNameRequest);
        changeOnlyYourFirstNameResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? changeOnlyYourFirstNameBody = await changeOnlyYourFirstNameResponse.Content.ReadResourceAsync<UserViewModel>();
        changeOnlyYourFirstNameBody!.Id.Should().Be(userId);
        changeOnlyYourFirstNameBody.FirstName.Should().Be("Victor");
        changeOnlyYourFirstNameBody.LastName.Should().Be("Traveller");

        // Step 6: Change your email to something that isn't one
        using HttpRequestMessage changeYourEmailToSomethingThatIsnTOneRequest = new(HttpMethod.Patch, Routes.Users.Item.Replace("{id}", userId));
        changeYourEmailToSomethingThatIsnTOneRequest.Content = new StringContent("""
        {
          "email": "not-an-email"
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeYourEmailToSomethingThatIsnTOneResponse = await Client.SendAsync(changeYourEmailToSomethingThatIsnTOneRequest);
        changeYourEmailToSomethingThatIsnTOneResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement changeYourEmailToSomethingThatIsnTOneBody = await changeYourEmailToSomethingThatIsnTOneResponse.Content.ReadFromJsonAsync<JsonElement>();
        changeYourEmailToSomethingThatIsnTOneBody.GetProperty("code").GetString().Should().Be("request.invalid");
        (changeYourEmailToSomethingThatIsnTOneBody.GetProperty("errors").GetProperty("email").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 7: Read it back
        HttpResponseMessage readItBackResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", userId));
        readItBackResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? readItBackBody = await readItBackResponse.Content.ReadResourceAsync<UserViewModel>();
        readItBackBody!.Id.Should().Be(userId);
        readItBackBody.FirstName.Should().Be("Victor");
        readItBackBody.LastName.Should().Be("Traveller");
        readItBackBody.Email.Should().Be(ownEmail);
        readItBackBody.PhoneNumber.Should().Be(ownPhone);
    }
}
