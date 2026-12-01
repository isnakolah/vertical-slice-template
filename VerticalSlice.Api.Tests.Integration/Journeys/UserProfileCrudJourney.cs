using System.Net;
using System.Text.Json;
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
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        // Step 1: Create user account
        var createToken = await Client.CreateSoloUser(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        createToken.Should().NotBeNullOrWhiteSpace();
        
        // Set authorization header for subsequent requests
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", createToken);
        
        // Step 2: Read own profile
        var profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        profileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var profilePayload = await profileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var userProfile = profilePayload!.Data;
        userProfile.Should().NotBeNull();
        userProfile.Email.Should().Be(userCredentials.Email);
        userProfile.PhoneNumber.Should().NotBeNullOrWhiteSpace();
        
        var userId = userProfile.Id;
        var originalPhoneNumber = userProfile.PhoneNumber;
        
        // Step 3: Update profile information
        var updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "UpdatedFirstName",
            LastName = "UpdatedLastName", 
            Email = userCredentials.Email, // Keep same email
            PhoneNumber = "+254700123456",
            ProfileImageUrl = "https://example.com/avatar.png"
        };
        
        var updateResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.Update.Replace("{id}", userId.ToString()),
            value: updateRequest
        );
        
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var updatePayload = await updateResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var updatedUser = updatePayload!.Data;
        updatedUser.Should().NotBeNull();
        updatedUser.FirstName.Should().Be("UpdatedFirstName");
        updatedUser.LastName.Should().Be("UpdatedLastName");
        updatedUser.Email.Should().BeEquivalentTo(userCredentials.Email);
        updatedUser.PhoneNumber.Should().Be("+254700123456");
        updatedUser.PhoneNumber.Should().NotBe(originalPhoneNumber);
        
        // Step 4: Verify profile was updated by reading again
        var verifyResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        verifyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var verifyPayload = await verifyResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var verifiedProfile = verifyPayload!.Data;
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
        var user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        // Create first user
        var user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        
        // Create second user
        var user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        // Login as user2 and get their profile to get their ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
            
        var user2ProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var user2Payload = await user2ProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var user2Profile = user2Payload!.Data;
        var user2Id = user2Profile.Id;
        
        // Act: Login as user1 and attempt to update user2's profile
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);
        
        var updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "Hacker",
            LastName = "Attempt",
            Email = user2Credentials.Email,
            PhoneNumber = "+254711111111",
            ProfileImageUrl = "https://example.com/avatar.png"
        };
        
        var updateResponse = await Client.PutAsJsonAsync(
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
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var profilePayload = await profileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var userProfile = profilePayload!.Data;
        var userId = userProfile.Id;
        
        // Act: Attempt to update with invalid data (empty names)
        var invalidUpdateRequest = new UserUpdateRequestDTO
        {
            FirstName = "", // Invalid - empty
            LastName = "", // Invalid - empty
            Email = "invalid-email", // Invalid - not a proper email
            PhoneNumber = "12345", // Invalid - not E.164
            ProfileImageUrl = "https://example.com/avatar.png"
        };
        
        var updateResponse = await Client.PutAsJsonAsync(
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
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Get user ID from current profile
        var currentProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var currentProfilePayload = await currentProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var currentProfile = currentProfilePayload!.Data;
        var userId = currentProfile.Id;
        
        // Act: Get user by specific ID
        var userByIdResponse = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", userId.ToString())
        );
        
        // Assert
        userByIdResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var userByIdPayload = await userByIdResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var userById = userByIdPayload!.Data;
        userById.Should().NotBeNull();
        userById.Id.Should().Be(userId);
        userById.Email.Should().Be(userCredentials.Email);
        userById.PhoneNumber.Should().NotBeNullOrWhiteSpace();
    }

    [Fact(DisplayName = "Profile journey: Update with duplicate phone number should fail")]
    public async Task UserProfileCrud_UpdateWithDuplicatePhone_ShouldFail()
    {
        var user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        var user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        var user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);

        Client.SetBearerToken(user1Token);
        var user1ProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var user1Payload = await user1ProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var user1Profile = user1Payload!.Data;

        Client.SetBearerToken(user2Token);
        var user2ProfileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var user2Payload = await user2ProfileResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var user2Profile = user2Payload!.Data;

        var duplicatePhoneRequest = new UserUpdateRequestDTO
        {
          FirstName = user2Profile.FirstName,
          LastName = user2Profile.LastName,
          Email = user2Profile.Email,
          PhoneNumber = user1Profile.PhoneNumber,
          ProfileImageUrl = "https://example.com/avatar.png"
        };

        var response = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.Update.Replace("{id}", user2Profile.Id.ToString()),
            value: duplicatePhoneRequest
        );

        // Valid on its own, so not a 400: it clashes with user 1's number.
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("phoneNumber").WhoseValue.Should().Equal("Phone number is already in use.");
        problem.Errors.Should().NotContainKey("email");
    }
}
