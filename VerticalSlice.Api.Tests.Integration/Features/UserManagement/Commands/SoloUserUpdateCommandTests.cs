using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class SoloUserUpdateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "SoloUserUpdateCommand: Valid update request succeeds")]
    public async Task SoloUserUpdate_ValidRequest_Succeeds()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();

        UserUpdateRequestDTO updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "UpdatedFirstName",
            LastName = "UpdatedLastName",
            Email = userCredentials.Email,
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", userProfile!.Id.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        UserViewModel? updatedUser = await response.Content.ReadDataAsync<UserViewModel>();
        updatedUser.Should().NotBeNull();
        updatedUser!.FirstName.Should().Be("UpdatedFirstName");
        updatedUser.LastName.Should().Be("UpdatedLastName");
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "SoloUserUpdateCommand: Update another user returns forbidden")]
    public async Task SoloUserUpdate_AnotherUser_ReturnsForbidden()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        string user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        string user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        // Get user2 ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        UserViewModel? user2Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        
        // Act as user1 trying to update user2
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);

        UserUpdateRequestDTO updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "HackedName",
            LastName = "HackedLastName",
            Email = user2Credentials.Email,
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", user2Profile!.Id.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "SoloUserUpdateCommand: Invalid data returns bad request")]
    public async Task SoloUserUpdate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();

        UserUpdateRequestDTO invalidUpdateRequest = new UserUpdateRequestDTO
        {
            FirstName = "", // Invalid - empty
            LastName = "", // Invalid - empty
            Email = "invalid-email", // Invalid format
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", userProfile!.Id.ToString()),
            invalidUpdateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKeys("firstName", "lastName", "email");
        problem.Extensions["code"].Should().BeOfType<JsonElement>().Which.GetString().Should().Be("request.invalid");
    }

    [Fact(DisplayName = "SoloUserUpdateCommand: An unknown user returns a 404 problem with user.not_found")]
    public async Task SoloUserUpdate_UnknownUser_ReturnsNotFoundProblem()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password));

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", FakeData.UnknownId),
            ValidUpdate(email: FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate().Email)
        );

        // Assert
        await response.ShouldBeUserNotFound();
    }

    [Fact(DisplayName = "SoloUserUpdateCommand: The signed-in user, deleted since signing in, gets a 404 problem with user.not_found")]
    public async Task SoloUserUpdate_DeletedUser_ReturnsNotFoundProblem()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password));

        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent)).Content.ReadDataAsync<UserViewModel>();
        (await Client.DeleteAsync(Routes.Users.Delete.Replace("{id}", userProfile!.Id))).StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", userProfile.Id),
            ValidUpdate(email: userCredentials.Email)
        );

        // Assert
        await response.ShouldBeUserNotFound();
    }

    [Fact(DisplayName = "SoloUserUpdateCommand: Another user's email and phone number return one 409 naming both")]
    public async Task SoloUserUpdate_DetailsTakenByAnotherUser_ReturnsConflictNamingBoth()
    {
        // Arrange
        UserViewModel other = await CreateAndReadUser();
        UserViewModel me = await CreateAndReadUser();

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", me.Id),
            ValidUpdate(email: other.Email) with { PhoneNumber = other.PhoneNumber }
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("email").WhoseValue.Should().Equal("Email is already in use.");
        problem.Errors.Should().ContainKey("phoneNumber").WhoseValue.Should().Equal("Phone number is already in use.");
        problem.Detail.Should().Be("The request conflicts with existing data.");
        problem.Extensions["code"].Should().BeOfType<JsonElement>().Which.GetString().Should().Be("user.details_taken");
    }

    [Fact(DisplayName = "SoloUserUpdateCommand: Keeping your own email and phone number isn't a conflict, and an unchanged profile says so")]
    public async Task SoloUserUpdate_UnchangedProfile_ReturnsOkWithItsMessage()
    {
        // Arrange
        UserViewModel me = await CreateAndReadUser();

        UserUpdateRequestDTO unchanged = new UserUpdateRequestDTO
        {
            FirstName = me.FirstName,
            LastName = me.LastName,
            Email = me.Email,
            PhoneNumber = me.PhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(Routes.Users.Update.Replace("{id}", me.Id), unchanged);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("success").GetBoolean().Should().BeTrue();
        body.GetProperty("message").GetString().Should().Be("User profile is already up to date");
        body.GetProperty("data").GetProperty("id").GetString().Should().Be(me.Id);
    }

    private async Task<UserViewModel> CreateAndReadUser()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(credentials.Email, credentials.Password));

        UserViewModel? user = await (await Client.GetAsync(Routes.Users.GetCurrent)).Content.ReadDataAsync<UserViewModel>();

        return user!;
    }

    private static UserUpdateRequestDTO ValidUpdate(string email) => new UserUpdateRequestDTO
    {
        FirstName = "UpdatedFirstName",
        LastName = "UpdatedLastName",
        Email = email,
        PhoneNumber = FakeData.UniquePhoneNumber,
        ProfileImageUrl = "https://example.com/avatar.png"
    };
}
