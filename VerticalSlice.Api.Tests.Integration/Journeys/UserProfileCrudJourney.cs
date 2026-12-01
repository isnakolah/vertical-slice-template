using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class UserProfileCrudJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Profile journey: Create User → Read Profile → Update Profile → Access Updated Profile")]
    public async Task UserProfileCrud_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        // Step 1: Create user account
        string createToken = await Client.CreateSoloUser(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        createToken.Should().NotBeNullOrWhiteSpace();
        
        // Set authorization header for subsequent requests
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", createToken);

        // Step 2: Read own profile
        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        profileResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        ApiResponse<UserViewModel>? profilePayload = await profileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel userProfile = profilePayload!.Data;
        userProfile.Should().NotBeNull();
        userProfile.Email.Should().Be(userCredentials.Email);
        userProfile.PhoneNumber.Should().NotBeNullOrWhiteSpace();

        string userId = userProfile.Id;
        string originalPhoneNumber = userProfile.PhoneNumber;

        // Step 3: Update profile information
        UserUpdateRequestDTO updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "UpdatedFirstName",
            LastName = "UpdatedLastName", 
            Email = userCredentials.Email, // Keep same email
            PhoneNumber = "+254700123456",
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        HttpResponseMessage updateResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.Update.Replace("{id}", userId.ToString()),
            value: updateRequest
        );
        
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        ApiResponse<UserViewModel>? updatePayload = await updateResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel updatedUser = updatePayload!.Data;
        updatedUser.Should().NotBeNull();
        updatedUser.FirstName.Should().Be("UpdatedFirstName");
        updatedUser.LastName.Should().Be("UpdatedLastName");
        updatedUser.Email.Should().BeEquivalentTo(userCredentials.Email);
        updatedUser.PhoneNumber.Should().Be("+254700123456");
        updatedUser.PhoneNumber.Should().NotBe(originalPhoneNumber);

        // Step 4: Verify profile was updated by reading again
        HttpResponseMessage verifyResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        verifyResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        ApiResponse<UserViewModel>? verifyPayload = await verifyResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel verifiedProfile = verifyPayload!.Data;
        verifiedProfile.Should().NotBeNull();
        verifiedProfile.FirstName.Should().Be("UpdatedFirstName");
        verifiedProfile.LastName.Should().Be("UpdatedLastName");
        verifiedProfile.Email.Should().BeEquivalentTo(userCredentials.Email);
        verifiedProfile.PhoneNumber.Should().Be("+254700123456");
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "Profile journey: User cannot update another user's profile")]
    public async Task UserProfileCrud_UpdateAnotherUser_ShouldFail()
    {
        // Arrange - Create two users
        LoginWithEmailPasswordRequestDTO user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        // Create first user
        string user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);

        // Create second user
        string user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        // Login as user2 and get their profile to get their ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);

        HttpResponseMessage user2ProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        ApiResponse<UserViewModel>? user2Payload = await user2ProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel user2Profile = user2Payload!.Data;
        string user2Id = user2Profile.Id;
        
        // Act: Login as user1 and attempt to update user2's profile
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);

        UserUpdateRequestDTO updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "Hacker",
            LastName = "Attempt",
            Email = user2Credentials.Email,
            PhoneNumber = "+254711111111",
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        HttpResponseMessage updateResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.Update.Replace("{id}", user2Id.ToString()),
            value: updateRequest
        );
        
        // Assert: Should be forbidden or unauthorized
        updateResponse.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "Profile journey: Update with invalid data should fail")]
    public async Task UserProfileCrud_UpdateWithInvalidData_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        ApiResponse<UserViewModel>? profilePayload = await profileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel userProfile = profilePayload!.Data;
        string userId = userProfile.Id;

        // Act: Attempt to update with invalid data (empty names)
        UserUpdateRequestDTO invalidUpdateRequest = new UserUpdateRequestDTO
        {
            FirstName = "", // Invalid - empty
            LastName = "", // Invalid - empty
            Email = "invalid-email", // Invalid - not a proper email
            PhoneNumber = "12345", // Invalid - not E.164
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        HttpResponseMessage updateResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.Update.Replace("{id}", userId.ToString()),
            value: invalidUpdateRequest
        );
        
        // Assert: Should return bad request
        updateResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
    
    [Fact(DisplayName = "Profile journey: View specific user profile by ID")]
    public async Task UserProfileCrud_ViewUserById_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Get user ID from current profile
        HttpResponseMessage currentProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        ApiResponse<UserViewModel>? currentProfilePayload = await currentProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel currentProfile = currentProfilePayload!.Data;
        string userId = currentProfile.Id;

        // Act: Get user by specific ID
        HttpResponseMessage userByIdResponse = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", userId.ToString())
        );
        
        // Assert
        userByIdResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        ApiResponse<UserViewModel>? userByIdPayload = await userByIdResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel userById = userByIdPayload!.Data;
        userById.Should().NotBeNull();
        userById.Id.Should().Be(userId);
        userById.Email.Should().Be(userCredentials.Email);
        userById.PhoneNumber.Should().NotBeNullOrWhiteSpace();
    }

    [Fact(DisplayName = "Profile journey: Update with duplicate phone number should fail")]
    public async Task UserProfileCrud_UpdateWithDuplicatePhone_ShouldFail()
    {
        LoginWithEmailPasswordRequestDTO user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        string user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        string user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);

        Client.SetBearerToken(user1Token);
        HttpResponseMessage user1ProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        ApiResponse<UserViewModel>? user1Payload = await user1ProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel user1Profile = user1Payload!.Data;

        Client.SetBearerToken(user2Token);
        HttpResponseMessage user2ProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        ApiResponse<UserViewModel>? user2Payload = await user2ProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel user2Profile = user2Payload!.Data;

        UserUpdateRequestDTO duplicatePhoneRequest = new UserUpdateRequestDTO
        {
          FirstName = user2Profile.FirstName,
          LastName = user2Profile.LastName,
          Email = user2Profile.Email,
          PhoneNumber = user1Profile.PhoneNumber,
          ProfileImageUrl = "https://example.com/avatar.png"
        };

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.Update.Replace("{id}", user2Profile.Id.ToString()),
            value: duplicatePhoneRequest
        );

        // Valid on its own, so not a 400: it clashes with user 1's number.
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("phoneNumber").WhoseValue.Should().Equal("Phone number is already in use.");
        problem.Errors.Should().NotContainKey("email");
    }
}
