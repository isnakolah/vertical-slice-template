// Written from apps/api/http/flows/fix-the-capitals-in-your-name.http. Edit it and it stops following the flow. (49811113)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class FixCapitalsInYourNameJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Fix the capitals in your name: See who you are → Save your last name in a hurry → Fix its capitals → Read it back")]
    public async Task FixCapitalsInYourName_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        // Create user and login
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        string loginToken = await Client.LoginAsync(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", loginToken);

        // Step 1: See who you are
        HttpResponseMessage seeWhoYouAreResponse = await Client.GetAsync(Routes.Users.Current);
        seeWhoYouAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeWhoYouAreBody = await seeWhoYouAreResponse.Content.ReadResourceAsync<UserViewModel>();
        seeWhoYouAreBody!.Active.Should().BeTrue();
        seeWhoYouAreBody.Role.Should().Be("SoloUser");
        string userId = seeWhoYouAreBody.Id;

        // Step 2: Save your last name in a hurry
        using HttpRequestMessage saveYourLastNameInAHurryRequest = new(HttpMethod.Patch, Routes.Users.Item.Replace("{id}", userId));
        saveYourLastNameInAHurryRequest.Content = new StringContent("""
        {
          "lastName": "mckay"
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage saveYourLastNameInAHurryResponse = await Client.SendAsync(saveYourLastNameInAHurryRequest);
        saveYourLastNameInAHurryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? saveYourLastNameInAHurryBody = await saveYourLastNameInAHurryResponse.Content.ReadResourceAsync<UserViewModel>();
        saveYourLastNameInAHurryBody!.Id.Should().Be(userId);
        saveYourLastNameInAHurryBody.LastName.Should().Be("mckay");

        // Step 3: Fix its capitals
        using HttpRequestMessage fixItsCapitalsRequest = new(HttpMethod.Patch, Routes.Users.Item.Replace("{id}", userId));
        fixItsCapitalsRequest.Content = new StringContent("""
        {
          "lastName": "McKay"
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage fixItsCapitalsResponse = await Client.SendAsync(fixItsCapitalsRequest);
        fixItsCapitalsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? fixItsCapitalsBody = await fixItsCapitalsResponse.Content.ReadResourceAsync<UserViewModel>();
        fixItsCapitalsBody!.Id.Should().Be(userId);
        fixItsCapitalsBody.LastName.Should().Be("McKay");

        // Step 4: Read it back
        HttpResponseMessage readItBackResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", userId));
        readItBackResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? readItBackBody = await readItBackResponse.Content.ReadResourceAsync<UserViewModel>();
        readItBackBody!.Id.Should().Be(userId);
        readItBackBody.LastName.Should().Be("McKay");
    }
}
